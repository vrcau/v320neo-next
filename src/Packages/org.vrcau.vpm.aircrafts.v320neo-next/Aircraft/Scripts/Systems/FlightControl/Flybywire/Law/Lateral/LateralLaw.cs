using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral.SubLaw;
using VRC.SDK3.Components;

namespace VAU.V320NeoNext.Runtime.Systems.FlightControl.Flybywire.Law.Lateral
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class LateralLaw : AbstractAvionicsBusClient
    {
        private SubLateralLaw _flightRollSubLateralLaw;
        private SubLateralLaw _flightYawSubLateralLaw;
        private SubLateralLaw _groundSubLateralLaw;

        private LateralLawState _currentLateralLawState;
        private LateralLawState _targetLateralLawState;

        [NonSerialized] public float WeightGroundMode;
        [NonSerialized] public float WeightFlightMode;

        public void InitLaw()
        {
            _flightRollSubLateralLaw = GetComponentInChildren<FlightRollSubLateralLaw>();
            _flightYawSubLateralLaw = GetComponentInChildren<FlightYawLateralLaw>();
            _groundSubLateralLaw = GetComponentInChildren<GroundSubLateralLaw>();

            ResetLaw();
        }

        public void ResetLaw()
        {
            _currentLateralLawState = LateralLawState.Ground;
            _targetLateralLawState = LateralLawState.Ground;
            WeightGroundMode = 1;
            WeightFlightMode = 0;
        }

        public void RunLateralLaw(
            float pilotRollInput, float pilotYawInput,
            out float rollOutput, out float yawOutput)
        {
            RunStateMachine();

            var isFlightModePrimary = _currentLateralLawState == LateralLawState.Flight;

            _flightRollSubLateralLaw.RunLaw(
                pilotRollInput, pilotYawInput, isFlightModePrimary,
                out var flightRollOutput, out var ___ignore1);
            _flightYawSubLateralLaw.RunLaw(
                pilotRollInput, pilotYawInput, isFlightModePrimary,
                out var ___ignore2, out var flightYawOutput);

            _groundSubLateralLaw.RunLaw(
                pilotRollInput, pilotYawInput, !isFlightModePrimary,
                out var groundRollOutput, out var groundYawOutput);

            rollOutput =
                WeightFlightMode * flightRollOutput +
                WeightGroundMode * groundRollOutput;
            yawOutput =
                WeightFlightMode * flightYawOutput +
                WeightGroundMode * groundYawOutput;
        }

        #region State Machine

        private void RunStateMachine()
        {
            var aircraftOnGround = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);

            switch (_currentLateralLawState)
            {
                case LateralLawState.Ground:
                    if (!aircraftOnGround && pitch > 8)
                    {
                        RequestStateTransition(LateralLawState.Flight, 0.5f);
                    }
                    else
                    {
                        RequestStateTransition(LateralLawState.Ground, 0);
                    }

                    break;
                case LateralLawState.Flight:
                    if (aircraftOnGround)
                    {
                        RequestStateTransition(LateralLawState.Ground, 0.5f);
                    }
                    else
                    {
                        RequestStateTransition(LateralLawState.Flight, 0.5f);
                    }

                    break;
                default:
                    Debug.LogWarning("Lateral law are in invalid state, this shouldn't happen.", this);
                    RequestStateTransition(LateralLawState.Ground, 0);
                    break;
            }
        }

        private void RequestStateTransition(LateralLawState targetState, float duration)
        {
            if (targetState == _targetLateralLawState) return;
            _targetLateralLawState = targetState;

            gameObject.KillAllTweens();
            VRCTween.TweenFloat(
                WeightGroundMode, IsTargetPitchState01(LateralLawState.Ground), duration,
                this, nameof(WeightGroundMode), nameof(_StubEventForTween),
                VRCTweenEase.Linear);
            VRCTween.TweenFloat(
                WeightFlightMode, IsTargetPitchState01(LateralLawState.Flight), duration,
                this, nameof(WeightFlightMode), nameof(_StubEventForTween),
                VRCTweenEase.Linear);

            VRCTween.DelayedCall(this, nameof(_OnStateTransitionCompleted), duration);
        }

        private float IsTargetPitchState01(LateralLawState lateralLawState)
        {
            return _targetLateralLawState == lateralLawState ? 1 : 0;
        }

        public void _OnStateTransitionCompleted()
        {
            _currentLateralLawState = _targetLateralLawState;
        }

        public void _StubEventForTween()
        {
        }

        #endregion
    }
}