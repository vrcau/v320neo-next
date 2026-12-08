using System;
using UnityEditor;
using UnityEngine;
using VAU.V320NeoNext.Editor.HttpBridge.Api;
using VAU.V320NeoNext.Editor.HttpBridge.Server;
using VAU.V320NeoNext.Editor.HttpBridge.UdonBridge;

namespace VAU.V320NeoNext.Editor.HttpBridge
{
    /// <summary>
    /// Top-level bridge service wiring <see cref="LocalHttpServer"/>, <see cref="AvionicsBusHttpEndpoints"/>,
    /// and <see cref="UdonBridge"/>, while managing Unity Editor lifecycle hooks and persisted settings.
    /// </summary>
    [InitializeOnLoad]
    internal sealed class AvionicsBusHttpBridgeService : IAvionicsBusBridgeRuntime
    {
        private const string PrefPrefix = "VAU.V320NeoNext.AvionicsBusHttpBridge.";
        private const string PrefPort = PrefPrefix + "Port";
        private const string PrefSamplingPhase = PrefPrefix + "SamplingPhase";
        private const string PrefBufferCapacity = PrefPrefix + "BufferCapacity";
        private const string PrefAllowWrite = PrefPrefix + "AllowWrite";
        private const string PrefAutoResumeAfterReload = PrefPrefix + "AutoResumeAfterReload";
        private const string SessionWasRunning = PrefPrefix + "WasRunning";

        public const int DefaultPort = 18230;

        public static AvionicsBusHttpBridgeService Instance { get; } = new AvionicsBusHttpBridgeService();

        private readonly LocalHttpServer _server;
        private readonly AvionicsBusRingBuffer _buffer;
        private readonly AvionicsBusPlayerLoopSampler _sampler;
        private readonly AvionicsBusHttpEndpoints _endpoints;

        private int _port;
        private int _bufferCapacity;
        private volatile bool _allowWrite;
        private volatile bool _isPlaying;
        private AvionicsBusHttpSamplingPhase _samplingPhase;
        private bool _autoResumeAfterReload;
        private string _lastError = "";

        static AvionicsBusHttpBridgeService()
        {
            Instance.InitializeEditorHooks();
        }

        private AvionicsBusHttpBridgeService()
        {
            _port = EditorPrefs.GetInt(PrefPort, DefaultPort);
            _samplingPhase = (AvionicsBusHttpSamplingPhase)EditorPrefs.GetInt(
                PrefSamplingPhase,
                (int)AvionicsBusHttpSamplingPhase.FixedUpdate);
            _bufferCapacity = EditorPrefs.GetInt(PrefBufferCapacity, AvionicsBusRingBuffer.DefaultCapacity);
            _allowWrite = EditorPrefs.GetBool(PrefAllowWrite, false);
            _autoResumeAfterReload = EditorPrefs.GetBool(PrefAutoResumeAfterReload, true);

            _server = new LocalHttpServer();
            _buffer = new AvionicsBusRingBuffer(_bufferCapacity);
            _sampler = new AvionicsBusPlayerLoopSampler(_buffer)
            {
                SamplingPhase = _samplingPhase
            };
            _endpoints = new AvionicsBusHttpEndpoints(this);
            _endpoints.Register(_server);
        }

        public LocalHttpServer Server => _server;
        public AvionicsBusRingBuffer Buffer => _buffer;
        public AvionicsBusPlayerLoopSampler Sampler => _sampler;
        public bool IsPlaying => _isPlaying;
        public bool IsRunning => _server.IsRunning;
        public string BaseUrl => _server.BaseUrl;
        public string LastError => !string.IsNullOrEmpty(_lastError) ? _lastError : _server.LastError;

        public int Port
        {
            get => _port;
            set
            {
                int clamped = Math.Max(1024, Math.Min(65535, value));
                if (_port == clamped) return;
                _port = clamped;
                EditorPrefs.SetInt(PrefPort, _port);
            }
        }

        public AvionicsBusHttpSamplingPhase SamplingPhase
        {
            get => _samplingPhase;
            set
            {
                if (_samplingPhase == value) return;
                _samplingPhase = value;
                _sampler.SamplingPhase = value;
                EditorPrefs.SetInt(PrefSamplingPhase, (int)value);
            }
        }

        public int BufferCapacity
        {
            get => _bufferCapacity;
            set
            {
                int clamped = Math.Max(16, Math.Min(65536, value));
                if (_bufferCapacity == clamped) return;
                _bufferCapacity = clamped;
                _buffer.SetCapacity(clamped);
                EditorPrefs.SetInt(PrefBufferCapacity, clamped);
            }
        }

        public bool AllowWrite
        {
            get => _allowWrite;
            set
            {
                if (_allowWrite == value) return;
                _allowWrite = value;
                EditorPrefs.SetBool(PrefAllowWrite, value);
            }
        }

        public bool AutoResumeAfterReload
        {
            get => _autoResumeAfterReload;
            set
            {
                if (_autoResumeAfterReload == value) return;
                _autoResumeAfterReload = value;
                EditorPrefs.SetBool(PrefAutoResumeAfterReload, value);
            }
        }

        public bool Start(out string error)
        {
            error = null;
            _lastError = "";
            _isPlaying = Application.isPlaying;

            if (_server.IsRunning)
            {
                return true;
            }

            _sampler.SamplingPhase = _samplingPhase;
            _buffer.SetCapacity(_bufferCapacity);

            if (!_server.Start(_port, out error))
            {
                _lastError = error ?? "Failed to start HTTP server.";
                return false;
            }

            _sampler.Start();
            SessionState.SetBool(SessionWasRunning, true);
            return true;
        }

        public void Stop(bool clearSessionFlag = true)
        {
            _sampler.Stop();
            _server.Stop();

            if (clearSessionFlag)
            {
                SessionState.SetBool(SessionWasRunning, false);
            }
        }

        public void ClearSamples()
        {
            _sampler.ResetSamples();
        }

        private void InitializeEditorHooks()
        {
            _isPlaying = Application.isPlaying;

            AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
            EditorApplication.quitting += OnEditorQuitting;
            EditorApplication.playModeStateChanged += OnPlayModeStateChanged;

            if (_autoResumeAfterReload && SessionState.GetBool(SessionWasRunning, false))
            {
                EditorApplication.delayCall += () =>
                {
                    if (!_server.IsRunning && SessionState.GetBool(SessionWasRunning, false))
                    {
                        if (!Start(out string err))
                        {
                            Debug.LogWarning("[AvionicsBusHttpBridge] Failed to auto-resume after domain reload: " + err);
                        }
                    }
                };
            }
        }

        private void OnBeforeAssemblyReload()
        {
            bool wasRunning = _server.IsRunning;
            Stop(clearSessionFlag: false);
            SessionState.SetBool(SessionWasRunning, wasRunning && _autoResumeAfterReload);
        }

        private void OnEditorQuitting()
        {
            Stop(clearSessionFlag: true);
        }

        private void OnPlayModeStateChanged(PlayModeStateChange state)
        {
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                _isPlaying = true;
                _sampler.ResetSamples();
            }
            else if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.EnteredEditMode)
            {
                _isPlaying = false;
            }
        }
    }
}
