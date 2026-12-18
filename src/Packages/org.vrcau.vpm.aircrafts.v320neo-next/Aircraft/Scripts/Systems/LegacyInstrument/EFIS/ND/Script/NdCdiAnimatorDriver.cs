using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.EFIS.ND.Script
{
    /// <summary>
    /// 替代旧 <c>VirtualCNS.CDIAnimationDriver</c> 的 ND ILS / VOR CDI 动画驱动：
    /// 自动跟随本侧 EFIS ND 页面切换数据源（ILS/ARC 读 MMR 1；VOR 页读 VOR 1 或右座 VOR 2）。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class NdCdiAnimatorDriver : AbstractAvionicsBusClient
    {
        public bool useRightEfis;
        public Animator cdiAnimator;

        public string courseFloatParameter = "LOCHDGNormalize";
        public string courseDeviationFloatParameter = "LOCDeviation";
        public string glideSlopeDeviationFloatParameter = "GSDeviation";
        public string toFromFloatParameter = "ToFrom";
        public string localizerBoolParameter = "LOCCaptured";
        public string glideSlopeBoolParameter = "GSCaptured";

        [Tooltip("ND ROSE ILS LOC 满偏角度（度）；真机 A320neo 为 1 dot = 0.8°，±2 dots = ±1.6°")]
        public float locFullScaleDeg = 1.6f;

        [Tooltip("ND ROSE ILS G/S 满偏角度（度）；真机 A320neo 为 1 dot = 0.4°，±2 dots = ±0.8°")]
        public float gsFullScaleDeg = 0.8f;

        [Tooltip("ND ROSE VOR 满偏角度（度）；真机 A320neo 为 1 dot = 5.0°，±2 dots = ±10.0°")]
        public float vorFullScaleDeg = 10.0f;

        [Range(-1.0f, 1.0f)] public float cdOff;
        [Range(-1.0f, 1.0f)] public float gsOff;
        public float dampTime = 0.1f;

        private AvionicsBusByteDataIds _ndPageId;
        private AvionicsBusByteDataIds _vorStatusFlagsId;
        private AvionicsBusIntDataIds _vorCourseId;
        private AvionicsBusFloatDataIds _vorCourseDevId;

        private int _courseHash;
        private int _courseDevHash;
        private int _gsDevHash;
        private int _toFromHash;
        private int _locBoolHash;
        private int _gsBoolHash;

        private bool _hasCourseParam;
        private bool _hasCourseDevParam;
        private bool _hasGsDevParam;
        private bool _hasToFromParam;
        private bool _hasLocBoolParam;
        private bool _hasGsBoolParam;
        private bool _isReady;

        protected override void _OnAvionicsBusStart()
        {
            if (useRightEfis)
            {
                _ndPageId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayPage;
                _vorStatusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_StatusFlags;
                _vorCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveCourseDeg;
                _vorCourseDevId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_CourseDeviationDeg;
            }
            else
            {
                _ndPageId = AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayPage;
                _vorStatusFlagsId = AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_StatusFlags;
                _vorCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveCourseDeg;
                _vorCourseDevId = AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_CourseDeviationDeg;
            }

            _hasCourseParam = !string.IsNullOrEmpty(courseFloatParameter);
            _hasCourseDevParam = !string.IsNullOrEmpty(courseDeviationFloatParameter);
            _hasGsDevParam = !string.IsNullOrEmpty(glideSlopeDeviationFloatParameter);
            _hasToFromParam = !string.IsNullOrEmpty(toFromFloatParameter);
            _hasLocBoolParam = !string.IsNullOrEmpty(localizerBoolParameter);
            _hasGsBoolParam = !string.IsNullOrEmpty(glideSlopeBoolParameter);

            if (_hasCourseParam) _courseHash = Animator.StringToHash(courseFloatParameter);
            if (_hasCourseDevParam) _courseDevHash = Animator.StringToHash(courseDeviationFloatParameter);
            if (_hasGsDevParam) _gsDevHash = Animator.StringToHash(glideSlopeDeviationFloatParameter);
            if (_hasToFromParam) _toFromHash = Animator.StringToHash(toFromFloatParameter);
            if (_hasLocBoolParam) _locBoolHash = Animator.StringToHash(localizerBoolParameter);
            if (_hasGsBoolParam) _gsBoolHash = Animator.StringToHash(glideSlopeBoolParameter);

            _isReady = true;
        }

        private void LateUpdate()
        {
            if (!_isReady || cdiAnimator == null) return;

            var dt = Time.deltaTime;
            var page = (NavigationDisplayPage)Convert.ToInt32(_ReadByte(_ndPageId));

            if (page == NavigationDisplayPage.Vor)
            {
                _UpdateVorMode(dt);
            }
            else
            {
                _UpdateIlsMode(dt);
            }
        }

        private void _UpdateVorMode(float dt)
        {
            var flags = _ReadByte(_vorStatusFlagsId);
            var signalValid = (flags & (byte)VorStatusFlags.SignalValid) != 0;
            var isTo = (flags & (byte)VorStatusFlags.To) != 0;
            var isFrom = (flags & (byte)VorStatusFlags.From) != 0;

            if (_hasCourseParam)
            {
                var course = _ReadInt(_vorCourseId);
                cdiAnimator.SetFloat(_courseHash, course / 360.0f);
            }

            if (_hasToFromParam)
            {
                var toFromVal = 0.5f;
                if (signalValid)
                {
                    if (isTo) toFromVal = 1.0f;
                    else if (isFrom) toFromVal = 0.0f;
                }

                cdiAnimator.SetFloat(_toFromHash, toFromVal, dampTime, dt);
            }

            if (_hasLocBoolParam)
            {
                cdiAnimator.SetBool(_locBoolHash, signalValid && (isTo || isFrom));
            }

            if (_hasCourseDevParam)
            {
                var devNorm = signalValid && (isTo || isFrom) && vorFullScaleDeg > 1e-3f
                    ? Mathf.Clamp(_ReadFloat(_vorCourseDevId) / vorFullScaleDeg, -1.0f, 1.0f)
                    : cdOff;
                cdiAnimator.SetFloat(_courseDevHash, (devNorm + 1.0f) * 0.5f, dampTime, dt);
            }

            if (_hasGsBoolParam)
            {
                cdiAnimator.SetBool(_gsBoolHash, false);
            }

            if (_hasGsDevParam)
            {
                cdiAnimator.SetFloat(_gsDevHash, (gsOff + 1.0f) * 0.5f, dampTime, dt);
            }
        }

        private void _UpdateIlsMode(float dt)
        {
            var flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            var locValid = (flags & (byte)MmrStatusFlags.LocalizerValid) != 0;
            var gsValid = (flags & (byte)MmrStatusFlags.GlideSlopeValid) != 0;

            if (_hasCourseParam)
            {
                var course = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveCourseDeg);
                cdiAnimator.SetFloat(_courseHash, course / 360.0f);
            }

            if (_hasToFromParam)
            {
                cdiAnimator.SetFloat(_toFromHash, locValid ? 1.0f : 0.5f, dampTime, dt);
            }

            if (_hasLocBoolParam)
            {
                cdiAnimator.SetBool(_locBoolHash, locValid);
            }

            if (_hasCourseDevParam)
            {
                var locNorm = locValid && locFullScaleDeg > 1e-3f
                    ? Mathf.Clamp(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg) /
                                  locFullScaleDeg, -1.0f, 1.0f)
                    : cdOff;
                cdiAnimator.SetFloat(_courseDevHash, (locNorm + 1.0f) * 0.5f, dampTime, dt);
            }

            if (_hasGsBoolParam)
            {
                cdiAnimator.SetBool(_gsBoolHash, gsValid);
            }

            if (_hasGsDevParam)
            {
                var gsNorm = gsValid && gsFullScaleDeg > 1e-3f
                    ? Mathf.Clamp(_ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg) /
                                  gsFullScaleDeg, -1.0f, 1.0f)
                    : gsOff;
                cdiAnimator.SetFloat(_gsDevHash, (gsNorm + 1.0f) * 0.5f, dampTime, dt);
            }
        }
    }
}
