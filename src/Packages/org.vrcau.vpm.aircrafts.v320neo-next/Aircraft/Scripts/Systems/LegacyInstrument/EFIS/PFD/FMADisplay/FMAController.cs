using System;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.LegacyAutoBrake;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.Utils;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.EFIS.PFD.FMADisplay
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class FMAController : AbstractAvionicsBusClient
    {
        private AircraftSystemData _aircraftSystemData;
        private AutoBrake _autoBrake;
        private DependenciesInjector _injector;
        private bool _isBusReady;

        private readonly float UPDATE_INTERVAL = UpdateIntervalUtil.GetUpdateIntervalFromFPS(30);
        private float _lastUpdate;

        protected override void _OnAvionicsBusStart()
        {
            _isBusReady = true;

            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode, nameof(_OnAutoFlightFmaChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode, nameof(_OnAutoFlightFmaChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode, nameof(_OnAutoFlightFmaChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode, nameof(_OnAutoFlightFmaChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode, nameof(_OnAutoFlightFmaChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability, nameof(_OnAutoFlightFmaChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active, nameof(_OnAutoFlightFmaChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active, nameof(_OnAutoFlightFmaChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn, nameof(_OnAutoFlightFmaChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn, nameof(_OnAutoFlightFmaChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise, nameof(_OnAutoFlightFmaChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed, nameof(_OnAutoFlightFmaChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, nameof(_OnAutoFlightFmaChanged));
            _SubscribeFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, nameof(_OnAutoFlightFmaChanged));

            _RefreshAutoFlightFmaFromBus();
        }

        public void _OnAutoFlightFmaChanged()
        {
            if (!_isBusReady) return;
            _RefreshAutoFlightFmaFromBus();
        }

        private void _RefreshAutoFlightFmaFromBus()
        {
            IsAutoPilot1Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active);
            IsAutoPilot2Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active);
            IsFlightDirector1Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn);
            IsFlightDirector2Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn);

            var vertActive = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            var vertArmed = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode));
            var latActive = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            var latArmed = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode));
            var athrReq = (AutoThrustRequestedMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode));
            var approachCap = (AutoFlightApproachCapability)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability));
            var selectedVs = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm);
            var selectedFpa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);

            VerticalActiveMode = FormatVerticalActiveMode(vertActive, selectedVs, selectedFpa);
            VerticalArmMode = FormatVerticalArmedMode(vertArmed);
            LateralActiveMode = FormatLateralMode(latActive);
            LateralArmMode = FormatLateralMode(latArmed);
            ApproachAbility = MapApproachAbility(approachCap);

            var cruise = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise);
            var armed = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed);
            IsAutoThrustActive = cruise || armed;
            IsAutoThrustArm = armed && !cruise;

            if (cruise)
            {
                if (athrReq == AutoThrustRequestedMode.ThrustClimb)
                    AutoThrustMode = "THR CLB";
                else if (athrReq == AutoThrustRequestedMode.ThrustIdle)
                    AutoThrustMode = "THR IDLE";
                else
                    AutoThrustMode = "SPEED";
            }
            else
            {
                AutoThrustMode = "";
            }
        }

        private static string FormatVerticalActiveMode(AutoFlightVerticalMode mode, int selectedVsFpm, float selectedFpaDeg)
        {
            switch (mode)
            {
                case AutoFlightVerticalMode.Alt: return "ALT";
                case AutoFlightVerticalMode.AltStar: return "ALT*";
                case AutoFlightVerticalMode.OpClb: return "OP CLB";
                case AutoFlightVerticalMode.OpDes: return "OP DES";
                case AutoFlightVerticalMode.Clb: return "CLB";
                case AutoFlightVerticalMode.Des: return "DES";
                case AutoFlightVerticalMode.Srs: return "SRS";
                case AutoFlightVerticalMode.Exped: return "EXPED";
                case AutoFlightVerticalMode.GsStar: return "G/S*";
                case AutoFlightVerticalMode.Gs: return "G/S";
                case AutoFlightVerticalMode.Flare: return "FLARE";
                case AutoFlightVerticalMode.Land: return "LAND";
                case AutoFlightVerticalMode.Vs:
                    return "V/S " + selectedVsFpm.ToString("+0000;-0000;+0000");
                case AutoFlightVerticalMode.Fpa:
                    return "FPA " + selectedFpaDeg.ToString("+0.0;-0.0;+0.0") + "°";
                default:
                    return "";
            }
        }

        private static string FormatVerticalArmedMode(AutoFlightVerticalMode mode)
        {
            switch (mode)
            {
                case AutoFlightVerticalMode.Alt: return "ALT";
                case AutoFlightVerticalMode.Gs: return "G/S";
                case AutoFlightVerticalMode.AltGs: return "ALT G/S";
                case AutoFlightVerticalMode.Clb: return "CLB";
                case AutoFlightVerticalMode.Des: return "DES";
                case AutoFlightVerticalMode.OpClb: return "OP CLB";
                case AutoFlightVerticalMode.OpDes: return "OP DES";
                default: return "";
            }
        }

        private static string FormatLateralMode(AutoFlightLateralMode mode)
        {
            switch (mode)
            {
                case AutoFlightLateralMode.Hdg: return "HDG";
                case AutoFlightLateralMode.Trk: return "TRK";
                case AutoFlightLateralMode.Nav: return "NAV";
                case AutoFlightLateralMode.LocStar: return "LOC*";
                case AutoFlightLateralMode.Loc: return "LOC";
                case AutoFlightLateralMode.Rwy: return "RWY";
                case AutoFlightLateralMode.RwyTrk: return "RWY TRK";
                case AutoFlightLateralMode.GaTrk: return "GA TRK";
                case AutoFlightLateralMode.Land: return "LAND";
                case AutoFlightLateralMode.RollOut: return "ROLL OUT";
                default: return "";
            }
        }

        private static ApproachAbility MapApproachAbility(AutoFlightApproachCapability capability)
        {
            switch (capability)
            {
                case AutoFlightApproachCapability.Cat1: return ApproachAbility.Cat1;
                case AutoFlightApproachCapability.Cat2: return ApproachAbility.Cat2;
                case AutoFlightApproachCapability.Cat3Single:
                case AutoFlightApproachCapability.Cat3Dual:
                    return ApproachAbility.Cat3;
                default:
                    return ApproachAbility.None;
            }
        }

        private void Start()
        {
            _injector = DependenciesInjector.GetInstance(this);

            _aircraftSystemData = _injector.equipmentData;
            _autoBrake = _injector.autoBrake;

            AutoThrustModeText.text = "";
            ManThrText.text = "";
            AutoBrkArmModeText.text = "";
            ManThrRoot.SetActive(false);

            VerticalArmModeText.text = "";
            VerticalModeText.text = "";

            HorizontalArmModeText.text = "";
            HorizontalModeText.text = "";

            ApproachAbilityText.text = "";
            ApproachMinimumText.text = "";

            AutoPilotText.text = "";
            FlightDirectorText.text = "";
            AutoThrustGameObject.SetActive(false);

            CommonModeRoot.SetActive(false);
            CommonModeText.text = "";

            SpecialMessageRoot.SetActive(false);
            MessageText.text = "";
        }

        public void LateUpdate()
        {
            if (!UpdateIntervalUtil.CanUpdate(ref _lastUpdate, UPDATE_INTERVAL)) return;

            switch (_aircraftSystemData.throttleLevelerSlot)
            {
                case ThrottleLevelerSlot.TOGA:
                    ManThrType = ManThrType.TOGA;
                    break;
                case ThrottleLevelerSlot.FlexMct:
                    ManThrType = ManThrType.MCT;
                    break;
                default:
                    ManThrType = ManThrType.None;
                    break;
            }

            /*
            if (_altHoldDFunc.AltHold) {
                VerticalActiveMode = "ALT";
                LateralActiveMode = "HDG";
                IsAutoPilot1Active = true;
            }
            else {
                VerticalActiveMode = "";
                LateralActiveMode = "";
                IsAutoPilot1Active = false;
            }
            */


            switch (_autoBrake.currentAutoBrakeMode)
            {
                case AutoBrakeMode.Low:
                    IsAutoBrakeArm = true;
                    AutoBrakeMode = AutoBrakeMode.Low;
                    break;
                case AutoBrakeMode.Med:
                    IsAutoBrakeArm = true;
                    AutoBrakeMode = AutoBrakeMode.Med;
                    break;
                case AutoBrakeMode.Max:
                    IsAutoBrakeArm = true;
                    AutoBrakeMode = AutoBrakeMode.Max;
                    break;
                case AutoBrakeMode.None:
                    IsAutoBrakeArm = false;
                    AutoBrakeMode = AutoBrakeMode.None;
                    break;
                default:
                    IsAutoBrakeArm = false;
                    AutoBrakeMode = AutoBrakeMode.None;
                    break;
            }

            IsAutoBrakeActive = _autoBrake.isAutoBrakeActive;

            if (_autoBrake.isAutoBrakeActive)
            {
            }
        }

        private void UpdateAutoThrustDisplay()
        {
            ManThrRoot.SetActive((_isAutoThrustArm || !_isAutoThrustActive) && ManThrType != ManThrType.None);
            AutoBrkArmModeGameObject.SetActive(!_isAutoBrakeActive);

            var autoBrakeString = "";
            switch (AutoBrakeMode)
            {
                case AutoBrakeMode.Max:
                    autoBrakeString = "MAX";
                    break;
                case AutoBrakeMode.Med:
                    autoBrakeString = "MED";
                    break;
                case AutoBrakeMode.Low:
                    autoBrakeString = "LOW";
                    break;
            }

            AutoThrustModeText.text = IsAutoBrakeActive ? $"BRK {autoBrakeString}" : AutoThrustMode;
            AutoBrkArmModeText.text = IsAutoBrakeArm ? $"BRK {autoBrakeString}" : "";

            switch (ManThrType)
            {
                case ManThrType.TOGA:
                    ManThrText.text = "MAN\nTOGA";
                    break;
                case ManThrType.MCT:
                    ManThrText.text = "MAN\nMCT";
                    break;
                case ManThrType.FLEX:
                    ManThrText.text = "MAN\nFLX+";
                    break;
                case ManThrType.None:
                    ManThrText.text = "";
                    break;
            }
        }

        private void UpdateLateralModeDisplay()
        {
            UpdateCommonModeDisplay();
            HorizontalModeText.text = LateralActiveMode;
            HorizontalArmModeText.text = LateralArmMode;
        }

        private void UpdateVerticalModeDisplay()
        {
            UpdateCommonModeDisplay();
            VerticalModeText.text = VerticalActiveMode;
            VerticalArmModeText.text = VerticalArmMode;
        }

        private void UpdateApproachDisplay()
        {
            var approachAbilityString = "";
            switch (ApproachAbility)
            {
                case ApproachAbility.Cat1:
                    approachAbilityString += "CAT 1";
                    break;
                case ApproachAbility.Cat2:
                    approachAbilityString += "CAT 2";
                    break;
                case ApproachAbility.Cat3:
                    approachAbilityString += "CAT 3";
                    break;
            }

            if (ApproachMinimumType != ApproachMinimumType.None && ApproachMinimumHeight > 0)
            {
                var approachMinimumTypeString = "";
                switch (ApproachMinimumType)
                {
                    case ApproachMinimumType.BARO:
                        approachMinimumTypeString = "BARO";
                        break;
                    case ApproachMinimumType.RADIO:
                        approachMinimumTypeString = "RADIO";
                        break;
                }

                ApproachMinimumText.text =
                    $"{approachMinimumTypeString} <color=#38FFFE>{ApproachMinimumHeight}</color>";
            }

            if (ApproachAbility == ApproachAbility.Cat3 && (IsAutoPilot1Active || IsAutoPilot2Active))
            {
                var channels = "\nSINGLE";
                if (IsAutoPilot1Active && IsAutoPilot2Active)
                    channels = "\nDUAL";

                approachAbilityString += channels;
            }

            ApproachAbilityText.text = approachAbilityString;
        }

        private void UpdateAutopilotStatusDisplay()
        {
            AutoThrustGameObject.SetActive(_isAutoThrustActive);
            AutoThrustText.text = IsAutoThrustArm ? $"<color={AirbusAvionicsTheme.Blue}>A/THR</color>" : "A/THR";

            if (IsAutoPilot1Active && IsAutoPilot2Active)
                AutoPilotText.text = "AP1+2";
            else if (IsAutoPilot1Active)
                AutoPilotText.text = "AP1";
            else if (IsAutoPilot2Active)
                AutoPilotText.text = "AP2";
            else
                AutoPilotText.text = "";

            if (IsFlightDirector1Active && IsFlightDirector2Active)
                FlightDirectorText.text = "1 FD 2";
            else if (IsFlightDirector1Active)
                FlightDirectorText.text = "1 FD -";
            else if (IsFlightDirector2Active)
                FlightDirectorText.text = "- FD 2";
            else
                FlightDirectorText.text = "";
        }

        private void UpdateSpecialMessageDisplay()
        {
            SpecialMessageRoot.SetActive(!string.IsNullOrWhiteSpace(SpecialMessage));
            MessageText.text = SpecialMessage;

            if (!string.IsNullOrWhiteSpace(SpecialMessageColor))
                MessageText.text = $"<color={SpecialMessageRoot}>{SpecialMessage}</color>";
        }

        private void UpdateCommonModeDisplay()
        {
            var isCommon = !string.IsNullOrWhiteSpace(LateralActiveMode) &&
                           !string.IsNullOrWhiteSpace(VerticalActiveMode) &&
                           LateralActiveMode == VerticalActiveMode;
            CommonModeRoot.SetActive(isCommon);
            CommonModeText.text = isCommon ? LateralActiveMode : "";
        }

        #region UI Control

        #region Autothrust Mode

        public Text AutoThrustModeText;
        public GameObject ManThrRoot;
        public Text ManThrText;
        public GameObject AutoBrkArmModeGameObject;
        public Text AutoBrkArmModeText;

        #endregion

        #region Vertical Mode

        public Text VerticalModeText;
        public Text VerticalArmModeText;

        #endregion

        #region Lateral Mode

        public Text HorizontalModeText;
        public Text HorizontalArmModeText;

        #endregion

        #region Approach

        public Text ApproachAbilityText;
        public Text ApproachMinimumText;

        #endregion

        #region Autopilot Status

        public Text AutoPilotText;
        public Text FlightDirectorText;
        public GameObject AutoThrustGameObject;
        public Text AutoThrustText;

        #endregion

        #region Common Mode

        public GameObject CommonModeRoot;
        public Text CommonModeText;

        #endregion

        #region Special Message

        public GameObject SpecialMessageRoot;
        public Text MessageText;

        #endregion

        #endregion

        #region Property

        #region AutoThrust

        [FieldChangeCallback(nameof(IsAutoThrustArm))]
        public bool _isAutoThrustArm;

        public bool IsAutoThrustArm
        {
            get => _isAutoThrustArm;
            set
            {
                _isAutoThrustArm = value;
                UpdateAutoThrustDisplay();
                UpdateAutopilotStatusDisplay();
            }
        }

        [FieldChangeCallback(nameof(AutoThrustMode))]
        public string _autoThrustMode = "";

        public string AutoThrustMode
        {
            get => _autoThrustMode;
            set
            {
                _autoThrustMode = value;
                UpdateAutoThrustDisplay();
            }
        }

        [FieldChangeCallback(nameof(IsAutoThrustActive))]
        public bool _isAutoThrustActive;

        public bool IsAutoThrustActive
        {
            get => _isAutoThrustActive;
            set
            {
                _isAutoThrustActive = value;
                UpdateAutoThrustDisplay();
                UpdateAutopilotStatusDisplay();
            }
        }

        [FieldChangeCallback(nameof(ManThrType))]
        public ManThrType _manThrType = ManThrType.None;

        public ManThrType ManThrType
        {
            get => _manThrType;
            set
            {
                _manThrType = value;
                UpdateAutoThrustDisplay();
            }
        }

        [FieldChangeCallback(nameof(AutoBrakeMode))]
        public AutoBrakeMode _autoBrakeMode = AutoBrakeMode.None;

        public AutoBrakeMode AutoBrakeMode
        {
            get => _autoBrakeMode;
            set
            {
                _autoBrakeMode = value;
                UpdateAutoThrustDisplay();
            }
        }

        [FieldChangeCallback(nameof(IsAutoBrakeActive))]
        public bool _isAutoBrakeActive;

        public bool IsAutoBrakeActive
        {
            get => _isAutoBrakeActive;
            set
            {
                _isAutoBrakeActive = value;
                UpdateAutoThrustDisplay();
            }
        }

        [FieldChangeCallback(nameof(IsAutoBrakeArm))]
        public bool _isAutoBrakeArm;

        public bool IsAutoBrakeArm
        {
            get => _isAutoBrakeArm;
            set
            {
                _isAutoBrakeArm = value;
                UpdateAutoThrustDisplay();
            }
        }

        #endregion

        #region Vertical Mode

        [FieldChangeCallback(nameof(VerticalActiveMode))]
        public string _verticalActiveMode = "";

        public string VerticalActiveMode
        {
            get => _verticalActiveMode;
            set
            {
                _verticalActiveMode = value;
                UpdateVerticalModeDisplay();
            }
        }

        [FieldChangeCallback(nameof(VerticalArmMode))]
        public string _verticalArmMode = "";

        public string VerticalArmMode
        {
            get => _verticalArmMode;
            set
            {
                _verticalArmMode = value;
                UpdateVerticalModeDisplay();
            }
        }

        #endregion

        #region Lateral Mode

        [FieldChangeCallback(nameof(LateralActiveMode))]
        public string _lateralActiveMode = "";

        public string LateralActiveMode
        {
            get => _lateralActiveMode;
            set
            {
                _lateralActiveMode = value;
                UpdateLateralModeDisplay();
            }
        }

        [FieldChangeCallback(nameof(LateralArmMode))]
        public string _lateralArmMode = "";

        public string LateralArmMode
        {
            get => _lateralArmMode;
            set
            {
                _lateralArmMode = value;
                UpdateLateralModeDisplay();
            }
        }

        #endregion

        #region Approach

        [FieldChangeCallback(nameof(ApproachAbility))]
        public ApproachAbility _approachAbility = ApproachAbility.None;

        public ApproachAbility ApproachAbility
        {
            get => _approachAbility;
            set
            {
                _approachAbility = value;
                UpdateApproachDisplay();
            }
        }

        [FieldChangeCallback(nameof(ApproachMinimumType))]
        public ApproachMinimumType _approachMinimumType = ApproachMinimumType.None;

        public ApproachMinimumType ApproachMinimumType
        {
            get => _approachMinimumType;
            set
            {
                _approachMinimumType = value;
                UpdateApproachDisplay();
            }
        }

        [FieldChangeCallback(nameof(ApproachMinimumHeight))]
        public int _approachMinimumHeight;

        public int ApproachMinimumHeight
        {
            get => _approachMinimumHeight;
            set
            {
                _approachMinimumHeight = value;
                UpdateApproachDisplay();
            }
        }

        #endregion

        #region Autopilot Status

        #region Autopilot

        [FieldChangeCallback(nameof(IsAutoPilot1Active))]
        public bool _isAutoPilot1Active;

        public bool IsAutoPilot1Active
        {
            get => _isAutoPilot1Active;
            set
            {
                _isAutoPilot1Active = value;
                UpdateAutopilotStatusDisplay();
            }
        }


        [FieldChangeCallback(nameof(IsAutoPilot2Active))]
        public bool _isAutoPilot2Active;

        public bool IsAutoPilot2Active
        {
            get => _isAutoPilot2Active;
            set
            {
                _isAutoPilot2Active = value;
                UpdateAutopilotStatusDisplay();
            }
        }

        #endregion

        #region FlightDirector

        [FieldChangeCallback(nameof(IsFlightDirector1Active))]
        public bool _isFlightDirector1Active;

        public bool IsFlightDirector1Active
        {
            get => _isFlightDirector1Active;
            set
            {
                _isFlightDirector1Active = value;
                UpdateAutopilotStatusDisplay();
            }
        }

        [FieldChangeCallback(nameof(IsFlightDirector2Active))]
        public bool _isFlightDirector2Active;

        public bool IsFlightDirector2Active
        {
            get => _isFlightDirector2Active;
            set
            {
                _isFlightDirector2Active = value;
                UpdateAutopilotStatusDisplay();
            }
        }

        #endregion

        #endregion

        #region Special Message

        [FieldChangeCallback(nameof(SpecialMessage))]
        public string _specialMessage = "";

        public string SpecialMessage
        {
            get => _specialMessage;
            set
            {
                _specialMessage = value;
                UpdateSpecialMessageDisplay();
            }
        }

        [FieldChangeCallback(nameof(SpecialMessageColor))]
        public string _specialMessageColor = "";

        public string SpecialMessageColor
        {
            get => _specialMessageColor;
            set
            {
                _specialMessageColor = value;
                UpdateSpecialMessageDisplay();
            }
        }

        #endregion

        #endregion
    }

    public enum ManThrType
    {
        TOGA = 0,
        FLEX = 1,
        MCT = 2,
        None = 3
    }

    public enum ApproachAbility
    {
        Cat1,
        Cat2,
        Cat3,
        None
    }

    public enum ApproachMinimumType
    {
        BARO,
        RADIO,
        None
    }
}