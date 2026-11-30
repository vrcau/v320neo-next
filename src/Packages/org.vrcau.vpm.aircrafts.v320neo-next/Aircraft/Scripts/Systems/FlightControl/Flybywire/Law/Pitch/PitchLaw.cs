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

            _pitchLawCurrentState = PitchLawState.Ground;
            _pitchLawTargetState = PitchLawState.Ground;
            WeightDirectMode = 1;
        }

        #region Mix Law Output

        public float RunPitchLaw(float pilotPitchInput)
        {
            RunStateMachine();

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

        private float _lastOnGroundAt = -1;

        private void RunStateMachine()
        {
            var aircraftOnGround = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var radioAltitude = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);

            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var protectionAoA = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);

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
                    if (radioAltitude <= 50)
                    {
                        RequestStateTransition(PitchLawState.Flare, 1);
                    }
                    else
                    {
                        RequestStateTransition(PitchLawState.Flight, 0);
                    }

                    break;
                case PitchLawState.HighAoA:
                    break;
                case PitchLawState.Flare:
                    var onGroundFor = _lastOnGroundAt - currentTime;
                    if (radioAltitude > 50)
                    {
                        RequestStateTransition(PitchLawState.Flight, 1);
                    }
                    else if (pitch < 2.5 && onGroundFor >= 5)
                    {
                        RequestStateTransition(PitchLawState.Ground, 5);
                    }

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

        private float GetHighAoaProtectionWeight()
        {
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var protectionAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);

            if (!_inAoAProtection)
            {
                _inAoAProtection = aoa > protectionAoa;
            }
            else if (aoa < protectionAoa - 0.5f)
            {
                _inAoAProtection = false;
            }

            var weightTarget = _inAoAProtection ? 1 : 0;
            var weightMaxDelta = Time.fixedDeltaTime * 1.5f;

            var weight =
                Mathf.MoveTowards(_lastAoaProtectionWeight, weightTarget, weightMaxDelta);
            _lastAoaProtectionWeight = weight;

            // _normalSubPitchLaw.weight = 1 - weight;
            // _aoaSubPitchLaw.weight = weight;

            return weight;
        }
    }
}