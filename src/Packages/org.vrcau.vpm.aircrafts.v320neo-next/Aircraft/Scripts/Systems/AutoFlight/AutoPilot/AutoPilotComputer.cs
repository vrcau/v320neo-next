using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.AutoPilot
{
    /// <summary>
    /// ATA 22 自动驾驶内环伺服（仅 Owner 运行）：
    /// 读取总线上的目标俯仰角/坡度角，输出虚拟侧杆指令 <c>V32NN_Frequent_FlightControl_AutoPilotInput</c>
    /// 驱动现有 FBW（<c>FlightControlLaw</c>），复用 C* 俯仰律、滚转速率律、偏航转弯协调与全套包线保护。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.AutoPilotComputer)]
    public sealed class AutoPilotComputer : AbstractAvionicsBusClient
    {
        [Header("--- Pitch Loop (Pitch Error -> C* Virtual Stick) ---")]
        public float pitchKp = 0.08f;
        public float pitchKi = 0.015f;
        public float pitchKdRate = 0.04f;
        public float pitchMaxIntegrator = 2.0f;
        public float maxPitchInput = 0.65f;
        public float pitchCmdSlewRate = 1.5f;

        [Header("--- Roll Loop (Bank Error -> Roll Rate -> Virtual Stick) ---")]
        public float bankToRollRateKp = 0.6f;
        public float maxApRollRateDegPerSec = 6.0f;
        public float fbwFullStickRollRateDegPerSec = 15.0f;
        public float maxRollInput = 0.6f;
        public float rollCmdSlewRate = 2.0f;

        private float _pitchIntegrator;
        private float _lastPitchCmd;
        private float _lastRollCmd;
        private bool _wasActive;

        protected override void _OnAvionicsBusStart()
        {
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged,
                nameof(_OnAutoPilotEngagedChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership,
                nameof(_OnOwnershipChanged));

            ResetAndClearOutput();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetAndClearOutput();
        }

        public void _OnAutoPilotEngagedChanged()
        {
            var isEngaged = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged);
            var isOwner = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership);

            if (!isEngaged || !isOwner)
            {
                ResetAndClearOutput();
            }
        }

        public void _OnOwnershipChanged()
        {
            if (!_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership))
            {
                ResetAndClearOutput();
            }
        }

        private void FixedUpdate()
        {
            var isOwner = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership);
            var isEngaged = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged);
            var isActive = isOwner && isEngaged;

            if (!isActive)
            {
                if (_wasActive)
                {
                    ResetAndClearOutput();
                }

                return;
            }

            _wasActive = true;

            var dt = Time.fixedDeltaTime;
            if (dt <= 0f) return;

            var targetPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetPitchDeg);
            var targetRollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetRollDeg);

            var currPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var currPitchRateDegPerSec = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond);
            var currRollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);

            // 1. 俯仰通道（带条件积分抗饱和）
            var pitchErrorDeg = targetPitchDeg - currPitchDeg;
            var unsatDemand = pitchErrorDeg * pitchKp + _pitchIntegrator * pitchKi - currPitchRateDegPerSec * pitchKdRate;
            var isSaturatedSameDir =
                (unsatDemand > maxPitchInput && pitchErrorDeg > 0f) ||
                (unsatDemand < -maxPitchInput && pitchErrorDeg < 0f);

            if (!isSaturatedSameDir)
            {
                _pitchIntegrator = Mathf.Clamp(_pitchIntegrator + pitchErrorDeg * dt, -pitchMaxIntegrator, pitchMaxIntegrator);
            }

            var rawPitchDemand = pitchErrorDeg * pitchKp + _pitchIntegrator * pitchKi - currPitchRateDegPerSec * pitchKdRate;
            // 与 NormalSubPitchLaw 符号一致：正俯仰需求（抬头）对应负向 AutoPilotInput.x
            var targetPitchInput = Mathf.Clamp(-rawPitchDemand, -maxPitchInput, maxPitchInput);
            _lastPitchCmd = Mathf.MoveTowards(_lastPitchCmd, targetPitchInput, pitchCmdSlewRate * dt);

            // 2. 滚转通道（目标坡度 -> 目标滚转率 -> 映射至 FBW 15 deg/s 满杆比例）
            var rollErrorDeg = targetRollDeg - currRollDeg;
            var desiredRollRateDeg = Mathf.Clamp(rollErrorDeg * bankToRollRateKp, -maxApRollRateDegPerSec, maxApRollRateDegPerSec);
            var fullStickRate = Mathf.Max(fbwFullStickRollRateDegPerSec, 1f);
            // 与 FlightRollSubLateralLaw 符号一致：正滚转需求（右坡）对应负向 AutoPilotInput.z
            var targetRollInput = Mathf.Clamp(-desiredRollRateDeg / fullStickRate, -maxRollInput, maxRollInput);
            _lastRollCmd = Mathf.MoveTowards(_lastRollCmd, targetRollInput, rollCmdSlewRate * dt);

            // 3. 偏航通道置零，交给 FBW FlightYawLateralLaw 自动完成转弯协调与偏航阻尼
            _WriteVector3(
                AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_AutoPilotInput,
                new Vector3(_lastPitchCmd, 0f, _lastRollCmd)
            );
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_ApPitchCmd, _lastPitchCmd);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_ApRollCmd, _lastRollCmd);
        }

        private void ResetAndClearOutput()
        {
            _wasActive = false;
            _pitchIntegrator = 0f;
            _lastPitchCmd = 0f;
            _lastRollCmd = 0f;

            _WriteVector3(AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_AutoPilotInput, Vector3.zero);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_ApPitchCmd, 0f);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_ApRollCmd, 0f);
        }
    }
}
