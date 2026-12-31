using System;
using JetBrains.Annotations;
using UdonSharp;

namespace VAU.V320NeoNext.Runtime.InputSystem.Communication
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class PttBindingMenuController : UdonSharpBehaviour
    {
        public PttInputController pttInputController;

        [NonSerialized] [PublicAPI] public string bindingOverviewText = "PTT";
        [NonSerialized] [PublicAPI] public bool isCapturing;

        private void Start()
        {
            _RefreshDisplay();
        }

        [PublicAPI]
        public void StartBind()
        {
            if (pttInputController == null) return;
            if (pttInputController.IsCapturing)
            {
                pttInputController._CancelCapture();
            }
            else
            {
                pttInputController._BeginCaptureBinding();
            }
        }

        [PublicAPI]
        public void ClearBind()
        {
            if (pttInputController == null) return;
            pttInputController._ClearCurrentBinding();
        }

        [PublicAPI]
        public void ResetDefault()
        {
            if (pttInputController == null) return;
            pttInputController._ResetCurrentBindingToDefault();
        }

        [PublicAPI]
        public void NextVrButton()
        {
            if (pttInputController == null) return;
            pttInputController._CycleVrBinding(1);
        }

        [PublicAPI]
        public void PrevVrButton()
        {
            if (pttInputController == null) return;
            pttInputController._CycleVrBinding(-1);
        }

        [PublicAPI]
        public void _RefreshDisplay()
        {
            if (pttInputController == null) return;
            isCapturing = pttInputController.IsCapturing;
            bindingOverviewText = pttInputController._GetCurrentBindingLabel();
        }
    }
}
