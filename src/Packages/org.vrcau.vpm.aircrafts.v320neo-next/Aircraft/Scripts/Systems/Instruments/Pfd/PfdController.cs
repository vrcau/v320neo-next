using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Pfd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PfdController : AbstractDisplayUnit
    {
        [Header("Data Source")]
        public PfdDataAdapter dataAdapter;

        [Header("EFIS Panel Green LEDs (Optional)")]
        public GameObject flightDirectionIndicator;
        public GameObject landingSystemIndicator;

        [Header("Layer A — Shader Materials (unique per DU)")]
        public Material adiMaterial;
        public Material speedTapeMaterial;
        public Material altTapeMaterial;
        public Material altDrum20Material;
        public Material headingTapeMaterial;
        public Material vsiNeedleMaterial;
        public Material screenMaterial;

        [Header("UI Scope Sections")]
        public PfdFmaSection fmaSection;
        public PfdAdiSection adiSection;
        public PfdSpeedSection speedSection;
        public PfdAltitudeSection altitudeSection;
        public PfdVsiSection vsiSection;
        public PfdHeadingSection headingSection;
        public PfdLsIlsSection lsIlsSection;
        public PfdOverlaySection overlaySection;

        private bool _initialized;
        private int _idColor;
        private bool _hasLast;
        private float _lastBrightness;
        private bool _lastFdLed;
        private bool _lastLsLed;

        private void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            _idColor = VRCShader.PropertyToID("_Color");
            _lastBrightness = PfdUiHelpers.InvalidFloat;

            if (fmaSection != null) fmaSection._Initialize(dataAdapter);
            if (adiSection != null) adiSection._Initialize(dataAdapter, adiMaterial);
            if (speedSection != null) speedSection._Initialize(dataAdapter, speedTapeMaterial);
            if (altitudeSection != null) altitudeSection._Initialize(dataAdapter, altTapeMaterial, altDrum20Material);
            if (vsiSection != null) vsiSection._Initialize(dataAdapter, vsiNeedleMaterial);
            if (headingSection != null) headingSection._Initialize(dataAdapter, headingTapeMaterial);
            if (lsIlsSection != null) lsIlsSection._Initialize(dataAdapter);
            if (overlaySection != null) overlaySection._Initialize(dataAdapter);
        }

        protected override void _OnAvionicsBusStart()
        {
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn, nameof(_OnFcuMetricAltChanged));
        }

        public void _OnFcuMetricAltChanged()
        {
            if (!gameObject.activeInHierarchy) return;
            if (_TickDisplay(0f))
            {
                _NotifyDirty();
            }
        }

        public override void _ForceRefresh()
        {
            EnsureInit();
            _hasLast = false;
            _lastBrightness = PfdUiHelpers.InvalidFloat;

            if (fmaSection != null) fmaSection._ResetCache();
            if (adiSection != null) adiSection._ResetCache();
            if (speedSection != null) speedSection._ResetCache();
            if (altitudeSection != null) altitudeSection._ResetCache();
            if (vsiSection != null) vsiSection._ResetCache();
            if (headingSection != null) headingSection._ResetCache();
            if (lsIlsSection != null) lsIlsSection._ResetCache();
            if (overlaySection != null) overlaySection._ResetCache();
        }

        public override bool _TickDisplay(float elapsed)
        {
            EnsureInit();
            if (dataAdapter == null) return false;

            dataAdapter._Sample(elapsed);

            bool force = !_hasLast;
            bool dirty = false;

            bool powered = dataAdapter.powered;
            bool selfTest = powered && dataAdapter.selfTestActive;
            bool active = powered && !selfTest;

            if (PfdUiHelpers.SetActiveIfChanged(flightDirectionIndicator, ref _lastFdLed, powered && dataAdapter.fdActive, force)) dirty = true;
            if (PfdUiHelpers.SetActiveIfChanged(landingSystemIndicator, ref _lastLsLed, powered && dataAdapter.lsActive, force)) dirty = true;

            float brt = powered ? Mathf.Clamp(dataAdapter.brightness, 0.05f, 1.0f) : 0f;
            if (screenMaterial != null && (force || Mathf.Abs(brt - _lastBrightness) > PfdUiHelpers.DirtyEps))
            {
                _lastBrightness = brt;
                screenMaterial.SetColor(_idColor, new Color(brt, brt, brt, 1f));
            }

            if (overlaySection != null) dirty |= overlaySection._Tick(powered, selfTest, active, force);
            if (fmaSection != null) dirty |= fmaSection._Tick(active, force);
            if (adiSection != null) dirty |= adiSection._Tick(active, force);
            if (speedSection != null) dirty |= speedSection._Tick(active, force);
            if (altitudeSection != null) dirty |= altitudeSection._Tick(active, elapsed, force);
            if (vsiSection != null) dirty |= vsiSection._Tick(active, force);
            if (headingSection != null) dirty |= headingSection._Tick(active, force);
            if (lsIlsSection != null) dirty |= lsIlsSection._Tick(active, force);

            _hasLast = true;
            return dirty;
        }
    }
}
