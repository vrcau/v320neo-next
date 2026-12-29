#if UNITY_EDITOR && !COMPILER_UDONSHARP
using UdonSharpEditor;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.AutoPilot;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.ModeLogic;
using VRC.Udon;

namespace VAU.V320NeoNext.Editor.InspectorEditor.AutoFlight
{
    [CustomEditor(typeof(FlightModeController))]
    public sealed class FlightModeControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            base.OnInspectorGUI();

            var client = (FlightModeController)target;
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("--- Live FMA / Mode Monitor ---", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("进入 Play 模式后显示实时方式状态机输出。", MessageType.None);
                return;
            }
            UdonBehaviour busUdon = ResolveBusUdon(client);
            var bytes = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.byteData)) as byte[] : null;
            var bools = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.boolData)) as bool[] : null;
            var floats = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.floatData)) as float[] : null;
            if (bytes == null || bools == null || floats == null)
            {
                EditorGUILayout.HelpBox("未找到运行中的 AvionicsBus 或总线尚未初始化。", MessageType.Warning);
                Repaint();
                return;
            }

            var latActive = (AutoFlightLateralMode)System.Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode]);
            var latArmed = (AutoFlightLateralMode)System.Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode]);
            var vertActive = (AutoFlightVerticalMode)System.Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode]);
            var vertArmed = (AutoFlightVerticalMode)System.Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode]);
            var athrReq = (AutoThrustRequestedMode)System.Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode]);
            var discReason = (ApDisconnectReason)System.Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApDisconnectReason]);
            var approachCap = (AutoFlightApproachCapability)System.Convert.ToInt32(bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability]);
            var ap1 = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active];
            var ap2 = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active];
            var ilsFrozen = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen];
            var hdgDashed = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed];
            var capturedAlt = floats[(int)AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt];
            var srsTargetSpd = floats[(int)AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt];
            var fdFlags = bytes[(int)AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags];
            var fdFlagsStr =
                $"{((fdFlags & FdCommandValidFlags.PitchBarValid) != 0 ? "PITCH " : "")}" +
                $"{((fdFlags & FdCommandValidFlags.RollBarValid) != 0 ? "ROLL " : "")}" +
                $"{((fdFlags & FdCommandValidFlags.YawBarValid) != 0 ? "YAW " : "")}" +
                $"{((fdFlags & FdCommandValidFlags.FpdBirdMode) != 0 ? "FPD" : "CROSS")}";

            EditorGUILayout.HelpBox(
                $"LAT: {latActive} (ARM: {latArmed}) | HDG DASHED: {hdgDashed}\n" +
                $"VERT: {vertActive} (ARM: {vertArmed}) | CAPT ALT: {capturedAlt:F0} ft | SRS TGT: {srsTargetSpd:F0} kt\n" +
                $"APPR CAP: {approachCap} | ILS FROZEN: {ilsFrozen}\n" +
                $"AP1: {ap1} | AP2: {ap2} | A/THR REQ: {athrReq}\n" +
                $"FD FLAGS: {fdFlagsStr} (0x{fdFlags:X2}) | LAST AP DISC: {discReason}",
                MessageType.Info
            );
            Repaint();
        }

        internal static UdonBehaviour ResolveBusUdon(AbstractAvionicsBusClient client)
        {
            UdonBehaviour clientUdon = UdonSharpEditorUtility.GetBackingUdonBehaviour(client);
            object rawBus = clientUdon != null ? clientUdon.GetProgramVariable("_avionicsBus") : null;
            if (rawBus is UdonBehaviour busUdon && AvionicsBusUdonAccessor.HasBusVariables(busUdon)) return busUdon;
            if (rawBus is AvionicsBus busProxy)
            {
                UdonBehaviour resolved = AvionicsBusUdonAccessor.GetBackingUdonBehaviour(busProxy);
                if (AvionicsBusUdonAccessor.HasBusVariables(resolved)) return resolved;
            }

            AvionicsBus bus = client.GetComponentInParent<AvionicsBus>() ??
                              client.transform.root.GetComponentInChildren<AvionicsBus>(true);
            return AvionicsBusUdonAccessor.GetBackingUdonBehaviour(bus);
        }
    }

    [CustomEditor(typeof(FlightDirectorComputer))]
    public sealed class FlightDirectorComputerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            base.OnInspectorGUI();

            var client = (FlightDirectorComputer)target;
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("--- Live FD Guidance Monitor ---", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("进入 Play 模式后显示实时 FD 制导输出。", MessageType.None);
                return;
            }
            UdonBehaviour busUdon = FlightModeControllerEditor.ResolveBusUdon(client);
            var floats = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.floatData)) as float[] : null;
            if (floats == null)
            {
                EditorGUILayout.HelpBox("未找到运行中的 AvionicsBus 或总线尚未初始化。", MessageType.Warning);
                Repaint();
                return;
            }

            var fdVer = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_PitchBarNormalized];
            var fdHor = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_RollBarNormalized];
            var fdYaw = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_YawBarNormalized];
            var targetPitch = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetPitchDeg];
            var currPitch = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch];
            var targetRoll = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetRollDeg];
            var currRoll = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll];
            var targetFpa = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetFpaDeg];
            var currFpa = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg];
            var targetVs = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_TargetVsFpm];
            var altErr = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_AltErrorFt];
            var spdErr = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_SpeedErrorKt];
            var locXtM = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_LocCrossTrackM];
            var gsVertM = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_AutoFlightDebug_GsVertErrM];

            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), fdVer, $"FD_ver (Pitch Bar): {fdVer:F3}");
            EditorGUILayout.Space(2);
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), fdHor, $"FD_hor (Roll Bar): {fdHor:F3}");
            EditorGUILayout.Space(2);
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(), Mathf.Clamp01((fdYaw + 1f) * 0.5f), $"FD_yaw (Yaw Bar): {fdYaw:F3}");
            EditorGUILayout.Space(4);
            EditorGUILayout.HelpBox(
                $"Pitch: {currPitch:F2}° -> {targetPitch:F2}°\n" +
                $"Roll:  {currRoll:F2}° -> {targetRoll:F2}°\n" +
                $"FPA:   {currFpa:F2}° -> {targetFpa:F2}° | Target VS: {targetVs:F0} fpm\n" +
                $"Alt Err: {altErr:F0} ft | Spd Err: {spdErr:F1} kt\n" +
                $"LOC XTrack: {locXtM:F1} m | G/S VertErr: {gsVertM:F1} m",
                MessageType.Info
            );
            Repaint();
        }
    }

    [CustomEditor(typeof(AutoPilotComputer))]
    public sealed class AutoPilotComputerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if (UdonSharpGUI.DrawDefaultUdonSharpBehaviourHeader(target)) return;
            base.OnInspectorGUI();

            var client = (AutoPilotComputer)target;
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("--- Live AP Servo Monitor ---", EditorStyles.boldLabel);

            if (!Application.isPlaying)
            {
                EditorGUILayout.HelpBox("进入 Play 模式后显示实时 AP 伺服输出。", MessageType.None);
                return;
            }
            UdonBehaviour busUdon = FlightModeControllerEditor.ResolveBusUdon(client);
            var bools = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.boolData)) as bool[] : null;
            var vec3s = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.vector3Data)) as Vector3[] : null;
            var floats = busUdon != null ? busUdon.GetProgramVariable(nameof(AvionicsBus.floatData)) as float[] : null;
            if (bools == null || vec3s == null || floats == null)
            {
                EditorGUILayout.HelpBox("未找到运行中的 AvionicsBus 或总线尚未初始化。", MessageType.Warning);
                Repaint();
                return;
            }

            var engaged = bools[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged];
            var isOwner = bools[(int)AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership];
            var apInput = vec3s[(int)AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_AutoPilotInput];
            var targetPitch = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetPitchDeg];
            var targetRoll = floats[(int)AvionicsBusFloatDataIds.V32NN_Frequent_FlightDirector_TargetRollDeg];

            EditorGUILayout.BeginVertical("box");
            GUI.backgroundColor = engaged ? Color.green : Color.grey;
            EditorGUILayout.LabelField("AP Engaged:", engaged ? "YES" : "NO", EditorStyles.boldLabel);
            GUI.backgroundColor = Color.white;
            EditorGUILayout.LabelField($"Owner: {isOwner} | Target Pitch: {targetPitch:F2}° | Target Roll: {targetRoll:F2}°");
            DrawBiBar(apInput.x, "Pitch Stick Cmd (X)");
            DrawBiBar(apInput.z, "Roll Stick Cmd (Z)");
            DrawBiBar(apInput.y, "Yaw Stick Cmd (Y)");
            EditorGUILayout.EndVertical();

            Repaint();
        }

        private static void DrawBiBar(float value, string label)
        {
            var normalized = Mathf.Clamp01((value + 1f) * 0.5f);
            EditorGUI.ProgressBar(EditorGUILayout.GetControlRect(false, 18), normalized, $"{label}: {value:F3}");
        }
    }
}
#endif
