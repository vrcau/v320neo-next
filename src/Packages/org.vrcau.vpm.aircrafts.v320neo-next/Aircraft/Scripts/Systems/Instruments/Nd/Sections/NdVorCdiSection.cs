using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdVorCdiSection : UdonSharpBehaviour
    {
        public GameObject rootGo;
        public Transform coursePivot;
        public GameObject coursePointerGo;
        public GameObject cdiBarGo;
        public Transform cdiBarTransform;
        public GameObject cdiToGo;
        public GameObject cdiFromGo;

        private NdDataAdapter _data;
        private bool _initialized;

        private bool _lastRootActive;
        private bool _lastCourseActive;
        private bool _lastCdiActive;
        private bool _lastToActive;
        private bool _lastFromActive;
        private float _lastCourseRot;
        private float _lastCdiX;

        public void _Initialize(NdDataAdapter data)
        {
            _data = data;
            _initialized = true;
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastCourseRot = NdUiHelpers.InvalidFloat;
            _lastCdiX = NdUiHelpers.InvalidFloat;
        }

        public bool _Tick(bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            bool showRoot = active && _data.isRoseVor && _data.hdgValid;
            dirty |= NdUiHelpers.SetActiveIfChanged(rootGo, ref _lastRootActive, showRoot, force);
            if (!showRoot) return dirty;

            float rotScreenDeg;
            if (_data.vorDotsScreenDegOverride >= 0f)
            {
                rotScreenDeg = _data.vorDotsScreenDegOverride;
            }
            else
            {
                rotScreenDeg = NdUiHelpers.Wrap360(_data.vorCrsDeg - _data.hdgDeg);
            }
            dirty |= NdUiHelpers.SetRotIfChanged(coursePivot, ref _lastCourseRot, -rotScreenDeg, force);

            bool showCourse = _data.vorCrsValid;
            dirty |= NdUiHelpers.SetActiveIfChanged(coursePointerGo, ref _lastCourseActive, showCourse, force);

            bool hasToFrom = _data.vorTo || _data.vorFrom;
            bool showCdi = showCourse && _data.vorSignalValid && hasToFrom;
            dirty |= NdUiHelpers.SetActiveIfChanged(cdiBarGo, ref _lastCdiActive, showCdi, force);

            if (showCdi)
            {
                bool showTo = _data.vorTo;
                dirty |= NdUiHelpers.SetActiveIfChanged(cdiToGo, ref _lastToActive, showTo, force);
                dirty |= NdUiHelpers.SetActiveIfChanged(cdiFromGo, ref _lastFromActive, !showTo, force);

                float x = _data.vorCdiDotsClamped * NdUiHelpers.CdiDotSpacingPx;
                if (cdiBarTransform != null && (force || Mathf.Abs(x - _lastCdiX) > NdUiHelpers.DirtyEps))
                {
                    _lastCdiX = x;
                    NdUiHelpers.SetLocalX(cdiBarTransform, x);
                    dirty = true;
                }
            }

            return dirty;
        }
    }
}
