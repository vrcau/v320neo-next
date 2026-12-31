using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class SimpleFlapAnimatorDriver : AbstractAvionicsBusClient
    {
        public SaccAirVehicle airVehicle;
        public Animator vehicleAnimator;

        public string flapAngleParameterName = "flapsangle";
        public string slatAngleParameterName = "slatsangle";
        public string flapLeverParameterName = "flapslever";

        public float maxFlapAngle = 35f;
        public float maxSlatAngle = 27f;
        public int maxLeverIndex = 4;

        private const AvionicsBusIntDataIds LeverIndexId =
            AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex;

        private const AvionicsBusFloatDataIds FlapAngleId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_FlapAngle;

        private const AvionicsBusFloatDataIds SlatAngleId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_SlatAngle;

        private int _flapAngleHash;
        private int _slatAngleHash;
        private int _flapLeverHash;
        private bool _hasFlapAngleParam;
        private bool _hasSlatAngleParam;
        private bool _hasFlapLeverParam;
        private bool _busReady;
        private float _lastFlapAngle;
        private float _lastSlatAngle;

        protected override void _OnAvionicsBusStart()
        {
            if (vehicleAnimator == null && airVehicle != null)
            {
                vehicleAnimator = airVehicle.VehicleAnimator;
            }

            _hasFlapAngleParam = !string.IsNullOrEmpty(flapAngleParameterName);
            if (_hasFlapAngleParam) _flapAngleHash = Animator.StringToHash(flapAngleParameterName);

            _hasSlatAngleParam = !string.IsNullOrEmpty(slatAngleParameterName);
            if (_hasSlatAngleParam) _slatAngleHash = Animator.StringToHash(slatAngleParameterName);

            _hasFlapLeverParam = !string.IsNullOrEmpty(flapLeverParameterName);
            if (_hasFlapLeverParam) _flapLeverHash = Animator.StringToHash(flapLeverParameterName);

            _SubscribeInt(LeverIndexId, nameof(_OnLeverIndexChanged));
            _busReady = true;

            ForceRefreshAnimator();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ForceRefreshAnimator();
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            ForceRefreshAnimator();
        }

        public void _OnLeverIndexChanged()
        {
            if (!_busReady || vehicleAnimator == null || !_hasFlapLeverParam || maxLeverIndex <= 0) return;

            var lever = _ReadInt(LeverIndexId);
            vehicleAnimator.SetFloat(_flapLeverHash, Mathf.Clamp01((float)lever / maxLeverIndex));
        }

        private void LateUpdate()
        {
            if (!_busReady || vehicleAnimator == null) return;

            var flapAngle = _ReadFloat(FlapAngleId);
            var slatAngle = _ReadFloat(SlatAngleId);

            if (_hasFlapAngleParam && maxFlapAngle > 0f && !Mathf.Approximately(flapAngle, _lastFlapAngle))
            {
                _lastFlapAngle = flapAngle;
                vehicleAnimator.SetFloat(_flapAngleHash, Mathf.Clamp01(flapAngle / maxFlapAngle));
            }

            if (_hasSlatAngleParam && maxSlatAngle > 0f && !Mathf.Approximately(slatAngle, _lastSlatAngle))
            {
                _lastSlatAngle = slatAngle;
                vehicleAnimator.SetFloat(_slatAngleHash, Mathf.Clamp01(slatAngle / maxSlatAngle));
            }
        }

        private void ForceRefreshAnimator()
        {
            if (!_busReady || vehicleAnimator == null) return;

            _OnLeverIndexChanged();

            _lastFlapAngle = _ReadFloat(FlapAngleId);
            if (_hasFlapAngleParam && maxFlapAngle > 0f)
            {
                vehicleAnimator.SetFloat(_flapAngleHash, Mathf.Clamp01(_lastFlapAngle / maxFlapAngle));
            }

            _lastSlatAngle = _ReadFloat(SlatAngleId);
            if (_hasSlatAngleParam && maxSlatAngle > 0f)
            {
                vehicleAnimator.SetFloat(_slatAngleHash, Mathf.Clamp01(_lastSlatAngle / maxSlatAngle));
            }
        }
    }
}
