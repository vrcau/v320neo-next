using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem
{
    /// <summary>
    /// Camera → RenderTexture 仪表渲染调度器。
    /// <para>
    /// 执行顺序位于所有航电计算与驾驶舱交互脚本之后；在 <c>LateUpdate</c> 末尾通过单帧开关
    /// <c>instrumentCamera.enabled</c> 顺着 Unity 原生渲染管线自动完成 UGUI 网格重建与按需出图，
    /// 避免在 <c>LateUpdate</c> 中手动调用 <c>Camera.Render()</c> 拍到上一帧旧 UI 状态。
    /// </para>
    /// <para>
    /// 建议放在 SaccEntity 的 <c>Enable In Vehicle</c> 子树下，由启停生命周期直接接管进出座舱。
    /// </para>
    /// </summary>
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.DisplayRenderScheduler)]
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class DisplayRenderScheduler : UdonSharpBehaviour
    {
        [Header("Render Target")]
        public Camera instrumentCamera;

        [Header("Modern Displays")]
        public AbstractDisplayUnit[] displays;

        [Header("Legacy Bridge (逐屏替换为新版后逐项移除)")]
        [Tooltip("拖入仍在使用的旧仪表根物体；只要有任一处于激活状态，调度器会按 legacyMaxFps 定期放行相机渲染。全部替换完毕后清空即可进入纯按需模式。")]
        public GameObject[] legacyActiveMarkers;

        public float legacyMaxFps = 30f;

        private float[] _accumulators;
        private float[] _elapsedSinceTick;
        private float _legacyAccumulator;
        private bool _dirtyThisFrame;
        private bool _initialized;

        private void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            int count = displays != null ? displays.Length : 0;
            _accumulators = new float[count];
            _elapsedSinceTick = new float[count];

            for (int i = 0; i < count; i++)
            {
                AbstractDisplayUnit du = displays[i];
                if (du != null)
                {
                    du._BindScheduler(this);
                }
            }
        }

        private void OnEnable()
        {
            EnsureInit();

            int count = _accumulators.Length;
            for (int i = 0; i < count; i++)
            {
                _accumulators[i] = 0f;
                _elapsedSinceTick[i] = 0f;

                AbstractDisplayUnit du = displays[i];
                if (du != null)
                {
                    du._ForceRefresh();
                }
            }

            _legacyAccumulator = 0f;
            _dirtyThisFrame = true;
        }

        private void OnDisable()
        {
            _dirtyThisFrame = false;
            if (instrumentCamera != null)
            {
                instrumentCamera.enabled = false;
            }
        }

        /// <summary>标记本帧末尾需要渲染一次仪表相机。</summary>
        public void _MarkDirty()
        {
            _dirtyThisFrame = true;
        }

        /// <summary>通知所有新版仪表清空脏检查缓存，并在下一帧放行一次相机渲染。</summary>
        public void _ForceRenderNextFrame()
        {
            EnsureInit();

            int count = displays != null ? displays.Length : 0;
            for (int i = 0; i < count; i++)
            {
                AbstractDisplayUnit du = displays[i];
                if (du != null)
                {
                    du._ForceRefresh();
                }
            }

            _dirtyThisFrame = true;
        }

        private void LateUpdate()
        {
            EnsureInit();

            float dt = Time.deltaTime;
            if (dt < 0f) dt = 0f;

            // 1) 驱动新版仪表周期 Tick
            int count = displays != null ? displays.Length : 0;
            for (int i = 0; i < count; i++)
            {
                AbstractDisplayUnit du = displays[i];
                if (du == null || !du.gameObject.activeInHierarchy) continue;

                float fps = du.targetFps;
                if (fps <= 0f) continue;

                float interval = 1f / fps;
                _accumulators[i] += dt;
                _elapsedSinceTick[i] += dt;

                if (_accumulators[i] >= interval)
                {
                    _accumulators[i] -= interval;
                    if (_accumulators[i] >= interval) _accumulators[i] = 0f;

                    float elapsed = _elapsedSinceTick[i];
                    _elapsedSinceTick[i] = 0f;

                    if (du._TickDisplay(elapsed))
                    {
                        _dirtyThisFrame = true;
                    }
                }
            }

            // 2) Legacy 零侵入桥接：只要仍有旧仪表激活，按 legacyMaxFps 对齐节拍放行相机
            if (legacyMaxFps > 0f && HasActiveLegacyMarker())
            {
                float legacyInterval = 1f / legacyMaxFps;
                _legacyAccumulator += dt;
                if (_legacyAccumulator >= legacyInterval)
                {
                    _legacyAccumulator -= legacyInterval;
                    if (_legacyAccumulator >= legacyInterval) _legacyAccumulator = 0f;
                    _dirtyThisFrame = true;
                }
            }
            else
            {
                _legacyAccumulator = 0f;
            }

            // 3) 单帧门控仪表相机
            bool shouldRender = _dirtyThisFrame;
            if (instrumentCamera != null && instrumentCamera.enabled != shouldRender)
            {
                instrumentCamera.enabled = shouldRender;
            }
            _dirtyThisFrame = false;
        }

        private bool HasActiveLegacyMarker()
        {
            if (legacyActiveMarkers == null) return false;
            int count = legacyActiveMarkers.Length;
            for (int i = 0; i < count; i++)
            {
                GameObject marker = legacyActiveMarkers[i];
                if (marker != null && marker.activeInHierarchy)
                {
                    return true;
                }
            }
            return false;
        }
    }
}
