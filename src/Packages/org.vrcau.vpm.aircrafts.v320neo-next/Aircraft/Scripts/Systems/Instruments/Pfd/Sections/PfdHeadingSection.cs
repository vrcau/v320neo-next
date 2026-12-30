using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdHeadingSection : UdonSharpBehaviour
    {
        private const int HDG_COUNT = 360;
        private const float HDG_TAPE_HALF_W = 119.66f;

        public RawImage headingTapeRawImage;
        public GameObject hdgGroup;
        public Transform hdgBugCyan;
        public Transform hdgBugMagenta;
        public Transform hdgIlsDagger;
        public GameObject hdgLubber;
        public Transform hdgTrackDiamond;
        public TextMeshProUGUI hdgOverflowLeftText;
        public TextMeshProUGUI hdgOverflowRightText;

        private PfdDataAdapter _dataAdapter;
        private Material _headingTapeMaterial;
        private bool _initialized;

        private int _idParams0;

        private Color _colCyan;
        private Color _colMagenta;

        private string[] _hdg3Table;

        private Vector4 _lastHdgParams0;
        private bool _lastHdgGroup;
        private bool _lastHdgBugCyan;
        private bool _lastHdgBugMag;
        private float _lastHdgBugX;
        private bool _lastHdgIlsAct;
        private float _lastHdgIlsX;
        private bool _lastHdgLubber;
        private bool _lastHdgTrkAct;
        private float _lastHdgTrkX;
        private bool _lastHdgOvfLAct;
        private bool _lastHdgOvfRAct;
        private int _lastHdgOvfVal;

        public void _Initialize(PfdDataAdapter adapter, Material mat)
        {
            _dataAdapter = adapter;
            _headingTapeMaterial = mat;
            if (headingTapeRawImage != null && mat != null)
            {
                headingTapeRawImage.material = mat;
            }
            if (!_initialized)
            {
                _initialized = true;
                _idParams0 = VRCShader.PropertyToID("_Params0");
                _colCyan = new Color(0f, 1f, 1f, 1f);
                _colMagenta = new Color(201f / 255f, 117f / 255f, 201f / 255f, 1f);
                _hdg3Table = PfdUiHelpers.BuildPadded3Table(HDG_COUNT);
            }
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastHdgBugX = PfdUiHelpers.InvalidFloat;
            _lastHdgIlsX = PfdUiHelpers.InvalidFloat;
            _lastHdgTrkX = PfdUiHelpers.InvalidFloat;
            _lastHdgOvfVal = int.MinValue;
        }

        public bool _Tick(bool active, bool force)
        {
            if (_dataAdapter == null) return false;
            bool hdgValid = active && _dataAdapter.hdgValid;
            bool lsOn = active && _dataAdapter.lsActive;
            bool dirty = false;
            if (PfdUiHelpers.SetActiveIfChanged(hdgGroup, ref _lastHdgGroup, active, force)) dirty = true;

            float hdg = PfdUiHelpers.Wrap360(_dataAdapter.hdgDeg);
            Vector4 hp0 = new Vector4(PfdUiHelpers.Wrap01(hdg / 360f), PfdTextureMetrics.HdgVisibleSpanU, 0.042f, hdgValid ? 1f : 0f);
            if (_headingTapeMaterial != null && (force || (hp0 - _lastHdgParams0).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq))
            {
                _lastHdgParams0 = hp0;
                _headingTapeMaterial.SetVector(_idParams0, hp0);
                dirty = true;
            }

            if (PfdUiHelpers.SetActiveIfChanged(hdgLubber, ref _lastHdgLubber, hdgValid, force)) dirty = true;

            float tgt = _dataAdapter.targetHdgDeg;
            bool hasTgt = hdgValid && tgt >= 0f;
            float diff = hasTgt ? Mathf.DeltaAngle(hdg, tgt) : 0f;
            float bx = diff * PfdTextureMetrics.HdgPxPerDeg;
            bool onTape = hasTgt && Mathf.Abs(bx) <= HDG_TAPE_HALF_W;
            bool mag = _dataAdapter.targetHdgManaged;

            if (hdgBugCyan != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(hdgBugCyan.gameObject, ref _lastHdgBugCyan, onTape && !mag, force)) dirty = true;
                if (onTape && !mag && (force || Mathf.Abs(bx - _lastHdgBugX) > PfdUiHelpers.DirtyEps)) { _lastHdgBugX = bx; PfdUiHelpers.SetLocalX(hdgBugCyan, bx); dirty = true; }
            }
            if (hdgBugMagenta != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(hdgBugMagenta.gameObject, ref _lastHdgBugMag, onTape && mag, force)) dirty = true;
                if (onTape && mag && (force || Mathf.Abs(bx - _lastHdgBugX) > PfdUiHelpers.DirtyEps)) { _lastHdgBugX = bx; PfdUiHelpers.SetLocalX(hdgBugMagenta, bx); dirty = true; }
            }

            bool ovfL = hasTgt && bx < -HDG_TAPE_HALF_W;
            bool ovfR = hasTgt && bx > HDG_TAPE_HALF_W;
            if (hdgOverflowLeftText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(hdgOverflowLeftText.gameObject, ref _lastHdgOvfLAct, ovfL, force)) dirty = true;
                if (ovfL)
                {
                    int iv = ((Mathf.RoundToInt(tgt) % 360) + 360) % 360;
                    if (force || iv != _lastHdgOvfVal) { _lastHdgOvfVal = iv; hdgOverflowLeftText.text = _hdg3Table[iv]; hdgOverflowLeftText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }
            if (hdgOverflowRightText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(hdgOverflowRightText.gameObject, ref _lastHdgOvfRAct, ovfR, force)) dirty = true;
                if (ovfR)
                {
                    int iv = ((Mathf.RoundToInt(tgt) % 360) + 360) % 360;
                    if (force || iv != _lastHdgOvfVal) { _lastHdgOvfVal = iv; hdgOverflowRightText.text = _hdg3Table[iv]; hdgOverflowRightText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }

            if (hdgIlsDagger != null)
            {
                bool showIls = hdgValid && lsOn && _dataAdapter.ilsCrsDeg >= 0f;
                if (PfdUiHelpers.SetActiveIfChanged(hdgIlsDagger.gameObject, ref _lastHdgIlsAct, showIls, force)) dirty = true;
                if (showIls)
                {
                    float ix = Mathf.Clamp(Mathf.DeltaAngle(hdg, _dataAdapter.ilsCrsDeg) * PfdTextureMetrics.HdgPxPerDeg, -HDG_TAPE_HALF_W, HDG_TAPE_HALF_W);
                    if (force || Mathf.Abs(ix - _lastHdgIlsX) > PfdUiHelpers.DirtyEps) { _lastHdgIlsX = ix; PfdUiHelpers.SetLocalX(hdgIlsDagger, ix); dirty = true; }
                }
            }

            if (hdgTrackDiamond != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(hdgTrackDiamond.gameObject, ref _lastHdgTrkAct, hdgValid, force)) dirty = true;
                if (hdgValid)
                {
                    float tx = Mathf.Clamp(Mathf.DeltaAngle(hdg, _dataAdapter.trkDeg) * PfdTextureMetrics.HdgPxPerDeg, -HDG_TAPE_HALF_W, HDG_TAPE_HALF_W);
                    if (force || Mathf.Abs(tx - _lastHdgTrkX) > PfdUiHelpers.DirtyEps) { _lastHdgTrkX = tx; PfdUiHelpers.SetLocalX(hdgTrackDiamond, tx); dirty = true; }
                }
            }

            return dirty;
        }
    }
}
