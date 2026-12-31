using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.Communication.Rmp
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class RmpDisplayController : AbstractAvionicsBusClient
    {
        public bool isRmp2;
        public Text activeFreqText;
        public Text standbyFreqText;
        public TextMeshProUGUI activeFreqTextTmp;
        public TextMeshProUGUI standbyFreqTextTmp;
        public DisplayRenderScheduler displayScheduler;
        public Renderer rmpScreenRenderer;
        public int rmpScreenMaterialIndex = 22;
        public RenderTexture instrumentRenderTexture;
        public Vector2 screenUvScale = new Vector2(0.25f, 0.25f);
        public Vector2 screenUvOffset = new Vector2(0f, 0.25f);

        private AvionicsBusBoolDataIds _powerOnId;
        private AvionicsBusByteDataIds _selectedRadioId;
        private bool _isBusReady;
        private bool _isDirty;
        private bool _materialBound;

        private void OnEnable()
        {
            BindScreenMaterial();
        }

        private void BindScreenMaterial()
        {
            if (_materialBound || rmpScreenRenderer == null || instrumentRenderTexture == null) return;
            Material[] mats = rmpScreenRenderer.materials;
            if (rmpScreenMaterialIndex < 0 || rmpScreenMaterialIndex >= mats.Length) return;
            Material m = mats[rmpScreenMaterialIndex];
            if (m == null) return;
            m.EnableKeyword("_EMISSION");
            m.SetColor("_Color", Color.black);
            m.SetColor("_EmissionColor", Color.white);
            m.SetTexture("_EmissionMap", instrumentRenderTexture);
            m.SetTextureScale("_MainTex", screenUvScale);
            m.SetTextureOffset("_MainTex", screenUvOffset);
            m.SetTextureScale("_EmissionMap", screenUvScale);
            m.SetTextureOffset("_EmissionMap", screenUvOffset);
            _materialBound = true;
        }

        protected override void _OnAvionicsBusStart()
        {
            BindScreenMaterial();
            _powerOnId = isRmp2
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_2_Sync_PowerOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_RMP_1_Sync_PowerOn;
            _selectedRadioId = isRmp2
                ? AvionicsBusByteDataIds.V32NN_Infrequent_RMP_2_Sync_SelectedRadio
                : AvionicsBusByteDataIds.V32NN_Infrequent_RMP_1_Sync_SelectedRadio;

            _SubscribeBool(_powerOnId, nameof(_OnDisplayBusChanged));
            _SubscribeByte(_selectedRadioId, nameof(_OnDisplayBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz, nameof(_OnDisplayBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz, nameof(_OnDisplayBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz, nameof(_OnDisplayBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz, nameof(_OnDisplayBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz, nameof(_OnDisplayBusChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz, nameof(_OnDisplayBusChanged));

            _isBusReady = true;
            _isDirty = true;
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _isDirty = true;
        }

        public void _OnDisplayBusChanged()
        {
            _isDirty = true;
        }

        private void LateUpdate()
        {
            if (!_isBusReady || !_isDirty) return;
            _isDirty = false;
            UpdateDisplay();
        }

        private void UpdateDisplay()
        {
            string activeStr = "";
            string standbyStr = "";

            if (_ReadBool(_powerOnId))
            {
                byte radio = _ReadByte(_selectedRadioId);
                if (CommChannels.IsVhf(radio))
                {
                    int activeKhz = 0;
                    int standbyKhz = 0;
                    switch (radio)
                    {
                        case CommChannels.Vhf1:
                            activeKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz);
                            standbyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz);
                            break;
                        case CommChannels.Vhf2:
                            activeKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz);
                            standbyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz);
                            break;
                        case CommChannels.Vhf3:
                            activeKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz);
                            standbyKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz);
                            break;
                    }

                    activeStr = VhfFrequencyTable.FormatFrequency(activeKhz);
                    standbyStr = VhfFrequencyTable.FormatFrequency(standbyKhz);
                }
            }

            if (activeFreqText != null) activeFreqText.text = activeStr;
            if (standbyFreqText != null) standbyFreqText.text = standbyStr;
            if (activeFreqTextTmp != null) activeFreqTextTmp.text = activeStr;
            if (standbyFreqTextTmp != null) standbyFreqTextTmp.text = standbyStr;

            if (displayScheduler != null)
            {
                displayScheduler._MarkDirty();
            }
        }
    }
}
