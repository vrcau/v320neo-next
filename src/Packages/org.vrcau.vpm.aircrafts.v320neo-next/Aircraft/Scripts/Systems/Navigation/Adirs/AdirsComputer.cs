using SaccFlightAndVehicles;
using UnityEngine;
using VAU.V320NeoNext.Runtime.AircraftSetup;
using VAU.V320NeoNext.Runtime.Bus;
using VirtualCNS;

namespace VAU.V320NeoNext.Runtime.Systems.Navigation.Adirs
{
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.Adr)]
    public sealed class AdirsComputer : AbstractAvionicsBusClient
    {
        public SaccAirVehicle airVehicle;

        private AvionicsBusFloatDataIds _altitudeId;
        private AvionicsBusFloatDataIds _indicatedAirspeedId;
        private AvionicsBusFloatDataIds _verticalSpeedId;
        private AvionicsBusFloatDataIds _machNumberId;
        private AvionicsBusFloatDataIds _aoaId;

        private AvionicsBusFloatDataIds _verticalGLoadId;
        private AvionicsBusFloatDataIds _lateralGLoadId;
        private AvionicsBusFloatDataIds _pitchId;
        private AvionicsBusFloatDataIds _rollId;
        private AvionicsBusFloatDataIds _betaId;
        private AvionicsBusFloatDataIds _yawRateId;
        private AvionicsBusFloatDataIds _trueAirspeedId;
        private AvionicsBusFloatDataIds _groundSpeedId;
        private AvionicsBusFloatDataIds _magneticHeadingId;
        private AvionicsBusFloatDataIds _magneticTrackId;
        private AvionicsBusFloatDataIds _flightPathAngleId;
        private AvionicsBusVector3DataIds _windVectorId;

        private Transform _saccEntityTransform;
        private Rigidbody _vehicleRigidbody;
        private VAU320LocalAircraftSettings _localAircraftSettings;
        private NavaidDatabase _navaidDatabase;

        private float _airSpeedInKnotLastFrame;
        private Vector3 _lastWindVector;
        private bool _hasPublishedWind;

        protected override void _OnAvionicsBusStart()
        {
            _altitudeId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet;
            _indicatedAirspeedId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed;
            _verticalSpeedId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute;
            _machNumberId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_MachNumber;
            _aoaId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA;

            _verticalGLoadId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Vertical_G_Load;
            _lateralGLoadId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Lateral_G_Load;
            _pitchId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch;
            _rollId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll;
            _betaId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Beta;
            _yawRateId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_YawRate;
            _trueAirspeedId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt;
            _groundSpeedId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt;
            _magneticHeadingId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg;
            _magneticTrackId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg;
            _flightPathAngleId = AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg;
            _windVectorId = AvionicsBusVector3DataIds.V32NN_Infrequent_ND_WindVector;

            _saccEntityTransform = airVehicle.EntityControl.transform;
            _vehicleRigidbody = airVehicle.EntityControl.GetComponent<Rigidbody>();
            _localAircraftSettings = GetComponentInParent<VAU320LocalAircraftSettings>();
        }

        protected override void _OnAvionicsBusPostStart()
        {
            if (_localAircraftSettings != null && _localAircraftSettings.RuntimeNavaidDatabase != null)
            {
                _navaidDatabase = _localAircraftSettings.RuntimeNavaidDatabase;
            }
            else
            {
                _navaidDatabase = NavaidDatabase.GetInstance();
            }
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            _airSpeedInKnotLastFrame = 0;
            _hasPublishedWind = false;
        }

        private void FixedUpdate()
        {
            var entityPositionY = _saccEntityTransform.position.y;
            var airVehicleVelocity = airVehicle.CurrentVel;

            var altitudeInMeter = entityPositionY - airVehicle.SeaLevel;
            var airSpeedInMeter = _ReadFloat(AvionicsBusFloatDataIds.Sim_Frequent_Sync_IndicatedAirSpeedInMeter);

            _WriteFloat(_altitudeId, altitudeInMeter * UnitConverterUtils.FeetPerMeter);

            var airSpeedInKnot = airSpeedInMeter * UnitConverterUtils.MetersPerSecondToKnots;
            var deltaAirSpeed = (airSpeedInKnot - _airSpeedInKnotLastFrame) * 10f / Time.deltaTime;
            _airSpeedInKnotLastFrame = airSpeedInKnot;

            _WriteFloat(_indicatedAirspeedId, airSpeedInKnot);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeedDetla, deltaAirSpeed);

            _WriteFloat(_verticalSpeedId, airVehicleVelocity.y * 60f * UnitConverterUtils.FeetPerMeter);
            _WriteFloat(_aoaId, _ReadFloat(AvionicsBusFloatDataIds.Sim_Frequent_Sync_AngleOfAttackPitch));

            if (altitudeInMeter < 11000)
            {
                var mach = airSpeedInMeter / (20.05f * Mathf.Sqrt(288f - altitudeInMeter * 0.65f / 100f));
                _WriteFloat(_machNumberId, mach);
            }
            else
            {
                _WriteFloat(_machNumberId, airSpeedInMeter * 295f);
            }

            _WriteFloat(
                AvionicsBusFloatDataIds.V32NN_Frqeuent_ADIRS_ADR_1_DynamicPressure,
                0.5f * 1.225f * airVehicle.Atmosphere * airSpeedInMeter * airSpeedInMeter
            );

            _WriteFloat(_verticalGLoadId, airVehicle.VertGs);

            var lateralGLoad = airVehicle.NumFUinAvgTime > 0
                ? airVehicle.Gs_all.x / airVehicle.NumFUinAvgTime
                : 0f;
            _WriteFloat(_lateralGLoadId, lateralGLoad);

            var oldPitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var pitch = -_saccEntityTransform.eulerAngles.x;
            pitch = pitch < -180 ? 360 + pitch : pitch;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch, pitch);

            var pitchRateInDegPerSecond = (pitch - oldPitch) / Time.fixedDeltaTime;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond,
                pitchRateInDegPerSecond);

            var oldroll = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);
            var roll = -_saccEntityTransform.eulerAngles.z;
            roll = roll < -180 ? 360 + roll : roll;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll, roll);

            var rollRateInDegPerSecond = (roll - oldroll) / Time.fixedDeltaTime;
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_RollRateInDegPerSecond,
                rollRateInDegPerSecond);

            var beta = airSpeedInMeter > 10f ? _ReadFloat(AvionicsBusFloatDataIds.Sim_Frequent_Sync_AngleOfAttackYaw) : 0f;
            _WriteFloat(_betaId, beta);

            if (_vehicleRigidbody == null)
            {
                _vehicleRigidbody = airVehicle.VehicleRigidbody;
            }

            var yawRateInDegPerSecond = _vehicleRigidbody != null
                ? _saccEntityTransform.InverseTransformDirection(_vehicleRigidbody.angularVelocity).y * Mathf.Rad2Deg
                : 0f;
            _WriteFloat(_yawRateId, yawRateInDegPerSecond);

            var magneticDeclination = _navaidDatabase != null ? _navaidDatabase.magneticDeclination : 0f;

            var trueAirspeedKt = airSpeedInMeter * UnitConverterUtils.MetersPerSecondToKnots;
            _WriteFloat(_trueAirspeedId, trueAirspeedKt);

            var horizSpeedMps = Mathf.Sqrt(
                airVehicleVelocity.x * airVehicleVelocity.x +
                airVehicleVelocity.z * airVehicleVelocity.z
            );
            _WriteFloat(_groundSpeedId, horizSpeedMps * UnitConverterUtils.MetersPerSecondToKnots);

            var trueHeadingDeg = (_saccEntityTransform.eulerAngles.y + 360f) % 360f;
            var magneticHeadingDeg = (trueHeadingDeg - magneticDeclination + 360f) % 360f;
            _WriteFloat(_magneticHeadingId, magneticHeadingDeg);
            _WriteInt(AvionicsBusIntDataIds.V32NN_Frequent_ADR_HeadingDegrees,
                Mathf.RoundToInt(magneticHeadingDeg) % 360);

            float magneticTrackDeg;
            if (horizSpeedMps > 2f)
            {
                var trueTrackDeg = (Mathf.Atan2(airVehicleVelocity.x, airVehicleVelocity.z) * Mathf.Rad2Deg + 360f) % 360f;
                var rawMagTrackDeg = (trueTrackDeg - magneticDeclination + 360f) % 360f;
                var blend = Mathf.InverseLerp(2f, 5f, horizSpeedMps);
                var deltaTrack = Mathf.DeltaAngle(magneticHeadingDeg, rawMagTrackDeg);
                magneticTrackDeg = (magneticHeadingDeg + deltaTrack * blend + 360f) % 360f;
            }
            else
            {
                magneticTrackDeg = magneticHeadingDeg;
            }
            _WriteFloat(_magneticTrackId, magneticTrackDeg);

            var flightPathAngleDeg = horizSpeedMps > 5f
                ? Mathf.Clamp(Mathf.Atan2(airVehicleVelocity.y, horizSpeedMps) * Mathf.Rad2Deg, -45f, 45f)
                : 0f;
            _WriteFloat(_flightPathAngleId, flightPathAngleDeg);

            var wind = airVehicle.FinalWind;
            if (!_hasPublishedWind || (wind - _lastWindVector).sqrMagnitude > 1e-4f)
            {
                _hasPublishedWind = true;
                _lastWindVector = wind;
                _WriteAndNotifyVector3(_windVectorId, wind);
            }
        }
    }
}