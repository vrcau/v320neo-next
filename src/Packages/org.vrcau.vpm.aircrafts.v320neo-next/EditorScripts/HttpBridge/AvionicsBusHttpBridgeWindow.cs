using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;

namespace VAU.V320NeoNext.Editor.HttpBridge
{
    /// <summary>
    /// AvionicsBus HTTP Bridge 控制面板（Tools / V320NeoNext / Avionics Bus HTTP Bridge）。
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
            EditorGUILayout.LabelField("运行状态", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField("服务状态", service.IsRunning ? "运行中 (" + service.BaseUrl + ")" : "已停止");

                    if (service.IsRunning)
                    {
                        if (GUILayout.Button("停止", GUILayout.Width(64f)))
                        {
                            service.Stop();
                        }
                    }
                    else
                    {
                        if (GUILayout.Button("启动", GUILayout.Width(64f)))
                        {
                            service.Start(out _);
                        }
                    }
                }

                EditorGUILayout.LabelField("Play Mode", Application.isPlaying ? "运行中（正在采样）" : "未运行（仅元信息可读）");
                EditorGUILayout.LabelField("活跃 SSE 连接", service.Server.ActiveSseConnections.ToString());
                EditorGUILayout.LabelField("累计采样帧 / 请求数", $"{service.Sampler.TotalSamplesCaptured} / {service.Server.TotalRequests}");

                using (new EditorGUI.DisabledScope(!service.IsRunning))
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("在浏览器打开诊断页"))
                    {
                        Application.OpenURL(service.BaseUrl + "/");
                    }

                    if (GUILayout.Button("复制地址", GUILayout.Width(84f)))
                    {
                        EditorGUIUtility.systemCopyBuffer = service.BaseUrl;
                    }

                    if (GUILayout.Button("清空缓冲", GUILayout.Width(84f)))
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
            EditorGUILayout.LabelField("服务配置", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUI.DisabledScope(service.IsRunning))
                {
                    int newPort = EditorGUILayout.IntField("监听端口 (127.0.0.1)", service.Port);
                    if (newPort != service.Port)
                    {
                        service.Port = newPort;
                    }
                }

                var newPhase = (AvionicsBusHttpSamplingPhase)EditorGUILayout.EnumPopup("采样时机", service.SamplingPhase);
                if (newPhase != service.SamplingPhase)
                {
                    service.SamplingPhase = newPhase;
                }

                int newCapacity = EditorGUILayout.IntField("环形缓冲容量（帧）", service.BufferCapacity);
                if (newCapacity != service.BufferCapacity)
                {
                    service.BufferCapacity = newCapacity;
                }

                bool allowWrite = EditorGUILayout.Toggle("允许外部写入 (POST /write)", service.AllowWrite);
                if (allowWrite != service.AllowWrite)
                {
                    service.AllowWrite = allowWrite;
                }

                bool autoResume = EditorGUILayout.Toggle("脚本重编译后自动恢复", service.AutoResumeAfterReload);
                if (autoResume != service.AutoResumeAfterReload)
                {
                    service.AutoResumeAfterReload = autoResume;
                }
            }
        }

        private static void DrawBusesSection(AvionicsBusHttpBridgeService service)
        {
            AvionicsBusInfo[] buses = service.Buffer.GetBuses();
            EditorGUILayout.LabelField($"检测到的 AvionicsBus ({buses.Length})", EditorStyles.boldLabel);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                if (buses.Length == 0)
                {
                    EditorGUILayout.LabelField("（当前场景未检测到 AvionicsBus，启动服务后自动扫描）", EditorStyles.miniLabel);
                    return;
                }

                for (int i = 0; i < buses.Length; i++)
                {
                    AvionicsBusInfo info = buses[i];
                    long latestSeq = service.Buffer.GetLatestSeq(info.BusId);
                    string state = info.Ready ? $"就绪 · seq={latestSeq}" : "未就绪";
                    EditorGUILayout.LabelField($"[{info.BusId}] {info.Name} ({state})");
                    EditorGUILayout.LabelField("  " + info.Path, EditorStyles.miniLabel);
                }
            }
        }

        private void DrawLogsSection(AvionicsBusHttpBridgeService service)
        {
            _showLogs = EditorGUILayout.Foldout(_showLogs, "最近写入记录", true);
            if (!_showLogs) return;

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                string[] logs = service.Sampler.GetRecentLogs();
                if (logs.Length == 0)
                {
                    EditorGUILayout.LabelField("（暂无外部写入记录）", EditorStyles.miniLabel);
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
            _showEndpoints = EditorGUILayout.Foldout(_showEndpoints, "HTTP API 速查", true);
            if (!_showEndpoints) return;

            string baseUrl = service.IsRunning ? service.BaseUrl : $"http://127.0.0.1:{service.Port}";
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.SelectableLabel(
                    $"GET  {baseUrl}/                                    内置极简诊断页\n" +
                    $"GET  {baseUrl}/api/v1/status                       运行与采样状态\n" +
                    $"GET  {baseUrl}/api/v1/buses                        场景中的 Bus 列表\n" +
                    $"GET  {baseUrl}/api/v1/schema                       全部参数元数据\n" +
                    $"GET  {baseUrl}/api/v1/snapshot?bus=0&keys=...      当前帧快照\n" +
                    $"GET  {baseUrl}/api/v1/stream?mode=batch&rate=15    SSE 实时流 (batch/latest)\n" +
                    $"POST {baseUrl}/api/v1/write                        单条或批量写入",
                    EditorStyles.miniLabel,
                    GUILayout.Height(112f));
            }
        }
    }
}
