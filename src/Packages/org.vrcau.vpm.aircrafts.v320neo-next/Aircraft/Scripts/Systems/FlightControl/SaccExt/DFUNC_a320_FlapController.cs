using SaccFlightAndVehicles;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.SaccExt
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class DFUNC_a320_FlapController : AbstractAvionicsBusClient
    {
        public SaccAirVehicle airVehicle;

        [Header("Specs")]
        public int flapLeverDetent = 5;

        public float[] flapDetents =
        {
            0,
            0,
            10,
            15,
            20,
            35
        };

        public float[] slatDetents =
        {
            0,
            18,
            18,
            22,
            22,
            27
        };

        [Tooltip("KIAS")]
        public float[] speedLimits =
        {
            350,
            230,
            215,
            200,
            185,
            177
        };

        [Tooltip("Drag")]
        public float[] dragMultiplier =
        {
            1,
            1.4f,
            1.6f,
            1.8f,
            1.9f,
            2f
        };

        public float[] liftMultiplier =
        {
            1,
            1.456f,
            1.6f,
            1.84f,
            1.9f,
            2.06f
        };

        public float response = 1f;

        [Header("Sounds")]
        public AudioSource[] audioSources = { };
        public float soundResponse = 1f;

        private const AvionicsBusBoolDataIds HaveOwnershipId =
            AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership;

        private const AvionicsBusFloatDataIds IndicatedAirspeedId =
            AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed;

        private const AvionicsBusIntDataIds LeverIndexId =
            AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex;

        private const AvionicsBusIntDataIds TargetDetentIndexId =
            AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_TargetDetentIndex;

        private const AvionicsBusIntDataIds ActualFlapPositionId =
            AvionicsBusIntDataIds.V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition;

        private const AvionicsBusFloatDataIds FlapAngleId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_FlapAngle;

        private const AvionicsBusFloatDataIds SlatAngleId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_SlatAngle;

        private const AvionicsBusFloatDataIds CurrentSpeedLimitId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_CurrentSpeedLimit;

        private const AvionicsBusFloatDataIds TargetSpeedLimitId =
            AvionicsBusFloatDataIds.V32NN_Frequent_Flap_TargetSpeedLimit;

        private int _targetDetentIndex;
        private int _actualDetentIndex;
        private float _targetFlapAngle;
        private float _targetSlatAngle;
        private float _targetLift;
        private float _targetDrag;
        private float _targetSpeedLimit;
        private float _flapAngle;
        private float _slatAngle;
        private float _speedLimit;
        private float _lift;
        private float _drag;
        private float _appliedExtraDrag;
        private float _appliedExtraLift;

        private float[] _audioVolumes;
        private float[] _audioPitches;

        private float _startTime;
        private bool _hasReceivedRemoteTarget;
        private bool _initialized;

        protected override void _OnAvionicsBusStart()
        {
            if (airVehicle == null)
            {
                var entity = GetComponentInParent<SaccEntity>();
                if (entity != null)
                {
                    airVehicle = (SaccAirVehicle)entity.GetExtention(GetUdonTypeName<SaccAirVehicle>());
                }
            }

            _audioVolumes = new float[audioSources.Length];
            _audioPitches = new float[audioSources.Length];
            for (var i = 0; i < audioSources.Length; i++)
            {
                var audioSource = audioSources[i];
                if (audioSource == null) continue;

                _audioVolumes[i] = audioSource.volume;
                _audioPitches[i] = audioSource.pitch;
                audioSource.Stop();
                audioSource.volume = 0f;
            }

            _startTime = Time.time;
            _hasReceivedRemoteTarget = false;
            _initialized = true;

            ResetLocalState();

            _SubscribeInt(LeverIndexId, nameof(_OnLeverIndexChanged));
            _SubscribeInt(TargetDetentIndexId, nameof(_OnTargetDetentIndexChanged));

            enabled = false;
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            if (!_initialized) return;

            ResetLocalState();
            _WriteAndNotifyInt(LeverIndexId, 0);
            _WriteAndNotifyInt(TargetDetentIndexId, 0);
        }

        protected override void _OnAvionicsBusRespawn_RunInRemote()
        {
            if (!_initialized) return;

            ResetLocalState();
        }

        public void SFEXT_G_Explode()
        {
            if (!_initialized) return;

            if (_ReadBool(HaveOwnershipId))
            {
                _OnAvionicsBusRespawn_RunInOwner();
            }
            else
            {
                ResetLocalState();
            }
        }

        public void _OnLeverIndexChanged()
        {
            if (!_initialized) return;
            if (!_ReadBool(HaveOwnershipId)) return;

            var leverIndex = Mathf.Clamp(_ReadInt(LeverIndexId), 0, flapLeverDetent - 1);
            var iasKt = _ReadFloat(IndicatedAirspeedId);

            int targetDetent;
            if (leverIndex == 0)
            {
                targetDetent = 0;
            }
            else if (leverIndex == 1 && iasKt <= 100f)
            {
                targetDetent = 2;
            }
            else if (leverIndex == 1 && iasKt > 100f)
            {
                targetDetent = 1;
            }
            else
            {
                targetDetent = leverIndex + 1;
            }

            targetDetent = Mathf.Clamp(targetDetent, 0, flapDetents.Length - 1);
            _WriteAndNotifyInt(TargetDetentIndexId, targetDetent);
        }

        public void _OnTargetDetentIndexChanged()
        {
            if (!_initialized) return;

            var targetDetent = Mathf.Clamp(_ReadInt(TargetDetentIndexId), 0, flapDetents.Length - 1);
            _targetDetentIndex = targetDetent;
            _targetFlapAngle = flapDetents[targetDetent];
            _targetSlatAngle = slatDetents[targetDetent];
            _targetLift = liftMultiplier[targetDetent];
            _targetDrag = dragMultiplier[targetDetent];
            _targetSpeedLimit = speedLimits[targetDetent];

            _WriteFloat(TargetSpeedLimitId, _targetSpeedLimit);

            if (!_ReadBool(HaveOwnershipId) && !_hasReceivedRemoteTarget && Time.time - _startTime < 5f)
            {
                _hasReceivedRemoteTarget = true;
                _flapAngle = _targetFlapAngle;
                _slatAngle = _targetSlatAngle;
                _speedLimit = _targetSpeedLimit;
                _lift = _targetLift;
                _drag = _targetDrag;
                _actualDetentIndex = _targetDetentIndex;
                ApplyParameters();
                PublishFrequentBusState();
                enabled = false;
                return;
            }

            _hasReceivedRemoteTarget = true;

            if (!IsAtTarget())
            {
                _actualDetentIndex = -_targetDetentIndex - 1;
                _WriteInt(ActualFlapPositionId, _actualDetentIndex);
                enabled = true;
            }
            else
            {
                _actualDetentIndex = _targetDetentIndex;
                _WriteInt(ActualFlapPositionId, _actualDetentIndex);
            }
        }

        private void Update()
        {
            var deltaTime = Time.deltaTime;
            var moving = !IsAtTarget();

            if (moving)
            {
                _flapAngle = Mathf.MoveTowards(_flapAngle, _targetFlapAngle, response * deltaTime);
                _slatAngle = Mathf.MoveTowards(_slatAngle, _targetSlatAngle, response * deltaTime);
                _speedLimit = Mathf.MoveTowards(_speedLimit, _targetSpeedLimit, response * 50f * deltaTime);
                _lift = Mathf.MoveTowards(_lift, _targetLift, response * 0.1f * deltaTime);
                _drag = Mathf.MoveTowards(_drag, _targetDrag, response * 0.1f * deltaTime);
                ApplyParameters();

                if (IsAtTarget())
                {
                    _speedLimit = _targetSpeedLimit;
                    _lift = _targetLift;
                    _drag = _targetDrag;
                    ApplyParameters();
                    _actualDetentIndex = _targetDetentIndex;
                    moving = false;
                }

                PublishFrequentBusState();
            }
            else if (_actualDetentIndex != _targetDetentIndex)
            {
                _actualDetentIndex = _targetDetentIndex;
                _WriteInt(ActualFlapPositionId, _actualDetentIndex);
            }

            var anyAudioPlaying = UpdateSounds(deltaTime, moving);
            if (!moving && !anyAudioPlaying)
            {
                enabled = false;
            }
        }

        private void ResetLocalState()
        {
            _targetDetentIndex = 0;
            _actualDetentIndex = 0;
            _targetFlapAngle = flapDetents[0];
            _targetSlatAngle = slatDetents[0];
            _targetSpeedLimit = speedLimits[0];
            _targetLift = liftMultiplier[0];
            _targetDrag = dragMultiplier[0];

            _flapAngle = _targetFlapAngle;
            _slatAngle = _targetSlatAngle;
            _speedLimit = _targetSpeedLimit;
            _lift = _targetLift;
            _drag = _targetDrag;

            if (airVehicle != null)
            {
                airVehicle.ExtraDrag -= _appliedExtraDrag;
                airVehicle.ExtraLift -= _appliedExtraLift;
            }
            _appliedExtraDrag = 0f;
            _appliedExtraLift = 0f;

            for (var i = 0; i < audioSources.Length; i++)
            {
                var audioSource = audioSources[i];
                if (audioSource == null) continue;
                audioSource.Stop();
                audioSource.volume = 0f;
            }

            _WriteFloat(TargetSpeedLimitId, _targetSpeedLimit);
            PublishFrequentBusState();

            enabled = false;
        }

        private bool IsAtTarget()
        {
            return Mathf.Approximately(_targetFlapAngle, _flapAngle)
                   && Mathf.Approximately(_targetSlatAngle, _slatAngle);
        }

        private void PublishFrequentBusState()
        {
            _WriteInt(ActualFlapPositionId, _actualDetentIndex);
            _WriteFloat(FlapAngleId, _flapAngle);
            _WriteFloat(SlatAngleId, _slatAngle);
            _WriteFloat(CurrentSpeedLimitId, _speedLimit);
        }

        private bool UpdateSounds(float deltaTime, bool moving)
        {
            var anyPlaying = false;

            for (var i = 0; i < audioSources.Length; i++)
            {
                var audioSource = audioSources[i];
                if (audioSource == null) continue;

                var targetVolume = moving ? _audioVolumes[i] : 0f;
                var volume = Mathf.Lerp(audioSource.volume, targetVolume, soundResponse * deltaTime);
                var stop = !moving && volume < 0.001f;

                if (stop)
                {
                    if (audioSource.isPlaying)
                    {
                        audioSource.Stop();
                    }
                    audioSource.volume = 0f;
                    audioSource.pitch = 0.8f * _audioPitches[i];
                }
                else
                {
                    audioSource.volume = volume;
                    var targetPitch = (moving ? 1.0f : 0.8f) * _audioPitches[i];
                    audioSource.pitch = Mathf.Lerp(audioSource.pitch, targetPitch, soundResponse * deltaTime);

                    if (!audioSource.isPlaying)
                    {
                        audioSource.loop = true;
                        if (audioSource.clip != null)
                        {
                            audioSource.time = audioSource.clip.length * Random.value;
                        }
                        audioSource.Play();
                    }

                    anyPlaying = true;
                }
            }

            return anyPlaying;
        }

        private void ApplyParameters()
        {
            if (airVehicle == null) return;

            var extraDrag = _drag - 1f;
            var extraLift = _lift - 1f;

            airVehicle.ExtraDrag += extraDrag - _appliedExtraDrag;
            airVehicle.ExtraLift += extraLift - _appliedExtraLift;

            _appliedExtraDrag = extraDrag;
            _appliedExtraLift = extraLift;
        }
    }
}
