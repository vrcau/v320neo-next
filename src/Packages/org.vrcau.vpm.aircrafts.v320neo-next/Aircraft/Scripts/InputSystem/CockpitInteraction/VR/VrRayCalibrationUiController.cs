using System;
using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction.VR
{
    /// <summary>
    /// In-cockpit World-Space UI controller for calibrating VrCockpitInteractor trigger ray angles and depth.
    /// Hidden automatically on Desktop clients. Uses separate collapsed toggle and body Canvases so the
    /// collapsed panel never blocks VRChat UI rays.
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class VrRayCalibrationUiController : UdonSharpBehaviour
    {
        public VrCockpitInteractor vrInteractor;
        public GameObject uiRoot;
        public GameObject bodyCanvasRoot;

        [Header("UI Controls & Readouts")]
        public TextMeshProUGUI toggleButtonText;
        public Slider pitchSlider;
        public TextMeshProUGUI pitchValueText;
        public Slider yawSlider;
        public TextMeshProUGUI yawValueText;
        public Slider depthSlider;
        public TextMeshProUGUI depthValueText;
        public TextMeshProUGUI previewButtonText;
        public TextMeshProUGUI summaryText;

        [NonSerialized] private bool _initialized;
        [NonSerialized] private bool _isExpanded;
        [NonSerialized] private bool _previewEnabled;
        [NonSerialized] private bool _suppressSliderCallback;
        [NonSerialized] private float _pitchDeg = 60f;
        [NonSerialized] private float _yawDeg;
        [NonSerialized] private float _depthMm = 55f;

        private void Start()
        {
            VRCPlayerApi local = Networking.LocalPlayer;
            if (Utilities.IsValid(local) && !local.IsUserInVR())
            {
                if (uiRoot != null) uiRoot.SetActive(false);
                return;
            }

            EnsureInitialized();
            _isExpanded = false;
            _previewEnabled = false;
            if (bodyCanvasRoot != null) bodyCanvasRoot.SetActive(false);
            if (vrInteractor != null) vrInteractor._SetForceShowCalibrationRay(false);
            SyncSliders();
            RefreshLabels();
        }

        private void EnsureInitialized()
        {
            if (_initialized) return;
            _initialized = true;

            ReadFromInteractor();
        }

        private void ReadFromInteractor()
        {
            if (vrInteractor == null) return;
            _pitchDeg = Mathf.Clamp(Mathf.Round(vrInteractor.rightRayEulerOffset.y), 0f, 120f);
            _yawDeg = Mathf.Clamp(Mathf.Round(vrInteractor.rightRayEulerOffset.x), -30f, 30f);
            _depthMm = Mathf.Clamp(Mathf.Round(vrInteractor.rightRayPositionOffset.z * 1000f), 0f, 120f);
        }

        public void TogglePanelCollapsed()
        {
            EnsureInitialized();
            _isExpanded = !_isExpanded;
            _previewEnabled = _isExpanded;

            if (bodyCanvasRoot != null) bodyCanvasRoot.SetActive(_isExpanded);
            if (vrInteractor != null) vrInteractor._SetForceShowCalibrationRay(_previewEnabled);
            RefreshLabels();
        }

        public void OnPitchSliderChanged()
        {
            if (_suppressSliderCallback) return;
            EnsureInitialized();
            if (pitchSlider == null) return;
            _pitchDeg = Mathf.Clamp(Mathf.Round(pitchSlider.value), 0f, 120f);
            ApplyCalibrationAndRefresh();
        }

        public void StepPitchMinus5()
        {
            StepPitch(-5f);
        }

        public void StepPitchMinus1()
        {
            StepPitch(-1f);
        }

        public void StepPitchPlus1()
        {
            StepPitch(1f);
        }

        public void StepPitchPlus5()
        {
            StepPitch(5f);
        }

        private void StepPitch(float delta)
        {
            EnsureInitialized();
            _pitchDeg = Mathf.Clamp(Mathf.Round(_pitchDeg + delta), 0f, 120f);
            SyncSliders();
            ApplyCalibrationAndRefresh();
        }

        public void OnYawSliderChanged()
        {
            if (_suppressSliderCallback) return;
            EnsureInitialized();
            if (yawSlider == null) return;
            _yawDeg = Mathf.Clamp(Mathf.Round(yawSlider.value), -30f, 30f);
            ApplyCalibrationAndRefresh();
        }

        public void StepYawMinus1()
        {
            StepYaw(-1f);
        }

        public void StepYawPlus1()
        {
            StepYaw(1f);
        }

        private void StepYaw(float delta)
        {
            EnsureInitialized();
            _yawDeg = Mathf.Clamp(Mathf.Round(_yawDeg + delta), -30f, 30f);
            SyncSliders();
            ApplyCalibrationAndRefresh();
        }

        public void OnDepthSliderChanged()
        {
            if (_suppressSliderCallback) return;
            EnsureInitialized();
            if (depthSlider == null) return;
            _depthMm = Mathf.Clamp(Mathf.Round(depthSlider.value), 0f, 120f);
            ApplyCalibrationAndRefresh();
        }

        public void ToggleCalibrationPreview()
        {
            EnsureInitialized();
            _previewEnabled = !_previewEnabled;
            if (vrInteractor != null) vrInteractor._SetForceShowCalibrationRay(_previewEnabled);
            RefreshLabels();
        }

        public void ResetRayCalibration()
        {
            EnsureInitialized();
            if (vrInteractor != null)
            {
                vrInteractor._ResetRayCalibration();
                ReadFromInteractor();
            }
            else
            {
                _pitchDeg = 60f;
                _yawDeg = 0f;
                _depthMm = 55f;
            }

            SyncSliders();
            RefreshLabels();
        }

        private void SyncSliders()
        {
            _suppressSliderCallback = true;
            if (pitchSlider != null) pitchSlider.value = _pitchDeg;
            if (yawSlider != null) yawSlider.value = _yawDeg;
            if (depthSlider != null) depthSlider.value = _depthMm;
            _suppressSliderCallback = false;
        }

        private void ApplyCalibrationAndRefresh()
        {
            if (vrInteractor != null)
            {
                vrInteractor._SetRayCalibration(_pitchDeg, _yawDeg, _depthMm * 0.001f);
            }
            RefreshLabels();
        }

        private void RefreshLabels()
        {
            int pitchInt = Mathf.RoundToInt(_pitchDeg);
            int yawInt = Mathf.RoundToInt(_yawDeg);
            float depthMeters = _depthMm * 0.001f;

            if (toggleButtonText != null)
            {
                toggleButtonText.text = "VR Ray " + pitchInt + "\u00B0 " + (_isExpanded ? "[-]" : "[+]");
            }

            if (pitchValueText != null)
            {
                pitchValueText.text = pitchInt + "\u00B0";
            }

            if (yawValueText != null)
            {
                yawValueText.text = yawInt + "\u00B0";
            }

            if (depthValueText != null)
            {
                depthValueText.text = (_depthMm * 0.1f).ToString("F1") + " cm";
            }

            if (previewButtonText != null)
            {
                previewButtonText.text = _previewEnabled ? "Preview: ON" : "Preview: OFF";
            }

            if (summaryText != null)
            {
                summaryText.text = "Euler (" + yawInt + ", " + pitchInt + ", 90) | Z " + depthMeters.ToString("F3") + "m";
            }
        }
    }
}
