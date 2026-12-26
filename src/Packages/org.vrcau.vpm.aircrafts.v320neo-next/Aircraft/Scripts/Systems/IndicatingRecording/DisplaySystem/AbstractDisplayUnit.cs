using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;

namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem
{
    /// <summary>
    /// 新版飞行仪表（PFD / ND / ECAM / ISIS 等）的统一基类。
    /// <para>
    /// 子类不再需要独立的 Update/LateUpdate；由 <see cref="DisplayRenderScheduler"/>
    /// 按 <see cref="targetFps"/> 节拍统一调用 <see cref="_TickDisplay"/>。
    /// 若子类在 AvionicsBus 事件回调中更新了 UI，请调用 <see cref="_NotifyDirty"/>
    /// 以在当前帧末尾立即放行相机渲染。
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public abstract class AbstractDisplayUnit : AbstractAvionicsBusClient
    {
        /// <summary>由 <see cref="DisplayRenderScheduler"/> 自动注入，无需手动绑定。</summary>
        [HideInInspector] public DisplayRenderScheduler _scheduler;

        [Tooltip("目标周期刷新率 (Hz)。设为 <= 0 表示纯事件驱动，不进行周期轮询。")]
        public float targetFps = 30f;

        /// <summary>Bus 引用是否已完成注入。</summary>
        protected bool _IsBusReady => _avionicsBus != null;

        /// <summary>由 <see cref="DisplayRenderScheduler"/> 在初始化时调用以建立反向引用。</summary>
        public void _BindScheduler(DisplayRenderScheduler scheduler)
        {
            _scheduler = scheduler;
        }

        /// <summary>
        /// 由调度器按 <see cref="targetFps"/> 节拍调用。
        /// </summary>
        /// <param name="elapsed">距该屏上次 Tick 实际经过的秒数，可用于阻尼或计时。</param>
        /// <returns>若本拍修改了任何可视状态（材质、Transform、文本、显隐）需要渲染 RT 则返回 true。</returns>
        public virtual bool _TickDisplay(float elapsed)
        {
            return false;
        }

        /// <summary>
        /// 当调度器重新启用（如 SaccEntity Enable In Vehicle 激活）或请求强制重绘时调用。
        /// 子类应在此处清空脏检查缓存，确保下一拍全量刷新。
        /// </summary>
        public virtual void _ForceRefresh() { }

        /// <summary>
        /// 供子类在 AvionicsBus 低频事件回调中调用，通知调度器在本帧末尾放行一次相机渲染。
        /// </summary>
        protected void _NotifyDirty()
        {
            if (_scheduler != null)
            {
                _scheduler._MarkDirty();
            }
        }
    }
}
