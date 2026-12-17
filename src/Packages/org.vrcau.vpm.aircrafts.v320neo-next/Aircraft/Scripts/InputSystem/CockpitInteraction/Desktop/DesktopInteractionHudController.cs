using System;
using TMPro;
using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Desktop
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class DesktopInteractionHudController : UdonSharpBehaviour
    {
        public GameObject hudRoot;
        public GameObject crosshairNormal;
        public GameObject crosshairActive;
        public GameObject tooltipPanel;

        public TextMeshProUGUI titleText;
        public TextMeshProUGUI valueText;
        public TextMeshProUGUI hintText;

        [NonSerialized] private bool _hudStateInitialized;

        private void Start()
        {
            if (!_hudStateInitialized)
            {
                _SetHudVisible(false);
            }
        }

        public void _SetHudVisible(bool visible)
        {
            _hudStateInitialized = true;
            if (hudRoot != null) hudRoot.SetActive(visible);
            if (!visible)
            {
                _ClearTarget();
            }
            else
            {
                if (crosshairNormal != null) crosshairNormal.SetActive(true);
                if (crosshairActive != null) crosshairActive.SetActive(false);
                if (tooltipPanel != null) tooltipPanel.SetActive(false);
            }
        }

        public void _ShowTarget(string displayName, string valueDisplay, byte controlKind, bool guardOpen)
        {
            if (crosshairNormal != null) crosshairNormal.SetActive(false);
            if (crosshairActive != null) crosshairActive.SetActive(true);
            if (tooltipPanel != null) tooltipPanel.SetActive(true);

            if (titleText != null)
            {
                titleText.text = string.IsNullOrEmpty(displayName) ? "CONTROL" : displayName;
            }

            if (valueText != null)
            {
                bool hasValue = !string.IsNullOrEmpty(valueDisplay);
                valueText.gameObject.SetActive(hasValue);
                valueText.text = hasValue ? valueDisplay : "";
            }

            if (hintText != null)
            {
                hintText.text = GetHintForKind(controlKind, guardOpen);
            }
        }

        public void _ClearTarget()
        {
            if (crosshairNormal != null) crosshairNormal.SetActive(true);
            if (crosshairActive != null) crosshairActive.SetActive(false);
            if (tooltipPanel != null) tooltipPanel.SetActive(false);
        }

        private static string GetHintForKind(byte controlKind, bool guardOpen)
        {
            switch (controlKind)
            {
                case CockpitControlKinds.PushButton:
                    return "[LMB] Press";
                case CockpitControlKinds.ToggleButton:
                    return "[LMB] Toggle";
                case CockpitControlKinds.MultiSwitch:
                    return "[LMB / Scroll+] Next  [RMB / Scroll-] Prev";
                case CockpitControlKinds.RotaryEncoder:
                    return "[Scroll] Adjust  [Shift+Scroll] Fast";
                case CockpitControlKinds.PushPullKnob:
                    return "[LMB] Push  [RMB] Pull  [Scroll] Adjust";
                case CockpitControlKinds.AxisLever:
                    return "[Scroll / LMB Drag] Move";
                case CockpitControlKinds.GuardedButton:
                    return guardOpen ? "[LMB] Activate  [RMB] Close Guard" : "[RMB] Open Guard";
                default:
                    return "";
            }
        }
    }
}
