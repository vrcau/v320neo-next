#if UNITY_EDITOR && !COMPILER_UDONSHARP
using System;
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;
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

            UdonBehaviour fcuUdon = GetBackingUdon(fcu);
            UdonBehaviour busUdon = ResolveBusUdon(fcu, fcuUdon);
            var bools = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.boolData)) as bool[] : null;
            var ints = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.intData)) as int[] : null;
            var floats = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.floatData)) as float[] : null;
            var bytes = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.byteData)) as byte[] : null;
            if (fcuUdon == null || busUdon == null || bools == null || ints == null || floats == null || bytes == null)
            {
                EditorGUILayout.HelpBox("正在等待 FCU / AvionicsBus 运行时初始化...", MessageType.Warning);
                Repaint();
                return;
            }

            bool isMach = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode];
            int targetSpd = ints[(int)AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt];
            float targetMach = floats[(int)AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach];
            bool isTrkFpa = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode];
            bool hdgDashed = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed];
            int targetHdg = ints[(int)AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg];
            int targetAlt = ints[(int)AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt];
            bool isAltStep100 = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100];
            bool isMetricAlt = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn];
            int targetVs = ints[(int)AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm];
            float targetFpa = floats[(int)AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg];

            bool ap1 = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active];
            bool ap2 = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active];
            bool athr =
                bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise] ||
                bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed];

            var latActive = (AutoFlightLateralMode)Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode]);
            var latArmed = (AutoFlightLateralMode)Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode]);
            var vertActive = (AutoFlightVerticalMode)Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode]);
            var vertArmed = (AutoFlightVerticalMode)Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode]);

            bool apprOn =
                vertActive == AutoFlightVerticalMode.Gs ||
                vertActive == AutoFlightVerticalMode.GsStar ||
                vertActive == AutoFlightVerticalMode.Land ||
                vertActive == AutoFlightVerticalMode.Flare ||
                vertArmed == AutoFlightVerticalMode.Gs ||
                vertArmed == AutoFlightVerticalMode.AltGs ||
                latActive == AutoFlightLateralMode.Land ||
                latActive == AutoFlightLateralMode.RollOut;

            bool locOn = !apprOn && (
                latActive == AutoFlightLateralMode.Loc ||
                latActive == AutoFlightLateralMode.LocStar ||
                latArmed == AutoFlightLateralMode.Loc
            );

            EditorGUILayout.LabelField(
                $"SPD: {(isMach ? $"M{targetMach:F2}" : $"{targetSpd} KT")} | " +
                $"{(isTrkFpa ? "TRK" : "HDG")}: {(hdgDashed ? "---" : $"{targetHdg:D3}°")} | " +
                $"ALT: {targetAlt:D5} FT | METRIC: {(isMetricAlt ? "ON" : "OFF")} | " +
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
            GUI.backgroundColor = isMetricAlt ? Color.cyan : Color.white;
            if (GUILayout.Button("METRIC ALT"))
            {
                SendEvent(fcuUdon, nameof(FCU.ToggleMetricAlt));
            }
            GUI.backgroundColor = Color.white;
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

        private static UdonBehaviour GetBackingUdon(FCU fcu)
        {
            UdonBehaviour udon = UdonSharpEditorUtility.GetBackingUdonBehaviour(fcu);
            if (udon != null) return udon;

            foreach (UdonBehaviour candidate in fcu.GetComponents<UdonBehaviour>())
            {
                if (candidate != null && UdonSharpEditorUtility.GetProxyBehaviour(candidate) == fcu)
                {
                    return candidate;
                }
            }

            return null;
        }

        private static UdonBehaviour ResolveBusUdon(FCU fcu, UdonBehaviour fcuUdon)
        {
            object rawBus = fcuUdon != null ? fcuUdon.GetProgramVariable("_avionicsBus") : null;
            if (rawBus is UdonBehaviour busUdon && AvionicsBusUdonAccessor.HasBusVariables(busUdon)) return busUdon;
            if (rawBus is AvionicsBus busProxy)
            {
                UdonBehaviour resolved = AvionicsBusUdonAccessor.GetBackingUdonBehaviour(busProxy);
                if (AvionicsBusUdonAccessor.HasBusVariables(resolved)) return resolved;
            }

            AvionicsBus bus = fcu.GetComponentInParent<AvionicsBus>() ??
                              fcu.transform.root.GetComponentInChildren<AvionicsBus>(true);
            return AvionicsBusUdonAccessor.GetBackingUdonBehaviour(bus);
        }

        private static void SendEvent(UdonBehaviour fcuUdon, string eventName)
        {
            if (fcuUdon == null || string.IsNullOrEmpty(eventName)) return;
            fcuUdon.SendCustomEvent(eventName);
        }
    }
}
#endif
