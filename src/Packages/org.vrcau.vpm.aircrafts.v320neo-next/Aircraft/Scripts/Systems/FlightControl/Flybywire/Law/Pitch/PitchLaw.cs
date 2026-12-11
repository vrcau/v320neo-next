using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw;
using VRC.SDK3.Components;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class PitchLaw : AbstractAvionicsBusClient
    {
        private PitchRateLaw _pitchRateLaw;

        private SubPitchLaw _flareSubPitchLaw;
        private SubPitchLaw _normalSubPitchLaw;
        private SubPitchLaw _aoaSubPitchLaw;

        [NonSerialized] public float WeightDirectMode;

        [NonSerialized] public float WeightFlareLaw;
        [NonSerialized] public float WeightNormalLaw;
        [NonSerialized] public float WeightAoALaw;

        private bool _inAoAProtection;
        private float _lastAoaProtectionWeight;

        private PitchLawState _pitchLawCurrentState;
        private PitchLawState _pitchLawTargetState;

        public void InitLaw()
        {
            _pitchRateLaw = GetComponentInChildren<PitchRateLaw>();

            _flareSubPitchLaw = GetComponentInChildren<FlareSubPitchLaw>();
            _normalSubPitchLaw = GetComponentInChildren<NormalSubPitchLaw>();
            _aoaSubPitchLaw = GetComponentInChildren<AoaSubPitchLaw>();

            ResetLaw();
        }

        public void ResetLaw()
        {
            _pitchLawCurrentState = PitchLawState.Ground;
            _pitchLawTargetState = PitchLawState.Ground;
            WeightDirectMode = 1;

            WeightAoALaw = 0;
            WeightFlareLaw = 0;
            WeightNormalLaw = 0;
        }

        #region Mix Law Output

        public float RunPitchLaw(float pilotPitchInput)
        {
            RunStateMachine(pilotPitchInput);

            var directWeight = Mathf.Max(WeightDirectMode, WeightFlareLaw);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_DirectWeight, directWeight);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_PitchRateWeight, 1 - directWeight);

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_FlareWeight, WeightFlareLaw);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_NormalWeight, WeightNormalLaw);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_AoAWeight, WeightAoALaw);

            var targetPitchRate =
                WeightFlareLaw * _flareSubPitchLaw.RunLaw(pilotPitchInput, IsPitchState(PitchLawState.Flare)) +
                WeightNormalLaw * _normalSubPitchLaw.RunLaw(pilotPitchInput, IsPitchState(PitchLawState.Flight)) +
                WeightAoALaw * _aoaSubPitchLaw.RunLaw(pilotPitchInput, IsPitchState(PitchLawState.HighAoA));

            var outputFromPitchRateLaw = _pitchRateLaw.RunLaw(targetPitchRate);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_PitchRateTarget, targetPitchRate);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_PitchRateOutput, outputFromPitchRateLaw);

            var outputToSacc =
                outputFromPitchRateLaw * (1 - directWeight) +
                pilotPitchInput * directWeight;

            return outputToSacc;
        }

        private bool IsPitchState(PitchLawState state) => _pitchLawCurrentState == state;

        #endregion

        #region State Machine

        private float _lastOnGroundAt;
        private float _pilotPitchInputLowerThanLowestExitAoAThresholdAt;
        private bool _isPilotPitchInputLowerThanLowestExitAoAThresholdLastFrame;

        private void RunStateMachine(float pilotPitchInput)
        {
            var aircraftOnGround = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var radioAltitude = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);

            var currentTime = Time.time;

            if (_lastOnGroundAt == 0)
            {
                if (aircraftOnGround)
                {
                    _lastOnGroundAt = currentTime;
                }
                else
                {
                    _lastOnGroundAt = 0;
                }
            }

            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var protectionAoA = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);
            var maxAoA = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxAoa);

            if (pilotPitchInput > 0.03125f)
            {
                if (!_isPilotPitchInputLowerThanLowestExitAoAThresholdLastFrame)
                {
                    _pilotPitchInputLowerThanLowestExitAoAThresholdAt = currentTime;
                    _isPilotPitchInputLowerThanLowestExitAoAThresholdLastFrame = true;
                }
            }
            else
            {
                _pilotPitchInputLowerThanLowestExitAoAThresholdAt = 0;
                _isPilotPitchInputLowerThanLowestExitAoAThresholdLastFrame = false;
            }

            var pilotPitchInputLowerThanLowestExitAoAThresholdFor =
                _isPilotPitchInputLowerThanLowestExitAoAThresholdLastFrame
                    ? currentTime - _pilotPitchInputLowerThanLowestExitAoAThresholdAt
                    : -1;

            var shouldEnterHighAoAProtection = (
                aoa > protectionAoA &&
                (
                    aoa >= maxAoA ||
                    // Exit High AoA Condition
                    !(
                        (pilotPitchInput > -0.03125f &&
                         pilotPitchInputLowerThanLowestExitAoAThresholdFor > 0.5f) &&
                        pilotPitchInput > 0.5f &&
                        (radioAltitude < 200 && pilotPitchInput < 0.5f)
                    )
                )
            );

            switch (_pitchLawCurrentState)
            {
                case PitchLawState.Ground:
                    if (!aircraftOnGround && pitch > 8)
                    {
                        RequestStateTransition(PitchLawState.Flight, 5);
                    }
                    else
                    {
                        RequestStateTransition(PitchLawState.Ground, 0);
                    }

                    break;
                case PitchLawState.Flight:
                    if (shouldEnterHighAoAProtection)
                    {
                        RequestStateTransition(PitchLawState.HighAoA, 1);
                        break;
                    }

                    if (radioAltitude <= 50)
                    {
                        RequestStateTransition(PitchLawState.Flare, 1);
                    }
                    else
                    {
                        RequestStateTransition(PitchLawState.Flight, 1);
                    }

                    break;
                case PitchLawState.HighAoA:
                    if (aoa < protectionAoA - 0.5f ||
                        pilotPitchInput > 0.5f ||
                        (aoa < maxAoA && pilotPitchInputLowerThanLowestExitAoAThresholdFor > 0.5f) ||
                        (radioAltitude < 200f && pilotPitchInput < 0.5f && aoa < protectionAoA - 2)
                       )
                    {
                        if (radioAltitude <= 50)
                        {
                            RequestStateTransition(PitchLawState.Flare, 1);
                        }
                        else
                        {
                            RequestStateTransition(PitchLawState.Flight, 1);
                        }
                    }

                    break;
                case PitchLawState.Flare:
                    var onGroundFor = _lastOnGroundAt - currentTime;
                    if (pitch < 2.5 && onGroundFor >= 5)
                    {
                        RequestStateTransition(PitchLawState.Ground, 5);
                    }

                    if (shouldEnterHighAoAProtection)
                    {
                        RequestStateTransition(PitchLawState.HighAoA, 1);
                        break;
                    }

                    if (radioAltitude > 50)
                    {
                        RequestStateTransition(PitchLawState.Flight, 1);
                        break;
                    }

                    RequestStateTransition(PitchLawState.Flare, 1);
                    break;
                default:
                    Debug.LogWarning("Pitch law are in invalid state, this shouldn't happen.", this);
                    _pitchLawTargetState = PitchLawState.Ground;
                    return;
            }
        }

        private void RequestStateTransition(PitchLawState targetState, float duration)
        {
            if (targetState == _pitchLawTargetState) return;
            _pitchLawTargetState = targetState;

            gameObject.KillAllTweens();
            VRCTween.TweenFloat(
                WeightDirectMode, IsTargetPitchState01(PitchLawState.Ground), duration,
                this, nameof(WeightDirectMode), nameof(_StubEventForTween),
                VRCTweenEase.Linear);
            VRCTween.TweenFloat(
                WeightNormalLaw, IsTargetPitchState01(PitchLawState.Flight), duration,
                this, nameof(WeightNormalLaw), nameof(_StubEventForTween),
                VRCTweenEase.Linear);
            VRCTween.TweenFloat(
                WeightAoALaw, IsTargetPitchState01(PitchLawState.HighAoA), duration,
                this, nameof(WeightAoALaw), nameof(_StubEventForTween),
                VRCTweenEase.Linear);
            VRCTween.TweenFloat(
                WeightFlareLaw, IsTargetPitchState01(PitchLawState.Flare), duration,
                this, nameof(WeightFlareLaw), nameof(_StubEventForTween),
                VRCTweenEase.Linear);

            VRCTween.DelayedCall(this, nameof(_OnStateTransitionCompleted), duration);
        }

        private float IsTargetPitchState01(PitchLawState pitchState)
        {
            return _pitchLawTargetState == pitchState ? 1 : 0;
        }

        public void _OnStateTransitionCompleted()
        {
            _pitchLawCurrentState = _pitchLawTargetState;
        }

        public void _StubEventForTween()
        {
        }

        #endregion
    }
}