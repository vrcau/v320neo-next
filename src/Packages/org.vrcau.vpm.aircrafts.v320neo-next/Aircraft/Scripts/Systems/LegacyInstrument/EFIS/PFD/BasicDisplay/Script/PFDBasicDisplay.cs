using JetBrains.Annotations;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider;
using VAU.V320NeoNext.Runtime.Systems.LegacyFlightDataProvider.LegacyADRIRU;
using VRC.SDKBase;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.EFIS.PFD.BasicDisplay.Script
{
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class PFDBasicDisplay : AbstractAvionicsBusClient
    {
        #region Aircraft Systems

        private DependenciesInjector _injector;

        private ADIRU _adiru;
        private RadioAltimeter.RadioAltimeter _radioAltimeter;
        private AircraftSystemData _aircraftSystemData;

        private FCU.Scripts.FCU _fcu;

        //private DFUNC_a320_FlapController _flaps;
        private SystemEventBus _eventBus;
        public FlightDirector flightDirector;

        #endregion

        private VRCPlayerApi _localPlayer;

        [Header("EFIS Indicator")] public GameObject flightDirectionIndicator;
        public GameObject landingSystemIndicator;

        public bool useRightEfis;

        private float _altitude;
        private float BankAngle;

        private float PitchAngle;
        private float RadioHeight;

        private AvionicsBusBoolDataIds _flightDirectorOnId;
        private AvionicsBusBoolDataIds _landingSystemOnId;

        public bool IsFlightDirectorOn
        {
            get => _ReadBool(_flightDirectorOnId);
            set => _WriteAndNotifyBool(_flightDirectorOnId, value);
        }

        public bool IsLandingSystemOn
        {
            get => _ReadBool(_landingSystemOnId);
            set => _WriteAndNotifyBool(_landingSystemOnId, value);
        }

        private void Start()
        {
            _injector = DependenciesInjector.GetInstance(this);

            _adiru = _injector.adiru;
            _radioAltimeter = _injector.radioAltimeter;
            _aircraftSystemData = _injector.equipmentData;
            _fcu = _injector.fcu;
            //_flaps = _injector.flaps;

            _localPlayer = Networking.LocalPlayer;
        }

        protected override void _OnAvionicsBusStart()
        {
            _flightDirectorOnId = useRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn;
            _landingSystemOnId = useRightEfis
                ? AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_LandingSystemOn
                : AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn;

            var isFlightDirectionOn = IsFlightDirectorOn;
            var isLandingSystemOn = IsLandingSystemOn;

            SetActiveIfChanged(flightDirectionIndicator, isFlightDirectionOn);
            SetActiveIfChanged(flightDirectorUI, isFlightDirectionOn);
            SetActiveIfChanged(landingSystem, isLandingSystemOn);
            SetActiveIfChanged(landingSystemIndicator, isLandingSystemOn);

            _SubscribeBool(_flightDirectorOnId, nameof(_OnFlightDirectorOnChanged));
            _SubscribeBool(_landingSystemOnId, nameof(_OnLandingSystemOnChanged));
        }

        public void _OnFlightDirectorOnChanged()
        {
            var isFlightDirectionOn = IsFlightDirectorOn;
            SetActiveIfChanged(flightDirectionIndicator, isFlightDirectionOn);
            SetActiveIfChanged(flightDirectorUI, isFlightDirectionOn);
            flightDirector.isFDOn = isFlightDirectionOn;
            //flightDirectorFail.SetActive(isFlightDirectionOn);
        }

        public void _OnLandingSystemOnChanged()
        {
            var isLandingSystemOn = IsLandingSystemOn;
            SetActiveIfChanged(landingSystem, isLandingSystemOn);
            SetActiveIfChanged(landingSystemIndicator, isLandingSystemOn);
        }

        #region Math

        private static float Remap01(float value, float valueMin, float valueMax)
        {
            value = Mathf.Clamp01((value - valueMin) / (valueMax - valueMin));
            return value;
        }

        private static void SetActiveIfChanged(GameObject target, bool active)
        {
            if (target.activeSelf != active)
                target.SetActive(active);
        }

        #endregion

        #region UI Elements

        [Header("UI Elements")] public GameObject VSbackground;

        public Text VSText;
        public Text RadioHeightText;
        public Text MeterAltitudeText;
        public Text MachNumberText;

        public GameObject TargetSpeedTop;
        public Text TargetSpeedTopText;
        public GameObject TargetSpeedBottom;
        public Text TargetSpeedBottomText;

        public GameObject landingSystem;

        public GameObject flightDirectorUI;
        public GameObject flightDirectorFail;
        public GameObject flightDirectorPitchBarObject;
        public GameObject flightDirectorRollBarObject;
        public GameObject flightDirectorYawBarObject;
        public GameObject flightDirectorFpdTargetObject;

        [Header("Speed element")] public GameObject[] disableOnGround;

        public GameObject[] enableOnGround;

        public GameObject pilotInputDisplay;

        #endregion

        #region Indicator Settings

        [Header("Indicator Settings")] [Tooltip("仪表的动画控制器")]
        public Animator IndicatorAnimator;

        [Header("下面的量程都是单侧的")] [Tooltip("速度表最大量程(节)")]
        public float MAXSPEED = 600f;

        [Tooltip("俯仰角最大量程(度)")] public float MAXPITCH = 90f;

        [Tooltip("滚转角最大量程(度)")] public float MAXBANK = 180f;

        [Tooltip("高度表最大量程(英尺)")] public float MAXALT = 99990f;

        [Tooltip("标高指示范围")] public float MAXRHE = 600f;

        [Tooltip("速度趋势指示范围")] public float MAXSPDTRND = 42f;

        [Header("对于数字每一位都需要单独动画的仪表")] public bool altbybit = true;

        [Tooltip("一些罗盘动画起始角度并不为0")] public float HDGoffset = 180;

        [Tooltip("爬升率最大量程(英尺/分钟)")] public float MAXVS = 6000;

        //侧滑这个数值先固定着
        [Tooltip("最大侧滑角")] public float MAXSLIPANGLE = 40;

        [Tooltip("最大垂直侧滑")] public float MAXTRACKPITCH = 25;

        #endregion

        #region Animation Hashs

        // animator strings that are sent every frame are converted to int for optimization
        private readonly int AIRSPEED_HASH = Animator.StringToHash("AirSpeedNormalize");
        private readonly int AIRSPEED_SECLECT_HASH = Animator.StringToHash("AirSpeedSelectNormalize");
        private readonly int PITCH_HASH = Animator.StringToHash("PitchAngleNormalize");
        private readonly int BANK_HASH = Animator.StringToHash("BankAngleNormalize");
        private readonly int ALT_HASH = Animator.StringToHash("AltitudeNormalize");
        private readonly int ALT10_HASH = Animator.StringToHash("Altitude10Normalize");
        private readonly int ALT100_HASH = Animator.StringToHash("Altitude100Normalize");
        private readonly int ALT1000_HASH = Animator.StringToHash("Altitude1000Normalize");
        private readonly int ALT10000_HASH = Animator.StringToHash("Altitude10000Normalize");
        private readonly int ROC_HASH = Animator.StringToHash("VerticalSpeedNormalize");
        private readonly int HEADING_HASH = Animator.StringToHash("HeadingNormalize");
        private readonly int SLIP_ANGLE_HASH = Animator.StringToHash("SlipAngleNormalize");
        private readonly int RH_HASH = Animator.StringToHash("RHNormalize");
        private readonly int TRKPCH_HASH = Animator.StringToHash("TRKPCHNormalize");
        private readonly int VMAX_HASH = Animator.StringToHash("VMAXNormalize");
        private readonly int VSW_HASH = Animator.StringToHash("VSWNormalize");
        private readonly int VFE_NEXT_HASH = Animator.StringToHash("VFENEXTNormalize");
        private readonly int VLS_HASH = Animator.StringToHash("VLSNormalize");
        private readonly int VPROT_Hash = Animator.StringToHash("VAlphaProtection");
        private readonly int VMaxAlpha_Hash = Animator.StringToHash("VMaxAlpha");
        private readonly int INPUT_X_HASH = Animator.StringToHash("PilotInputX");
        private readonly int INPUT_Y_HASH = Animator.StringToHash("PilotInputY");
        private readonly int SPEED_TREND = Animator.StringToHash("SpeedTrend");

        private readonly int animHashFDVer = Animator.StringToHash("FD_ver");
        private readonly int animHashFDHor = Animator.StringToHash("FD_hor");

        #endregion

        #region Update

        private float _lastUpdateAt;

        private void LateUpdate()
        {
            var currentTime = Time.time;
            if (currentTime - _lastUpdateAt < 0.0333f) // 30fps
            {
                return;
            }

            _lastUpdateAt = currentTime;
            
            //这里可以用来做仪表更新延迟之类的逻辑
            PitchAngle = _adiru.irs.pitch;
            BankAngle = _adiru.irs.bank;
            RadioHeight = _radioAltimeter.radioAltitude;
            //AirSpeed
            UpdateAirspeed();
            //Altitude
            UpdateAltitude();
            //RH
            UpdateRadioAltitude();
            //VS
            UpdateVerticalSpeed();
            //Heading
            UpdateHeading();
            //Bank
            UpdateBank();
            //Pitch
            UpdatePitch();
            //Slip
            UpdateSlip();
            //TrackPitch
            UpdateTrackPitch();

            UpdateMachNumber();

            UpdatePilotInput();

            UpdateFD();
        }

        #region Speed

        // F and S
        // public int SSpeed = 178;
        // public int FSpeed = 137;

        public int GreenDotSpeed = 195;
        private bool _lastOnGroundState;

        private void UpdateAirspeed()
        {
            var isAircraftGrounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            if (_lastOnGroundState != isAircraftGrounded)
            {
                _lastOnGroundState = isAircraftGrounded;
                foreach (var item in disableOnGround) SetActiveIfChanged(item, !isAircraftGrounded);
                foreach (var item in enableOnGround) SetActiveIfChanged(item, isAircraftGrounded);
            }

            var IAS = _adiru.adr.instrumentAirSpeed;
            IndicatorAnimator.SetFloat(AIRSPEED_HASH, IAS / MAXSPEED);

            #region Target Speed

            IndicatorAnimator.SetFloat(AIRSPEED_SECLECT_HASH, _fcu.targetSpeed / 500f);

            TargetSpeedTopText.text = _fcu.targetSpeed.ToString();
            TargetSpeedBottomText.text = _fcu.targetSpeed.ToString();

            SetActiveIfChanged(TargetSpeedBottom, _adiru.adr.instrumentAirSpeed - _fcu.targetSpeed > 45);
            SetActiveIfChanged(TargetSpeedTop, _fcu.targetSpeed - _adiru.adr.instrumentAirSpeed > 45);

            #endregion

            #region Speed Trend

            var deltaAirSpeed = 
                _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeedDetla);
            IndicatorAnimator.SetFloat(SPEED_TREND,
                Remap01(Mathf.Abs(deltaAirSpeed) > 5 ? deltaAirSpeed : 0, -MAXSPDTRND, MAXSPDTRND));

            #endregion

            #region VMAX

            var VMAX = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            IndicatorAnimator.SetFloat(VMAX_HASH, VMAX / 360f);

            #endregion

            #region VSW

            var VSW = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_Stall_Warning_Speed);
            IndicatorAnimator.SetFloat(VSW_HASH, VSW / 300f);

            #endregion

            #region VProt & VMaxAlpha

            var vProt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_AlphaProtectionSpeed);
            var vMaxAlpha = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxAlphaSpeed);

            IndicatorAnimator.SetFloat(VPROT_Hash, vProt / 640f);
            IndicatorAnimator.SetFloat(VMaxAlpha_Hash, vMaxAlpha / 640f);

            #endregion

            #region VFE NEXT

            var flaps = _aircraftSystemData.Flap;
            var VFENext = flaps.speedLimits[1]; //0
            switch (flaps.targetDetentIndex)
            {
                case 1: //1
                    VFENext = flaps.speedLimits[3];
                    break;
                case 3:
                    VFENext = flaps.speedLimits[4];
                    break;
                case 4:
                    VFENext = flaps.speedLimits[5];
                    break;
            }

            IndicatorAnimator.SetFloat(VFE_NEXT_HASH, VFENext / 240f);

            #endregion

            #region VLS

            var VLS = _ReadFloat(AvionicsBusFloatDataIds.v32NN_Frequent_FAC_1_LowestSelectableSpeed);
            IndicatorAnimator.SetFloat(VLS_HASH, VLS / 200f);

            #endregion
        }

        private void UpdateMachNumber()
        {
            if (_adiru.adr.mach > 0.5f)
            {
                SetActiveIfChanged(MachNumberText.gameObject, true);
                MachNumberText.text = "." + (_adiru.adr.mach * 100f).ToString("f0");
            }
            else
            {
                SetActiveIfChanged(MachNumberText.gameObject, false);
            }
        }

        #endregion

        #region Altitude

        private void UpdateAltitude()
        {
            //默认都会写Altitude
            _altitude = _adiru.adr.pressureAltitude;
            IndicatorAnimator.SetFloat(ALT_HASH, _altitude / MAXALT);

            var meterAltitude = (int)(_altitude / 3.28084f);
            MeterAltitudeText.text = $"{meterAltitude - meterAltitude % 10} <color=#FFFFFF>M</color>";

            if (!altbybit) return;
            IndicatorAnimator.SetFloat(ALT10_HASH, _altitude % 100 / 100f);
            IndicatorAnimator.SetFloat(ALT100_HASH, (int)(_altitude / 100f) % 10 / 10f);
            IndicatorAnimator.SetFloat(ALT1000_HASH, (int)(_altitude / 1000f) % 10 / 10f);
            IndicatorAnimator.SetFloat(ALT10000_HASH, (int)(_altitude / 10000f) % 10 / 10f);
        }

        private void UpdateRadioAltitude()
        {
            if (!_radioAltimeter.isAvailable | RadioHeight > 2500f)
            {
                SetActiveIfChanged(RadioHeightText.gameObject, false);
            }
            else
            {
                SetActiveIfChanged(RadioHeightText.gameObject, true);
                RadioHeightText.text = RadioHeight.ToString("f0");
                var RadioAltitudeNormal = Remap01(RadioHeight, -MAXRHE, MAXRHE);
                IndicatorAnimator.SetFloat(RH_HASH, RadioAltitudeNormal);
            }
        }

        #endregion

        private void UpdateVerticalSpeed()
        {
            var verticalSpeed = _adiru.adr.verticalSpeed;
            var VerticalSpeedNormal = Remap01(_adiru.adr.verticalSpeed, -MAXVS, MAXVS);
            IndicatorAnimator.SetFloat(ROC_HASH, VerticalSpeedNormal);
            if (Mathf.Abs(verticalSpeed) > 200)
            {
                SetActiveIfChanged(VSbackground, true);
                if (Mathf.Abs(verticalSpeed) > 6000)
                    VSText.color = new Color(0.91373f, 0.54901f, 0);
                else if (1000 < RadioHeight && RadioHeight < 2000 && Mathf.Abs(verticalSpeed) > 2000)
                    VSText.color = new Color(0.91373f, 0.54901f, 0);
                else if (RadioHeight < 1200 && Mathf.Abs(verticalSpeed) > 1200)
                    VSText.color = new Color(0.91373f, 0.54901f, 0);
                else
                    VSText.color = new Color(0, 1, 0);

                VSText.text = Mathf.Abs(verticalSpeed / 100).ToString("f0");
            }
            else
            {
                SetActiveIfChanged(VSbackground, false);
            }
        }

        private void UpdateHeading()
        {
            IndicatorAnimator.SetFloat(HEADING_HASH, (_adiru.irs.heading - HDGoffset + 360) % 360 / 360f);
        }

        private void UpdatePitch()
        {
            //玄学问题，Pitch 跟 Bank 调用不了Remap01??
            //可能不是玄学问题，Pitch与Bank可能为负数值
            var PitchAngleNormal = Mathf.Clamp01((PitchAngle + MAXPITCH) / (MAXPITCH + MAXPITCH));
            IndicatorAnimator.SetFloat(PITCH_HASH, PitchAngleNormal);
        }

        private void UpdateBank()
        {
            var BankAngleNormal = Mathf.Clamp01((BankAngle + MAXBANK) / (MAXBANK + MAXBANK));
            IndicatorAnimator.SetFloat(BANK_HASH, BankAngleNormal);
        }

        private void UpdateSlip()
        {
            IndicatorAnimator.SetFloat(SLIP_ANGLE_HASH,
                Mathf.Clamp01((_adiru.irs.trackSlipAngle + MAXSLIPANGLE) / (MAXSLIPANGLE + MAXSLIPANGLE)));
        }

        private void UpdateTrackPitch()
        {
            IndicatorAnimator.SetFloat(TRKPCH_HASH,
                Mathf.Clamp01((_adiru.irs.trackPitchAngle + MAXTRACKPITCH) / (MAXTRACKPITCH + MAXTRACKPITCH)));
        }

        private Vector3 ownerRotationInputs;

        private void UpdatePilotInput()
        {
            SetActiveIfChanged(pilotInputDisplay,
                _aircraftSystemData.isAircraftGrounded &&
                (_aircraftSystemData.isEngine1Avail || _aircraftSystemData.isEngine2Avail));

            if (!pilotInputDisplay.activeSelf) return;

            var rotationInputs = _aircraftSystemData.pilotInput;
            if (_aircraftSystemData.isOwner)
            {
                if (_localPlayer.IsUserInVR())
                {
                    ownerRotationInputs = rotationInputs;
                }
                else
                {
                    // prevent instant movement in desktop mode
                    ownerRotationInputs = Vector3.MoveTowards(ownerRotationInputs, rotationInputs, 7 * Time.deltaTime);
                }

                IndicatorAnimator.SetFloat(INPUT_Y_HASH, ownerRotationInputs.x * 0.5f + 0.5f);
                IndicatorAnimator.SetFloat(INPUT_X_HASH, ownerRotationInputs.z * 0.5f + 0.5f);

                return;
            }

            IndicatorAnimator.SetFloat(INPUT_Y_HASH, rotationInputs.x * 0.5f + 0.5f);
            IndicatorAnimator.SetFloat(INPUT_X_HASH, rotationInputs.z * 0.5f + 0.5f);
        }

        private void UpdateFD()
        {
            if (flightDirector == null) return;

            // 1. 驱动 FD 运算逻辑（传入 PFD 当前解算的姿态数据）
            flightDirector.UpdateFDLogic(_adiru.adr.instrumentAirSpeed,
                _adiru.adr.verticalSpeed, PitchAngle, BankAngle,
                _adiru.irs.trackPitchAngle,
                _adiru.irs.trackSlipAngle,
                _adiru.irs.heading,
                _adiru.adr.pressureAltitude,
                RadioHeight,
                _aircraftSystemData.isAircraftGrounded);

            // 2. 将归一化偏转参数传给 Animator
            if (IndicatorAnimator != null)
            {
                IndicatorAnimator.SetFloat(animHashFDVer, flightDirector.fdVerNormalized);
                IndicatorAnimator.SetFloat(animHashFDHor, flightDirector.fdHorNormalized);
            }

            // 3. 更新 UI 显示与隐藏模式 (Crossbars vs FPD 绿鸟模式)
            if (!flightDirector.isFPDMode)
            {
                // 十字杆模式
                if (flightDirectorPitchBarObject != null)
                    SetActiveIfChanged(flightDirectorPitchBarObject, flightDirector.isPitchBarVisible);
                if (flightDirectorRollBarObject != null)
                    SetActiveIfChanged(flightDirectorRollBarObject, flightDirector.isRollBarVisible);
                if (flightDirectorYawBarObject != null)
                    SetActiveIfChanged(flightDirectorYawBarObject, flightDirector.isYawBarVisible);
                if (flightDirectorFpdTargetObject != null) SetActiveIfChanged(flightDirectorFpdTargetObject, false);
            }
            else
            {
                // FPD (TRK-FPA) 绿鸟指引圈模式
                if (flightDirectorPitchBarObject != null) SetActiveIfChanged(flightDirectorPitchBarObject, false);
                if (flightDirectorRollBarObject != null) SetActiveIfChanged(flightDirectorRollBarObject, false);
                if (flightDirectorYawBarObject != null) SetActiveIfChanged(flightDirectorYawBarObject, false);
                if (flightDirectorFpdTargetObject != null)
                    SetActiveIfChanged(flightDirectorFpdTargetObject,
                        flightDirector.isPitchBarVisible || flightDirector.isRollBarVisible);
            }
        }

        #endregion

        #region Touch Switch Event

        [PublicAPI]
        public void ToggleFlightDirection()
        {
            IsFlightDirectorOn = !IsFlightDirectorOn;
        }

        [PublicAPI]
        public void ToggleLandingSystem()
        {
            IsLandingSystemOn = !IsLandingSystemOn;
        }

        #endregion
    }
}