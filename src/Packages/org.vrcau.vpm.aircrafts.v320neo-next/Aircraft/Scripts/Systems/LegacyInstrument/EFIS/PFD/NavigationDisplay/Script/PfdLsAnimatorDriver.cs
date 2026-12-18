using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.EFIS.PFD.NavigationDisplay.Script
{
    /// <summary>
    /// 替代旧 <c>VirtualCNS.CDIAnimationDriver</c> 的 PFD LS (LOC / G/S) 动画驱动：
    /// 直接从 AvionicsBus 读取 MMR 1 的物理偏差角度与有效状态，再按量程映射到 Animator 参数。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class PfdLsAnimatorDriver : AbstractAvionicsBusClient
    {
        public Animator cdiAnimator;

        public string courseDeviationFloatParameter = "LOCDeviation";
        public string glideSlopeDeviationFloatParameter = "GSDeviation";
        public string localizerBoolParameter = "LOCCaptured";
        public string glideSlopeBoolParameter = "GSCaptured";

        [Tooltip("LOC 动画满偏对应角度（度）；真机 A320neo FCOM 为 1 dot = 0.8°，±2 dots 满偏 = ±1.6°")]
        public float locFullScaleDeg = 1.6f;

        [Tooltip("G/S 动画满偏对应角度（度）；真机 A320neo FCOM 为 1 dot = 0.4°，±2 dots 满偏 = ±0.8°")]
        public float gsFullScaleDeg = 0.8f;

        [Range(-1.0f, 1.0f)] public float cdOff;
        [Range(-1.0f, 1.0f)] public float gsOff;
        public float dampTime = 0.1f;

        private int _courseDeviationHash;
        private int _glideSlopeDeviationHash;
        private int _localizerBoolHash;
        private int _glideSlopeBoolHash;
        private bool _hasCourseDevParam;
        private bool _hasGsDevParam;
        private bool _hasLocBoolParam;
        private bool _hasGsBoolParam;
        private bool _isReady;

        protected override void _OnAvionicsBusStart()
        {
            _hasCourseDevParam = !string.IsNullOrEmpty(courseDeviationFloatParameter);
            _hasGsDevParam = !string.IsNullOrEmpty(glideSlopeDeviationFloatParameter);
            _hasLocBoolParam = !string.IsNullOrEmpty(localizerBoolParameter);
            _hasGsBoolParam = !string.IsNullOrEmpty(glideSlopeBoolParameter);

            if (_hasCourseDevParam) _courseDeviationHash = Animator.StringToHash(courseDeviationFloatParameter);
            if (_hasGsDevParam) _glideSlopeDeviationHash = Animator.StringToHash(glideSlopeDeviationFloatParameter);
            if (_hasLocBoolParam) _localizerBoolHash = Animator.StringToHash(localizerBoolParameter);
            if (_hasGsBoolParam) _glideSlopeBoolHash = Animator.StringToHash(glideSlopeBoolParameter);

            _isReady = true;
        }

        private void LateUpdate()
        {
            if (!_isReady || cdiAnimator == null) return;

            var dt = Time.deltaTime;
            var flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);

            var locValid = (flags & (byte)MmrStatusFlags.LocalizerValid) != 0;
            var gsValid = (flags & (byte)MmrStatusFlags.GlideSlopeValid) != 0;

            if (_hasLocBoolParam)
            {
                cdiAnimator.SetBool(_localizerBoolHash, locValid);
            }

            if (_hasCourseDevParam)
            {
                var locNorm = locValid && locFullScaleDeg > 1e-3f
                    ? Mathf.Clamp(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg) /
                                  locFullScaleDeg, -1.0f, 1.0f)
                    : cdOff;
                cdiAnimator.SetFloat(_courseDeviationHash, (locNorm + 1.0f) * 0.5f, dampTime, dt);
            }

            if (_hasGsBoolParam)
            {
                cdiAnimator.SetBool(_glideSlopeBoolHash, gsValid);
            }

            if (_hasGsDevParam)
            {
                var gsNorm = gsValid && gsFullScaleDeg > 1e-3f
                    ? Mathf.Clamp(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg) /
                                  gsFullScaleDeg, -1.0f, 1.0f)
                    : gsOff;
                cdiAnimator.SetFloat(_glideSlopeDeviationHash, (gsNorm + 1.0f) * 0.5f, dampTime, dt);
            }
        }
    }
}
