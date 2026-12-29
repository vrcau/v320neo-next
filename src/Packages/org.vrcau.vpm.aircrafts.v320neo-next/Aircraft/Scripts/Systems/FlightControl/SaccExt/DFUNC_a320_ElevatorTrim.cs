using JetBrains.Annotations;
using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

//note:this code is original from https://github.com/esnya/EsnyaSFAddons
//to satisfy vau320's demand, add autotrim
//to optimize change vellift in SAV to trim
//2024-09-29 尝试一个新东西，先把这个脚本作用在JoystickOverridde上，（FBW？）
//2026-10-12 自动配平逻辑移动到 LegacyAutoElevatorTrim
namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.SaccExt
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.SaccJoystickOverridenActuator)]
    public class DFUNC_a320_ElevatorTrim : AbstractAvionicsBusClient
    {
        public SaccAirVehicle SAVControl;
        public string animatorParameterName = "elevtrim";

        private Rigidbody _vehicleRigidbody;
        private Transform _pitchForcePosition;
        private Animator _vehicleAnimator;

        private float _rotMultiMaxSpeed;

        public const float MinTrimDeg = -4.0f;
        public const float MaxTrimDeg = 13.5f;

        public float initialTrim = 0f;
        public float trimStrengthPerDeg = 1f / 13.5f;
        private float _prevTrim;

        private float Trim
        {
            get => _ReadFloat(TrimPositionId);
            set => _WriteFloat(TrimPositionId, Mathf.Clamp(value, MinTrimDeg, MaxTrimDeg));
        }

        private const AvionicsBusFloatDataIds TrimPositionId =
            AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_Sync_TrimPosition;

        private const AvionicsBusFloatDataIds ManualInputTimestampId =
            AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_ManualInputTimestamp;

        #region Lifetime (Start, Respawn)

        public void SFEXT_L_EntityStart()
        {
            _rotMultiMaxSpeed = SAVControl.RotMultiMaxSpeed;
            _vehicleAnimator = SAVControl.VehicleAnimator;
            _vehicleRigidbody = SAVControl.VehicleRigidbody;
            _pitchForcePosition = SAVControl.PitchMoment;
        }
        
        private void Start()
        {
            _rotMultiMaxSpeed = SAVControl.RotMultiMaxSpeed;
            _vehicleAnimator = SAVControl.VehicleAnimator;
            _vehicleRigidbody = SAVControl.VehicleRigidbody;
            _pitchForcePosition = SAVControl.PitchMoment;
        }

        protected override void _OnAvionicsBusStart()
        {
            _WriteFloat(ManualInputTimestampId, -1f);
            _SubscribeBool(AvionicsBusBoolDataIds.Sim_Infrequent_HasPilot, nameof(_HasPilotChanged));

            ResetStatus();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner() => ResetStatus();

        public void _HasPilotChanged()
        {
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HasPilot))
                gameObject.SetActive(true);
        }

        #endregion

        private void ResetStatus()
        {
            Trim = initialTrim;
            _prevTrim = Trim;

            DoTrimAnimatorAndUiUpdate();
        }

        private void DoTrimAnimatorAndUiUpdate()
        {
            if (_vehicleAnimator)
            {
                var normalizedAnim = Mathf.Clamp01(0.5f + (Trim / MaxTrimDeg) * 0.5f);
                _vehicleAnimator.SetFloat(animatorParameterName, normalizedAnim);
            }
        }

        private void FixedUpdate()
        {
            var hasPilot = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HasPilot);
            var isPilot = _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_IsPilot);

            var trimChanged = !Mathf.Approximately(Trim, _prevTrim);
            _prevTrim = Trim;

            if (trimChanged) DoTrimAnimatorAndUiUpdate();
            if (!hasPilot && !trimChanged)
                gameObject.SetActive(false);

            if (!isPilot) return;

            var rotLift = Mathf.Clamp(SAVControl.AirSpeed / _rotMultiMaxSpeed, -1, 1);

            var trimForce = (Trim * trimStrengthPerDeg * SAVControl.PitchStrength) * rotLift * SAVControl.Atmosphere *
                            -SAVControl.VehicleTransform.up;
            trimForce *= _vehicleRigidbody.mass;
            _vehicleRigidbody.AddForceAtPosition(trimForce, _pitchForcePosition.position, ForceMode.Force);

            //尝试了不同的作用力方式
            //1.改VelLiftStart
            //SAVControl.SetProgramVariable("VelLiftStart", trim * trimStrength + trimBias);
            //2.AddForceAtPosition

            //Vector3 trimPitching = Vector3.zero;
            //trim *= SAVControl.PitchStrength;
            //trim *= rotlift * Mathf.Min(SAVControl.AoALiftPitch, SAVControl.AoALiftYaw);
            //var downspeed = -Vector3.Dot(SAVControl.AirVel, SAVControl.VehicleTransform.up);
            //trimPitching = ((((SAVControl.VehicleTransform.up * trim) + (SAVControl.VehicleTransform.up * downspeed * SAVControl.VelStraightenStrPitch * SAVControl.AoALiftPitch * rotlift)) * SAVControl.Atmosphere));
            //vehicleRigidbody.AddForceAtPosition(trimPitching, transform.position, ForceMode.Force);//deltatime is built into ForceMode.Force

            //3.写JoystickOverride
            //FBWRotationInputs.x = Mathf.Clamp(trim, -1, 1);
            //FBWRotationInputs.y = 0;
            //FBWRotationInputs.z = 0;
            //SAVControl.SetProgramVariable("JoystickOverride", FBWRotationInputs);
        }

        #region User Input

        public KeyCode desktopUp = KeyCode.PageUp, desktopDown = KeyCode.PageDown;

        public float desktopStep = 0.1f;
        public float desktopRatePerSecond = 1.0f;

        [PublicAPI]
        public void _TrimUp()
        {
            Trim += desktopStep;
            _WriteFloat(ManualInputTimestampId, Time.time);
        }

        [PublicAPI]
        public void _TrimDown()
        {
            Trim -= desktopStep;
            _WriteFloat(ManualInputTimestampId, Time.time);
        }

        public override void PostLateUpdate()
        {
            if (!_ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_IsPilot)) return;

            var isUp = Input.GetKey(desktopUp);
            var isDown = Input.GetKey(desktopDown);
            if (!isUp && !isDown) return;

            var delta = desktopRatePerSecond * Time.deltaTime;
            if (isUp) Trim += delta;
            if (isDown) Trim -= delta;
            _WriteFloat(ManualInputTimestampId, Time.time);
        }

        #endregion
    }
}