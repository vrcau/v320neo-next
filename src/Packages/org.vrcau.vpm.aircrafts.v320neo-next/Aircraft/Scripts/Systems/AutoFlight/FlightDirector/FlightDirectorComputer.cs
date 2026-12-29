using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.Lateral;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.Vertical;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector
{
    /// <summary>
    /// 飞行指引计算机主调度：
    /// Owner 端每 FixedUpdate 运行（50Hz）；非 Owner 端按 <see cref="remoteUpdateIntervalSeconds"/> 低频本地计算（20Hz），
    /// 实现零高频网络同步下副驾/乘客端完整的 FD 显示。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.FlightDirectorComputer)]
    public sealed class FlightDirectorComputer : AbstractAvionicsBusClient
    {
        [Header("--- Guidance Law References (Optional Auto-Find) ---")]
        public LateralGuidanceLaw lateralGuidanceLaw;
        public VerticalGuidanceLaw verticalGuidanceLaw;

        [Header("--- FD Bar Scaling & Filtering ---")]
        public float maxPitchDevDeg = 15.0f;
        public float maxRollDevDeg = 30.0f;
        public float maxFpaDevDeg = 10.0f;
        public float fdBarFilterSpeed = 12.0f;

        [Header("--- Non-Owner Update Rate ---")]
        public float remoteUpdateIntervalSeconds = 0.05f;

        private float _smoothedPitchErr;
        private float _smoothedRollErr;
        private float _smoothedYawNorm;
        private float _lastRemoteUpdateTime;

        protected override void _OnAvionicsBusStart()
        {
            if (lateralGuidanceLaw == null)
                lateralGuidanceLaw = GetComponentInChildren<LateralGuidanceLaw>(true);
            if (verticalGuidanceLaw == null)
                verticalGuidanceLaw = GetComponentInChildren<VerticalGuidanceLaw>(true);

            ResetOutputs();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetOutputs();
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            ResetOutputs();
        }

        private void FixedUpdate()
        {
            if (lateralGuidanceLaw == null || verticalGuidanceLaw == null) return;

            var isOwner = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership);
            float dt;

            if (isOwner)
            {
                dt = Time.fixedDeltaTime;
            }
            else
            {
                var now = Time.time;
                dt = now - _lastRemoteUpdateTime;
                if (dt < remoteUpdateIntervalSeconds) return;
                _lastRemoteUpdateTime = now;
                if (dt > 0.25f) dt = remoteUpdateIntervalSeconds;
            }

            if (dt <= 0f) return;

            var latMode = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            var vertMode = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            var fdFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags);

            var currPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var currRollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);
            var currFpaDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg);

            var targetRollDeg = lateralGuidanceLaw.ComputeTargetRoll(latMode, dt);
            verticalGuidanceLaw.ComputeTargetPitchAndFpa(vertMode, dt, out var targetPitchDeg, out var targetFpaDeg);

            var isFpdBirdMode = (fdFlags & FdCommandValidFlags.FpdBirdMode) != 0;
            var rawPitchErr = isFpdBirdMode ? (targetFpaDeg - currFpaDeg) : (targetPitchDeg - currPitchDeg);
            var rawRollErr = targetRollDeg - currRollDeg;

            var alpha = 1f - Mathf.Exp(-fdBarFilterSpeed * dt);
            _smoothedPitchErr = Mathf.Lerp(_smoothedPitchErr, rawPitchErr, alpha);
            _smoothedRollErr = Mathf.Lerp(_smoothedRollErr, rawRollErr, alpha);
            var rawYawNorm = lateralGuidanceLaw.ComputeYawGuidanceNormalized(latMode);
            _smoothedYawNorm = Mathf.Lerp(_smoothedYawNorm, rawYawNorm, alpha);

            var vertScale = Mathf.Max(isFpdBirdMode ? maxFpaDevDeg : maxPitchDevDeg, 1f);
            var rollScale = Mathf.Max(maxRollDevDeg, 1f);

            // 保持与现有 PFD Animator 参数方向一致：
            // pitchError > 0（需抬头）时 FD_ver 减小；rollError > 0（需右坡）时 FD_hor 增大
            var fdPitchNorm = Mathf.Clamp01(0.5f + (-_smoothedPitchErr / vertScale) * 0.5f);
            var fdRollNorm = Mathf.Clamp01(0.5f + (_smoothedRollErr / rollScale) * 0.5f);

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetPitchDeg, targetPitchDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetRollDeg, targetRollDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetFpaDeg, targetFpaDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_PitchErrorDeg, _smoothedPitchErr);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_RollErrorDeg, _smoothedRollErr);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_PitchBarNormalized, fdPitchNorm);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_RollBarNormalized, fdRollNorm);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_YawBarNormalized, Mathf.Clamp(_smoothedYawNorm, -1f, 1f));
        }

        private void ResetOutputs()
        {
            var currPitchDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var currRollDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);
            var currFpaDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg);
            var currVsFpm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);

            if (lateralGuidanceLaw != null) lateralGuidanceLaw.ResetLaw(currRollDeg);
            if (verticalGuidanceLaw != null) verticalGuidanceLaw.ResetLaw(currPitchDeg, currFpaDeg, currVsFpm);

            _smoothedPitchErr = 0f;
            _smoothedRollErr = 0f;
            _smoothedYawNorm = 0f;
            _lastRemoteUpdateTime = Time.time;

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetPitchDeg, currPitchDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetRollDeg, currRollDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetFpaDeg, currFpaDeg);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_PitchErrorDeg, 0f);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_RollErrorDeg, 0f);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_PitchBarNormalized, 0.5f);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_RollBarNormalized, 0.5f);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_YawBarNormalized, 0f);
        }
    }
}
