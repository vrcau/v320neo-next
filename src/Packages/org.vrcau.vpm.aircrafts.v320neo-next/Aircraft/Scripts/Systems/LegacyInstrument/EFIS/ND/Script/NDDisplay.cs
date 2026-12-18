using System;
using JetBrains.Annotations;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.EfisControl;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider.LegacyADRIRU;
using VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.Utils;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.EFIS.ND.Script
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class NDDisplay : AbstractAvionicsBusClient
    {
        private const float MAX_SLIP_ANGLE = 50;

        private int _mainDataSource = 1;

        public bool useRightEfis;

        private AvionicsBusByteDataIds _navigationDisplayPageId;
        private AvionicsBusByteDataIds _navigationDisplayFilterId;

        private AvionicsBusIntDataIds _mainVorFreqKhzId;
        private AvionicsBusIntDataIds _mainVorCourseId;
        private AvionicsBusStringDataIds _mainVorIdentityId;

        private NavigationDisplayPage NavigationDisplayPage
        {
            get => (NavigationDisplayPage)Convert.ToInt32(_ReadByte(_navigationDisplayPageId));
            set => _WriteAndNotifyByte(_navigationDisplayPageId, Convert.ToByte(value));
        }

        private NavigationDisplayFilter NavigationDisplayMapFilterType
        {
            get => (NavigationDisplayFilter)Convert.ToInt32(_ReadByte(_navigationDisplayFilterId));
            set => _WriteAndNotifyByte(_navigationDisplayFilterId, Convert.ToByte(value));
        }

        [Tooltip("仪表的动画控制器")] public Animator IndicatorAnimator;

        private DependenciesInjector _injector;

        private MapDisplay[] _mapDisplays;

        private ADIRU _adiru;
        private SystemEventBus _eventBus;

        public Transform receiverTransform;

        protected override void _OnAvionicsBusStart()
        {
            if (useRightEfis)
            {
                _navigationDisplayPageId =
                    AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayPage;
                _navigationDisplayFilterId =
                    AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayFilter;
                _mainVorFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveFrequencyKhz;
                _mainVorCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_2_ActiveCourseDeg;
                _mainVorIdentityId = AvionicsBusStringDataIds.V32NN_Infrequent_VOR_2_Identity;
                _mainDataSource = 2;
            }
            else
            {
                _navigationDisplayPageId =
                    AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayPage;
                _navigationDisplayFilterId =
                    AvionicsBusByteDataIds.V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayFilter;
                _mainVorFreqKhzId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveFrequencyKhz;
                _mainVorCourseId = AvionicsBusIntDataIds.V32NN_Infrequent_VOR_1_ActiveCourseDeg;
                _mainVorIdentityId = AvionicsBusStringDataIds.V32NN_Infrequent_VOR_1_Identity;
                _mainDataSource = 1;
            }

            _injector = DependenciesInjector.GetInstance(this);
            _adiru = _injector.adiru;

            _mapDisplays = GetComponentsInChildren<MapDisplay>(true);

            if (!receiverTransform) receiverTransform = transform;

            foreach (var mapDisplay in _mapDisplays)
            {
                mapDisplay._Init();
            }

            UpdateNavigationDisplayPage();
            UpdateNavigationDisplayMapFilter();

            _SubscribeByte(_navigationDisplayPageId, nameof(_OnNavigationDisplayPageChanged));
            _SubscribeByte(_navigationDisplayFilterId, nameof(_OnNavigationDisplayMapFilterChanged));
        }

        public void _OnNavigationDisplayPageChanged() => UpdateNavigationDisplayPage();
        public void _OnNavigationDisplayMapFilterChanged() => UpdateNavigationDisplayMapFilter();

        #region Animation Hashs

        private readonly int HEADING_HASH = Animator.StringToHash("HeadingNormalize");
        private readonly int SLIP_ANGLE_HASH = Animator.StringToHash("SlipAngleNormalize");

        #endregion

        #region UI Elements

        [Header("UI element")] public Text TASText;

        public Text GSText;

        [Header("WayPoint & Navigation Indicatior")]
        public Text line1Text; //NI下 ILS or VOR1

        public Text line2Text; //NI下  频率
        public Text line3Text; //NI下 "CRS"
        public Text line4Text; //NI下 NAME

        [Header("Navaid indication")] public Text VOR1Name;

        public Text VOR1Dist;

        public Text VOR2Name;
        public Text VOR2Dist;

        public GameObject VOR1SelectOnly;
        public GameObject VOR2SelectOnly;
        public GameObject NavInfoIndicatior;

        public GameObject GSIndicator;

        #endregion

        #region EFIS Indicator Elements

        [Header("Pages")] public GameObject ARCPage;

        public GameObject VORPage;
        public GameObject ILSPage;

        #endregion

        #region Update

        private readonly float UPDATE_INTERVAL = UpdateIntervalUtil.GetUpdateIntervalFromFPS(30);
        private float _lastUpdate;

        private void LateUpdate()
        {
            if (!UpdateIntervalUtil.CanUpdate(ref _lastUpdate, UPDATE_INTERVAL)) return;

            UpdateHeading();
            UpdateSlip();
            TASText.text = _adiru.adr.trueAirSpeed.ToString("f0");
            GSText.text = _adiru.irs.groundSpeed.ToString("f0");

            UpdateNavigation();
        }

        private void UpdateHeading()
        {
            IndicatorAnimator.SetFloat(HEADING_HASH, _adiru.irs.heading / 360f);
        }

        private void UpdateSlip()
        {
            IndicatorAnimator.SetFloat(SLIP_ANGLE_HASH,
                Mathf.Clamp01((_adiru.irs.trackSlipAngle + MAX_SLIP_ANGLE) / (MAX_SLIP_ANGLE + MAX_SLIP_ANGLE)));
        }

        #region Navaid

        private void UpdateNavigation()
        {
            var vor1Flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_VOR_1_StatusFlags);
            var vor2Flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_VOR_2_StatusFlags);

            var vor1Tuned = (vor1Flags & (byte)VorStatusFlags.Tuned) != 0;
            var vor2Tuned = (vor2Flags & (byte)VorStatusFlags.Tuned) != 0;

            VOR1SelectOnly.SetActive(vor1Tuned);
            VOR2SelectOnly.SetActive(vor2Tuned);

            NavInfoIndicatior.SetActive(vor2Tuned);

            UpdateNavigationInfo(vor1Flags, vor2Flags);
        }

        private void UpdateNavigationInfo(byte vor1Flags, byte vor2Flags)
        {
            if (NavigationDisplayPage != NavigationDisplayPage.Plan)
            {
                if ((vor1Flags & (byte)VorStatusFlags.Tuned) != 0)
                {
                    var vor1Id = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_VOR_1_Identity);
                    VOR1Name.text = string.IsNullOrEmpty(vor1Id) ? "---" : vor1Id;
                    VOR1Dist.text = (vor1Flags & (byte)VorStatusFlags.DmeValid) != 0
                        ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_VOR_1_DmeDistanceNm).ToString("f2")
                        : "--.-";
                }

                if ((vor2Flags & (byte)VorStatusFlags.Tuned) != 0)
                {
                    var vor2Id = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_VOR_2_Identity);
                    VOR2Name.text = string.IsNullOrEmpty(vor2Id) ? "---" : vor2Id;
                    VOR2Dist.text = (vor2Flags & (byte)VorStatusFlags.DmeValid) != 0
                        ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_VOR_2_DmeDistanceNm).ToString("f2")
                        : "--.-";
                }
            }

            switch (NavigationDisplayPage)
            {
                case NavigationDisplayPage.Ils:
                    line1Text.text = $"ILS{_mainDataSource}";
                    var mmrFreqKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz);
                    if (mmrFreqKhz > 0)
                    {
                        var mmrCourse = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveCourseDeg);
                        var mmrIdentity = _ReadString(AvionicsBusStringDataIds.V32NN_Infrequent_MMR_1_Identity);
                        var displayIdentity = string.IsNullOrEmpty(mmrIdentity) ? "---" : mmrIdentity;

                        line2Text.text =
                            $"<color={AirbusAvionicsTheme.Carmine}>{(mmrFreqKhz * 0.001f):f2}</color>";
                        line3Text.text =
                            $"CRS <color={AirbusAvionicsTheme.Carmine}>{mmrCourse:000}</color> <color={AirbusAvionicsTheme.Blue}>°</color>";
                        line4Text.text =
                            $"<color={AirbusAvionicsTheme.Carmine}>{displayIdentity}</color>";
                    }
                    else
                    {
                        line2Text.text = $"<color={AirbusAvionicsTheme.Carmine}>---.--</color>";
                        line3Text.text =
                            $"CRS <color={AirbusAvionicsTheme.Carmine}>---</color> <color={AirbusAvionicsTheme.Blue}>°</color>";
                        line4Text.text = $"<color={AirbusAvionicsTheme.Carmine}>---</color>";
                    }

                    break;
                case NavigationDisplayPage.Vor:
                    line1Text.text = $"VOR{_mainDataSource}";
                    var mainVorFreqKhz = _ReadInt(_mainVorFreqKhzId);
                    if (mainVorFreqKhz > 0)
                    {
                        var mainVorCourse = _ReadInt(_mainVorCourseId);
                        var mainVorIdentity = _ReadString(_mainVorIdentityId);
                        line2Text.text = (mainVorFreqKhz * 0.001f).ToString("f2");
                        line3Text.text = $"CRS {mainVorCourse:000}°";
                        line4Text.text = string.IsNullOrEmpty(mainVorIdentity) ? "---" : mainVorIdentity;
                    }
                    else
                    {
                        line2Text.text = "---.--";
                        line3Text.text = "CRS ---°";
                        line4Text.text = "---";
                    }

                    break;
            }
        }

        #endregion

        #endregion

        #region Navigation Display Pages

        private void UpdateNavigationDisplayPage()
        {
            ARCPage.SetActive(false);
            VORPage.SetActive(false);
            ILSPage.SetActive(false);

            switch (NavigationDisplayPage)
            {
                case NavigationDisplayPage.Ils:
                    ILSPage.SetActive(true);
                    break;
                case NavigationDisplayPage.Vor:
                    VORPage.SetActive(true);
                    break;
                case NavigationDisplayPage.Arc:
                    ARCPage.SetActive(true);
                    break;
                default:
                    //ARCPage.SetActive(true);
                    NavigationDisplayPage =
                        (NavigationDisplayPage)(((int)NavigationDisplayPage + 1) % 5); //页面为空的话自动跳到下一个页面
                    break;
            }
        }

        [PublicAPI]
        public void NDPageNextLocal()
        {
            SetNdPage((int)NavigationDisplayPage + 1);
        }

        [PublicAPI]
        public void NDPagePrevLocal()
        {
            SetNdPage((int)NavigationDisplayPage - 1);
        }

        [PublicAPI]
        public void NDPageChangeLocal()
        {
            // for one direction
            SetNdPage(((int)NavigationDisplayPage + 1) % 5);
        }

        private void SetNdPage(int pageIndex)
        {
            if (pageIndex < 0)
            {
                NavigationDisplayPage = NavigationDisplayPage.Plan;
                return;
            }

            if (pageIndex > (int)NavigationDisplayPage.Plan + 1)
            {
                NavigationDisplayPage = NavigationDisplayPage.Ils;
                return;
            }

            NavigationDisplayPage = (NavigationDisplayPage)pageIndex;
        }

        #endregion

        #region EFIS

        private void SetVisibilityType(NavigationDisplayFilter visibilityType)
        {
            Debug.Log(nameof(SetVisibilityType) + " " + visibilityType);
            NavigationDisplayMapFilterType = visibilityType;
        }

        private void UpdateNavigationDisplayMapFilter()
        {
            Debug.Log(nameof(UpdateNavigationDisplayMapFilter) + " " + NavigationDisplayMapFilterType);
            foreach (var mapDisplay in _mapDisplays)
                mapDisplay.SetVisibilityType(NavigationDisplayMapFilterType);
        }

        // For TouchSwitch Event
        [PublicAPI]
        public void ToggleVisibilityTypeCSTR()
        {
            ToggleVisibilityType(NavigationDisplayFilter.Constraint);
        }

        [PublicAPI]
        public void ToggleVisibilityTypeWPT()
        {
            Debug.Log(nameof(ToggleVisibilityTypeWPT));
            ToggleVisibilityType(NavigationDisplayFilter.Waypoint);
        }

        [PublicAPI]
        public void ToggleVisibilityTypeVORD()
        {
            Debug.Log(nameof(ToggleVisibilityTypeVORD));
            ToggleVisibilityType(NavigationDisplayFilter.VorDme);
        }

        [PublicAPI]
        public void ToggleVisibilityTypeNDB()
        {
            ToggleVisibilityType(NavigationDisplayFilter.Ndb);
        }

        [PublicAPI]
        public void ToggleVisibilityTypeAPPT()
        {
            ToggleVisibilityType(NavigationDisplayFilter.Airport);
        }

        [PublicAPI]
        private void ToggleVisibilityType(NavigationDisplayFilter type)
        {
            SetVisibilityType(NavigationDisplayMapFilterType == type ? NavigationDisplayFilter.None : type);
        }

        #endregion
    }
}
