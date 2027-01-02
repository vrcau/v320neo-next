using TMPro;
using UdonSharp;
using UnityEngine;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdCompassSection : UdonSharpBehaviour
    {
        public GameObject compassRoseGo;
        public GameObject rangeRingsGo;
        public GameObject fixed45TrianglesGo;
        public GameObject lubberLineGo;
        public Transform lubberLineTransform;
        public GameObject aircraftSymbolGo;
        public Transform aircraftSymbolTransform;

        public GameObject hdgBugPivotGo;
        public Transform hdgBugPivot;
        public Transform hdgBugTransform;

        public GameObject trackDiamondPivotGo;
        public Transform trackDiamondPivot;
        public Transform trackDiamondTransform;

        [Header("ROSE Range Marks")]
        public GameObject rangeMarksGo;
        public TextMeshProUGUI rangeMarkInnerText;
        public TextMeshProUGUI rangeMarkOuterText;

        [Header("ARC Range Marks (1/2 & 3/4 only)")]
        public GameObject arcRangeMarksGo;
        public TextMeshProUGUI arcHalfLeftText;
        public TextMeshProUGUI arcHalfRightText;
        public TextMeshProUGUI arcThreeQuarterLeftText;
        public TextMeshProUGUI arcThreeQuarterRightText;

        [Header("ARC Off-Arc HDG Bug Readouts")]
        public GameObject arcOffHdgLeftGo;
        public TextMeshProUGUI arcOffHdgLeftText;
        public GameObject arcOffHdgRightGo;
        public TextMeshProUGUI arcOffHdgRightText;

        private NdDataAdapter _data;
        private Material _compassMat;
        private Material _ringsMat;
        private int _idParams0;
        private int _idParams1;
        private int _idParams2;
        private int _idParams3;
        private bool _initialized;

        private string[] _rangeInnerLabels;
        private string[] _rangeOuterLabels;
        private string[] _arcThreeQuarterLabels;
        private string[] _pad3;

        private Vector4 _lastCompassP0;
        private Vector4 _lastCompassP1;
        private Vector4 _lastCompassP2;
        private Vector4 _lastRingsP0;
        private Vector4 _lastRingsP1;
        private Vector4 _lastRingsP2;
        private Vector4 _lastRingsP3;

        private bool _lastRoseActive;
        private bool _lastRingsActive;
        private bool _lastTrisActive;
        private bool _lastLubberActive;
        private bool _lastAcftActive;
        private bool _lastHdgBugActive;
        private bool _lastOffLeftActive;
        private bool _lastOffRightActive;
        private bool _lastTrkActive;
        private bool _lastRangeMarksActive;
        private bool _lastArcRangeMarksActive;

        private Vector2 _lastLubberPos;
        private Vector2 _lastAcftPos;
        private Vector2 _lastBugPivotPos;
        private Vector2 _lastBugPos;
        private Vector2 _lastTrkPivotPos;
        private Vector2 _lastTrkPos;

        private float _lastHdgBugRot;
        private float _lastTrkRot;
        private string _lastInnerText;
        private string _lastOuterText;
        private string _lastArcHalfL;
        private string _lastArcHalfR;
        private string _lastArc34L;
        private string _lastArc34R;
        private string _lastOffLeftText;
        private string _lastOffRightText;

        public void _Initialize(NdDataAdapter data, Material compassMat, Material ringsMat)
        {
            _data = data;
            _compassMat = compassMat;
            _ringsMat = ringsMat;
            if (_initialized) return;
            _initialized = true;

            _idParams0 = VRCShader.PropertyToID("_Params0");
            _idParams1 = VRCShader.PropertyToID("_Params1");
            _idParams2 = VRCShader.PropertyToID("_Params2");
            _idParams3 = VRCShader.PropertyToID("_Params3");

            _rangeInnerLabels = new string[] { "2.5", "5", "10", "20", "40", "80" };
            _rangeOuterLabels = new string[] { "5", "10", "20", "40", "80", "160" };
            _arcThreeQuarterLabels = new string[] { "7.5", "15", "30", "60", "120", "240" };
            _pad3 = NdUiHelpers.BuildPadded3Table(360);
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastCompassP0 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastCompassP1 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastCompassP2 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastRingsP0 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastRingsP1 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastRingsP2 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastRingsP3 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);

            _lastLubberPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastAcftPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastBugPivotPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastBugPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastTrkPivotPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);
            _lastTrkPos = new Vector2(NdUiHelpers.InvalidFloat, NdUiHelpers.InvalidFloat);

            _lastHdgBugRot = NdUiHelpers.InvalidFloat;
            _lastTrkRot = NdUiHelpers.InvalidFloat;
            _lastInnerText = null;
            _lastOuterText = null;
            _lastArcHalfL = null;
            _lastArcHalfR = null;
            _lastArc34L = null;
            _lastArc34R = null;
            _lastOffLeftText = null;
            _lastOffRightText = null;
        }

        public bool _Tick(bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            bool hdgValid = active && _data.hdgValid;
            bool isArc = _data.isArc;
            bool isVorOrLs = _data.isRoseVor || _data.isRoseLs;
            int idx = Mathf.Clamp(_data.rangeIndex, 0, 5);

            dirty |= NdUiHelpers.SetActiveIfChanged(compassRoseGo, ref _lastRoseActive, hdgValid, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(rangeRingsGo, ref _lastRingsActive, active, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(fixed45TrianglesGo, ref _lastTrisActive, hdgValid && !isArc, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(lubberLineGo, ref _lastLubberActive, hdgValid, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(aircraftSymbolGo, ref _lastAcftActive, hdgValid, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(rangeMarksGo, ref _lastRangeMarksActive, active && !isArc, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(arcRangeMarksGo, ref _lastArcRangeMarksActive, active && isArc, force);

            // Compass rose shader params
            if (hdgValid)
            {
                float rad = -_data.hdgDeg * Mathf.Deg2Rad;
                Vector4 cp0 = new Vector4(Mathf.Cos(rad), Mathf.Sin(rad), 1f, isArc ? 1f : 0f);
                dirty |= NdUiHelpers.SetVec4IfChanged(_compassMat, _idParams0, ref _lastCompassP0, cp0, force);
            }
            else
            {
                Vector4 cp0 = new Vector4(1f, 0f, 0f, isArc ? 1f : 0f);
                dirty |= NdUiHelpers.SetVec4IfChanged(_compassMat, _idParams0, ref _lastCompassP0, cp0, force);
            }

            Vector4 cp1 = new Vector4(NdUiHelpers.ArcCx, NdUiHelpers.ArcCy, 1f / 820f, NdUiHelpers.ArcClipHalfDeg);
            Vector4 cp2 = new Vector4(4.0f, 507.0f, 344.5f, 0f);
            dirty |= NdUiHelpers.SetVec4IfChanged(_compassMat, _idParams1, ref _lastCompassP1, cp1, force);
            dirty |= NdUiHelpers.SetVec4IfChanged(_compassMat, _idParams2, ref _lastCompassP2, cp2, force);

            // Range rings shader params
            if (!isArc)
            {
                bool showInnerDashed = active && !_data.isRoseLs && (!_data.isRoseVor || !hdgValid);
                bool innerDashRed = !hdgValid;
                bool showOuterRed = active && !hdgValid;
                bool showCenterRed = active && !hdgValid;
                bool showTicks = active && (isVorOrLs || _data.showInnerTicks);

                Vector4 rp0 = new Vector4(
                    showInnerDashed ? 1f : 0f,
                    innerDashRed ? 1f : 0f,
                    showOuterRed ? 1f : 0f,
                    showCenterRed ? 1f : 0f
                );
                float tIn = _data.isRoseLs ? (80.33f / 512f) : (_data.isRoseVor ? (80.5f / 512f) : (38.5f / 512f));
                float tOut = _data.isRoseLs ? (86.45f / 512f) : (_data.isRoseVor ? (86.5f / 512f) : (44.5f / 512f));
                Vector4 rp1 = new Vector4(showTicks ? 1f : 0f, tIn, tOut, 0f);
                dirty |= NdUiHelpers.SetVec4IfChanged(_ringsMat, _idParams0, ref _lastRingsP0, rp0, force);
                dirty |= NdUiHelpers.SetVec4IfChanged(_ringsMat, _idParams1, ref _lastRingsP1, rp1, force);
            }
            else
            {
                bool showQuarter = idx > 0; // hide 0.25R at 10 NM
                bool showArcTicks = idx <= 1; // 10 NM or 20 NM
                float arcTIn = idx == 0 ? 78.5f : 37.5f;
                float arcTOut = idx == 0 ? 84.5f : 44.5f;
                bool isRedFail = active && !hdgValid;

                Vector4 rp1 = new Vector4(0f, 0f, 0f, 1f);
                Vector4 rp2 = new Vector4(NdUiHelpers.ArcCx, NdUiHelpers.ArcCy, showQuarter ? 1f : 0f, showArcTicks ? 1f : 0f);
                Vector4 rp3 = new Vector4(arcTIn, arcTOut, isRedFail ? 1f : 0f, 417.0f);
                dirty |= NdUiHelpers.SetVec4IfChanged(_ringsMat, _idParams1, ref _lastRingsP1, rp1, force);
                dirty |= NdUiHelpers.SetVec4IfChanged(_ringsMat, _idParams2, ref _lastRingsP2, rp2, force);
                dirty |= NdUiHelpers.SetVec4IfChanged(_ringsMat, _idParams3, ref _lastRingsP3, rp3, force);
            }

            // Switch pivot & symbol positions between ROSE and ARC
            float pivX = isArc ? -0.5f : 0f;
            float pivY = isArc ? (256f - NdUiHelpers.ArcCy) : 0f;

            if (hdgValid)
            {
                dirty |= NdUiHelpers.SetLocalPosIfChanged(aircraftSymbolTransform, ref _lastAcftPos, isArc ? -0.33f : 0f, isArc ? (256f - 417.0f) : 0f, force);
                dirty |= NdUiHelpers.SetLocalPosIfChanged(lubberLineTransform, ref _lastLubberPos, 0f, isArc ? (256f - 85.17f) : 166.5f, force);
            }

            dirty |= NdUiHelpers.SetLocalPosIfChanged(hdgBugPivot, ref _lastBugPivotPos, pivX, pivY, force);
            dirty |= NdUiHelpers.SetLocalPosIfChanged(hdgBugTransform, ref _lastBugPos, 0f, isArc ? 338.05f : 181.5f, force);
            dirty |= NdUiHelpers.SetLocalPosIfChanged(trackDiamondPivot, ref _lastTrkPivotPos, pivX, pivY, force);
            dirty |= NdUiHelpers.SetLocalPosIfChanged(trackDiamondTransform, ref _lastTrkPos, 0f, isArc ? 321.85f : 160.5f, force);

            // HDG bug & ARC off-arc cyan readout
            bool wantsBug = hdgValid && _data.showHdgBug;
            float rel = Mathf.DeltaAngle(_data.hdgDeg, _data.selHdgDeg);
            bool offArcLeft = wantsBug && isArc && rel < -NdUiHelpers.ArcOffHdgThresholdDeg;
            bool offArcRight = wantsBug && isArc && rel > NdUiHelpers.ArcOffHdgThresholdDeg;
            bool showTriangleBug = wantsBug && !offArcLeft && !offArcRight;

            dirty |= NdUiHelpers.SetActiveIfChanged(hdgBugPivotGo, ref _lastHdgBugActive, showTriangleBug, force);
            if (showTriangleBug)
            {
                dirty |= NdUiHelpers.SetRotIfChanged(hdgBugPivot, ref _lastHdgBugRot, -rel, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(arcOffHdgLeftGo, ref _lastOffLeftActive, offArcLeft, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(arcOffHdgRightGo, ref _lastOffRightActive, offArcRight, force);
            if (offArcLeft || offArcRight)
            {
                string selStr = _pad3[Mathf.RoundToInt(NdUiHelpers.Wrap360(_data.selHdgDeg)) % 360];
                if (offArcLeft) dirty |= NdUiHelpers.SetTmpIfChanged(arcOffHdgLeftText, ref _lastOffLeftText, selStr, force);
                if (offArcRight) dirty |= NdUiHelpers.SetTmpIfChanged(arcOffHdgRightText, ref _lastOffRightText, selStr, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(trackDiamondPivotGo, ref _lastTrkActive, hdgValid, force);
            if (hdgValid)
            {
                float trkRel = Mathf.DeltaAngle(_data.hdgDeg, _data.trkDeg);
                dirty |= NdUiHelpers.SetRotIfChanged(trackDiamondPivot, ref _lastTrkRot, -trkRel, force);
            }

            if (active)
            {
                if (!isArc)
                {
                    dirty |= NdUiHelpers.SetTmpIfChanged(rangeMarkInnerText, ref _lastInnerText, _rangeInnerLabels[idx], force);
                    dirty |= NdUiHelpers.SetTmpIfChanged(rangeMarkOuterText, ref _lastOuterText, _rangeOuterLabels[idx], force);
                }
                else
                {
                    string halfStr = _rangeOuterLabels[idx];
                    string q3Str = _arcThreeQuarterLabels[idx];
                    dirty |= NdUiHelpers.SetTmpIfChanged(arcHalfLeftText, ref _lastArcHalfL, halfStr, force);
                    dirty |= NdUiHelpers.SetTmpIfChanged(arcHalfRightText, ref _lastArcHalfR, halfStr, force);
                    dirty |= NdUiHelpers.SetTmpIfChanged(arcThreeQuarterLeftText, ref _lastArc34L, q3Str, force);
                    dirty |= NdUiHelpers.SetTmpIfChanged(arcThreeQuarterRightText, ref _lastArc34R, q3Str, force);
                }
            }

            return dirty;
        }
    }
}
