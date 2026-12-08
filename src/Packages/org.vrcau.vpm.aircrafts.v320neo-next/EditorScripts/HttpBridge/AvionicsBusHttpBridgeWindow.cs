using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;

namespace VAU.V320NeoNext.Editor.HttpBridge
{
    /// <summary>
    /// Unity Editor control window for the AvionicsBus HTTP Bridge (Tools / V320NeoNext / Avionics Bus HTTP Bridge).
    /// </summary>
    public sealed class AvionicsBusHttpBridgeWindow : EditorWindow
    {
        private const double RepaintIntervalSeconds = 0.25;

        private bool _showLogs = true;
        private bool _showEndpoints;
        private Vector2 _scroll;
        private double _nextRepaintTime;

        [MenuItem("Tools/V320NeoNext/Avionics Bus HTTP Bridge")]
        public static void Open()
        {
            var window = GetWindow<AvionicsBusHttpBridgeWindow>("Avionics Bus HTTP");
            window.minSize = new Vector2(380f, 420f);
            window.Show();
        }

        private void OnInspectorUpdate()
        {
            double now = EditorApplication.timeSinceStartup;
            if (now >= _nextRepaintTime)
            {
                _nextRepaintTime = now + RepaintIntervalSeconds;
                Repaint();
            }
        }

        private void OnGUI()
        {
            AvionicsBusHttpBridgeService service = AvionicsBusHttpBridgeService.Instance;

            using (var scrollScope = new EditorGUILayout.ScrollViewScope(_scroll))
            {
                _scroll = scrollScope.scrollPosition;

                DrawStatusSection(service);
                EditorGUILayout.Space(8);
                DrawConfigSection(service);
                EditorGUILayout.Space(8);
                DrawBusesSection(service);
                EditorGUILayout.Space(8);
                DrawLogsSection(service);
                EditorGUILayout.Space(8);
                DrawEndpointsReference(service);
            }
        }

        private static void DrawStatusSection(AvionicsBusHttpBridgeService service)
        {
            EditorGUILayout.LabelField("Status", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("Server", service.IsRunning ? "Running (" + service.BaseUrl + ")" : "Stopped");

                    if (service.IsRunning)
                    {
                        if (GUILayout.Button("Stop", GUILayout.Width(64f)))
                        {
                            service.Stop();
                        }
                    }
                    else
                    {
                        if (GUILayout.Button("Start", GUILayout.Width(64f)))
                        {
                            service.Start(out _);
                        }
                    }
                }

                EditorGUILayout.LabelField("Play Mode", Application.isPlaying ? "Playing (sampling active)" : "Stopped (metadata only)");
                EditorGUILayout.LabelField("Active SSE Clients", service.Server.ActiveSseConnections.ToString());
                EditorGUILayout.LabelField("Samples / Requests", $"{service.Sampler.TotalSamplesCaptured} / {service.Server.TotalRequests}");

                using (new EditorGUI.DisabledScope(!service.IsRunning))
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("Open Diagnostics Page"))
                    {
                        Application.OpenURL(service.BaseUrl + "/");
                    }

                    if (GUILayout.Button("Copy URL", GUILayout.Width(84f)))
                    {
                        EditorGUIUtility.systemCopyBuffer = service.BaseUrl;
                    }

                    if (GUILayout.Button("Clear Buffer", GUILayout.Width(92f)))
                    {
                        service.ClearSamples();
                    }
                }

                if (!string.IsNullOrEmpty(service.LastError))
                {
                    EditorGUILayout.HelpBox(service.LastError, MessageType.Error);
                }
            }
        }

        private static void DrawConfigSection(AvionicsBusHttpBridgeService service)
        {
            EditorGUILayout.LabelField("Configuration", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUI.DisabledScope(service.IsRunning))
                {
                    int newPort = EditorGUILayout.IntField("Port (127.0.0.1)", service.Port);
                    if (newPort != service.Port)
                    {
                        service.Port = newPort;
                    }
                }

                var newPhase = (AvionicsBusHttpSamplingPhase)EditorGUILayout.EnumPopup("Sampling Phase", service.SamplingPhase);
                if (newPhase != service.SamplingPhase)
                {
                    service.SamplingPhase = newPhase;
                }

                int newCapacity = EditorGUILayout.IntField("Ring Buffer Capacity (frames)", service.BufferCapacity);
                if (newCapacity != service.BufferCapacity)
                {
                    service.BufferCapacity = newCapacity;
                }

                bool allowWrite = EditorGUILayout.Toggle("Allow External Writes", service.AllowWrite);
                if (allowWrite != service.AllowWrite)
                {
                    service.AllowWrite = allowWrite;
                }

                bool autoResume = EditorGUILayout.Toggle("Auto-Resume After Reload", service.AutoResumeAfterReload);
                if (autoResume != service.AutoResumeAfterReload)
                {
                    service.AutoResumeAfterReload = autoResume;
                }
            }
        }

        private static void DrawBusesSection(AvionicsBusHttpBridgeService service)
        {
            AvionicsBusInfo[] buses = service.Buffer.GetBuses();
            EditorGUILayout.LabelField($"Detected AvionicsBus Instances ({buses.Length})", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (buses.Length == 0)
                {
                    EditorGUILayout.LabelField("(No AvionicsBus detected; start the server to scan loaded scenes)", EditorStyles.miniLabel);
                    return;
                }

                for (int i = 0; i < buses.Length; i++)
                {
                    AvionicsBusInfo info = buses[i];
                    long latestSeq = service.Buffer.GetLatestSeq(info.BusId);
                    string state = info.Ready ? $"Ready · seq={latestSeq}" : "Not Ready";
                    EditorGUILayout.LabelField($"[{info.BusId}] {info.Name} ({state})");
                    EditorGUILayout.LabelField("  " + info.Path, EditorStyles.miniLabel);
                }
            }
        }

        private void DrawLogsSection(AvionicsBusHttpBridgeService service)
        {
            _showLogs = EditorGUILayout.Foldout(_showLogs, "Recent Write Logs", true);
            if (!_showLogs) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                string[] logs = service.Sampler.GetRecentLogs();
                if (logs.Length == 0)
                {
                    EditorGUILayout.LabelField("(No external write operations yet)", EditorStyles.miniLabel);
                    return;
                }

                for (int i = logs.Length - 1; i >= 0; i--)
                {
                    EditorGUILayout.LabelField(logs[i], EditorStyles.miniLabel);
                }
            }
        }

        private void DrawEndpointsReference(AvionicsBusHttpBridgeService service)
        {
            _showEndpoints = EditorGUILayout.Foldout(_showEndpoints, "HTTP API Reference", true);
            if (!_showEndpoints) return;

            string baseUrl = service.IsRunning ? service.BaseUrl : $"http://127.0.0.1:{service.Port}";
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.SelectableLabel(
                    $"GET  {baseUrl}/                                    Built-in diagnostics page\n" +
                    $"GET  {baseUrl}/api/v1/status                       Server and sampling status\n" +
                    $"GET  {baseUrl}/api/v1/buses                        Detected AvionicsBus instances\n" +
                    $"GET  {baseUrl}/api/v1/schema                       Full parameter metadata catalog\n" +
                    $"GET  {baseUrl}/api/v1/snapshot?bus=0&keys=...      Latest frame snapshot\n" +
                    $"GET  {baseUrl}/api/v1/stream?mode=batch&rate=15    SSE stream (batch / latest)\n" +
                    $"POST {baseUrl}/api/v1/write                        Single or batch parameter write",
                    EditorStyles.miniLabel,
                    GUILayout.Height(112f));
            }
        }
    }
}
