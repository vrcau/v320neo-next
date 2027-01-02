using UdonSharp;
using UnityEngine;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdLsSection : UdonSharpBehaviour
    {
        [Header("LOC Scale (Rotates with CRS - HDG; hidden in HDG FAIL)")]
        public GameObject locRootGo;
        public Transform coursePivot;
        public GameObject locDotsGo;
        public GameObject coursePointerGo;
        public GameObject locBarGo;
        public Transform locBarTransform;

        [Header("G/S Scale (Right edge; persists in HDG FAIL)")]
        public GameObject gsRootGo;
        public GameObject gsDotsGo;
        public GameObject gsRefBarGo;
        public GameObject gsDiamondFullGo;
        public Transform gsDiamondFullTransform;
        public GameObject gsDiamondHalfGo;
        public Transform gsDiamondHalfTransform;

        private NdDataAdapter _data;
        private bool _initialized;

        private bool _lastLocRoot;
        private bool _lastLocDots;
        private bool _lastCourse;
        private bool _lastLocBar;
        private float _lastCourseRot;
        private float _lastLocBarX;

        private bool _lastGsRoot;
        private bool _lastGsDots;
        private bool _lastGsRef;
        private bool _lastGsFull;
        private bool _lastGsHalf;
        private float _lastGsFullY;
        private float _lastGsHalfY;
        private float _lastGsHalfScaleY;

        public void _Initialize(NdDataAdapter data)
        {
            _data = data;
            _initialized = true;
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastCourseRot = NdUiHelpers.InvalidFloat;
            _lastLocBarX = NdUiHelpers.InvalidFloat;
            _lastGsFullY = NdUiHelpers.InvalidFloat;
            _lastGsHalfY = NdUiHelpers.InvalidFloat;
            _lastGsHalfScaleY = NdUiHelpers.InvalidFloat;
        }

        public bool _Tick(bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            bool isLs = active && _data.isRoseLs;
            bool hdgValid = isLs && _data.hdgValid;

            // --- LOC (hidden in HDG FAIL) ---
            dirty |= NdUiHelpers.SetActiveIfChanged(locRootGo, ref _lastLocRoot, hdgValid, force);
            if (hdgValid)
            {
                float rotScreenDeg = NdUiHelpers.Wrap360(_data.ilsCrsDeg - _data.hdgDeg);
                dirty |= NdUiHelpers.SetRotIfChanged(coursePivot, ref _lastCourseRot, -rotScreenDeg, force);

                bool showCourse = _data.ilsCrsValid;
                dirty |= NdUiHelpers.SetActiveIfChanged(coursePointerGo, ref _lastCourse, showCourse, force);

                bool flashOn = _data.ilsLocExcessFlashOn;
                dirty |= NdUiHelpers.SetActiveIfChanged(locDotsGo, ref _lastLocDots, flashOn, force);

                bool showLocBar = showCourse && _data.ilsLocValid && !_data.ilsBackCourse && !_data.locFlagVisible && flashOn;
                dirty |= NdUiHelpers.SetActiveIfChanged(locBarGo, ref _lastLocBar, showLocBar, force);
                if (showLocBar && locBarTransform != null)
                {
                    float x = _data.ilsLocDotsClamped * NdUiHelpers.LsLocDotSpacingPx;
                    if (force || Mathf.Abs(x - _lastLocBarX) > NdUiHelpers.DirtyEps)
                    {
                        _lastLocBarX = x;
                        NdUiHelpers.SetLocalX(locBarTransform, x);
                        dirty = true;
                    }
                }
            }

            // --- G/S (persists during HDG FAIL) ---
            dirty |= NdUiHelpers.SetActiveIfChanged(gsRootGo, ref _lastGsRoot, isLs, force);
            if (isLs)
            {
                bool gsFlashOn = _data.ilsGsExcessFlashOn;
                bool gsFlag = _data.gsFlagVisible;

                dirty |= NdUiHelpers.SetActiveIfChanged(gsDotsGo, ref _lastGsDots, gsFlashOn, force);
                // Hide yellow center reference bar while G/S red flag is visible or during excess-dev off phase
                bool showRef = !gsFlag && gsFlashOn;
                dirty |= NdUiHelpers.SetActiveIfChanged(gsRefBarGo, ref _lastGsRef, showRef, force);

                bool showDiamond = _data.ilsGsValid && !_data.ilsBackCourse && !gsFlag && gsFlashOn;
                if (!showDiamond)
                {
                    dirty |= NdUiHelpers.SetActiveIfChanged(gsDiamondFullGo, ref _lastGsFull, false, force);
                    dirty |= NdUiHelpers.SetActiveIfChanged(gsDiamondHalfGo, ref _lastGsHalf, false, force);
                }
                else
                {
                    float dots = _data.ilsGsDotsClamped;
                    bool isHalf = Mathf.Abs(dots) >= NdUiHelpers.LsMaxDots - 0.001f;
                    dirty |= NdUiHelpers.SetActiveIfChanged(gsDiamondFullGo, ref _lastGsFull, !isHalf, force);
                    dirty |= NdUiHelpers.SetActiveIfChanged(gsDiamondHalfGo, ref _lastGsHalf, isHalf, force);

                    if (!isHalf && gsDiamondFullTransform != null)
                    {
                        // Fly-Up positive = higher y in Unity Y-up coords
                        float y = dots * NdUiHelpers.LsGsDotSpacingPx;
                        if (force || Mathf.Abs(y - _lastGsFullY) > NdUiHelpers.DirtyEps)
                        {
                            _lastGsFullY = y;
                            Vector3 lp = gsDiamondFullTransform.localPosition;
                            gsDiamondFullTransform.localPosition = new Vector3(lp.x, y, lp.z);
                            dirty = true;
                        }
                    }
                    else if (isHalf && gsDiamondHalfTransform != null)
                    {
                        // Top peg (^ at y = +85.33 + 5.25), bottom peg (v at y = -85.33 - 5.25)
                        // Native sprite sym_nd_ls_gs_diamond_half points UP (^).
                        bool isTop = dots > 0f;
                        float y = isTop ? (85.33f + 5.25f) : (-85.33f - 5.25f);
                        float scaleY = isTop ? 1f : -1f;
                        if (force || Mathf.Abs(y - _lastGsHalfY) > NdUiHelpers.DirtyEps)
                        {
                            _lastGsHalfY = y;
                            Vector3 lp = gsDiamondHalfTransform.localPosition;
                            gsDiamondHalfTransform.localPosition = new Vector3(lp.x, y, lp.z);
                            dirty = true;
                        }
                        if (force || Mathf.Abs(scaleY - _lastGsHalfScaleY) > NdUiHelpers.DirtyEps)
                        {
                            _lastGsHalfScaleY = scaleY;
                            Vector3 ls = gsDiamondHalfTransform.localScale;
                            gsDiamondHalfTransform.localScale = new Vector3(ls.x, scaleY, ls.z);
                            dirty = true;
                        }
                    }
                }
            }

            return dirty;
        }
    }
}
