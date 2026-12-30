using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdVsiSection : UdonSharpBehaviour
    {
        private const int VS_MAX_H = 99;
        private const float VSI_PIVOT_X = 528.72f;
        private const float VSI_PIVOT_Y = 260.33f;
        private const float VSI_TIP_X = 485.0f;
        private const float VSI_ZERO_Y = 260.33f;

        public RawImage vsiNeedleRawImage;
        public GameObject vsiGroup;
        public GameObject vsiReadoutGroup;
        public TextMeshProUGUI vsiReadoutText;

        private PfdDataAdapter _dataAdapter;
        private Material _vsiNeedleMaterial;
        private bool _initialized;

        private int _idNeedleColor;
        private int _idNeedleParams;
        private int _idStyleParams;

        private Color _colGreen;
        private Color _colAmber;

        private string[] _vs2Table;

        private Vector4 _lastVsiNeedleParams;
        private Vector4 _lastVsiStyleParams;
        private bool _lastVsiAmber;
        private bool _lastVsiGroup;
        private bool _lastVsiReadoutAct;
        private float _lastVsiReadoutY;
        private int _lastVsiIdx;
        private bool _lastVsiReadoutAmber;

        public void _Initialize(PfdDataAdapter adapter, Material mat)
        {
            _dataAdapter = adapter;
            _vsiNeedleMaterial = mat;
            if (vsiNeedleRawImage != null && mat != null)
            {
                vsiNeedleRawImage.material = mat;
            }
            if (!_initialized)
            {
                _initialized = true;
                _idNeedleColor = VRCShader.PropertyToID("_NeedleColor");
                _idNeedleParams = VRCShader.PropertyToID("_NeedleParams");
                _idStyleParams = VRCShader.PropertyToID("_StyleParams");
                _colGreen = new Color(0f, 1f, 0f, 1f);
                _colAmber = new Color(230f / 255f, 128f / 255f, 0f, 1f);
                _vs2Table = PfdUiHelpers.BuildPadded2Table(VS_MAX_H + 1);
            }
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastVsiReadoutY = PfdUiHelpers.InvalidFloat;
            _lastVsiIdx = int.MinValue;
        }

        public bool _Tick(bool active, bool force)
        {
            if (_dataAdapter == null) return false;
            bool vsValid = active && _dataAdapter.vsValid;
            bool dirty = false;
            if (PfdUiHelpers.SetActiveIfChanged(vsiGroup, ref _lastVsiGroup, active, force)) dirty = true;

            float vs = _dataAdapter.vsFpm;
            float absVs = Mathf.Abs(vs);
            float ra = _dataAdapter.raFt;
            bool amber = (absVs > 6000f) || (ra > 1000f && ra < 2500f && vs < -2000f) || (ra >= 0f && ra < 1000f && vs < -1200f);

            float dy = VsiFpmToPx(vs);
            float tipY = VSI_ZERO_Y - dy;
            Vector4 np = new Vector4(VSI_PIVOT_X, VSI_PIVOT_Y, VSI_TIP_X, tipY);
            Vector4 sp = new Vector4(3.6f, 510.0f, 1.0f, vsValid ? 1.0f : 0.0f);

            if (_vsiNeedleMaterial != null)
            {
                if (force || (np - _lastVsiNeedleParams).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastVsiNeedleParams = np; _vsiNeedleMaterial.SetVector(_idNeedleParams, np); dirty = true; }
                if (force || (sp - _lastVsiStyleParams).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq) { _lastVsiStyleParams = sp; _vsiNeedleMaterial.SetVector(_idStyleParams, sp); dirty = true; }
                if (force || amber != _lastVsiAmber) { _lastVsiAmber = amber; _vsiNeedleMaterial.SetColor(_idNeedleColor, amber ? _colAmber : _colGreen); dirty = true; }
            }

            bool showReadout = vsValid && absVs >= 200f;
            if (PfdUiHelpers.SetActiveIfChanged(vsiReadoutGroup, ref _lastVsiReadoutAct, showReadout, force)) dirty = true;
            if (showReadout && vsiReadoutText != null)
            {
                int idx = Mathf.Clamp(Mathf.RoundToInt(absVs / 100f), 0, VS_MAX_H);
                if (force || idx != _lastVsiIdx) { _lastVsiIdx = idx; vsiReadoutText.text = _vs2Table[idx]; dirty = true; }
                if (force || amber != _lastVsiReadoutAmber) { _lastVsiReadoutAmber = amber; vsiReadoutText.color = amber ? _colAmber : _colGreen; dirty = true; }
                float ry = Mathf.Clamp(-4.33f + dy + (vs >= 0f ? 10f : -10f), -160f, 160f);
                if (force || Mathf.Abs(ry - _lastVsiReadoutY) > PfdUiHelpers.DirtyEps)
                {
                    _lastVsiReadoutY = ry;
                    PfdUiHelpers.SetLocalY(vsiReadoutGroup.transform, ry);
                    dirty = true;
                }
            }

            return dirty;
        }

        private static float VsiFpmToPx(float fpm)
        {
            float sign = fpm < 0f ? -1f : 1f;
            float a = Mathf.Abs(fpm);
            float px;
            if (a <= 1000f) px = a * 0.088f;
            else if (a <= 2000f) px = 88.0f + (a - 1000f) * 0.032f;
            else if (a <= 6000f) px = 120.0f + (a - 2000f) * 0.00825f;
            else px = 153.0f;
            return px * sign;
        }
    }
}
