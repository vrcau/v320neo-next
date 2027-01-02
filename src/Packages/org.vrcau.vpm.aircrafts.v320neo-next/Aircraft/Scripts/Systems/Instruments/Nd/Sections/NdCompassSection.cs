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
        public GameObject aircraftSymbolGo;
        public GameObject hdgBugPivotGo;
        public GameObject trackDiamondPivotGo;
        public GameObject rangeMarksGo;

        public Transform hdgBugPivot;
        public Transform trackDiamondPivot;

        public TextMeshProUGUI rangeMarkInnerText;
        public TextMeshProUGUI rangeMarkOuterText;

        private NdDataAdapter _data;
        private Material _compassMat;
        private Material _ringsMat;
        private int _idParams0;
        private int _idParams1;
        private bool _initialized;

        private string[] _rangeInnerLabels;
        private string[] _rangeOuterLabels;

        private Vector4 _lastCompassP0;
        private Vector4 _lastRingsP0;
        private Vector4 _lastRingsP1;
        private bool _lastRoseActive;
        private bool _lastRingsActive;
        private bool _lastTrisActive;
        private bool _lastLubberActive;
        private bool _lastAcftActive;
        private bool _lastHdgBugActive;
        private bool _lastTrkActive;
        private bool _lastRangeMarksActive;
        private float _lastHdgBugRot;
        private float _lastTrkRot;
        private string _lastInnerText;
        private string _lastOuterText;

        public void _Initialize(NdDataAdapter data, Material compassMat, Material ringsMat)
        {
            _data = data;
            _compassMat = compassMat;
            _ringsMat = ringsMat;
            if (_initialized) return;
            _initialized = true;

            _idParams0 = VRCShader.PropertyToID("_Params0");
            _idParams1 = VRCShader.PropertyToID("_Params1");
            _rangeInnerLabels = new string[] { "2.5", "5", "10", "20", "40", "80" };
            _rangeOuterLabels = new string[] { "5", "10", "20", "40", "80", "160" };
            _ResetCache();
        }

        public void _ResetCache()
        {
            _lastCompassP0 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastRingsP0 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastRingsP1 = new Vector4(NdUiHelpers.InvalidFloat, 0f, 0f, 0f);
            _lastHdgBugRot = NdUiHelpers.InvalidFloat;
            _lastTrkRot = NdUiHelpers.InvalidFloat;
            _lastInnerText = null;
            _lastOuterText = null;
        }

        public bool _Tick(bool active, bool force)
        {
            if (!_initialized || _data == null) return false;
            bool dirty = false;

            bool hdgValid = active && _data.hdgValid;
            bool isVor = _data.isRoseVor;
            bool showInnerDashed = active && (!isVor || !hdgValid);
            bool innerDashRed = !hdgValid;
            bool showOuterRed = active && !hdgValid;
            bool showCenterRed = active && !hdgValid;
            bool showTicks = active && (isVor || _data.showInnerTicks);

            dirty |= NdUiHelpers.SetActiveIfChanged(compassRoseGo, ref _lastRoseActive, hdgValid, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(rangeRingsGo, ref _lastRingsActive, active, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(fixed45TrianglesGo, ref _lastTrisActive, hdgValid, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(lubberLineGo, ref _lastLubberActive, hdgValid, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(aircraftSymbolGo, ref _lastAcftActive, hdgValid, force);
            dirty |= NdUiHelpers.SetActiveIfChanged(rangeMarksGo, ref _lastRangeMarksActive, active, force);

            if (hdgValid)
            {
                float rad = -_data.hdgDeg * Mathf.Deg2Rad;
                Vector4 cp0 = new Vector4(Mathf.Cos(rad), Mathf.Sin(rad), 1f, 0f);
                dirty |= NdUiHelpers.SetVec4IfChanged(_compassMat, _idParams0, ref _lastCompassP0, cp0, force);
            }
            else
            {
                Vector4 cp0 = new Vector4(1f, 0f, 0f, 0f);
                dirty |= NdUiHelpers.SetVec4IfChanged(_compassMat, _idParams0, ref _lastCompassP0, cp0, force);
            }

            Vector4 rp0 = new Vector4(
                showInnerDashed ? 1f : 0f,
                innerDashRed ? 1f : 0f,
                showOuterRed ? 1f : 0f,
                showCenterRed ? 1f : 0f
            );
            float tIn = isVor ? (80.5f / 512f) : (38.5f / 512f);
            float tOut = isVor ? (86.5f / 512f) : (44.5f / 512f);
            Vector4 rp1 = new Vector4(showTicks ? 1f : 0f, tIn, tOut, 0f);
            dirty |= NdUiHelpers.SetVec4IfChanged(_ringsMat, _idParams0, ref _lastRingsP0, rp0, force);
            dirty |= NdUiHelpers.SetVec4IfChanged(_ringsMat, _idParams1, ref _lastRingsP1, rp1, force);

            bool showBug = hdgValid && _data.showHdgBug;
            dirty |= NdUiHelpers.SetActiveIfChanged(hdgBugPivotGo, ref _lastHdgBugActive, showBug, force);
            if (showBug)
            {
                float rel = Mathf.DeltaAngle(_data.hdgDeg, _data.selHdgDeg);
                dirty |= NdUiHelpers.SetRotIfChanged(hdgBugPivot, ref _lastHdgBugRot, -rel, force);
            }

            dirty |= NdUiHelpers.SetActiveIfChanged(trackDiamondPivotGo, ref _lastTrkActive, hdgValid, force);
            if (hdgValid)
            {
                float trkRel = Mathf.DeltaAngle(_data.hdgDeg, _data.trkDeg);
                dirty |= NdUiHelpers.SetRotIfChanged(trackDiamondPivot, ref _lastTrkRot, -trkRel, force);
            }

            if (active)
            {
                int idx = Mathf.Clamp(_data.rangeIndex, 0, 5);
                dirty |= NdUiHelpers.SetTmpIfChanged(rangeMarkInnerText, ref _lastInnerText, _rangeInnerLabels[idx], force);
                dirty |= NdUiHelpers.SetTmpIfChanged(rangeMarkOuterText, ref _lastOuterText, _rangeOuterLabels[idx], force);
            }

            return dirty;
        }
    }
}
