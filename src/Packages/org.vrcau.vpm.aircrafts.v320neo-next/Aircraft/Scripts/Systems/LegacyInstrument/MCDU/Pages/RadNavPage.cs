using UdonSharp;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.LegacFmgc;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.MCDU.Scripts;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.MCDU.Pages
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.Manual)]
    public class RadNavPage : MCDUPage
    {
        private FMGC _fmgc;
        private Scripts.MCDU _mcdu;

        private int[] _intData;
        private string[] _stringData;
        private bool[] _boolData;

        private bool _initialized;

        private void Start()
        {
            var injector = DependenciesInjector.GetInstance(this);
            if (injector != null) _fmgc = injector.fmgc;

            var bus = GetComponentInParent<AvionicsBus>();
            if (bus != null)
            {
                _intData = bus.intData;
                _stringData = bus.stringData;
                _boolData = bus.boolData;
            }

            _initialized = _fmgc != null && _intData != null;
        }

        public override void OnPageInit(Scripts.MCDU mcdu)
        {
            _mcdu = mcdu;

            mcdu.titleLineText.text = "RADIO NAV";
            UpdateUI();
        }

        public override void OnPageUpdate()
        {
            UpdateUI();
        }

        private void UpdateUI()
        {
            if (!_initialized || _mcdu == null) return;

            var backupNavActive = _boolData[(int)AvionicsBusBoolDataIds.V32NN_Infrequent_DRAIMS_Sync_BackupNavActive];

            if (backupNavActive)
            {
                _mcdu.l1Label.text = "VOR1/FREQ";
                _mcdu.l1Text.text = "<color=#30FFFF>    /      </color>";
                _mcdu.l2Label.text = "CRS";
                _mcdu.l2Text.text = "<color=#30FFFF>   </color>";
                _mcdu.l3Label.text = " LS /FREQ";
                _mcdu.l3Text.text = "<color=#30FFFF>    /      </color>";
                _mcdu.l4Label.text = "CRS";
                _mcdu.l4Text.text = "<color=#30FFFF>   </color>";
                _mcdu.l5Label.text = "ADF1/FREQ";
                _mcdu.l5Text.text = "<color=#30FFFF>    /      </color>";
                _mcdu.r1Label.text = "VOR2/FREQ";
                _mcdu.r1Text.text = "<color=#30FFFF>    /      </color>";
                _mcdu.r2Label.text = "CRS";
                _mcdu.r2Text.text = "<color=#30FFFF>   </color>";
                return;
            }

            var vor1Index = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveNavaidIndex];
            var vor1FreqKhz = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveFrequencyKhz];
            var vor1Course = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveCourseDeg];
            var vor1Id = _stringData[(int)AvionicsBusStringDataIds.V32NN_Infrequent_VOR_1_Identity];

            var vor2Index = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveNavaidIndex];
            var vor2FreqKhz = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveFrequencyKhz];
            var vor2Course = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveCourseDeg];
            var vor2Id = _stringData[(int)AvionicsBusStringDataIds.V32NN_Infrequent_VOR_2_Identity];

            var ilsIndex = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveNavaidIndex];
            var ilsFreqKhz = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz];
            var ilsCourse = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveCourseDeg];
            var ilsId = _stringData[(int)AvionicsBusStringDataIds.V32NN_Infrequent_MMR_1_Identity];

            var adfIndex = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_ADF_1_ActiveNavaidIndex];
            var adfFreqHz = _intData[(int)AvionicsBusIntDataIds.V32NN_Infrequent_ADF_1_ActiveFrequencyHz];
            var adfId = _stringData[(int)AvionicsBusStringDataIds.V32NN_Infrequent_ADF_1_Identity];

            _mcdu.l1Label.text = "VOR1/FREQ";
            _mcdu.l1Text.text =
                $"<color=#30FFFF>{(string.IsNullOrEmpty(vor1Id) ? "[  ]" : vor1Id)}/{(vor1Index >= 0 ? (vor1FreqKhz * 0.001f).ToString("F2") : "[  . ]")}</color>";
            _mcdu.l2Label.text = "CRS";
            _mcdu.l2Text.text = $"<color=#30FFFF>{(vor1Index >= 0 ? vor1Course.ToString("000") : "[ ]")}</color>";

            _mcdu.l3Label.text = " LS /FREQ";
            _mcdu.l3Text.text =
                $"<color=#30FFFF>{(string.IsNullOrEmpty(ilsId) ? "[  ]" : ilsId)}/{(ilsIndex >= 0 ? (ilsFreqKhz * 0.001f).ToString("F2") : "[  . ]")}</color>";
            _mcdu.l4Label.text = "CRS";
            _mcdu.l4Text.text = $"<color=#30FFFF>{(ilsIndex >= 0 ? ilsCourse.ToString("000") : "[ ]")}</color>";

            _mcdu.l5Label.text = "ADF1/FREQ";
            _mcdu.l5Text.text =
                $"<color=#30FFFF>{(string.IsNullOrEmpty(adfId) ? "[  ]" : adfId)}/{(adfIndex >= 0 ? (adfFreqHz * 0.001f).ToString("F1") : "[  . ]")}</color>";

            _mcdu.r1Label.text = "VOR2/FREQ";
            _mcdu.r1Text.text =
                $"<color=#30FFFF>{(string.IsNullOrEmpty(vor2Id) ? "[  ]" : vor2Id)}/{(vor2Index >= 0 ? (vor2FreqKhz * 0.001f).ToString("F2") : "[  . ]")}</color>";
            _mcdu.r2Label.text = "CRS";
            _mcdu.r2Text.text = $"<color=#30FFFF>{(vor2Index >= 0 ? vor2Course.ToString("000") : "[ ]")}</color>";
        }

        // ADF
        public override void L5()
        {
            if (!_initialized) return;

            var input = _mcdu.scratchpad;

            if (MCDUInputValidationUtils.TryGetFrequency(input, out var frequency))
            {
                if (_fmgc.radNav.SetADFByFrequency(frequency))
                {
                    UpdateUI();
                    _mcdu.ClearInput();
                    return;
                }

                _mcdu.SendMCDUMessage("NOT IN DATABASE");
                return;
            }

            if (MCDUInputValidationUtils.ValidateNavaid(input))
            {
                if (_fmgc.radNav.SetADFByName(input))
                {
                    UpdateUI();
                    _mcdu.ClearInput();
                    return;
                }

                _mcdu.SendMCDUMessage("NOT IN DATABASE");
                return;
            }

            _mcdu.SendMCDUMessage("FORMAT ERROR");
        }

        private void SetVORFrequency(int index)
        {
            if (!_initialized) return;

            var input = _mcdu.scratchpad;
            if (MCDUInputValidationUtils.TryGetFrequency(input, out var frequency))
            {
                if (_fmgc.radNav.SetVORByFrequency(index, frequency))
                {
                    UpdateUI();
                    _mcdu.ClearInput();
                    return;
                }

                _mcdu.SendMCDUMessage("NOT IN DATABASE");
                return;
            }

            if (MCDUInputValidationUtils.ValidateNavaid(input))
            {
                if (_fmgc.radNav.SetVORByName(index, input))
                {
                    UpdateUI();
                    _mcdu.ClearInput();
                    return;
                }

                _mcdu.SendMCDUMessage("NOT IN DATABASE");
                return;
            }

            _mcdu.SendMCDUMessage("FORMAT ERROR");
        }

        private void SetVORCourse(int index)
        {
            if (!_initialized) return;

            if (MCDUInputValidationUtils.TryGetCourse(_mcdu.scratchpad, out var course))
            {
                _fmgc.radNav.SetVORCourse(index, course);
                UpdateUI();
                _mcdu.ClearInput();
                return;
            }

            _mcdu.SendMCDUMessage("FORMAT ERROR");
        }

        #region VOR

        // VOR1/FREQ
        public override void L1()
        {
            SetVORFrequency(1);
        }

        // VOR1 CRS
        public override void L2()
        {
            SetVORCourse(1);
        }

        // VOR2/FREQ
        public override void R1()
        {
            SetVORFrequency(2);
        }

        // VOR 2 COURSE
        public override void R2()
        {
            SetVORCourse(2);
        }

        #endregion

        #region LS

        // LS/FREQ
        public override void L3()
        {
            if (!_initialized) return;

            var input = _mcdu.scratchpad;

            if (MCDUInputValidationUtils.TryGetFrequency(input, out var frequency))
            {
                if (_fmgc.radNav.SetILSByFrequency(frequency))
                {
                    _mcdu.ClearInput();
                    UpdateUI();
                    return;
                }

                _mcdu.SendMCDUMessage("NOT IN DATABASE");
                return;
            }

            if (MCDUInputValidationUtils.ValidateNavaid(input))
            {
                if (_fmgc.radNav.SetILSByName(input))
                {
                    _mcdu.ClearInput();
                    UpdateUI();
                    return;
                }

                _mcdu.SendMCDUMessage("NOT IN DATABASE");
                return;
            }

            _mcdu.SendMCDUMessage("FORMAT ERROR");
        }

        // LS COURSE
        public override void L4()
        {
            if (!_initialized) return;

            if (MCDUInputValidationUtils.TryGetCourse(_mcdu.scratchpad, out var course))
            {
                _fmgc.radNav.SetILSCourse(course);
                UpdateUI();
                _mcdu.ClearInput();
                return;
            }

            _mcdu.SendMCDUMessage("FORMAT ERROR");
        }

        #endregion
    }
}
