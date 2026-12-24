#if UNITY_EDITOR && !COMPILER_UDONSHARP
using System;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.FCU.Scripts;
using VRC.Udon;

namespace VAU.V320NeoNext.Editor.InspectorEditor.AutoFlight
{
    [CustomEditor(typeof(FCU))]
    public sealed class FcuEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            base.OnInspectorGUI();

            var fcu = (FCU)target;

            EditorGUILayout.Space(12);
            EditorGUILayout.HelpBox("FCU 测试控制台（Play 模式下通过 AvionicsBus / UdonBehaviour 生效）", MessageType.Info);

            if (!Application.isPlaying) return;

            UdonBehaviour fcuUdon = AutoFlightEditorBusHelper.TryGetBackingUdonBehaviour(fcu);
            bool hasBus = AutoFlightEditorBusHelper.TryGetLiveBusHeap(fcu, out var bus);
            if (fcuUdon == null || !hasBus)
            {
                EditorGUILayout.HelpBox("正在等待 FCU / AvionicsBus 运行时初始化...", MessageType.Warning);
                Repaint();
                return;
            }

            bool isMach = bus.ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode);
            int targetSpd = bus.ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt);
            float targetMach = bus.ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach);
            bool isTrkFpa = bus.ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            int targetHdg = bus.ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg);
            int targetAlt = bus.ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            bool isAltStep100 = bus.ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100);
            int targetVs = bus.ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm);
            float targetFpa = bus.ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);

            bool ap1 = bus.ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active);
            bool ap2 = bus.ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active);
            bool athr =
                bus.ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise) ||
                bus.ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed);

            var latActive = (AutoFlightLateralMode)Convert.ToInt32(bus.ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            var latArmed = (AutoFlightLateralMode)Convert.ToInt32(bus.ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode));
            var vertActive = (AutoFlightVerticalMode)Convert.ToInt32(bus.ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            var vertArmed = (AutoFlightVerticalMode)Convert.ToInt32(bus.ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode));

            bool apprOn =
                vertActive == AutoFlightVerticalMode.Gs ||
                vertActive == AutoFlightVerticalMode.GsStar ||
                vertActive == AutoFlightVerticalMode.Land ||
                vertActive == AutoFlightVerticalMode.Flare ||
                vertArmed == AutoFlightVerticalMode.Gs ||
                latActive == AutoFlightLateralMode.Land ||
                latActive == AutoFlightLateralMode.RollOut;

            bool locOn = !apprOn && (
                latActive == AutoFlightLateralMode.Loc ||
                latActive == AutoFlightLateralMode.LocStar ||
                latArmed == AutoFlightLateralMode.Loc
            );

            EditorGUILayout.LabelField(
                $"SPD: {(isMach ? $"M{targetMach:F2}" : $"{targetSpd} KT")} | " +
                $"{(isTrkFpa ? "TRK" : "HDG")}: {targetHdg:D3}° | " +
                $"ALT: {targetAlt:D5} FT | " +
                $"V/S: {targetVs:+0000;-0000;+0000} | FPA: {targetFpa:+0.0;-0.0;+0.0}°"
            );

            EditorGUILayout.Space(4);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("PUSH SPD")) SendEvent(fcuUdon, nameof(FCU.PushSpeedKnob));
            if (GUILayout.Button("PULL SPD")) SendEvent(fcuUdon, nameof(FCU.PullSpeedKnob));
            if (GUILayout.Button("SPD -10")) SendEvent(fcuUdon, nameof(FCU.TurnSpeedKnobMinus10));
            if (GUILayout.Button("SPD +10")) SendEvent(fcuUdon, nameof(FCU.TurnSpeedKnobPlus10));
            if (GUILayout.Button("SPD/MACH")) SendEvent(fcuUdon, nameof(FCU.ToggleSpdMach));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("PUSH HDG")) SendEvent(fcuUdon, nameof(FCU.PushHeadingKnob));
            if (GUILayout.Button("PULL HDG")) SendEvent(fcuUdon, nameof(FCU.PullHeadingKnob));
            if (GUILayout.Button("HDG -10")) SendEvent(fcuUdon, nameof(FCU.TurnHeadingKnobMinus10));
            if (GUILayout.Button("HDG +10")) SendEvent(fcuUdon, nameof(FCU.TurnHeadingKnobPlus10));
            if (GUILayout.Button("HDG/TRK")) SendEvent(fcuUdon, nameof(FCU.ToggleHdgTrkMode));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("PUSH ALT")) SendEvent(fcuUdon, nameof(FCU.PushAltitudeKnob));
            if (GUILayout.Button("PULL ALT")) SendEvent(fcuUdon, nameof(FCU.PullAltitudeKnob));
            if (GUILayout.Button(isAltStep100 ? "ALT -100" : "ALT -1000"))
            {
                SendEvent(fcuUdon, isAltStep100 ? nameof(FCU.TurnAltitudeKnobMinus1h) : nameof(FCU.TurnAltitudeKnobMinus1k));
            }
            if (GUILayout.Button(isAltStep100 ? "ALT +100" : "ALT +1000"))
            {
                SendEvent(fcuUdon, isAltStep100 ? nameof(FCU.TurnAltitudeKnobPlus1h) : nameof(FCU.TurnAltitudeKnobPlus1k));
            }
            if (GUILayout.Button(isAltStep100 ? "STEP: 100" : "STEP: 1000"))
            {
                SendEvent(fcuUdon, nameof(FCU.ToggleAltitudeStep));
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("PUSH VS (0)")) SendEvent(fcuUdon, nameof(FCU.PushVSKnobToLevelOff));
            if (GUILayout.Button("PULL VS")) SendEvent(fcuUdon, nameof(FCU.PullVSKnob));
            if (GUILayout.Button("VS -5")) SendEvent(fcuUdon, nameof(FCU.TurnVSKnobMinus5h));
            if (GUILayout.Button("VS +5")) SendEvent(fcuUdon, nameof(FCU.TurnVSKnoblus5h));
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.BeginHorizontal();
            GUI.backgroundColor = ap1 ? Color.green : Color.white;
            if (GUILayout.Button("AP 1")) SendEvent(fcuUdon, nameof(FCU.PressAP1));
            GUI.backgroundColor = ap2 ? Color.green : Color.white;
            if (GUILayout.Button("AP 2")) SendEvent(fcuUdon, nameof(FCU.PressAP2));
            GUI.backgroundColor = athr ? Color.green : Color.white;
            if (GUILayout.Button("A/THR")) SendEvent(fcuUdon, nameof(FCU.PressATHR));
            GUI.backgroundColor = locOn ? Color.yellow : Color.white;
            if (GUILayout.Button("LOC")) SendEvent(fcuUdon, nameof(FCU.PressLOC));
            GUI.backgroundColor = apprOn ? Color.yellow : Color.white;
            if (GUILayout.Button("APPR")) SendEvent(fcuUdon, nameof(FCU.PressAPPR));
            GUI.backgroundColor = Color.white;
            EditorGUILayout.EndHorizontal();

            Repaint();
        }

        private static void SendEvent(UdonBehaviour fcuUdon, string eventName)
        {
            if (fcuUdon == null || string.IsNullOrEmpty(eventName)) return;
            fcuUdon.SendCustomEvent(eventName);
        }
    }
}
#endif
