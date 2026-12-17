using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.FCU.Scripts;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.Handlers
{
    /// <summary>
    /// Bridges FCU push/pull knobs and pushbuttons to the existing FCU script.
    /// Control IDs:
    /// 0 = SPD/MACH Knob, 1 = HDG/TRK Knob, 2 = ALT Knob, 3 = V/S-FPA Knob,
    /// 10 = SPD/MACH Button, 11 = HDG/TRK-V/S/FPA Button, 12 = ALT Step (100/1000) Toggle,
    /// 13 = AP1, 14 = AP2, 15 = A/THR, 16 = LOC, 17 = APPR, 18 = EXPED.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class FcuControlHandler : AbstractCockpitControlHandler
    {
        public FCU fcu;

        public const int IdSpeedKnob = 0;
        public const int IdHeadingKnob = 1;
        public const int IdAltitudeKnob = 2;
        public const int IdVerticalSpeedKnob = 3;

        public const int IdSpdMachBtn = 10;
        public const int IdHdgTrkBtn = 11;
        public const int IdAltStepToggle = 12;
        public const int IdAp1Btn = 13;
        public const int IdAp2Btn = 14;
        public const int IdAthrBtn = 15;
        public const int IdLocBtn = 16;
        public const int IdApprBtn = 17;
        public const int IdExpedBtn = 18;

        public override void _OnControlAction(int controlId, byte action, float value)
        {
            if (fcu == null) return;

            int mult = value != 0f ? Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(value))) : 1;

            switch (controlId)
            {
                case IdSpeedKnob:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PushSpeedKnob();
                    else if (action == CockpitControlActions.SecondaryPress) fcu.PullSpeedKnob();
                    else if (action == CockpitControlActions.Increment) fcu.TurnSpeedKnob(mult);
                    else if (action == CockpitControlActions.Decrement) fcu.TurnSpeedKnob(-mult);
                    break;

                case IdHeadingKnob:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PushHeadingKnob();
                    else if (action == CockpitControlActions.SecondaryPress) fcu.PullHeadingKnob();
                    else if (action == CockpitControlActions.Increment) fcu.TurnHeadingKnob(mult);
                    else if (action == CockpitControlActions.Decrement) fcu.TurnHeadingKnob(-mult);
                    break;

                case IdAltitudeKnob:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PushAltitudeKnob();
                    else if (action == CockpitControlActions.SecondaryPress) fcu.PullAltitudeKnob();
                    else if (action == CockpitControlActions.Increment) fcu.TurnAltitudeKnob(mult > 1 ? 10 : 1);
                    else if (action == CockpitControlActions.Decrement) fcu.TurnAltitudeKnob(mult > 1 ? -10 : -1);
                    break;

                case IdVerticalSpeedKnob:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PushVSKnobToLevelOff();
                    else if (action == CockpitControlActions.SecondaryPress) fcu.PullVSKnob();
                    else if (action == CockpitControlActions.Increment) fcu.TurnVSKnob(mult > 1 ? 5 : 1);
                    else if (action == CockpitControlActions.Decrement) fcu.TurnVSKnob(mult > 1 ? -5 : -1);
                    break;

                case IdSpdMachBtn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.ToggleSpdMach();
                    break;
                case IdHdgTrkBtn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.ToggleHdgTrkMode();
                    break;
                case IdAltStepToggle:
                    if (action == CockpitControlActions.PrimaryPress || action == CockpitControlActions.Increment || action == CockpitControlActions.Decrement)
                        fcu.ToggleAltitudeStep();
                    break;
                case IdAp1Btn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PressAP1();
                    break;
                case IdAp2Btn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PressAP2();
                    break;
                case IdAthrBtn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PressATHR();
                    break;
                case IdLocBtn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PressLOC();
                    break;
                case IdApprBtn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PressAPPR();
                    break;
                case IdExpedBtn:
                    if (action == CockpitControlActions.PrimaryPress) fcu.PressEXPED();
                    break;
            }
        }

        public override string _GetControlValueText(int controlId)
        {
            if (fcu == null) return "";

            switch (controlId)
            {
                case IdSpeedKnob:
                    string spdMode = fcu.speedGuidance == GuidanceMode.Managed ? "MANAGED" : "SELECTED";
                    string spdStr = fcu.isMachMode ? ("M " + fcu.targetSpeed.ToString("F2")) : (Mathf.RoundToInt(fcu.targetSpeed) + " KT");
                    return spdStr + " (" + spdMode + ")";

                case IdHeadingKnob:
                    string hdgMode = fcu.lateralGuidance == GuidanceMode.Managed ? "MANAGED" : "SELECTED";
                    return Mathf.RoundToInt(fcu.targetHeading).ToString("000") + "° (" + hdgMode + ")";

                case IdAltitudeKnob:
                    return Mathf.RoundToInt(fcu.preSelectAltitude) + " FT (STEP " + fcu.altitudeStep + ")";

                case IdVerticalSpeedKnob:
                    if (fcu.isTrkFpaMode) return fcu.targetFPA.ToString("+0.0;-0.0;0.0") + "°";
                    return Mathf.RoundToInt(fcu.targetVS).ToString("+0;-0;0") + " FPM";

                case IdAltStepToggle:
                    return fcu.altitudeStep + " FT";
                case IdAp1Btn:
                    return fcu.isAP1Active ? "ON" : "OFF";
                case IdAp2Btn:
                    return fcu.isAP2Active ? "ON" : "OFF";
                case IdAthrBtn:
                    return fcu.isATHRActive ? "ON" : "OFF";
                case IdLocBtn:
                    return FormatApprStatus(fcu.locStatus);
                case IdApprBtn:
                    return FormatApprStatus(fcu.apprStatus);
                case IdExpedBtn:
                    return fcu.isExpedActive ? "ON" : "OFF";
                default:
                    return "";
            }
        }

        private static string FormatApprStatus(ApprModeStatus status)
        {
            switch (status)
            {
                case ApprModeStatus.Armed:
                    return "ARMED";
                case ApprModeStatus.Engaged:
                    return "ENGAGED";
                default:
                    return "OFF";
            }
        }
    }
}
