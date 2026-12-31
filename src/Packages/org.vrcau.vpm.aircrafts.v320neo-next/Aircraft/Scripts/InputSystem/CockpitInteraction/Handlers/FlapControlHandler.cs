using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.CockpitVisuals;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FlapControlHandler : AbstractCockpitControlHandler
    {
        public CockpitInteractionSoundPlayer soundPlayer;
        public CockpitMotionController motionController;
        public string lockPulseMotionId = "LOCK_FLAPS";
        public float dragStepThreshold = 0.14f;

        [NonSerialized] private float _dragAccum;
        [NonSerialized] private float _lastDragTime;
        [NonSerialized] private int _lockPulseSlot = -1;

        protected override void _OnAvionicsBusPostStart()
        {
            if (motionController != null && !string.IsNullOrEmpty(lockPulseMotionId))
            {
                _lockPulseSlot = motionController._FindMotionSlot(lockPulseMotionId);
            }
        }

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (_avionicsBus == null) return;

            int stepDelta = 0;
            if (action == CockpitControlActions.SetAxisDelta)
            {
                if (Time.time - _lastDragTime > 0.25f)
                {
                    _dragAccum = 0f;
                }
                _lastDragTime = Time.time;
                _dragAccum += value;

                float threshold = Mathf.Max(dragStepThreshold, 0.02f);
                while (_dragAccum <= -threshold)
                {
                    _dragAccum += threshold;
                    stepDelta += 1;
                }
                while (_dragAccum >= threshold)
                {
                    _dragAccum -= threshold;
                    stepDelta -= 1;
                }
            }
            else if (action == CockpitControlActions.Decrement || action == CockpitControlActions.SecondaryPress)
            {
                stepDelta = 1;
            }
            else if (action == CockpitControlActions.Increment || action == CockpitControlActions.PrimaryPress)
            {
                stepDelta = -1;
            }

            if (stepDelta == 0) return;

            int current = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex);
            int next = Mathf.Clamp(current + stepDelta, 0, 4);
            if (next == current) return;

            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex, next);

            if (soundPlayer != null)
            {
                soundPlayer._PlaySound(CockpitSoundTypes.LeverDetent);
            }

            if (motionController != null && _lockPulseSlot >= 0)
            {
                motionController._TriggerPulseTo(_lockPulseSlot, 1f);
            }
        }

        public override string _GetControlValueText(int controlId)
        {
            if (_avionicsBus == null) return "";

            int lever = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex);
            int targetDetent = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_TargetDetentIndex);
            int actualDetent = _ReadInt(AvionicsBusIntDataIds.V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition);

            string leverLabel = FormatLeverLabel(lever, targetDetent);
            if (actualDetent < 0)
            {
                return leverLabel + " (MOVING)";
            }

            return leverLabel;
        }

        private static string FormatLeverLabel(int leverIndex, int targetDetent)
        {
            if (leverIndex == 1 && targetDetent == 2) return "1+F";
            switch (leverIndex)
            {
                case 0: return "0";
                case 1: return "1";
                case 2: return "2";
                case 3: return "3";
                case 4: return "FULL";
                default: return leverIndex.ToString();
            }
        }
    }
}
