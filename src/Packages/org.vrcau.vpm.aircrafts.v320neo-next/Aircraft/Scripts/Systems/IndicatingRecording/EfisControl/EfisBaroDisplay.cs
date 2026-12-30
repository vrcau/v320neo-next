using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public sealed class EfisBaroDisplay : AbstractAvionicsBusClient
    {
        public bool isRightEfis;
        public Text qnhText;
        public GameObject qnhModeIndicator;
        public GameObject baroModeIndicator;
        public DisplayRenderScheduler displayScheduler;

        private AvionicsBusIntDataIds _baroQnhHpaId;
        private AvionicsBusBoolDataIds _baroIsStdId;
        private AvionicsBusBoolDataIds _baroIsInHgId;

        private bool _isBusReady;
        private bool _isDirty;

        protected override void _OnAvionicsBusStart()
        {
            _baroQnhHpaId = isRightEfis
                ? AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroQnhHpa
                : AvionicsBusIntDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroQnhHpa;
            _baroIsStdId = isRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsStd
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsStd;
            _baroIsInHgId = isRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_BaroIsInHg
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_BaroIsInHg;

            _SubscribeInt(_baroQnhHpaId, nameof(_OnBaroChanged));
            _SubscribeBool(_baroIsStdId, nameof(_OnBaroChanged));
            _SubscribeBool(_baroIsInHgId, nameof(_OnBaroChanged));

            _isBusReady = true;
            _isDirty = true;
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _isDirty = true;
        }

        public void _OnBaroChanged()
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
            bool isStd = _ReadBool(_baroIsStdId);
            bool isInHg = _ReadBool(_baroIsInHgId);
            int qnhHpa = _ReadInt(_baroQnhHpaId);

            if (qnhText != null)
            {
                if (isStd)
                {
                    qnhText.text = "Std";
                }
                else if (isInHg)
                {
                    float inHg = qnhHpa * 0.029529983f;
                    qnhText.text = inHg.ToString("00.00");
                }
                else
                {
                    qnhText.text = qnhHpa.ToString("D4");
                }
            }

            if (qnhModeIndicator != null && qnhModeIndicator.activeSelf != !isStd)
            {
                qnhModeIndicator.SetActive(!isStd);
            }

            bool showBaro = !isStd && isInHg;
            if (baroModeIndicator != null && baroModeIndicator.activeSelf != showBaro)
            {
                baroModeIndicator.SetActive(showBaro);
            }

            if (displayScheduler != null)
            {
                displayScheduler._MarkDirty();
            }
        }
    }
}
