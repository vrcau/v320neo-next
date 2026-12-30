using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdSpeedSection : UdonSharpBehaviour
    {
        private const int SPD_MAX_INT = 540;
        private const int MACH_MIN_H = 45;
        private const int MACH_MAX_H = 99;
        private const float MACH_SHOW = 0.50f;
        private const float MACH_HIDE = 0.45f;
        private const float TREND_SHOW_KT = 2.0f;
        private const float TREND_HIDE_KT = 1.0f;
        private const float SPD_TAPE_HALF_H = 137.66f;

        public RawImage speedTapeRawImage;
        public GameObject spdGroup;
        public Transform spdTargetBugCyan;
        public Transform spdTargetBugMagenta;
        public GameObject spdTrendGroup;
        public RectTransform spdTrendLine;
        public Transform spdTrendHead;
        public Transform spdV1Marker;
        public TextMeshProUGUI spdV1OverflowText;
        public Transform spdVrMarker;
        public Transform spdGreenDotMarker;
        public Transform spdVfeNextMarker;
        public Transform spdFMarker;
        public Transform spdSMarker;
        public TextMeshProUGUI spdOverflowTopText;
        public TextMeshProUGUI spdOverflowBotText;
        public TextMeshProUGUI machText;

        private PfdDataAdapter _dataAdapter;
        private Material _speedTapeMaterial;
        private bool _initialized;

        private int _idParams0;
        private int _idParams1;
        private int _idBandParams0;
        private int _idBandParams1;
        private int _idBandFlags;

        private Color _colCyan;
        private Color _colMagenta;

        private string[] _spd3Table;
        private string[] _machTable;

        private bool _machVisible;
        private bool _trendVisible;

        private Vector4 _lastSpdParams0;
        private Vector4 _lastSpdParams1;
        private Vector4 _lastSpdBand0;
        private Vector4 _lastSpdBand1;
        private Vector4 _lastSpdBandFlags;

        private bool _lastSpdGroup;
        private bool _lastSpdTrend;
        private float _lastSpdTrendPx;
        private bool _lastSpdTopActive;
        private bool _lastSpdBotActive;
        private int _lastSpdTopVal;
        private int _lastSpdBotVal;
        private bool _lastSpdBugCyan;
        private bool _lastSpdBugMag;
        private float _lastSpdBugY;
        private bool _lastMachActive;
        private int _lastMachIdx;
        private float _lastV1Y;
        private float _lastVrY;
        private float _lastGdY;
        private float _lastVfeY;
        private float _lastFY;
        private float _lastSY;
        private bool _lastV1Act;
        private bool _lastVrAct;
        private bool _lastV1OvfAct;
        private int _lastV1OvfVal;
        private bool _lastGdAct;
        private bool _lastVfeAct;
        private bool _lastFAct;
        private bool _lastSAct;

        public void _Initialize(PfdDataAdapter adapter, Material mat)
        {
            _dataAdapter = adapter;
            _speedTapeMaterial = mat;
            if (speedTapeRawImage != null && mat != null)
            {
                speedTapeRawImage.material = mat;
            }
            if (!_initialized)
            {
                _initialized = true;
                _idParams0 = VRCShader.PropertyToID("_Params0");
                _idParams1 = VRCShader.PropertyToID("_Params1");
                _idBandParams0 = VRCShader.PropertyToID("_BandParams0");
                _idBandParams1 = VRCShader.PropertyToID("_BandParams1");
                _idBandFlags = VRCShader.PropertyToID("_BandFlags");
                _colCyan = new Color(0f, 1f, 1f, 1f);
                _colMagenta = new Color(201f / 255f, 117f / 255f, 201f / 255f, 1f);
                _spd3Table = PfdUiHelpers.BuildPadded3Table(SPD_MAX_INT + 1);
                _machTable = PfdUiHelpers.BuildMachTable(MACH_MIN_H, MACH_MAX_H);
            }
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastSpdBand0 = Vector4.zero;
            _lastSpdBand1 = Vector4.zero;
            _lastV1OvfVal = int.MinValue;
            _lastSpdTrendPx = PfdUiHelpers.InvalidFloat;
            _lastSpdBugY = PfdUiHelpers.InvalidFloat;
            _lastV1Y = PfdUiHelpers.InvalidFloat;
            _lastVrY = PfdUiHelpers.InvalidFloat;
            _lastGdY = PfdUiHelpers.InvalidFloat;
            _lastVfeY = PfdUiHelpers.InvalidFloat;
            _lastFY = PfdUiHelpers.InvalidFloat;
            _lastSY = PfdUiHelpers.InvalidFloat;
            _lastSpdTopVal = int.MinValue;
            _lastSpdBotVal = int.MinValue;
            _lastMachIdx = int.MinValue;
        }

        public bool _Tick(bool active, bool force)
        {
            if (_dataAdapter == null) return false;
            bool spdValid = active && _dataAdapter.spdValid;
            bool dirty = false;
            if (PfdUiHelpers.SetActiveIfChanged(spdGroup, ref _lastSpdGroup, active, force)) dirty = true;

            float ias = Mathf.Max(PfdTextureMetrics.SpdMinKt, _dataAdapter.iasKt);
            float clampedIas = Mathf.Clamp(ias, PfdTextureMetrics.SpdMinKt, PfdTextureMetrics.SpdMaxKt);
            float centerV = PfdTextureMetrics.SpdUvAtMin + (clampedIas - PfdTextureMetrics.SpdMinKt) * PfdTextureMetrics.SpdUvPerKt;
            float uvAtMax = PfdTextureMetrics.SpdUvAtMin + (PfdTextureMetrics.SpdMaxKt - PfdTextureMetrics.SpdMinKt) * PfdTextureMetrics.SpdUvPerKt;
            float uMin = (PfdTextureMetrics.SpdTexWidth - (float)PfdTextureMetrics.SpdVisibleWidthPx) / PfdTextureMetrics.SpdTexWidth;
            float halfTexU = 0.5f / PfdTextureMetrics.SpdTexWidth;

            Vector4 sp0 = new Vector4(centerV, PfdTextureMetrics.SpdVisibleSpanUv, PfdTextureMetrics.SpdUvAtMin, uvAtMax);
            Vector4 sp1 = new Vector4(uMin, 1.0f, halfTexU, spdValid ? 0f : 1f);
            Vector4 sb0 = new Vector4(clampedIas, PfdUiHelpers.SanitizeFinite(_dataAdapter.vmaxKt), PfdUiHelpers.SanitizeFinite(_dataAdapter.vlsKt), PfdUiHelpers.SanitizeFinite(_dataAdapter.vAlphaProtKt));
            Vector4 sb1 = new Vector4(PfdUiHelpers.SanitizeFinite(_dataAdapter.vAlphaMaxKt), PfdUiHelpers.SanitizeFinite(_dataAdapter.vswKt), PfdTextureMetrics.SpdMinKt, PfdTextureMetrics.SpdUvPerKt);
            Vector4 sbf = new Vector4(spdValid ? 1f : 0f, _dataAdapter.onGround ? 1f : 0f, _dataAdapter.isAltLaw ? 1f : 0f, 9.0f);

            if (_speedTapeMaterial != null)
            {
                if (force || (sp0 - _lastSpdParams0).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastSpdParams0 = sp0; _speedTapeMaterial.SetVector(_idParams0, sp0); dirty = true; }
                if (force || (sp1 - _lastSpdParams1).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastSpdParams1 = sp1; _speedTapeMaterial.SetVector(_idParams1, sp1); dirty = true; }
                if (force || (sb0 - _lastSpdBand0).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastSpdBand0 = sb0; _speedTapeMaterial.SetVector(_idBandParams0, sb0); dirty = true; }
                if (force || (sb1 - _lastSpdBand1).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastSpdBand1 = sb1; _speedTapeMaterial.SetVector(_idBandParams1, sb1); dirty = true; }
                if (force || (sbf - _lastSpdBandFlags).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastSpdBandFlags = sbf; _speedTapeMaterial.SetVector(_idBandFlags, sbf); dirty = true; }
            }

            float pxPerKt = PfdTextureMetrics.SpdUvPerKt * PfdTextureMetrics.SpdTexHeight;

            float absTrend = Mathf.Abs(_dataAdapter.spdTrendKt);
            if (absTrend > TREND_SHOW_KT) _trendVisible = true;
            else if (absTrend < TREND_HIDE_KT) _trendVisible = false;
            bool showTrend = spdValid && _trendVisible;
            if (PfdUiHelpers.SetActiveIfChanged(spdTrendGroup, ref _lastSpdTrend, showTrend, force)) dirty = true;
            if (showTrend && spdTrendLine != null)
            {
                float trendPx = Mathf.Clamp(_dataAdapter.spdTrendKt * pxPerKt, -SPD_TAPE_HALF_H, SPD_TAPE_HALF_H);
                if (force || Mathf.Abs(trendPx - _lastSpdTrendPx) > PfdUiHelpers.DirtyEps)
                {
                    _lastSpdTrendPx = trendPx;
                    float h = Mathf.Abs(trendPx);
                    spdTrendLine.sizeDelta = new Vector2(2f, h);
                    spdTrendLine.localPosition = new Vector3(0f, trendPx * 0.5f, 0f);
                    if (spdTrendHead != null)
                    {
                        spdTrendHead.localPosition = new Vector3(0f, trendPx, 0f);
                        spdTrendHead.localRotation = Quaternion.Euler(0f, 0f, trendPx >= 0f ? 0f : 180f);
                    }
                    dirty = true;
                }
            }

            float tgt = _dataAdapter.targetSpdKt;
            bool hasTgt = spdValid && tgt >= PfdTextureMetrics.SpdMinKt;
            float tgtY = (tgt - clampedIas) * pxPerKt;
            bool onTape = hasTgt && Mathf.Abs(tgtY) <= SPD_TAPE_HALF_H;
            bool mag = _dataAdapter.targetSpdManaged;

            if (spdTargetBugCyan != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(spdTargetBugCyan.gameObject, ref _lastSpdBugCyan, onTape && !mag, force)) dirty = true;
                if (onTape && !mag && (force || Mathf.Abs(tgtY - _lastSpdBugY) > PfdUiHelpers.DirtyEps))
                {
                    _lastSpdBugY = tgtY;
                    Vector3 lp = spdTargetBugCyan.localPosition;
                    spdTargetBugCyan.localPosition = new Vector3(lp.x, tgtY, lp.z);
                    dirty = true;
                }
            }
            if (spdTargetBugMagenta != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(spdTargetBugMagenta.gameObject, ref _lastSpdBugMag, onTape && mag, force)) dirty = true;
                if (onTape && mag && (force || Mathf.Abs(tgtY - _lastSpdBugY) > PfdUiHelpers.DirtyEps))
                {
                    _lastSpdBugY = tgtY;
                    Vector3 lp = spdTargetBugMagenta.localPosition;
                    spdTargetBugMagenta.localPosition = new Vector3(lp.x, tgtY, lp.z);
                    dirty = true;
                }
            }

            bool ovfTop = hasTgt && tgtY > SPD_TAPE_HALF_H;
            bool ovfBot = hasTgt && tgtY < -SPD_TAPE_HALF_H;
            if (spdOverflowTopText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(spdOverflowTopText.gameObject, ref _lastSpdTopActive, ovfTop, force)) dirty = true;
                if (ovfTop)
                {
                    int iv = Mathf.Clamp(Mathf.RoundToInt(tgt), 0, SPD_MAX_INT);
                    if (force || iv != _lastSpdTopVal) { _lastSpdTopVal = iv; spdOverflowTopText.text = _spd3Table[iv]; spdOverflowTopText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }
            if (spdOverflowBotText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(spdOverflowBotText.gameObject, ref _lastSpdBotActive, ovfBot, force)) dirty = true;
                if (ovfBot)
                {
                    int iv = Mathf.Clamp(Mathf.RoundToInt(tgt), 0, SPD_MAX_INT);
                    if (force || iv != _lastSpdBotVal) { _lastSpdBotVal = iv; spdOverflowBotText.text = _spd3Table[iv]; spdOverflowBotText.color = mag ? _colMagenta : _colCyan; dirty = true; }
                }
            }

            float v1Kt = _dataAdapter.v1Kt;
            bool v1Ovf = spdValid && v1Kt > 0f && (v1Kt - clampedIas) * pxPerKt > SPD_TAPE_HALF_H - 12f;
            if (spdV1OverflowText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(spdV1OverflowText.gameObject, ref _lastV1OvfAct, v1Ovf, force)) dirty = true;
                if (v1Ovf)
                {
                    int iv = Mathf.Clamp(Mathf.RoundToInt(v1Kt), 0, SPD_MAX_INT);
                    if (force || iv != _lastV1OvfVal) { _lastV1OvfVal = iv; spdV1OverflowText.text = _spd3Table[iv]; dirty = true; }
                }
            }

            dirty |= UpdateSpdMarker(spdV1Marker, v1Kt, clampedIas, pxPerKt, spdValid && !v1Ovf, ref _lastV1Act, ref _lastV1Y, force);
            dirty |= UpdateSpdMarker(spdVrMarker, _dataAdapter.vrKt, clampedIas, pxPerKt, spdValid, ref _lastVrAct, ref _lastVrY, force);
            dirty |= UpdateSpdMarker(spdGreenDotMarker, _dataAdapter.greenDotKt, clampedIas, pxPerKt, spdValid && !_dataAdapter.onGround, ref _lastGdAct, ref _lastGdY, force);
            dirty |= UpdateSpdMarker(spdVfeNextMarker, _dataAdapter.vfeNextKt, clampedIas, pxPerKt, spdValid && !_dataAdapter.onGround, ref _lastVfeAct, ref _lastVfeY, force);
            dirty |= UpdateSpdMarker(spdFMarker, _dataAdapter.fSpdKt, clampedIas, pxPerKt, spdValid && !_dataAdapter.onGround, ref _lastFAct, ref _lastFY, force);
            dirty |= UpdateSpdMarker(spdSMarker, _dataAdapter.sSpdKt, clampedIas, pxPerKt, spdValid && !_dataAdapter.onGround, ref _lastSAct, ref _lastSY, force);

            float mach = _dataAdapter.mach;
            if (mach > MACH_SHOW) _machVisible = true;
            else if (mach < MACH_HIDE) _machVisible = false;
            bool showMach = spdValid && _machVisible;
            if (machText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(machText.gameObject, ref _lastMachActive, showMach, force)) dirty = true;
                if (showMach)
                {
                    int idx = Mathf.Clamp(Mathf.RoundToInt(mach * 100f), MACH_MIN_H, MACH_MAX_H) - MACH_MIN_H;
                    if (force || idx != _lastMachIdx) { _lastMachIdx = idx; machText.text = _machTable[idx]; dirty = true; }
                }
            }

            return dirty;
        }

        private bool UpdateSpdMarker(Transform tf, float kt, float ias, float pxPerKt, bool allow, ref bool lastAct, ref float lastY, bool force)
        {
            if (tf == null) return false;
            float y = (kt - ias) * pxPerKt;
            bool show = allow && kt > PfdTextureMetrics.SpdMinKt && Mathf.Abs(y) <= SPD_TAPE_HALF_H;
            bool dirty = PfdUiHelpers.SetActiveIfChanged(tf.gameObject, ref lastAct, show, force);
            if (show && (force || Mathf.Abs(y - lastY) > PfdUiHelpers.DirtyEps))
            {
                lastY = y;
                Vector3 lp = tf.localPosition;
                tf.localPosition = new Vector3(lp.x, y, lp.z);
                dirty = true;
            }
            return dirty;
        }
    }
}
