using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch.SubLaw;
using VRC.SDK3.Components;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Pitch
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class PitchLaw : AbstractAvionicsBusClient
    {
        [Header("Flare Transition")]
        public float flareArmAltitudeFt = 60f;
        public float flareEnterRaFt = 50f;
        public float flareExitRaFt = 55f;

        private PitchRateLaw _pitchRateLaw;
        private AutoPitchTrimLaw _autoPitchTrimLaw;

        private FlareSubPitchLaw _flareSubPitchLaw;
        private NormalSubPitchLaw _normalSubPitchLaw;
        private SubPitchLaw _aoaSubPitchLaw;

        [NonSerialized] public float WeightDirectMode;

        [NonSerialized] public float WeightFlareLaw;
        [NonSerialized] public float WeightNormalLaw;
        [NonSerialized] public float WeightAoALaw;

        private const float ActiveWeightThreshold = 0.0001f;

        private bool _inAoAProtection;
        private float _lastAoaProtectionWeight;
        private int _lastPitchRateSaturation;
        private float _lastOutputToSacc;
        private bool _hasClearedFlareArmAltitude;

        private PitchLawState _pitchLawCurrentState;
        private PitchLawState _pitchLawTargetState;

        public void InitLaw()
        {
            _pitchRateLaw = GetComponentInChildren<PitchRateLaw>();
            _autoPitchTrimLaw = GetComponentInChildren<AutoPitchTrimLaw>();

            _flareSubPitchLaw = GetComponentInChildren<FlareSubPitchLaw>();
            _normalSubPitchLaw = GetComponentInChildren<NormalSubPitchLaw>();
            _aoaSubPitchLaw = GetComponentInChildren<AoaSubPitchLaw>();

            ResetLaw();
        }

        public void ResetLaw()
        {
            gameObject.KillAllTweens();

            _pitchLawCurrentState = PitchLawState.Ground;
            _pitchLawTargetState = PitchLawState.Ground;
            WeightDirectMode = 1;

            WeightAoALaw = 0;
            WeightFlareLaw = 0;
            WeightNormalLaw = 0;

            _lastPitchRateSaturation = 0;
            _lastOutputToSacc = 0f;
            _hasClearedFlareArmAltitude = false;
            _groundPitchResetTimer = 0f;
            _pilotPitchInputLowerThanLowestExitAoAThresholdAt = 0;
            _isPilotPitchInputLowerThanLowestExitAoAThresholdLastFrame = false;

            if (_pitchRateLaw != null) _pitchRateLaw.ResetLaw();
            if (_autoPitchTrimLaw != null) _autoPitchTrimLaw.ResetLaw();
            if (_flareSubPitchLaw != null) _flareSubPitchLaw.ResetLaw();
            if (_normalSubPitchLaw != null) _normalSubPitchLaw.ResetLaw();
            if (_aoaSubPitchLaw != null) _aoaSubPitchLaw.ResetLaw();
        }

        #region Mix Law Output

        public float RunPitchLaw(float pilotPitchInput)
        {
            RunStateMachine(pilotPitchInput);

            var directWeight = Mathf.Clamp01(WeightDirectMode);
            var flareWeight = Mathf.Clamp01(WeightFlareLaw);
            var pitchRateWeight = Mathf.Clamp01(WeightNormalLaw + WeightAoALaw);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_DirectWeight, directWeight);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_PitchRateWeight, pitchRateWeight);

            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_FlareWeight, flareWeight);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_NormalWeight, WeightNormalLaw);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_AoAWeight, WeightAoALaw);

            _flareSubPitchLaw.SetPendingEntryOutput(_lastOutputToSacc);
            var flareOutput = _flareSubPitchLaw.RunLaw(
                pilotPitchInput, flareWeight, IsTargetPitchState(PitchLawState.Flare), _lastPitchRateSaturation);
            var normalOutput = _normalSubPitchLaw.RunLaw(
                pilotPitchInput, WeightNormalLaw, IsTargetPitchState(PitchLawState.Flight), _lastPitchRateSaturation);
            var aoaOutput = _aoaSubPitchLaw.RunLaw(
                pilotPitchInput, WeightAoALaw, IsTargetPitchState(PitchLawState.HighAoA), _lastPitchRateSaturation);

            var pitchRateSubLawWeightSum = WeightNormalLaw + WeightAoALaw;
            var targetPitchRate = pitchRateSubLawWeightSum > ActiveWeightThreshold
                ? (WeightNormalLaw * normalOutput + WeightAoALaw * aoaOutput) / pitchRateSubLawWeightSum
                : 0f;

            var nonPitchRateWeight = directWeight + flareWeight;
            var nonPitchRateOutput = flareOutput * flareWeight + pilotPitchInput * directWeight;
            var equivalentDirectInput = nonPitchRateWeight > ActiveWeightThreshold
                ? Mathf.Clamp(nonPitchRateOutput / nonPitchRateWeight, -1f, 1f)
                : pilotPitchInput;

            var outputFromPitchRateLaw = _pitchRateLaw.RunLaw(
                targetPitchRate, pitchRateWeight, equivalentDirectInput, out _lastPitchRateSaturation);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_PitchRateTarget, targetPitchRate);
            _WriteFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FlyByWireDebug_PitchRateOutput, outputFromPitchRateLaw);

            if (_autoPitchTrimLaw != null)
            {
                _autoPitchTrimLaw.RunLaw(
                    outputFromPitchRateLaw,
                    pitchRateWeight,
                    IsTargetPitchState(PitchLawState.Flight),
                    IsTargetPitchState(PitchLawState.HighAoA) || WeightAoALaw > ActiveWeightThreshold,
                    _normalSubPitchLaw != null && _normalSubPitchLaw.IsHighSpeedProtectionActive);
            }

            var totalWeight = pitchRateWeight + nonPitchRateWeight;
            var rawOutput = outputFromPitchRateLaw * pitchRateWeight + nonPitchRateOutput;
            var outputToSacc = totalWeight > ActiveWeightThreshold
                ? Mathf.Clamp(rawOutput / totalWeight, -1f, 1f)
                : Mathf.Clamp(pilotPitchInput, -1f, 1f);
            _lastOutputToSacc = outputToSacc;

            return outputToSacc;
        }

        private bool IsTargetPitchState(PitchLawState state) => _pitchLawTargetState == state;

        #endregion

        #region State Machine

        private float _groundPitchResetTimer;
        private float _pilotPitchInputLowerThanLowestExitAoAThresholdAt;
        private bool _isPilotPitchInputLowerThanLowestExitAoAThresholdLastFrame;

        private void RunStateMachine(float pilotPitchInput)
        {
            var aircraftOnGround = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var radioAltitude = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);

            var currentTime = Time.time;

            if (aircraftOnGround && pitch < 2.5f)
            {
                _groundPitchResetTimer += Time.fixedDeltaTime;
            }
            else
            {
                _groundPitchResetTimer = 0f;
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

            var shouldEnterHighAoAProtection =
                aoa > protectionAoA &&
                (
                    aoa >= maxAoA ||
                    !(
                        pilotPitchInput > 0.5f ||
                        (pilotPitchInput > 0.03125f &&
                         pilotPitchInputLowerThanLowestExitAoAThresholdFor > 0.5f)
                    )
                );

            if (aircraftOnGround && _pitchLawCurrentState == PitchLawState.Ground)
            {
                _hasClearedFlareArmAltitude = false;
            }
            else if (!aircraftOnGround && radioAltitude > flareArmAltitudeFt)
            {
                _hasClearedFlareArmAltitude = true;
            }

            var isApEngaged = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged);
            var vertMode = (AutoFlightVerticalMode)Convert.ToInt32(
                _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            var suppressFlareForApAutoland = !aircraftOnGround && isApEngaged &&
                                             (vertMode == AutoFlightVerticalMode.Land ||
                                              vertMode == AutoFlightVerticalMode.Flare);

            var shouldEnterFlare = aircraftOnGround ||
                                   (!suppressFlareForApAutoland &&
                                    radioAltitude <= flareEnterRaFt &&
                                    _hasClearedFlareArmAltitude);

            switch (_pitchLawCurrentState)
            {
                case PitchLawState.Ground:
                    if (aircraftOnGround)
                    {
                        RequestStateTransition(PitchLawState.Ground, 0);
                    }
                    else if (pitch > 8)
                    {
                        RequestStateTransition(PitchLawState.Flight, 5);
                    }

                    break;
                case PitchLawState.Flight:
                    if (shouldEnterHighAoAProtection)
                    {
                        RequestStateTransition(PitchLawState.HighAoA, 1);
                        break;
                    }

                    if (shouldEnterFlare)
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
                        if (shouldEnterFlare)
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
                    if (_groundPitchResetTimer >= 5f)
                    {
                        if (_pitchLawTargetState != PitchLawState.Ground && _autoPitchTrimLaw != null)
                        {
                            _autoPitchTrimLaw.RequestLandingTrimReset();
                        }

                        RequestStateTransition(PitchLawState.Ground, 5);
                        break;
                    }

                    if (shouldEnterHighAoAProtection)
                    {
                        RequestStateTransition(PitchLawState.HighAoA, 1);
                        break;
                    }

                    if (suppressFlareForApAutoland)
                    {
                        RequestStateTransition(PitchLawState.Flight, 0.5f);
                        break;
                    }

                    if (!aircraftOnGround && radioAltitude > flareExitRaFt)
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
                    VRCTweenEase.Linear)
                .SetUpdate(VRCTweenUpdateType.FixedUpdate);
            VRCTween.TweenFloat(
                    WeightNormalLaw, IsTargetPitchState01(PitchLawState.Flight), duration,
                    this, nameof(WeightNormalLaw), nameof(_StubEventForTween),
                    VRCTweenEase.Linear)
                .SetUpdate(VRCTweenUpdateType.FixedUpdate);
            VRCTween.TweenFloat(
                    WeightAoALaw, IsTargetPitchState01(PitchLawState.HighAoA), duration,
                    this, nameof(WeightAoALaw), nameof(_StubEventForTween),
                    VRCTweenEase.Linear)
                .SetUpdate(VRCTweenUpdateType.FixedUpdate);
            VRCTween.TweenFloat(
                    WeightFlareLaw, IsTargetPitchState01(PitchLawState.Flare), duration,
                    this, nameof(WeightFlareLaw), nameof(_StubEventForTween),
                    VRCTweenEase.Linear)
                .SetUpdate(VRCTweenUpdateType.FixedUpdate);

            VRCTween.DelayedCall(this, nameof(_OnStateTransitionCompleted), duration)
                .SetUpdate(VRCTweenUpdateType.FixedUpdate);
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