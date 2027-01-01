using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.CockpitVisuals
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.CockpitAnnunciatorController)]
    public class CockpitAnnunciatorController : AbstractAvionicsBusClient
    {
        [HideInInspector] public MeshRenderer[] renderers;
        [HideInInspector] public int[] materialIndices;
        [HideInInspector] public Vector4[] chan0Rects;
        [HideInInspector] public Vector4[] chan1Rects;
        [HideInInspector] public float[] backlightScales;

        [HideInInspector] public string[] ruleIds;
        [HideInInspector] public int[] ruleRendererIndices;
        [HideInInspector] public byte[] ruleChannelSlots;
        [HideInInspector] public byte[] ruleBusTypes;
        [HideInInspector] public int[] ruleBusDataIds;
        [HideInInspector] public byte[] ruleConditions;
        [HideInInspector] public int[] ruleCompareInts;
        [HideInInspector] public float[] ruleCompareFloats;
        [HideInInspector] public float[] ruleOnIntensities;
        [HideInInspector] public float[] ruleOffIntensities;

        [HideInInspector] public int[] subscribedBoolIds;
        [HideInInspector] public int[] subscribedIntIds;
        [HideInInspector] public int[] subscribedByteIds;
        [HideInInspector] public int[] subscribedFloatIds;

        [NonSerialized] private MaterialPropertyBlock _mpb;
        [NonSerialized] private int _chan0RectId;
        [NonSerialized] private int _chan0IntensityId;
        [NonSerialized] private int _chan1RectId;
        [NonSerialized] private int _chan1IntensityId;
        [NonSerialized] private int _backlightScaleId;
        [NonSerialized] private float[] _rendererChan0;
        [NonSerialized] private float[] _rendererChan1;
        [NonSerialized] private float[] _lastAppliedChan0;
        [NonSerialized] private float[] _lastAppliedChan1;
        [NonSerialized] private float[] _manualRuleIntensities;
        [NonSerialized] private bool[] _hasManualOverride;
        [NonSerialized] private bool _dirty;
        [NonSerialized] private bool _forceAll;
        [NonSerialized] private bool _busReady;
        [NonSerialized] private bool _annunciatorTestActive;
        [NonSerialized] private float _brightnessScale = 1f;

        protected override void _OnAvionicsBusStart()
        {
            int rendererCount = renderers != null ? renderers.Length : 0;
            int ruleCount = ruleRendererIndices != null ? ruleRendererIndices.Length : 0;

            _rendererChan0 = new float[rendererCount];
            _rendererChan1 = new float[rendererCount];
            _lastAppliedChan0 = new float[rendererCount];
            _lastAppliedChan1 = new float[rendererCount];
            _manualRuleIntensities = new float[ruleCount];
            _hasManualOverride = new bool[ruleCount];

            _chan0RectId = VRCShader.PropertyToID("_Chan0Rect");
            _chan0IntensityId = VRCShader.PropertyToID("_Chan0Intensity");
            _chan1RectId = VRCShader.PropertyToID("_Chan1Rect");
            _chan1IntensityId = VRCShader.PropertyToID("_Chan1Intensity");
            _backlightScaleId = VRCShader.PropertyToID("_BacklightScale");

            _mpb = new MaterialPropertyBlock();

            if (subscribedBoolIds != null)
            {
                for (int i = 0; i < subscribedBoolIds.Length; i++)
                {
                    _SubscribeBool((AvionicsBusBoolDataIds)subscribedBoolIds[i], nameof(_OnBusChanged));
                }
            }

            if (subscribedIntIds != null)
            {
                for (int i = 0; i < subscribedIntIds.Length; i++)
                {
                    _SubscribeInt((AvionicsBusIntDataIds)subscribedIntIds[i], nameof(_OnBusChanged));
                }
            }

            if (subscribedByteIds != null)
            {
                for (int i = 0; i < subscribedByteIds.Length; i++)
                {
                    _SubscribeByte((AvionicsBusByteDataIds)subscribedByteIds[i], nameof(_OnBusChanged));
                }
            }

            if (subscribedFloatIds != null)
            {
                for (int i = 0; i < subscribedFloatIds.Length; i++)
                {
                    _SubscribeFloat((AvionicsBusFloatDataIds)subscribedFloatIds[i], nameof(_OnBusChanged));
                }
            }

            _brightnessScale = 1f;
            _busReady = true;
            _dirty = true;
            _forceAll = true;
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _dirty = true;
            _forceAll = true;
        }

        private void LateUpdate()
        {
            if (!_busReady || !_dirty) return;
            _dirty = false;

            int rendererCount = renderers != null ? renderers.Length : 0;
            for (int i = 0; i < rendererCount; i++)
            {
                _rendererChan0[i] = 0f;
                _rendererChan1[i] = 0f;
            }

            int ruleCount = ruleRendererIndices != null ? ruleRendererIndices.Length : 0;
            for (int r = 0; r < ruleCount; r++)
            {
                int ri = ruleRendererIndices[r];
                if (ri < 0 || ri >= rendererCount) continue;

                float intensity;
                if (_hasManualOverride[r])
                {
                    intensity = _manualRuleIntensities[r];
                }
                else if (_annunciatorTestActive)
                {
                    intensity = ruleOnIntensities[r];
                }
                else
                {
                    bool active = EvaluateRule(r);
                    intensity = active ? ruleOnIntensities[r] : ruleOffIntensities[r];
                }

                intensity *= _brightnessScale;

                byte slot = ruleChannelSlots[r];
                if (slot == 0)
                {
                    _rendererChan0[ri] = intensity;
                }
                else if (slot == 1)
                {
                    _rendererChan1[ri] = intensity;
                }
            }

            for (int i = 0; i < rendererCount; i++)
            {
                MeshRenderer renderer = renderers[i];
                if (renderer == null) continue;

                float c0 = _rendererChan0[i];
                float c1 = _rendererChan1[i];
                if (!_forceAll &&
                    Mathf.Abs(c0 - _lastAppliedChan0[i]) <= 1e-5f &&
                    Mathf.Abs(c1 - _lastAppliedChan1[i]) <= 1e-5f)
                {
                    continue;
                }

                _mpb.Clear();
                _mpb.SetVector(_chan0RectId, chan0Rects[i]);
                _mpb.SetFloat(_chan0IntensityId, c0);
                _mpb.SetVector(_chan1RectId, chan1Rects[i]);
                _mpb.SetFloat(_chan1IntensityId, c1);
                _mpb.SetFloat(_backlightScaleId, backlightScales[i]);
                renderer.SetPropertyBlock(_mpb, materialIndices[i]);

                _lastAppliedChan0[i] = c0;
                _lastAppliedChan1[i] = c1;
            }

            _forceAll = false;
        }

        private bool EvaluateRule(int r)
        {
            byte condition = ruleConditions[r];
            int busDataId = ruleBusDataIds[r];

            switch (condition)
            {
                case CockpitAnnunciatorConditions.BoolTrue:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusBoolDataIds.Count) return false;
                    return _ReadBool((AvionicsBusBoolDataIds)busDataId);
                case CockpitAnnunciatorConditions.BoolFalse:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusBoolDataIds.Count) return false;
                    return !_ReadBool((AvionicsBusBoolDataIds)busDataId);
                case CockpitAnnunciatorConditions.IntEquals:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusIntDataIds.Count) return false;
                    return _ReadInt((AvionicsBusIntDataIds)busDataId) == ruleCompareInts[r];
                case CockpitAnnunciatorConditions.IntNotEquals:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusIntDataIds.Count) return false;
                    return _ReadInt((AvionicsBusIntDataIds)busDataId) != ruleCompareInts[r];
                case CockpitAnnunciatorConditions.ByteEquals:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusByteDataIds.Count) return false;
                    return Convert.ToInt32(_ReadByte((AvionicsBusByteDataIds)busDataId)) == ruleCompareInts[r];
                case CockpitAnnunciatorConditions.ByteBitMaskAny:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusByteDataIds.Count) return false;
                    return (Convert.ToInt32(_ReadByte((AvionicsBusByteDataIds)busDataId)) & ruleCompareInts[r]) != 0;
                case CockpitAnnunciatorConditions.FloatGreater:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusFloatDataIds.Count) return false;
                    return _ReadFloat((AvionicsBusFloatDataIds)busDataId) > ruleCompareFloats[r];
                case CockpitAnnunciatorConditions.FloatLess:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusFloatDataIds.Count) return false;
                    return _ReadFloat((AvionicsBusFloatDataIds)busDataId) < ruleCompareFloats[r];
                case CockpitAnnunciatorConditions.ManualOnly:
                    return false;
                case CockpitAnnunciatorConditions.FcuLocArmedOrActive:
                    return EvaluateFcuLocArmedOrActive();
                case CockpitAnnunciatorConditions.FcuApprArmedOrActive:
                    return EvaluateFcuApprArmedOrActive();
                case CockpitAnnunciatorConditions.FcuExpedActive:
                    return EvaluateFcuExpedActive();
                case CockpitAnnunciatorConditions.FcuAthrActive:
                    return EvaluateFcuAthrActive();
                case CockpitAnnunciatorConditions.AutoBrakeDecelForMode:
                    return _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_AutoBrake_Sync_Mode) == ruleCompareInts[r] &&
                           _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoBrake_Active) &&
                           _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoBrake_ReachDecelTarget);
                case CockpitAnnunciatorConditions.IntBitMaskAny:
                    if (busDataId < 0 || busDataId >= (int)AvionicsBusIntDataIds.Count) return false;
                    return (_ReadInt((AvionicsBusIntDataIds)busDataId) & ruleCompareInts[r]) != 0;
                case CockpitAnnunciatorConditions.Rmp1SelectedRadioPowered:
                    return _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn) &&
                           Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio)) == ruleCompareInts[r];
                case CockpitAnnunciatorConditions.Rmp2SelectedRadioPowered:
                    return _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn) &&
                           Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio)) == ruleCompareInts[r];
                default:
                    return false;
            }
        }

        private bool EvaluateFcuLocArmedOrActive()
        {
            if (EvaluateFcuApprArmedOrActive()) return false;
            AutoFlightLateralMode active = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            AutoFlightLateralMode armed = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode));
            return active == AutoFlightLateralMode.Loc ||
                   active == AutoFlightLateralMode.LocStar ||
                   armed == AutoFlightLateralMode.Loc;
        }

        private bool EvaluateFcuApprArmedOrActive()
        {
            AutoFlightVerticalMode vActive = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            AutoFlightVerticalMode vArmed = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode));
            AutoFlightLateralMode lActive = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            return vActive == AutoFlightVerticalMode.Gs ||
                   vActive == AutoFlightVerticalMode.GsStar ||
                   vActive == AutoFlightVerticalMode.Land ||
                   vActive == AutoFlightVerticalMode.Flare ||
                   vArmed == AutoFlightVerticalMode.Gs ||
                   vArmed == AutoFlightVerticalMode.AltGs ||
                   lActive == AutoFlightLateralMode.Land ||
                   lActive == AutoFlightLateralMode.RollOut;
        }

        private bool EvaluateFcuExpedActive()
        {
            AutoFlightVerticalMode vActive = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            return vActive == AutoFlightVerticalMode.Exped;
        }

        private bool EvaluateFcuAthrActive()
        {
            return _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise) ||
                   _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed);
        }

        public void _OnBusChanged()
        {
            _dirty = true;
        }

        public void _SetAnnunciatorTest(bool active)
        {
            _annunciatorTestActive = active;
            _dirty = true;
        }

        public void _SetBrightnessScale(float scale)
        {
            _brightnessScale = Mathf.Max(0f, scale);
            _dirty = true;
        }

        public int _FindRuleSlot(string ruleId)
        {
            if (ruleIds == null || string.IsNullOrEmpty(ruleId)) return -1;
            for (int i = 0; i < ruleIds.Length; i++)
            {
                if (ruleIds[i] == ruleId) return i;
            }
            return -1;
        }

        public void _SetManualIntensity(int ruleSlot, float intensity)
        {
            if (_hasManualOverride == null || ruleSlot < 0 || ruleSlot >= _hasManualOverride.Length) return;
            _manualRuleIntensities[ruleSlot] = intensity;
            _hasManualOverride[ruleSlot] = true;
            _dirty = true;
        }

        public void _ClearManualOverride(int ruleSlot)
        {
            if (_hasManualOverride == null || ruleSlot < 0 || ruleSlot >= _hasManualOverride.Length) return;
            _hasManualOverride[ruleSlot] = false;
            _dirty = true;
        }
    }
}
