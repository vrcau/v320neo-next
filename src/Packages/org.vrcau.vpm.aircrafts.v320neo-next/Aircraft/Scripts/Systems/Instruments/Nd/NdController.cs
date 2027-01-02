using UdonSharp;
using UnityEngine;
using VRC.SDKBase;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.Instruments.Nd
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NdController : AbstractDisplayUnit
    {
        [Header("Data Source")]
        public NdDataAdapter dataAdapter;

        [Header("Layer A — Shader Materials (unique per DU)")]
        public Material compassRoseMaterial;
        public Material rangeRingsMaterial;
        public Material screenMaterial;

        [Header("UI Scope Sections")]
        public NdCompassSection compassSection;
        public NdMapOverlaySection mapOverlaySection;
        public NdVorCdiSection vorCdiSection;
        public NdLsSection lsSection;
        public NdNavaidPointersSection navaidPointersSection;
        public NdTopInfoSection topInfoSection;
        public NdOverlaySection overlaySection;

        private bool _initialized;
        private int _idColor;
        private bool _hasLast;
        private float _lastBrightness;

        private void EnsureInit()
        {
            if (_initialized) return;
            _initialized = true;

            _idColor = VRCShader.PropertyToID("_Color");
            _lastBrightness = NdUiHelpers.InvalidFloat;

            if (compassSection != null) compassSection._Initialize(dataAdapter, compassRoseMaterial, rangeRingsMaterial);
            if (mapOverlaySection != null) mapOverlaySection._Initialize(dataAdapter);
            if (vorCdiSection != null) vorCdiSection._Initialize(dataAdapter);
            if (lsSection != null) lsSection._Initialize(dataAdapter);
            if (navaidPointersSection != null) navaidPointersSection._Initialize(dataAdapter);
            if (topInfoSection != null) topInfoSection._Initialize(dataAdapter);
            if (overlaySection != null) overlaySection._Initialize(dataAdapter);
        }

        public override void _ForceRefresh()
        {
            EnsureInit();
            _hasLast = false;
            _lastBrightness = NdUiHelpers.InvalidFloat;

            if (compassSection != null) compassSection._ResetCache();
            if (mapOverlaySection != null) mapOverlaySection._ResetCache();
            if (vorCdiSection != null) vorCdiSection._ResetCache();
            if (lsSection != null) lsSection._ResetCache();
            if (navaidPointersSection != null) navaidPointersSection._ResetCache();
            if (topInfoSection != null) topInfoSection._ResetCache();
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

            float brt = powered ? Mathf.Clamp(dataAdapter.brightness, 0.05f, 1.0f) : 0f;
            if (screenMaterial != null && (force || Mathf.Abs(brt - _lastBrightness) > NdUiHelpers.DirtyEps))
            {
                _lastBrightness = brt;
                screenMaterial.SetColor(_idColor, new Color(brt, brt, brt, 1f));
            }

            if (overlaySection != null) dirty |= overlaySection._Tick(powered, selfTest, active, force);
            if (compassSection != null) dirty |= compassSection._Tick(active, force);
            if (mapOverlaySection != null) dirty |= mapOverlaySection._Tick(active, force);
            if (vorCdiSection != null) dirty |= vorCdiSection._Tick(active, force);
            if (lsSection != null) dirty |= lsSection._Tick(active, force);
            if (navaidPointersSection != null) dirty |= navaidPointersSection._Tick(active, force);
            if (topInfoSection != null) dirty |= topInfoSection._Tick(active, force);

            _hasLast = true;
            return dirty;
        }
    }
}
