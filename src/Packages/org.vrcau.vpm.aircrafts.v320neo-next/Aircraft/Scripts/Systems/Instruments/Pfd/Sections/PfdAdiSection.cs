using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdAdiSection : UdonSharpBehaviour
    {
        private const int RA_MAX_STEP = 250;
        private const float DECLUTTER_PITCH_UP_ENTER = 25.0f;
        private const float DECLUTTER_PITCH_UP_EXIT = 22.0f;
        private const float DECLUTTER_PITCH_DN_ENTER = -13.0f;
        private const float DECLUTTER_PITCH_DN_EXIT = -10.0f;
        private const float DECLUTTER_BANK_ENTER = 45.0f;
        private const float DECLUTTER_BANK_EXIT = 40.0f;
        private const float SIDESTICK_MAX_X = 93.67f;
        private const float SIDESTICK_MAX_Y = 72.67f;
        private const float SLIP_MAX_PX = 28.0f;

        public RawImage adiRawImage;
        public GameObject adiGroup;
        public GameObject rollScaleGroup;
        public Transform rollIndexPivot;
        public Transform betaTrapezoid;
        public float betaBaseY = 93.0f;
        public GameObject aircraftWings;
        public GameObject aircraftFixedDim;
        public GameObject aircraftCenterBg;
        public GameObject aircraftCenterFrame;
        public GameObject protNormalGroup;
        public GameObject protAltGroup;
        public GameObject sidestickGroup;
        public Transform sidestickCross;
        public GameObject fdGroup;
        public Transform fdBarH;
        public Transform fdBarV;
        public Transform fdYawBar;
        public GameObject birdGroup;
        public Transform fpvBird;
        public Transform fpdCircle;
        public Transform raPivot;
        public TextMeshProUGUI raText;

        private PfdDataAdapter _dataAdapter;
        private Material _adiMaterial;
        private bool _initialized;

        private int _idParams0;
        private int _idCapParams;
        private int _idLadderParams;
        private int _idHdgTickParams;

        private Color _colGreen;
        private Color _colAmber;

        private string[] _raTable;
        private string[] _raLowTable;

        private bool _pitchDecluttered;
        private bool _bankDecluttered;

        private Vector4 _lastAdiParams0;
        private Vector4 _lastAdiCapParams;
        private Vector4 _lastAdiLadderParams;
        private Vector4 _lastAdiHdgTickParams;

        private bool _lastAdiGroup;
        private bool _lastRollScale;
        private bool _lastProtNorm;
        private bool _lastProtAlt;
        private bool _lastSidestick;
        private bool _lastFdGroup;
        private bool _lastBirdGroup;
        private bool _lastFpdActive;
        private bool _lastRaActive;
        private int _lastRaIdx;
        private bool _lastRaAmber;
        private float _lastRaRollDeg;
        private float _lastRollDeg;
        private float _lastBetaX;
        private float _lastStickX;
        private float _lastStickY;
        private float _lastFdHY;
        private float _lastFdVX;
        private bool _lastFdHActive;
        private bool _lastFdVActive;
        private bool _lastFdYawActive;
        private float _lastFdYawX;
        private float _lastFpvX;
        private float _lastFpvY;
        private float _lastFpdX;
        private float _lastFpdY;
        private float _lastFpdTiltZ;
        private bool _lastWingsDim;
        private bool _lastWingsDimAlt;
        private bool _lastAcCenterBg;
        private bool _lastAcCenterFrame;

        public void _Initialize(PfdDataAdapter adapter, Material mat)
        {
            _dataAdapter = adapter;
            _adiMaterial = mat;
            if (adiRawImage != null && mat != null)
            {
                adiRawImage.material = mat;
            }
            if (!_initialized)
            {
                _initialized = true;
                _idParams0 = VRCShader.PropertyToID("_Params0");
                _idCapParams = VRCShader.PropertyToID("_CapParams");
                _idLadderParams = VRCShader.PropertyToID("_LadderParams");
                _idHdgTickParams = VRCShader.PropertyToID("_HdgTickParams");
                _colGreen = new Color(0f, 1f, 0f, 1f);
                _colAmber = new Color(230f / 255f, 128f / 255f, 0f, 1f);
                _raTable = PfdUiHelpers.BuildRaTable(RA_MAX_STEP);
                _raLowTable = PfdUiHelpers.BuildIntTable(0, 50);
            }
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastRaRollDeg = PfdUiHelpers.InvalidFloat;
            _lastAdiLadderParams = new Vector4(-1f, -1f, -1f, -1f);
            _lastRollDeg = PfdUiHelpers.InvalidFloat;
            _lastBetaX = PfdUiHelpers.InvalidFloat;
            _lastStickX = PfdUiHelpers.InvalidFloat;
            _lastStickY = PfdUiHelpers.InvalidFloat;
            _lastFdHY = PfdUiHelpers.InvalidFloat;
            _lastFdVX = PfdUiHelpers.InvalidFloat;
            _lastFdYawX = PfdUiHelpers.InvalidFloat;
            _lastFpvX = PfdUiHelpers.InvalidFloat;
            _lastFpvY = PfdUiHelpers.InvalidFloat;
            _lastFpdX = PfdUiHelpers.InvalidFloat;
            _lastFpdY = PfdUiHelpers.InvalidFloat;
            _lastFpdTiltZ = PfdUiHelpers.InvalidFloat;
            _lastRaIdx = int.MinValue;
        }

        public bool _Tick(bool active, bool force)
        {
            if (_dataAdapter == null) return false;
            bool attValid = active && _dataAdapter.attValid;
            bool dirty = false;
            if (PfdUiHelpers.SetActiveIfChanged(adiGroup, ref _lastAdiGroup, active, force)) dirty = true;

            float pitchDeg = _dataAdapter.pitchDeg;
            float rollDeg = _dataAdapter.rollDeg;
            float raFt = _dataAdapter.raFt;
            float hdgDeg = _dataAdapter.hdgDeg;

            if (pitchDeg > DECLUTTER_PITCH_UP_ENTER || pitchDeg < DECLUTTER_PITCH_DN_ENTER) _pitchDecluttered = true;
            else if (pitchDeg < DECLUTTER_PITCH_UP_EXIT && pitchDeg > DECLUTTER_PITCH_DN_EXIT) _pitchDecluttered = false;

            float absRoll = Mathf.Abs(rollDeg);
            if (absRoll > DECLUTTER_BANK_ENTER) _bankDecluttered = true;
            else if (absRoll < DECLUTTER_BANK_EXIT) _bankDecluttered = false;

            bool decluttered = _pitchDecluttered || _bankDecluttered;

            float horizonPx = PfdPitchToPx(pitchDeg);
            float capTopPx = PfdTextureMetrics.AdiCapLimitPx;
            float botY = (raFt >= 0f && raFt < 250f)
                ? Mathf.Clamp(-horizonPx - raFt * PfdTextureMetrics.AdiRaPxPerFt, -PfdTextureMetrics.AdiCapLimitPx, PfdTextureMetrics.AdiCapLimitPx - 2f)
                : -PfdTextureMetrics.AdiCapLimitPx;
            float capBotPx = -botY;

            float rollRad = rollDeg * Mathf.Deg2Rad;
            Vector4 p0 = new Vector4(pitchDeg, rollRad, 2.0f, attValid ? 0f : 1f);
            Vector4 cap = new Vector4(1.0f, capTopPx, capBotPx, PfdTextureMetrics.AdiCapLinePx);
            float hdgPhase10 = hdgDeg - Mathf.Floor(hdgDeg / 10f) * 10f;
            Vector4 htick = new Vector4(hdgPhase10, PfdTextureMetrics.HdgPxPerDeg, 6.0f, 1.5f);

            if (_adiMaterial != null)
            {
                if (force || (p0 - _lastAdiParams0).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq)
                {
                    _lastAdiParams0 = p0;
                    _adiMaterial.SetVector(_idParams0, p0);
                    dirty = true;
                }
                if (force || (cap - _lastAdiCapParams).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq)
                {
                    _lastAdiCapParams = cap;
                    _adiMaterial.SetVector(_idCapParams, cap);
                    dirty = true;
                }
                if (force || (htick - _lastAdiHdgTickParams).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq)
                {
                    _lastAdiHdgTickParams = htick;
                    _adiMaterial.SetVector(_idHdgTickParams, htick);
                    dirty = true;
                }
            }

            bool showRoll = attValid;
            if (PfdUiHelpers.SetActiveIfChanged(rollScaleGroup, ref _lastRollScale, showRoll, force)) dirty = true;
            if (rollIndexPivot != null)
            {
                if (rollIndexPivot.gameObject.activeSelf != attValid)
                {
                    rollIndexPivot.gameObject.SetActive(attValid);
                    dirty = true;
                }
                if (attValid && (force || Mathf.Abs(rollDeg - _lastRollDeg) > PfdUiHelpers.DirtyEps))
                {
                    _lastRollDeg = rollDeg;
                    rollIndexPivot.localRotation = Quaternion.Euler(0f, 0f, rollDeg);
                    dirty = true;
                }
            }

            if (betaTrapezoid != null && attValid)
            {
                float bx = Mathf.Clamp(_dataAdapter.betaDeg / 20f, -1f, 1f) * SLIP_MAX_PX;
                if (force || Mathf.Abs(bx - _lastBetaX) > PfdUiHelpers.DirtyEps)
                {
                    _lastBetaX = bx;
                    betaTrapezoid.localPosition = new Vector3(bx, betaBaseY, 0f);
                    dirty = true;
                }
            }

            bool isAlt = _dataAdapter.isAltLaw;
            bool showProt = attValid;
            if (PfdUiHelpers.SetActiveIfChanged(protNormalGroup, ref _lastProtNorm, showProt && !isAlt, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(protAltGroup, ref _lastProtAlt, showProt && isAlt, force)) dirty = true;

            float protMode = !showProt ? 0f : (isAlt ? (_dataAdapter.onGround ? 4f : 3f) : (_dataAdapter.onGround ? 2f : 1f));
            Vector4 ladP = new Vector4(PfdTextureMetrics.PitchTexWidth, PfdTextureMetrics.PitchTexHeight, 0.0f, protMode);
            if (_adiMaterial != null && (force || (ladP - _lastAdiLadderParams).sqrMagnitude > PfdUiHelpers.VecDirtyEpsSq))
            {
                _lastAdiLadderParams = ladP;
                _adiMaterial.SetVector(_idLadderParams, ladP);
                dirty = true;
            }

            bool showStick = attValid && _dataAdapter.showSidestick && !decluttered;
            if (PfdUiHelpers.SetActiveIfChanged(sidestickGroup, ref _lastSidestick, showStick, force)) dirty = true;
            if (showStick && sidestickCross != null)
            {
                float sx = Mathf.Clamp(_dataAdapter.sidestickX, -1f, 1f) * SIDESTICK_MAX_X;
                float sy = Mathf.Clamp(_dataAdapter.sidestickY, -1f, 1f) * SIDESTICK_MAX_Y;
                if (force || Mathf.Abs(sx - _lastStickX) > PfdUiHelpers.DirtyEps || Mathf.Abs(sy - _lastStickY) > PfdUiHelpers.DirtyEps)
                {
                    _lastStickX = sx;
                    _lastStickY = sy;
                    sidestickCross.localPosition = new Vector3(sx, sy, 0f);
                    dirty = true;
                }
            }

            bool showFdPitch = _dataAdapter.showFdPitchBar;
            bool showFdRoll = _dataAdapter.showFdRollBar;
            bool showYaw = _dataAdapter.showYawBar;
            bool showFdBars = attValid && _dataAdapter.fdActive && !_dataAdapter.isFpdBirdMode && !decluttered &&
                              (showFdPitch || showFdRoll || showYaw);
            bool showBird = attValid && _dataAdapter.trkFpaMode && !decluttered;
            bool showFpd = showBird && _dataAdapter.fdActive && _dataAdapter.isFpdBirdMode &&
                           (showFdPitch || showFdRoll);
            if (PfdUiHelpers.SetActiveIfChanged(aircraftWings, ref _lastWingsDim, attValid, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(aircraftFixedDim, ref _lastWingsDimAlt, false, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(aircraftCenterBg, ref _lastAcCenterBg, attValid, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(aircraftCenterFrame, ref _lastAcCenterFrame, attValid, force)) dirty = true;

            if (PfdUiHelpers.SetActiveIfChanged(fdGroup, ref _lastFdGroup, showFdBars, force)) dirty = true;
            if (showFdBars)
            {
                if (fdBarH != null)
                {
                    if (PfdUiHelpers.SetActiveIfChanged(fdBarH.gameObject, ref _lastFdHActive, showFdPitch, force)) dirty = true;
                    if (showFdPitch)
                    {
                        float hy = Mathf.Abs(_dataAdapter.fdPitchOffsetPx) > 0.01f
                            ? Mathf.Clamp(-_dataAdapter.fdPitchOffsetPx, -100f, 100f)
                            : Mathf.Clamp(PfdPitchToPx(_dataAdapter.fdPitchDeg) - horizonPx, -100f, 100f);
                        if (force || Mathf.Abs(hy - _lastFdHY) > PfdUiHelpers.DirtyEps)
                        {
                            _lastFdHY = hy;
                            fdBarH.localPosition = new Vector3(0f, hy, 0f);
                            dirty = true;
                        }
                    }
                }
                if (fdBarV != null)
                {
                    if (PfdUiHelpers.SetActiveIfChanged(fdBarV.gameObject, ref _lastFdVActive, showFdRoll, force)) dirty = true;
                    if (showFdRoll)
                    {
                        float vx = Mathf.Clamp((_dataAdapter.fdRollDeg - rollDeg) * 2.5f, -90f, 90f);
                        if (force || Mathf.Abs(vx - _lastFdVX) > PfdUiHelpers.DirtyEps)
                        {
                            _lastFdVX = vx;
                            fdBarV.localPosition = new Vector3(vx, 0f, 0f);
                            dirty = true;
                        }
                    }
                }
                if (fdYawBar != null)
                {
                    if (PfdUiHelpers.SetActiveIfChanged(fdYawBar.gameObject, ref _lastFdYawActive, showYaw, force)) dirty = true;
                    float yx = Mathf.Clamp(_dataAdapter.yawBarNorm, -1f, 1f) * 60f;
                    if (showYaw && (force || Mathf.Abs(yx - _lastFdYawX) > PfdUiHelpers.DirtyEps))
                    {
                        _lastFdYawX = yx;
                        fdYawBar.localPosition = new Vector3(yx, 0f, 0f);
                        dirty = true;
                    }
                }
            }

            if (PfdUiHelpers.SetActiveIfChanged(birdGroup, ref _lastBirdGroup, showBird, force)) dirty = true;
            if (fpdCircle != null && PfdUiHelpers.SetActiveIfChanged(fpdCircle.gameObject, ref _lastFpdActive, showFpd, force)) dirty = true;
            if (showBird)
            {
                float driftPx = Mathf.Clamp(_dataAdapter.fpvDriftDeg, -21f, 21f) * PfdTextureMetrics.HdgPxPerDeg;
                float fpvH = PfdPitchToPx(_dataAdapter.fpvPitchDeg) - horizonPx;
                float cosR = Mathf.Cos(rollRad);
                float sinR = Mathf.Sin(rollRad);

                float fpvX = Mathf.Clamp(driftPx * cosR - fpvH * sinR, -90f, 90f);
                float fpvY = Mathf.Clamp(driftPx * sinR + fpvH * cosR, -100f, 100f);
                if (fpvBird != null && (force || Mathf.Abs(fpvX - _lastFpvX) > PfdUiHelpers.DirtyEps || Mathf.Abs(fpvY - _lastFpvY) > PfdUiHelpers.DirtyEps))
                {
                    _lastFpvX = fpvX;
                    _lastFpvY = fpvY;
                    fpvBird.localPosition = new Vector3(fpvX, fpvY, 0f);
                    dirty = true;
                }
                if (fpdCircle != null && showFpd)
                {
                    float fpdH = PfdPitchToPx(_dataAdapter.fpdPitchDeg) - horizonPx;
                    float fpdX = Mathf.Clamp(driftPx * cosR - fpdH * sinR, -90f, 90f);
                    float fpdY = Mathf.Clamp(driftPx * sinR + fpdH * cosR, -100f, 100f);
                    if (force || Mathf.Abs(fpdX - _lastFpdX) > PfdUiHelpers.DirtyEps || Mathf.Abs(fpdY - _lastFpdY) > PfdUiHelpers.DirtyEps)
                    {
                        _lastFpdX = fpdX;
                        _lastFpdY = fpdY;
                        fpdCircle.localPosition = new Vector3(fpdX, fpdY, 0f);
                        dirty = true;
                    }
                    float fpdTiltZ = -Mathf.Clamp(_dataAdapter.fpdBankDeg, -45f, 45f) * 0.77f;
                    if (force || Mathf.Abs(fpdTiltZ - _lastFpdTiltZ) > PfdUiHelpers.DirtyEps)
                    {
                        _lastFpdTiltZ = fpdTiltZ;
                        fpdCircle.localRotation = Quaternion.Euler(0f, 0f, fpdTiltZ);
                        dirty = true;
                    }
                }
            }

            bool showRa = attValid && raFt >= -20f && raFt < 2500f;
            if (raText != null)
            {
                if (PfdUiHelpers.SetActiveIfChanged(raText.gameObject, ref _lastRaActive, showRa, force)) dirty = true;
                if (showRa)
                {
                    int raKey = raFt < 50f ? -(Mathf.Clamp(Mathf.RoundToInt(Mathf.Max(0f, raFt)), 0, 50) + 1) : Mathf.Clamp(Mathf.RoundToInt(raFt / 10f), 0, RA_MAX_STEP);
                    bool amber = raFt < 400f || (_dataAdapter.dhFt >= 0f && raFt < _dataAdapter.dhFt + 100f);
                    if (force || raKey != _lastRaIdx)
                    {
                        _lastRaIdx = raKey;
                        raText.text = raKey < 0 ? _raLowTable[-raKey - 1] : _raTable[raKey];
                        dirty = true;
                    }
                    if (force || amber != _lastRaAmber)
                    {
                        _lastRaAmber = amber;
                        raText.color = amber ? _colAmber : _colGreen;
                        dirty = true;
                    }
                    if (raPivot != null && (force || Mathf.Abs(rollDeg - _lastRaRollDeg) > PfdUiHelpers.DirtyEps))
                    {
                        _lastRaRollDeg = rollDeg;
                        raPivot.localRotation = Quaternion.Euler(0f, 0f, rollDeg);
                        dirty = true;
                    }
                }
            }

            return dirty;
        }

        private static float PfdPitchToPx(float deg)
        {
            if (deg >= 0f)
            {
                if (deg <= PfdTextureMetrics.PitchPosKnotDeg1) return deg * (PfdTextureMetrics.PitchPosKnotPx1 / PfdTextureMetrics.PitchPosKnotDeg1);
                if (deg <= PfdTextureMetrics.PitchPosKnotDeg2) return PfdTextureMetrics.PitchPosKnotPx1 + (deg - PfdTextureMetrics.PitchPosKnotDeg1) * ((PfdTextureMetrics.PitchPosKnotPx2 - PfdTextureMetrics.PitchPosKnotPx1) / (PfdTextureMetrics.PitchPosKnotDeg2 - PfdTextureMetrics.PitchPosKnotDeg1));
                if (deg <= PfdTextureMetrics.PitchPosKnotDeg3) return PfdTextureMetrics.PitchPosKnotPx2 + (deg - PfdTextureMetrics.PitchPosKnotDeg2) * ((PfdTextureMetrics.PitchPosKnotPx3 - PfdTextureMetrics.PitchPosKnotPx2) / (PfdTextureMetrics.PitchPosKnotDeg3 - PfdTextureMetrics.PitchPosKnotDeg2));
                return PfdTextureMetrics.PitchPosKnotPx3 + (deg - PfdTextureMetrics.PitchPosKnotDeg3) * ((PfdTextureMetrics.PitchPosKnotPx4 - PfdTextureMetrics.PitchPosKnotPx3) / (PfdTextureMetrics.PitchPosKnotDeg4 - PfdTextureMetrics.PitchPosKnotDeg3));
            }
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg4) return deg * (PfdTextureMetrics.PitchNegKnotPx4 / PfdTextureMetrics.PitchNegKnotDeg4);
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg3) return PfdTextureMetrics.PitchNegKnotPx4 + (deg - PfdTextureMetrics.PitchNegKnotDeg4) * ((PfdTextureMetrics.PitchNegKnotPx3 - PfdTextureMetrics.PitchNegKnotPx4) / (PfdTextureMetrics.PitchNegKnotDeg3 - PfdTextureMetrics.PitchNegKnotDeg4));
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg2) return PfdTextureMetrics.PitchNegKnotPx3 + (deg - PfdTextureMetrics.PitchNegKnotDeg3) * ((PfdTextureMetrics.PitchNegKnotPx2 - PfdTextureMetrics.PitchNegKnotPx3) / (PfdTextureMetrics.PitchNegKnotDeg2 - PfdTextureMetrics.PitchNegKnotDeg3));
            if (deg >= PfdTextureMetrics.PitchNegKnotDeg1) return PfdTextureMetrics.PitchNegKnotPx2 + (deg - PfdTextureMetrics.PitchNegKnotDeg2) * ((PfdTextureMetrics.PitchNegKnotPx1 - PfdTextureMetrics.PitchNegKnotPx2) / (PfdTextureMetrics.PitchNegKnotDeg1 - PfdTextureMetrics.PitchNegKnotDeg2));
            return PfdTextureMetrics.PitchNegKnotPx1 + (deg - PfdTextureMetrics.PitchNegKnotDeg1) * ((PfdTextureMetrics.PitchNegKnotPx0 - PfdTextureMetrics.PitchNegKnotPx1) / (PfdTextureMetrics.PitchNegKnotDeg0 - PfdTextureMetrics.PitchNegKnotDeg1));
        }
    }
}
