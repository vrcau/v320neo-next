using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.Navigation.RadioNavCommon;

namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.FlightDirector.ModeLogic
{
    /// <summary>
    /// ATA 22 飞行方式状态机（仅 Owner 裁决）：
    /// 管理横向/纵向 Active 与 Armed 模式、Basic Mode、双 FD 关重开重置、ALT* 动态捕获、
    /// V/S-FPA 速度保护回退、HDG-VS ↔ TRK-FPA 无缝切换、AP1/AP2 接通与保护脱开、
    /// A/THR 期望模式请求以及 FD 指引杆显隐裁决。
    /// <para>
    /// 无 SRS/RWY 的 Phase 1 中，起飞离地前保持模式为 None，直到飞行员接通 AP、拉出旋钮或在空中重开 FD 才进入制导模式，
    /// 以避免人工起飞抬轮阶段产生非预期指引杆指令。
    /// </para>
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    [DefaultExecutionOrder(AircraftScriptsExecutionOrder.FlightModeController)]
    public sealed class FlightModeController : AbstractAvionicsBusClient
    {
        [Header("--- Altitude Capture ---")]
        public float altImmediateHoldBandFt = 100f;
        public float altCaptureDecelG = 0.14f;
        public float altCaptureSlopeKp = 10.0f;
        public float altCaptureResponseTimeSec = 0.8f;
        public float minCaptureLeadFt = 30f;
        public float maxCaptureLeadFt = 1200f;
        public float altStarExitDeltaFt = 250f;
        public float altLockBandFt = 25f;
        public float altLockMaxVsFpm = 200f;
        public float altStarSettleBandFt = 30f;
        public float altStarSettleTimeSec = 1.5f;
        public float altChangeCaptureInhibitSec = 3.0f;
        public float altArmUnlockDeltaFt = 250f;

        [Header("--- AP Engagement & Protection ---")]
        public float minAirborneTimeForApSec = 2.0f;
        public float pilotOverrideThreshold = 0.5f;
        public float pilotOverrideYawThreshold = 0.6f;
        public float pilotOverrideHoldSec = 0.15f;
        public float manualTrimOverrideHoldSec = 0.25f;
        public float manualTrimOverrideDeltaDeg = 0.5f;
        public float apMaxPitchUpDeg = 25f;
        public float apMaxPitchDownDeg = -15f;
        public float apMaxBankDeg = 45f;
        public float fdMinRadioAltitudeFt = 30f;

        [Header("--- Speed Protection Reversion ---")]
        public float lowSpeedReversionMarginKt = 2f;
        public float highSpeedReversionMarginKt = 2f;
        public float speedTrendTriggerKt = 0.5f;

        [Header("--- Takeoff / Go-Around (SRS) & Airborne Fallback ---")]
        public float airborneFallbackDelaySec = 5.0f;
        public float srsToDefaultV2Kt = 145f;
        public float srsToVlsOffsetKt = 8f;
        public float srsToAirborneIncrementKt = 10f;
        public float srsGaFallbackVlsKt = 135f;
        public float srsGaVappVlsMarginKt = 5f;
        public float srsGaMaxAboveVlsKt = 25f;
        public float srsMaxBelowVmaxKt = 5f;
        public float takeoffAccelHeightFt = 1500f;
        public float goAroundAccelHeightFt = 1500f;
        public float goAroundMaxGroundTimeSec = 30f;
        public float srsGaMinModeChangeRaFt = 100f;
        public float srsAltCaptureMinRaFt = 400f;
        public float flxMctDetentThreshold = 0.93f;
        public float togaDetentThreshold = 0.98f;

        [Header("--- Approach (ILS CAT 1) ---")]
        public float minApproachArmRaFt = 400f;
        public float ilsTuningFreezeRaFt = 700f;
        public float landModeEngageRaFt = 400f;
        public float locDotDeg = 0.8f;
        public float locCaptureMaxDots = 2.3f;
        public float locSmallAngleCaptureDots = 1.3f;
        public float locSmallAngleDeg = 15f;
        public float locMaxInterceptAngleDeg = 115f;
        public float locCaptureBankRefDeg = 20f;
        public float locCaptureLeadTimeSec = 2.5f;
        public float locEstablishedDevDeg = 0.2f;
        public float locEstablishedTrackErrDeg = 3.0f;
        public float locEstablishedHoldSec = 2.0f;
        public float gsDotDeg = 0.4f;
        public float gsCaptureMaxDots = 2.0f;
        public float gsCaptureBelowDots = 0.55f;
        public float gsCaptureAboveDots = 0.75f;
        public float gsEstablishedMinTimeSec = 15.0f;
        public float gsEstablishedDevDeg = 0.1333f;
        public float signalLossRevertSec = 1.0f;

        [Header("--- Heading Preselection ---")]
        public float headingPreselectTimeoutSec = 45.0f;

        [Header("--- Autoland (FLARE / ROLL OUT / Capability) ---")]
        public float flareEngageBaseRaFt = 40f;
        public float flareEngageMinRaFt = 30f;
        public float flareEngageMaxRaFt = 60f;
        public float flareNominalSinkFpm = 700f;
        public float flareVsLeadSec = 1.0f;
        public float retardIdleRaFt = 30f;
        public float fdYawBarMaxRaFt = 30f;
        public float capabilityMemorizeRaFt = 200f;
        public float rollOutExitTrackDiffDeg = 20f;
        public float rollOutExitHoldSec = 0.3f;
        public float rollOutTrackMinGsKt = 15f;

        // Owner 内部状态缓存
        private AutoFlightLateralMode _lateralActiveMode;
        private AutoFlightLateralMode _lateralArmedMode;
        private AutoFlightVerticalMode _verticalActiveMode;
        private AutoFlightVerticalMode _verticalArmedMode;
        private AutoThrustRequestedMode _autoThrustRequestedMode;
        private byte _fdValidFlags;
        private ApDisconnectReason _apDisconnectReason;
        private AutoFlightApproachCapability _approachCapability;
        private bool _ap1Active;
        private bool _ap2Active;
        private bool _ilsTuningFrozen;
        private bool _headingWindowDashed;
        private float _capturedAltitudeFt;
        private float _srsTargetSpeedKt;

        // 上次已发布到总线的镜像（仅变更时 Notify）
        private bool _hasPublished;
        private byte _pubLateralActive;
        private byte _pubLateralArmed;
        private byte _pubVerticalActive;
        private byte _pubVerticalArmed;
        private byte _pubAthrMode;
        private byte _pubFdFlags;
        private byte _pubDisconnectReason;
        private byte _pubApproachCapability;
        private bool _pubAp1;
        private bool _pubAp2;
        private bool _pubAnyAp;
        private bool _pubIlsTuningFrozen;
        private bool _pubHeadingWindowDashed;
        private float _pubCapturedAlt;
        private float _pubSrsTargetSpeedKt;

        // 运行时追踪
        private bool _isPostStarted;
        private bool _wasGuidanceChannelActive;
        private float _airborneTime;
        private float _groundedTime;
        private bool _wasGrounded = true;
        private bool _wasAirborneBeforeTouchdown;
        private bool _wasTogaDetent;
        private bool _isSrsGoAround;
        private float _srsBaseV2Kt;
        private float _srsAccelAltFt;
        private float _pilotOverrideTimer;
        private float _manualTrimOverrideTimer;
        private float _manualTrimOverrideStartDeg;
        private bool _isTrackingManualTrimOverride;
        private float _altChangeInhibitTimer;
        private float _altStarSettleTimer;
        private bool _altArmUnlocked = true;
        private float _headingPreselectTimer;
        private float _locEstablishedTimer;
        private float _gsStarElapsedTimer;
        private float _locLossTimer;
        private float _gsLossTimer;
        private bool _hasLatchedIlsTuning;
        private int _latchedIlsIndex;
        private int _latchedIlsFreqKhz;
        private int _latchedIlsCourseDeg;
        private AutoFlightApproachCapability _memorizedApproachCapability;
        private float _rollOutExitTimer;
        private int _lastSelectedHeadingOrTrackDeg;
        private int _lastSelectedAltitudeFt;
        private bool _isWritingOwnFcuSelection;

        protected override void _OnAvionicsBusStart()
        {
            ResetStateToDefault();
            PublishIfChanged(true);

            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg,
                nameof(_OnSelectedHeadingChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt,
                nameof(_OnSelectedAltitudeChanged));

            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushHeading,
                nameof(_OnFcuPushHeading));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullHeading,
                nameof(_OnFcuPullHeading));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushAltitude,
                nameof(_OnFcuPushAltitude));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullAltitude,
                nameof(_OnFcuPullAltitude));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushSpeed,
                nameof(_OnFcuPushSpeed));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullSpeed,
                nameof(_OnFcuPullSpeed));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushVerticalSpeed,
                nameof(_OnFcuPushVerticalSpeed));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullVerticalSpeed,
                nameof(_OnFcuPullVerticalSpeed));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_ToggleTrkFpa,
                nameof(_OnFcuToggleTrkFpa));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressAp1,
                nameof(_OnFcuPressAp1));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressAp2,
                nameof(_OnFcuPressAp2));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressLoc,
                nameof(_OnFcuPressLoc));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressAppr,
                nameof(_OnFcuPressAppr));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressExped,
                nameof(_OnFcuPressExped));
            _SubscribeOwnerEvent(AvionicsBusOwnerEventIds.V32NN_Event_AutoFlight_DisconnectAp,
                nameof(_OnAutoFlightDisconnectAp));

            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn,
                nameof(_OnFlightDirectorSwitchChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn,
                nameof(_OnFlightDirectorSwitchChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership,
                nameof(_OnOwnershipChanged));
        }

        protected override void _OnAvionicsBusPostStart()
        {
            _isPostStarted = true;
            SyncCacheFromBus();
            _wasGuidanceChannelActive = IsGuidanceChannelActive();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetStateToDefault();
            PublishIfChanged(true);
        }

        public void _OnOwnershipChanged()
        {
            if (!_isPostStarted) return;
            SyncCacheFromBus();
            _wasGuidanceChannelActive = IsGuidanceChannelActive();
            _pilotOverrideTimer = 0f;
            ResetManualTrimOverrideTracking();
        }

        public void _OnFlightDirectorSwitchChanged()
        {
            if (!_isPostStarted) return;
            if (!IsOwner()) return;

            EvaluateGuidanceChannelTransition();
            UpdateDerivedOutputs();
            PublishIfChanged(false);
        }

        private void FinalizeFcuInteraction()
        {
            EvaluateGuidanceChannelTransition();
            EnforceDualApEligibility();
            UpdateDerivedOutputs();
            PublishIfChanged(false);
        }

        public void _OnSelectedHeadingChanged()
        {
            if (!_isPostStarted || _isWritingOwnFcuSelection) return;
            var next = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg);
            if (next == _lastSelectedHeadingOrTrackDeg) return;
            _lastSelectedHeadingOrTrackDeg = next;
            if (!IsOwner()) return;

            HandleTurnHeading();
            FinalizeFcuInteraction();
        }

        public void _OnSelectedAltitudeChanged()
        {
            if (!_isPostStarted) return;
            var next = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            if (next == _lastSelectedAltitudeFt) return;
            _lastSelectedAltitudeFt = next;
            if (!IsOwner()) return;

            HandleTurnAltitude();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPushHeading()
        {
            if (!_isPostStarted || !IsOwner()) return;
            if (IsDashedLateralMode(_lateralActiveMode) && _headingPreselectTimer > 0f)
            {
                _headingPreselectTimer = 0f;
            }
            else if (!CanEngageManagedLateral())
            {
                return;
            }

            FinalizeFcuInteraction();
        }

        public void _OnFcuPushAltitude()
        {
            if (!_isPostStarted || !IsOwner()) return;
            if (!CanEngageManagedVertical()) return;
            FinalizeFcuInteraction();
        }

        public void _OnFcuPushSpeed()
        {
            if (!_isPostStarted || !IsOwner()) return;
            if (!CanEngageManagedSpeed()) return;
            FinalizeFcuInteraction();
        }

        public void _OnFcuPullSpeed()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePullSpeed();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPullHeading()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePullHeading();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPullAltitude()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePullAltitude();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPullVerticalSpeed()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePullVerticalSpeed();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPushVerticalSpeed()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePushVerticalSpeed();
            FinalizeFcuInteraction();
        }

        public void _OnFcuToggleTrkFpa()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandleToggleTrkFpa();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPressAp1()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePressAp(true);
            FinalizeFcuInteraction();
        }

        public void _OnFcuPressAp2()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePressAp(false);
            FinalizeFcuInteraction();
        }

        public void _OnFcuPressLoc()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePressLoc();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPressAppr()
        {
            if (!_isPostStarted || !IsOwner()) return;
            HandlePressAppr();
            FinalizeFcuInteraction();
        }

        public void _OnFcuPressExped()
        {
            if (!_isPostStarted || !IsOwner()) return;
        }

        public void _OnAutoFlightDisconnectAp()
        {
            if (!_isPostStarted || !IsOwner()) return;
            if (_ap1Active || _ap2Active)
            {
                DisconnectAllAp(ApDisconnectReason.InstinctiveDisconnect);
            }

            FinalizeFcuInteraction();
        }

        private void FixedUpdate()
        {
            if (!_isPostStarted) return;
            if (!IsOwner()) return;

            var dt = Time.fixedDeltaTime;
            var grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            _airborneTime = grounded ? 0f : (_airborneTime + dt);
            if (_altChangeInhibitTimer > 0f)
            {
                _altChangeInhibitTimer = Mathf.Max(0f, _altChangeInhibitTimer - dt);
            }

            if (_headingPreselectTimer > 0f)
            {
                if (!IsDashedLateralMode(_lateralActiveMode) || IsLandLocked())
                {
                    _headingPreselectTimer = 0f;
                }
                else
                {
                    _headingPreselectTimer = Mathf.Max(0f, _headingPreselectTimer - dt);
                }
            }

            UpdateTakeoffGoAroundAndGroundLifecycle(dt, grounded);
            EvaluateGuidanceChannelTransition();

            if (_ap1Active || _ap2Active)
            {
                CheckApAutoDisconnect(dt, grounded);
                EvaluateGuidanceChannelTransition();
            }

            if (IsGuidanceChannelActive())
            {
                // 离地满 5s 且任意通道仍为空白时，自动进入基础方式（V/S or FPA / HDG or TRK）
                if (!grounded && _airborneTime >= airborneFallbackDelaySec)
                {
                    if (_lateralActiveMode == AutoFlightLateralMode.None ||
                        _verticalActiveMode == AutoFlightVerticalMode.None)
                    {
                        EngageMissingBasicModes();
                    }
                }

                UpdateApproachModes(dt);
                UpdateAltitudeCaptureAndArm();
                CheckSpeedProtectionReversion();
            }

            EnforceDualApEligibility();
            UpdateDerivedOutputs();
            PublishIfChanged(false);
        }

        #region Command Handling

        // 未来 FMS/LNAV 接入时扩展这三个钩子
        private bool CanEngageManagedLateral() => false;
        private bool CanEngageManagedVertical() => false;
        private bool CanEngageManagedSpeed() => false;

        private void HandlePullSpeed()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;
            if (IsLandLocked()) return;

            if (_verticalActiveMode == AutoFlightVerticalMode.Srs)
            {
                if (_airborneTime < airborneFallbackDelaySec) return;
                var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
                if (_isSrsGoAround && radioAlt <= srsGaMinModeChangeRaFt) return;

                var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
                var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
                if (targetAlt > currAlt)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpClb;
                    _verticalArmedMode = AutoFlightVerticalMode.Alt;
                    _altArmUnlocked = true;
                    _isSrsGoAround = false;
                    _srsTargetSpeedKt = 0f;
                }
            }
        }

        private void HandleTurnHeading()
        {
            if (IsLandLocked()) return;
            if (!IsDashedLateralMode(_lateralActiveMode)) return;

            _headingPreselectTimer = headingPreselectTimeoutSec;
        }

        private void HandlePullHeading()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;
            if (_airborneTime < airborneFallbackDelaySec) return;
            if (IsLandLocked()) return;

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            var wasLocOrArmed = _lateralArmedMode == AutoFlightLateralMode.Loc || IsLocEngaged();
            var wasDashed = IsDashedLateralMode(_lateralActiveMode) && _headingPreselectTimer <= 0f;

            if (wasDashed)
            {
                SyncHeadingWindowToCurrent(isTrkFpa);
            }

            _headingPreselectTimer = 0f;
            _lateralActiveMode = isTrkFpa ? AutoFlightLateralMode.Trk : AutoFlightLateralMode.Hdg;
            _lateralArmedMode = AutoFlightLateralMode.None;

            if (wasLocOrArmed)
            {
                DisarmOrRevertVerticalApproach(isTrkFpa);
                ClearApproachLatchAndTimers();
            }
        }

        private void HandlePullAltitude()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;
            if (_airborneTime < airborneFallbackDelaySec) return;
            if (IsLandLocked()) return;
            // FCOM: ALT* 期间只能通过修改目标高度 >250ft 退出，不允许直接按/拉其它俯仰方式切出
            if (_verticalActiveMode == AutoFlightVerticalMode.AltStar) return;
            if (_verticalActiveMode == AutoFlightVerticalMode.Srs && _isSrsGoAround &&
                _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude) <= srsGaMinModeChangeRaFt)
            {
                return;
            }

            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);

            _altStarSettleTimer = 0f;
            _gsStarElapsedTimer = 0f;
            _gsLossTimer = 0f;
            _isSrsGoAround = false;
            _srsTargetSpeedKt = 0f;

            if (Mathf.Abs(targetAlt - currAlt) <= altImmediateHoldBandFt)
            {
                _capturedAltitudeFt = targetAlt;
                _verticalActiveMode = AutoFlightVerticalMode.Alt;
                _verticalArmedMode = IsGsArmed() ? AutoFlightVerticalMode.Gs : AutoFlightVerticalMode.None;
                _altArmUnlocked = false;
            }
            else
            {
                _capturedAltitudeFt = 0f;
                _verticalActiveMode = targetAlt > currAlt
                    ? AutoFlightVerticalMode.OpClb
                    : AutoFlightVerticalMode.OpDes;
                _verticalArmedMode = IsGsArmed() ? AutoFlightVerticalMode.AltGs : AutoFlightVerticalMode.Alt;
                _altArmUnlocked = true;
            }
        }

        private void HandlePullVerticalSpeed()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;
            if (IsLandLocked()) return;
            // FCOM: ALT* 期间只能通过修改目标高度 >250ft 退出
            if (_verticalActiveMode == AutoFlightVerticalMode.AltStar) return;
            if (_verticalActiveMode == AutoFlightVerticalMode.Srs && _isSrsGoAround &&
                _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude) <= srsGaMinModeChangeRaFt)
            {
                return;
            }

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            if (_verticalActiveMode != AutoFlightVerticalMode.Vs &&
                _verticalActiveMode != AutoFlightVerticalMode.Fpa)
            {
                SyncVerticalWindowToCurrent(isTrkFpa);
            }

            _capturedAltitudeFt = 0f;
            _altStarSettleTimer = 0f;
            _gsStarElapsedTimer = 0f;
            _gsLossTimer = 0f;
            _isSrsGoAround = false;
            _srsTargetSpeedKt = 0f;
            _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
        }

        private void HandlePushVerticalSpeed()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;
            if (IsLandLocked()) return;
            // FCOM: ALT* 期间只能通过修改目标高度 >250ft 退出
            if (_verticalActiveMode == AutoFlightVerticalMode.AltStar) return;
            if (_verticalActiveMode == AutoFlightVerticalMode.Srs && _isSrsGoAround &&
                _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude) <= srsGaMinModeChangeRaFt)
            {
                return;
            }

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, 0);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, 0f);
            _capturedAltitudeFt = 0f;
            _altStarSettleTimer = 0f;
            _gsStarElapsedTimer = 0f;
            _gsLossTimer = 0f;
            _isSrsGoAround = false;
            _srsTargetSpeedKt = 0f;
            _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
        }

        private void HandleTurnAltitude()
        {
            if (IsLandLocked()) return;

            // FCOM: 修改 FCU 预选高度后的 3s 内抑制 ALT* 接通
            _altChangeInhibitTimer = altChangeCaptureInhibitSec;

            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);

            // ALT 保持期间仅改预选高度窗，不动 _capturedAltitudeFt；若改动高度则解锁 ALT 预位
            if (_verticalActiveMode == AutoFlightVerticalMode.Alt)
            {
                _altArmUnlocked = Mathf.Abs(targetAlt - _capturedAltitudeFt) >= 1f;
                return;
            }

            _altArmUnlocked = true;

            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);

            if (_verticalActiveMode == AutoFlightVerticalMode.AltStar &&
                Mathf.Abs(targetAlt - _capturedAltitudeFt) > altStarExitDeltaFt)
            {
                SyncVerticalWindowToCurrent(isTrkFpa);
                _capturedAltitudeFt = 0f;
                _altStarSettleTimer = 0f;
                _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
                return;
            }

            if (_verticalActiveMode == AutoFlightVerticalMode.OpClb && targetAlt < currAlt - 100f)
            {
                SyncVerticalWindowToCurrent(isTrkFpa);
                _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
                return;
            }

            if (_verticalActiveMode == AutoFlightVerticalMode.OpDes && targetAlt > currAlt + 100f)
            {
                SyncVerticalWindowToCurrent(isTrkFpa);
                _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
            }
        }

        private void HandleToggleTrkFpa()
        {
            var nextTrkFpa = !_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode, nextTrkFpa);

            // 切换 HDG-V/S <-> TRK-FPA 时将目标值同步为目标模式对应的当前磁航迹/磁航向
            SyncHeadingWindowToCurrent(nextTrkFpa);

            if (nextTrkFpa)
            {
                if (_lateralActiveMode == AutoFlightLateralMode.Hdg)
                {
                    _lateralActiveMode = AutoFlightLateralMode.Trk;
                }

                if (_verticalActiveMode == AutoFlightVerticalMode.Vs)
                {
                    var vsFpm = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm);
                    var fpa = ConvertVsFpmToFpaDeg(vsFpm);
                    _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, fpa);
                    _verticalActiveMode = AutoFlightVerticalMode.Fpa;
                }
            }
            else
            {
                if (_lateralActiveMode == AutoFlightLateralMode.Trk)
                {
                    _lateralActiveMode = AutoFlightLateralMode.Hdg;
                }

                if (_verticalActiveMode == AutoFlightVerticalMode.Fpa)
                {
                    var fpa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);
                    var vsFpm = ConvertFpaDegToVsFpm(fpa);
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, vsFpm);
                    _verticalActiveMode = AutoFlightVerticalMode.Vs;
                }
            }

            if (IsDashedLateralMode(_lateralActiveMode) && !IsLandLocked() && _headingPreselectTimer > 0f)
            {
                _headingPreselectTimer = headingPreselectTimeoutSec;
            }
        }

        private void HandlePressAp(bool isAp1)
        {
            if (isAp1 && _ap1Active)
            {
                _ap1Active = false;
                _apDisconnectReason = ApDisconnectReason.ManualFcu;
                return;
            }

            if (!isAp1 && _ap2Active)
            {
                _ap2Active = false;
                _apDisconnectReason = ApDisconnectReason.ManualFcu;
                return;
            }

            if (!CanEngageAp()) return;

            // Phase 1 非进近状态：AP1 / AP2 严格互斥（Phase 2 进近预位/捕获时允许双 AP）
            if (!IsApproachDualApAllowed())
            {
                _ap1Active = isAp1;
                _ap2Active = !isAp1;
            }
            else
            {
                if (isAp1) _ap1Active = true;
                else _ap2Active = true;
            }

            _apDisconnectReason = ApDisconnectReason.None;
            _pilotOverrideTimer = 0f;
            ResetManualTrimOverrideTracking();

            // 接通 AP 时若某通道为 None，自动进入 Basic Mode
            EngageMissingBasicModes();
        }

        private void HandlePressLoc()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;
            if (IsLandLocked()) return;

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);

            // 若 G/S 已预位或已接通：按 LOC pb 仅解除/退出 G/S，保留 LOC
            if (IsGsArmed() || IsGsEngaged())
            {
                DisarmOrRevertVerticalApproach(isTrkFpa);
                return;
            }

            // 若仅 LOC 已预位：解除预位
            if (_lateralArmedMode == AutoFlightLateralMode.Loc)
            {
                _lateralArmedMode = AutoFlightLateralMode.None;
                ClearApproachLatchAndTimers();
                return;
            }

            // 若 LOC* / LOC 已接通：退出至 HDG / TRK
            if (_lateralActiveMode == AutoFlightLateralMode.LocStar ||
                _lateralActiveMode == AutoFlightLateralMode.Loc)
            {
                RevertLateralToBasic(isTrkFpa);
                ClearApproachLatchAndTimers();
                return;
            }

            // 预位 LOC（FCOM DSC-22_30-40-80-10）
            var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            if (!CanArmLoc(radioAlt)) return;

            _lateralArmedMode = AutoFlightLateralMode.Loc;
            LatchIlsTuning();
        }

        private void HandlePressAppr()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;
            if (IsLandLocked()) return;

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);

            // 取消进近（FCOM DSC-22_30-40-80-10 / DSC-22_30-40-30-10）
            if (IsGsArmed() || IsGsEngaged())
            {
                var locEngaged = _lateralActiveMode == AutoFlightLateralMode.LocStar ||
                                 _lateralActiveMode == AutoFlightLateralMode.Loc;
                if (locEngaged)
                {
                    if (radioAlt <= minApproachArmRaFt) return;
                    RevertLateralToBasic(isTrkFpa);
                    RevertVerticalToBasic(isTrkFpa);
                }
                else
                {
                    if (_lateralArmedMode == AutoFlightLateralMode.Loc)
                    {
                        _lateralArmedMode = AutoFlightLateralMode.None;
                    }

                    DisarmOrRevertVerticalApproach(isTrkFpa);
                }

                ClearApproachLatchAndTimers();
                return;
            }

            // 预位 APPR (LOC / G/S 各自独立判定，FCOM DSC-22_30-40-80-10 / 80-20)
            var locAlreadyEngaged = _lateralActiveMode == AutoFlightLateralMode.LocStar ||
                                    _lateralActiveMode == AutoFlightLateralMode.Loc;
            var locAlreadyArmed = _lateralArmedMode == AutoFlightLateralMode.Loc;
            var armLoc = !locAlreadyEngaged && !locAlreadyArmed && CanArmLoc(radioAlt);
            var armGs = CanArmGs(radioAlt);
            if (!armLoc && !armGs) return;

            if (armLoc)
            {
                _lateralArmedMode = AutoFlightLateralMode.Loc;
            }

            if (armGs)
            {
                _verticalArmedMode = _verticalArmedMode == AutoFlightVerticalMode.Alt
                    ? AutoFlightVerticalMode.AltGs
                    : AutoFlightVerticalMode.Gs;
            }

            LatchIlsTuning();
        }

        private bool IsApproachDualApAllowed()
        {
            var approachDualAp = (_lateralArmedMode == AutoFlightLateralMode.Loc || IsLocEngaged()) &&
                                 (IsGsArmed() || IsGsEngaged());
            var goAroundDualAp = _verticalActiveMode == AutoFlightVerticalMode.Srs && _isSrsGoAround;
            return approachDualAp || goAroundDualAp;
        }

        private void EnforceDualApEligibility()
        {
            if (!IsApproachDualApAllowed() && _ap1Active && _ap2Active)
            {
                _ap2Active = false;
            }
        }

        private bool CanEngageAp()
        {
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return false;
            if (_airborneTime < minAirborneTimeForApSec) return false;

            var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
            var roll = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);
            var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
            var protAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);
            var ias = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);

            if (pitch > apMaxPitchUpDeg || pitch < apMaxPitchDownDeg) return false;
            if (Mathf.Abs(roll) > apMaxBankDeg) return false;
            if (protAoa > 1f && aoa >= protAoa - 0.5f) return false;
            if (vMax > 120f && ias >= vMax + 4f) return false;

            return true;
        }

        #endregion

        #region Continuous Logic

        private void EvaluateGuidanceChannelTransition()
        {
            var nowActive = IsGuidanceChannelActive();
            if (_wasGuidanceChannelActive == nowActive) return;

            _wasGuidanceChannelActive = nowActive;

            if (!nowActive)
            {
                if (IsDashedLateralMode(_lateralActiveMode) && _headingPreselectTimer <= 0f)
                {
                    var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
                    SyncHeadingWindowToCurrent(isTrkFpa);
                }
                _headingPreselectTimer = 0f;

                // 双 FD 全关且无 AP 接通：彻底复位全部方式并将 A/THR 回退到 SPEED
                _lateralActiveMode = AutoFlightLateralMode.None;
                _lateralArmedMode = AutoFlightLateralMode.None;
                _verticalActiveMode = AutoFlightVerticalMode.None;
                _verticalArmedMode = AutoFlightVerticalMode.None;
                _approachCapability = AutoFlightApproachCapability.None;
                _ilsTuningFrozen = false;
                _capturedAltitudeFt = 0f;
                _altArmUnlocked = true;
                _isSrsGoAround = false;
                _srsAccelAltFt = 0f;
                _srsTargetSpeedKt = 0f;
                _srsBaseV2Kt = 0f;
                _autoThrustRequestedMode = AutoThrustRequestedMode.Speed;
                _memorizedApproachCapability = AutoFlightApproachCapability.None;
                _rollOutExitTimer = 0f;
                ClearApproachLatchAndTimers();
            }
            else
            {
                // 从全关重新开启任意一部 FD（或 AP）：仅在空中进入 Basic Mode
                if (!_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded))
                {
                    EngageMissingBasicModes();
                }
            }
        }

        private void EngageMissingBasicModes()
        {
            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);

            if (_lateralActiveMode == AutoFlightLateralMode.None)
            {
                SyncHeadingWindowToCurrent(isTrkFpa);
                _headingPreselectTimer = 0f;
                _lateralActiveMode = isTrkFpa ? AutoFlightLateralMode.Trk : AutoFlightLateralMode.Hdg;
                _lateralArmedMode = AutoFlightLateralMode.None;
            }

            if (_verticalActiveMode == AutoFlightVerticalMode.None)
            {
                SyncVerticalWindowToCurrent(isTrkFpa);
                var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
                var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
                _altArmUnlocked = Mathf.Abs(targetAlt - currAlt) > altArmUnlockDeltaFt;
                _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
            }
        }

        private void CheckApAutoDisconnect(float dt, bool grounded)
        {
            if (grounded && _lateralActiveMode != AutoFlightLateralMode.RollOut)
            {
                DisconnectAllAp(ApDisconnectReason.Touchdown);
                return;
            }

            var pilotInput = _ReadVector3(AvionicsBusVector3DataIds.V32NN_Frequent_FlightControl_LocalPilotInput);
            if (Mathf.Abs(pilotInput.x) > pilotOverrideThreshold ||
                Mathf.Abs(pilotInput.z) > pilotOverrideThreshold ||
                Mathf.Abs(pilotInput.y) > pilotOverrideYawThreshold)
            {
                _pilotOverrideTimer += dt;
                if (_pilotOverrideTimer >= pilotOverrideHoldSec)
                {
                    DisconnectAllAp(ApDisconnectReason.PilotOverride);
                    return;
                }
            }
            else
            {
                _pilotOverrideTimer = 0f;
            }

            var manualTrimTs = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_ManualInputTimestamp);
            var currentTrimDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ElevatorTrim_Sync_TrimPosition);
            var isManualTrimRecent = manualTrimTs >= 0f && (Time.time - manualTrimTs) <= 0.12f;
            if (isManualTrimRecent)
            {
                if (!_isTrackingManualTrimOverride)
                {
                    _isTrackingManualTrimOverride = true;
                    _manualTrimOverrideStartDeg = currentTrimDeg;
                    _manualTrimOverrideTimer = 0f;
                }

                _manualTrimOverrideTimer += dt;
                var manualTrimDelta = Mathf.Abs(currentTrimDeg - _manualTrimOverrideStartDeg);
                if (_manualTrimOverrideTimer >= manualTrimOverrideHoldSec || manualTrimDelta >= manualTrimOverrideDeltaDeg)
                {
                    DisconnectAllAp(ApDisconnectReason.PilotOverride);
                    return;
                }
            }
            else
            {
                _manualTrimOverrideTimer = 0f;
                if (manualTrimTs < 0f || (Time.time - manualTrimTs) > 0.5f)
                {
                    _isTrackingManualTrimOverride = false;
                }
            }

            if (!grounded)
            {
                var aoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AoA);
                var protAoa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_ProtectionAoa);
                if (protAoa > 1f && aoa >= protAoa)
                {
                    DisconnectAllAp(ApDisconnectReason.HighAoAProtection);
                    return;
                }

                var ias = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
                var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
                if (vMax > 120f && ias >= vMax + 6f)
                {
                    DisconnectAllAp(ApDisconnectReason.HighSpeedProtection);
                    return;
                }

                var pitch = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Pitch);
                var roll = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_Roll);
                if (pitch > apMaxPitchUpDeg || pitch < apMaxPitchDownDeg || Mathf.Abs(roll) > apMaxBankDeg)
                {
                    DisconnectAllAp(ApDisconnectReason.AttitudeLimit);
                }
            }
        }

        private void DisconnectAllAp(ApDisconnectReason reason)
        {
            _ap1Active = false;
            _ap2Active = false;
            _apDisconnectReason = reason;
            _pilotOverrideTimer = 0f;
            ResetManualTrimOverrideTracking();
        }

        private void ResetManualTrimOverrideTracking()
        {
            _manualTrimOverrideTimer = 0f;
            _manualTrimOverrideStartDeg = 0f;
            _isTrackingManualTrimOverride = false;
        }

        private void UpdateTakeoffGoAroundAndGroundLifecycle(float dt, bool grounded)
        {
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var selectedAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var thrustLever = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Engine_Both_ThrustLever);
            var isReversing =
                _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Engine_Engine_1_Sync_ReverserLeverOn) ||
                _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_Engine_Engine_2_Sync_ReverserLeverOn);
            var isTogaDetent = !isReversing && thrustLever >= togaDetentThreshold;
            var isTakeoffThrust = !isReversing && thrustLever >= flxMctDetentThreshold;

            var flapLeverIndex = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex);
            var slatAngle = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Flap_SlatAngle);
            var flapAngle = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Flap_FlapAngle);
            var flapsOrSlatsExtended = flapLeverIndex >= 1 || slatAngle > 0.5f || flapAngle > 0.5f;

            // 1. 触地事件：记录触地复飞窗口并清理残留空中方式
            if (!_wasGrounded && grounded)
            {
                _wasAirborneBeforeTouchdown = true;
                _groundedTime = 0f;

                if (!isTogaDetent)
                {
                    if (_lateralActiveMode == AutoFlightLateralMode.Flare ||
                        _verticalActiveMode == AutoFlightVerticalMode.Flare)
                    {
                        _lateralActiveMode = AutoFlightLateralMode.RollOut;
                        _verticalActiveMode = AutoFlightVerticalMode.RollOut;
                        _lateralArmedMode = AutoFlightLateralMode.None;
                        _verticalArmedMode = AutoFlightVerticalMode.None;
                        _headingPreselectTimer = 0f;
                        _rollOutExitTimer = 0f;
                    }
                    else if (_lateralActiveMode != AutoFlightLateralMode.RollOut &&
                             _verticalActiveMode != AutoFlightVerticalMode.RollOut)
                    {
                        ClearAllModesAndApproach();
                    }
                }
            }

            if (grounded && !isTogaDetent &&
                (_lateralActiveMode == AutoFlightLateralMode.Flare ||
                 _verticalActiveMode == AutoFlightVerticalMode.Flare))
            {
                _lateralActiveMode = AutoFlightLateralMode.RollOut;
                _verticalActiveMode = AutoFlightVerticalMode.RollOut;
                _lateralArmedMode = AutoFlightLateralMode.None;
                _verticalArmedMode = AutoFlightVerticalMode.None;
                _headingPreselectTimer = 0f;
                _rollOutExitTimer = 0f;
            }

            if (grounded)
            {
                _groundedTime += dt;
                if (_groundedTime >= goAroundMaxGroundTimeSec)
                {
                    _wasAirborneBeforeTouchdown = false;
                }
            }

            // 2. 离地事件：刷新 SRS TO 加速高度与 V2+10kt 目标速度
            if (_wasGrounded && !grounded)
            {
                if (_verticalActiveMode == AutoFlightVerticalMode.Srs && !_isSrsGoAround)
                {
                    _srsAccelAltFt = currAlt + takeoffAccelHeightFt;
                    _srsTargetSpeedKt = ComputeSrsToTargetSpeedKt(true);
                }
            }

            // 3. SRS GA 接通（TOGA 卡位上升沿）
            var inGoAroundWindow = !grounded || (_wasAirborneBeforeTouchdown && _groundedTime < goAroundMaxGroundTimeSec);
            var inSrsTo = _verticalActiveMode == AutoFlightVerticalMode.Srs && !_isSrsGoAround;
            if (!_wasTogaDetent && isTogaDetent && flapLeverIndex >= 1 && inGoAroundWindow && !inSrsTo)
            {
                EngageSrsGoAround(currAlt, selectedAlt);
            }
            // 4. 地面 SRS TO 接通与 RTO 中断清除
            else if (grounded && _lateralActiveMode != AutoFlightLateralMode.RollOut &&
                     (!_wasAirborneBeforeTouchdown || _groundedTime >= goAroundMaxGroundTimeSec))
            {
                if (isTakeoffThrust && flapsOrSlatsExtended && IsGuidanceChannelActive())
                {
                    if (_verticalActiveMode != AutoFlightVerticalMode.Srs)
                    {
                        if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode))
                        {
                            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode, false);
                        }

                        _verticalActiveMode = AutoFlightVerticalMode.Srs;
                        _isSrsGoAround = false;
                        _srsAccelAltFt = currAlt + takeoffAccelHeightFt;
                        _srsTargetSpeedKt = ComputeSrsToTargetSpeedKt(false);
                        _capturedAltitudeFt = 0f;
                        _altStarSettleTimer = 0f;
                        _altArmUnlocked = true;
                        _verticalArmedMode = selectedAlt > _srsAccelAltFt
                            ? AutoFlightVerticalMode.OpClb
                            : AutoFlightVerticalMode.Alt;
                    }
                    else if (!_isSrsGoAround)
                    {
                        _verticalArmedMode = selectedAlt > _srsAccelAltFt
                            ? AutoFlightVerticalMode.OpClb
                            : AutoFlightVerticalMode.Alt;
                    }
                }
                else if (_verticalActiveMode == AutoFlightVerticalMode.Srs && !_isSrsGoAround)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.None;
                    _verticalArmedMode = AutoFlightVerticalMode.None;
                    _srsAccelAltFt = 0f;
                    _srsTargetSpeedKt = 0f;
                    _srsBaseV2Kt = 0f;
                }
            }

            // 5. 空中 SRS 维持与到达 ACCEL ALT 自动切入 OP CLB
            if (!grounded && _verticalActiveMode == AutoFlightVerticalMode.Srs)
            {
                var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
                if (IsValidVmax(vMax))
                {
                    _srsTargetSpeedKt = Mathf.Min(_srsTargetSpeedKt, vMax - srsMaxBelowVmaxKt);
                }

                _verticalArmedMode = selectedAlt > _srsAccelAltFt
                    ? AutoFlightVerticalMode.OpClb
                    : AutoFlightVerticalMode.Alt;

                if (_verticalArmedMode == AutoFlightVerticalMode.OpClb &&
                    currAlt >= _srsAccelAltFt &&
                    _airborneTime >= airborneFallbackDelaySec &&
                    (!_isSrsGoAround || radioAlt > srsGaMinModeChangeRaFt))
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpClb;
                    _verticalArmedMode = AutoFlightVerticalMode.Alt;
                    _altArmUnlocked = true;
                    _isSrsGoAround = false;
                    _srsTargetSpeedKt = 0f;
                }
            }

            _wasTogaDetent = isTogaDetent;
            _wasGrounded = grounded;
        }

        private void EngageSrsGoAround(float currAlt, float selectedAlt)
        {
            var fd1 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn);
            var fd2 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn);
            if (!fd1 && !fd2)
            {
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn, true);
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn, true);
                _wasGuidanceChannelActive = true;
            }

            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode))
            {
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode, false);
            }

            // 强制打破 LAND / 进近与预位状态
            _lateralArmedMode = AutoFlightLateralMode.None;
            _approachCapability = AutoFlightApproachCapability.None;
            _ilsTuningFrozen = false;
            _headingWindowDashed = false;
            _capturedAltitudeFt = 0f;
            _altStarSettleTimer = 0f;
            _headingPreselectTimer = 0f;
            _memorizedApproachCapability = AutoFlightApproachCapability.None;
            _rollOutExitTimer = 0f;
            ClearApproachLatchAndTimers();

            if (_lateralActiveMode != AutoFlightLateralMode.Hdg)
            {
                var currHdg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);
                WriteSelectedHeading(NormalizeDegInt(currHdg));
                _lateralActiveMode = AutoFlightLateralMode.Hdg;
            }

            _verticalActiveMode = AutoFlightVerticalMode.Srs;
            _isSrsGoAround = true;
            _altArmUnlocked = true;
            _srsAccelAltFt = currAlt + goAroundAccelHeightFt;
            _srsTargetSpeedKt = ComputeSrsGaTargetSpeedKt();
            _verticalArmedMode = selectedAlt > _srsAccelAltFt
                ? AutoFlightVerticalMode.OpClb
                : AutoFlightVerticalMode.Alt;
        }

        private float ComputeSrsToTargetSpeedKt(bool isAirborne)
        {
            var vls = _ReadFloat(AvionicsBusFloatDataIds.v32NN_Frequent_FAC_1_LowestSelectableSpeed);
            var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            var safeVmax = IsValidVmax(vMax) ? vMax : 230f;

            if (!isAirborne || _srsBaseV2Kt < 100f)
            {
                var candidateV2 = srsToDefaultV2Kt;
                if (IsValidVls(vls))
                {
                    candidateV2 = Mathf.Max(candidateV2, vls + srsToVlsOffsetKt);
                }

                var upperV2 = Mathf.Max(120f, safeVmax - 15f);
                _srsBaseV2Kt = Mathf.Clamp(candidateV2, 120f, upperV2);
            }

            if (!isAirborne) return _srsBaseV2Kt;

            var upperAirborne = Mathf.Max(_srsBaseV2Kt, safeVmax - srsMaxBelowVmaxKt);
            return Mathf.Clamp(_srsBaseV2Kt + srsToAirborneIncrementKt, _srsBaseV2Kt, upperAirborne);
        }

        private float ComputeSrsGaTargetSpeedKt()
        {
            var currIas = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            var vls = _ReadFloat(AvionicsBusFloatDataIds.v32NN_Frequent_FAC_1_LowestSelectableSpeed);
            var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            var safeVls = IsValidVls(vls) ? vls : srsGaFallbackVlsKt;
            var safeVmax = IsValidVmax(vMax) ? vMax : 230f;

            var minSpeed = safeVls + srsGaVappVlsMarginKt;
            var maxSpeed = Mathf.Min(safeVls + srsGaMaxAboveVlsKt, safeVmax - srsMaxBelowVmaxKt);
            if (maxSpeed < minSpeed) maxSpeed = minSpeed;

            return Mathf.Clamp(Mathf.Max(currIas, minSpeed), minSpeed, maxSpeed);
        }

        private static bool IsValidVls(float vls) => vls > 90f && vls < 300f;
        private static bool IsValidVmax(float vMax) => vMax > 120f && vMax < 450f;

        private void ClearAllModesAndApproach()
        {
            if (IsDashedLateralMode(_lateralActiveMode) && _headingPreselectTimer <= 0f)
            {
                var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
                SyncHeadingWindowToCurrent(isTrkFpa);
            }
            _headingPreselectTimer = 0f;

            _lateralActiveMode = AutoFlightLateralMode.None;
            _lateralArmedMode = AutoFlightLateralMode.None;
            _verticalActiveMode = AutoFlightVerticalMode.None;
            _verticalArmedMode = AutoFlightVerticalMode.None;
            _approachCapability = AutoFlightApproachCapability.None;
            _ilsTuningFrozen = false;
            _headingWindowDashed = false;
            _capturedAltitudeFt = 0f;
            _altStarSettleTimer = 0f;
            _altArmUnlocked = true;
            _isSrsGoAround = false;
            _srsAccelAltFt = 0f;
            _srsTargetSpeedKt = 0f;
            _srsBaseV2Kt = 0f;
            _memorizedApproachCapability = AutoFlightApproachCapability.None;
            _rollOutExitTimer = 0f;
            ClearApproachLatchAndTimers();
        }

        private float ComputeCaptureLeadFt(float vsFpm)
        {
            var absVsFps = Mathf.Abs(vsFpm) / 60f;
            var decelFtPerSec2 = Mathf.Max(altCaptureDecelG, 0.04f) * 9.80665f * UnitConverterUtils.FeetPerMeter;
            var tauSec = 60f / Mathf.Max(altCaptureSlopeKp, 1f);
            var kneeVsFps = decelFtPerSec2 * tauSec;

            float kinematicLeadFt;
            if (absVsFps <= kneeVsFps)
            {
                kinematicLeadFt = absVsFps * tauSec;
            }
            else
            {
                kinematicLeadFt = (absVsFps * absVsFps) / (2f * decelFtPerSec2)
                                  + 0.5f * decelFtPerSec2 * tauSec * tauSec;
            }

            var totalLeadFt = kinematicLeadFt + absVsFps * altCaptureResponseTimeSec;
            return Mathf.Clamp(totalLeadFt, minCaptureLeadFt, maxCaptureLeadFt);
        }

        private void UpdateApproachModes(float dt)
        {
            var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var anyApproachEngaged = IsLocEngaged() || IsGsEngaged();
            _ilsTuningFrozen = anyApproachEngaged && radioAlt <= ilsTuningFreezeRaFt;

            if (!IsApproachArmedOrEngaged())
            {
                ClearApproachLatchAndTimers();
                return;
            }

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);

            // 高于 700ft RA 时若 MMR 调谐被修改，按 FCOM 解除/回退进近方式
            if (!_ilsTuningFrozen && _hasLatchedIlsTuning && HasIlsTuningChanged())
            {
                if (_lateralArmedMode == AutoFlightLateralMode.Loc)
                    _lateralArmedMode = AutoFlightLateralMode.None;
                if (IsGsArmed())
                    DisarmGsOnly();

                if (IsLocEngaged()) RevertLateralToBasic(isTrkFpa);
                if (IsGsEngaged()) RevertVerticalToBasic(isTrkFpa);

                ClearApproachLatchAndTimers();
                return;
            }

            var mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            var isBackCourse = (mmrFlags & (byte)MmrStatusFlags.BackCourse) != 0;
            var locBeamValid = (mmrFlags & (byte)MmrStatusFlags.LocalizerValid) != 0;
            var locValid = locBeamValid && !isBackCourse;
            var gsValid = (mmrFlags & (byte)MmrStatusFlags.GlideSlopeValid) != 0 && !isBackCourse;
            var dmeValid = (mmrFlags & (byte)MmrStatusFlags.DmeValid) != 0;

            // 1. 信号丢失 / 反航道回退保护
            if (IsLocEngaged() &&
                _lateralActiveMode != AutoFlightLateralMode.Flare &&
                _lateralActiveMode != AutoFlightLateralMode.RollOut)
            {
                var locSignalOk = _lateralActiveMode == AutoFlightLateralMode.Land ? locBeamValid : locValid;
                if (!locSignalOk)
                {
                    _locLossTimer += dt;
                    if (_locLossTimer >= signalLossRevertSec)
                    {
                        RevertLateralToBasic(isTrkFpa);
                        DisarmOrRevertVerticalApproach(isTrkFpa);
                        ClearApproachLatchAndTimers();
                        return;
                    }
                }
                else
                {
                    _locLossTimer = 0f;
                }
            }
            else
            {
                _locLossTimer = 0f;
            }

            if (IsGsEngaged() &&
                _verticalActiveMode != AutoFlightVerticalMode.Flare &&
                _verticalActiveMode != AutoFlightVerticalMode.RollOut)
            {
                if (!gsValid)
                {
                    _gsLossTimer += dt;
                    if (_gsLossTimer >= signalLossRevertSec)
                    {
                        if (_verticalActiveMode == AutoFlightVerticalMode.Land && locValid)
                        {
                            _lateralActiveMode = AutoFlightLateralMode.Loc;
                        }
                        else if (!locValid)
                        {
                            RevertLateralToBasic(isTrkFpa);
                        }

                        RevertVerticalToBasic(isTrkFpa);
                        _gsStarElapsedTimer = 0f;
                        _gsLossTimer = 0f;
                        return;
                    }
                }
                else
                {
                    _gsLossTimer = 0f;
                }
            }
            else
            {
                _gsLossTimer = 0f;
            }

            var locDevDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_LocalizerDeviationDeg);
            var locCourseDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_LocalizerCourseDeg);
            var gsDevDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg);
            var nominalGsAngleDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_MMR_1_GlideSlopeAngleDeg);
            if (nominalGsAngleDeg < 0.5f) nominalGsAngleDeg = RadioNavMath.GlideSlopeDefaultAngleDeg;

            var currTrackDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg);
            var trackErrDeg = Mathf.DeltaAngle(locCourseDeg, currTrackDeg);
            var absTrackErr = Mathf.Abs(trackErrDeg);

            // 2. LOC Armed -> LOC*
            if (_lateralArmedMode == AutoFlightLateralMode.Loc && locValid)
            {
                var locDots = Mathf.Abs(locDevDeg) / Mathf.Max(locDotDeg, 0.1f);
                var smallAngleCapture = absTrackErr <= locSmallAngleDeg && locDots < locSmallAngleCaptureDots;

                var wideAngleCapture = false;
                if (absTrackErr > locSmallAngleDeg && absTrackErr <= locMaxInterceptAngleDeg && locDots < locCaptureMaxDots)
                {
                    // Fly-Right(locDevDeg > 0) 且向航向道收敛(trackErrDeg < 0) 或 Fly-Left(locDevDeg < 0) 且 trackErrDeg > 0
                    // 实际 RadioNavMath 中 locDevDeg > 0 为飞机在航道左侧；向右收敛时 track > locCourse => trackErrDeg > 0
                    var converging = (locDevDeg * trackErrDeg) > 0f;
                    if (converging)
                    {
                        var dmeNm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_MMR_1_DmeDistanceNm);
                        var distM = EstimateApproachDistanceM(dmeValid, dmeNm, radioAlt, nominalGsAngleDeg);
                        var crossTrackM = Mathf.Abs(distM * Mathf.Sin(locDevDeg * Mathf.Deg2Rad));

                        var gsKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt);
                        var gsMps = Mathf.Max(gsKt / UnitConverterUtils.MetersPerSecondToKnots, 35f);
                        var turnRadiusM = (gsMps * gsMps) / (9.80665f * Mathf.Tan(locCaptureBankRefDeg * Mathf.Deg2Rad));
                        var captureCrossTrackM = turnRadiusM * (1f - Mathf.Cos(Mathf.Min(absTrackErr, 90f) * Mathf.Deg2Rad))
                                                 + gsMps * locCaptureLeadTimeSec;

                        wideAngleCapture = crossTrackM <= Mathf.Max(captureCrossTrackM, 80f);
                    }
                }

                if (smallAngleCapture || wideAngleCapture)
                {
                    _lateralActiveMode = AutoFlightLateralMode.LocStar;
                    _lateralArmedMode = AutoFlightLateralMode.None;
                    _locEstablishedTimer = 0f;
                    _headingPreselectTimer = 0f;
                }
            }
            // 3. LOC* -> LOC
            else if (_lateralActiveMode == AutoFlightLateralMode.LocStar && locValid)
            {
                if (Mathf.Abs(locDevDeg) <= locEstablishedDevDeg && absTrackErr <= locEstablishedTrackErrDeg)
                {
                    _locEstablishedTimer += dt;
                    if (_locEstablishedTimer >= locEstablishedHoldSec)
                    {
                        _lateralActiveMode = AutoFlightLateralMode.Loc;
                        _locEstablishedTimer = 0f;
                    }
                }
                else
                {
                    _locEstablishedTimer = 0f;
                }
            }

            // 4. G/S Armed -> G/S*（FCOM: 必须 LOC* 或 LOC 已接通）
            if (IsGsArmed() &&
                (_lateralActiveMode == AutoFlightLateralMode.LocStar || _lateralActiveMode == AutoFlightLateralMode.Loc) &&
                gsValid)
            {
                var currFpaDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg);
                var gsDots = Mathf.Abs(gsDevDeg) / Mathf.Max(gsDotDeg, 0.05f);
                var nearDots = Mathf.Lerp(0.1f, 0.333f, Mathf.InverseLerp(400f, 2000f, radioAlt));

                var belowCapture = gsDevDeg > 0f && gsDots <= gsCaptureBelowDots && currFpaDeg > (-nominalGsAngleDeg + 0.3f);
                var aboveCapture = gsDevDeg < 0f && gsDots <= gsCaptureAboveDots && currFpaDeg < (-nominalGsAngleDeg - 0.3f);
                var nearCapture = gsDots <= nearDots;

                if (gsDots < gsCaptureMaxDots && (nearCapture || belowCapture || aboveCapture))
                {
                    _verticalActiveMode = AutoFlightVerticalMode.GsStar;
                    _verticalArmedMode = AutoFlightVerticalMode.None;
                    _capturedAltitudeFt = 0f;
                    _altStarSettleTimer = 0f;
                    _gsStarElapsedTimer = 0f;
                }
            }
            // 5. G/S* -> G/S（FCOM 原文：接通满 15s 且偏差 < 1/3 dot）
            else if (_verticalActiveMode == AutoFlightVerticalMode.GsStar && gsValid)
            {
                _gsStarElapsedTimer += dt;
                if (_gsStarElapsedTimer >= gsEstablishedMinTimeSec && Mathf.Abs(gsDevDeg) < gsEstablishedDevDeg)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.Gs;
                }
            }

            // 6. LAND 公共方式（FCOM DSC-22_30-40-80-30：CAT 1 下 LOC + G/S 且 < 400ft RA）
            if (_lateralActiveMode == AutoFlightLateralMode.Loc &&
                _verticalActiveMode == AutoFlightVerticalMode.Gs &&
                radioAlt < landModeEngageRaFt)
            {
                _lateralActiveMode = AutoFlightLateralMode.Land;
                _verticalActiveMode = AutoFlightVerticalMode.Land;
                _lateralArmedMode = AutoFlightLateralMode.None;
                _verticalArmedMode = AutoFlightVerticalMode.None;
                _headingPreselectTimer = 0f;
            }

            // 7. FLARE 公共方式（FCOM DSC-22_30-40-80-40 / DSC-22_30-40-10）
            if (_lateralActiveMode == AutoFlightLateralMode.Land &&
                _verticalActiveMode == AutoFlightVerticalMode.Land &&
                IsRadioAltitudeValid(radioAlt))
            {
                var gearDown = !_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_LandingGear_Sync_GearLeverUp);
                var flapsOrSlatsExtended =
                    _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_Flap_Sync_LeverIndex) >= 1 ||
                    _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Flap_SlatAngle) > 0.5f ||
                    _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_Flap_FlapAngle) > 0.5f;

                if (gearDown || flapsOrSlatsExtended)
                {
                    var vsFpm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);
                    var extraSinkFps = Mathf.Max(0f, -vsFpm - flareNominalSinkFpm) / 60f;
                    var flareEngageRa = Mathf.Clamp(
                        flareEngageBaseRaFt + extraSinkFps * flareVsLeadSec,
                        flareEngageMinRaFt,
                        flareEngageMaxRaFt
                    );

                    if (radioAlt <= flareEngageRa)
                    {
                        _lateralActiveMode = AutoFlightLateralMode.Flare;
                        _verticalActiveMode = AutoFlightVerticalMode.Flare;
                        _lateralArmedMode = AutoFlightLateralMode.None;
                        _verticalArmedMode = AutoFlightVerticalMode.None;
                        _headingPreselectTimer = 0f;
                    }
                }
            }

            // 8. ROLL OUT 偏离跑道退出检查（FCOM DSC-22_30-40-80-50：偏差 > 20° 时断开 AP 并退出）
            if (_lateralActiveMode == AutoFlightLateralMode.RollOut)
            {
                var gsKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt);
                var currHdgDeg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);
                var refCourseDeg = gsKt >= rollOutTrackMinGsKt ? currTrackDeg : currHdgDeg;
                if (Mathf.Abs(Mathf.DeltaAngle(locCourseDeg, refCourseDeg)) > rollOutExitTrackDiffDeg)
                {
                    _rollOutExitTimer += dt;
                    if (_rollOutExitTimer >= rollOutExitHoldSec)
                    {
                        DisconnectAllAp(ApDisconnectReason.RollOutExit);
                        ClearAllModesAndApproach();
                        return;
                    }
                }
                else
                {
                    _rollOutExitTimer = 0f;
                }
            }
            else
            {
                _rollOutExitTimer = 0f;
            }
        }

        private float EstimateApproachDistanceM(bool dmeValid, float dmeNm, float radioAltFt, float nominalGsAngleDeg)
        {
            if (dmeValid && dmeNm > 0.1f)
            {
                return Mathf.Clamp(dmeNm * RadioNavMath.MetersPerNauticalMile, 1200f, 25000f);
            }

            var raMeters = Mathf.Max(radioAltFt / UnitConverterUtils.FeetPerMeter, 30f);
            var tanAngle = Mathf.Max(Mathf.Tan(nominalGsAngleDeg * Mathf.Deg2Rad), 0.02f);
            return Mathf.Clamp(raMeters / tanAngle, 1500f, 18000f);
        }

        private void UpdateAltitudeCaptureAndArm()
        {
            if (_verticalActiveMode == AutoFlightVerticalMode.GsStar ||
                _verticalActiveMode == AutoFlightVerticalMode.Gs ||
                _verticalActiveMode == AutoFlightVerticalMode.Land ||
                _verticalActiveMode == AutoFlightVerticalMode.Flare ||
                _verticalActiveMode == AutoFlightVerticalMode.RollOut)
            {
                return;
            }

            var gsArmed = IsGsArmed();
            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            var vsFpm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);
            var altError = targetAlt - currAlt;
            // FCOM DSC-22_30-40-50-10 L2: 偏离 FCU 选定高度超过 250 ft 时解锁 ALT 预位
            if (_verticalActiveMode != AutoFlightVerticalMode.Alt &&
                Mathf.Abs(altError) > altArmUnlockDeltaFt)
            {
                _altArmUnlocked = true;
            }
            var isCaptureInhibited = _altChangeInhibitTimer > 0f;
            var captureLeadFt = ComputeCaptureLeadFt(vsFpm);

            if (_verticalActiveMode == AutoFlightVerticalMode.OpClb)
            {
                // 包括接近目标高度及已轻微过冲（altError < 0）的情况
                if (!isCaptureInhibited && altError <= captureLeadFt)
                {
                    EnterAltStar(targetAlt);
                    return;
                }
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.OpDes)
            {
                // 包括接近目标高度及已轻微过冲（altError > 0）的情况
                if (!isCaptureInhibited && altError >= -captureLeadFt)
                {
                    EnterAltStar(targetAlt);
                    return;
                }
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Vs ||
                     _verticalActiveMode == AutoFlightVerticalMode.Fpa)
            {
                var commandedDir = _verticalActiveMode == AutoFlightVerticalMode.Vs
                    ? (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm)
                    : _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);

                var commandedTowardTarget = (altError > 0f && commandedDir > 0f) ||
                                            (altError < 0f && commandedDir < 0f);
                var canArmAlt = _altArmUnlocked && commandedTowardTarget;
                var approaching = (altError > 0f && vsFpm > 30f) ||
                                  (altError < 0f && vsFpm < -30f);

                if (!isCaptureInhibited && canArmAlt && approaching && Mathf.Abs(altError) <= captureLeadFt)
                {
                    EnterAltStar(targetAlt);
                    return;
                }
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Srs)
            {
                var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
                if (!isCaptureInhibited && radioAlt > srsAltCaptureMinRaFt && altError <= captureLeadFt)
                {
                    EnterAltStar(targetAlt);
                    _isSrsGoAround = false;
                    _srsTargetSpeedKt = 0f;
                }
                return;
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.AltStar)
            {
                var absCapErr = Mathf.Abs(_capturedAltitudeFt - currAlt);
                if (absCapErr <= altStarSettleBandFt)
                {
                    _altStarSettleTimer += Time.fixedDeltaTime;
                }
                else
                {
                    _altStarSettleTimer = 0f;
                }

                if ((absCapErr <= altLockBandFt && Mathf.Abs(vsFpm) <= altLockMaxVsFpm) ||
                    _altStarSettleTimer >= altStarSettleTimeSec)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.Alt;
                    _altStarSettleTimer = 0f;
                    _altArmUnlocked = false;
                }

                _verticalArmedMode = gsArmed ? AutoFlightVerticalMode.Gs : AutoFlightVerticalMode.None;
                return;
            }

            // ALT 预位条件（若同时预位 G/S，合并为 AltGs 以便 FMA 第二行显示 "ALT G/S"）
            var shouldArmAlt = false;
            if (_verticalActiveMode == AutoFlightVerticalMode.OpClb ||
                _verticalActiveMode == AutoFlightVerticalMode.OpDes)
            {
                shouldArmAlt = true;
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Vs)
            {
                var targetVs = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm);
                shouldArmAlt = _altArmUnlocked && ((altError > 0f && targetVs > 0) || (altError < 0f && targetVs < 0));
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Fpa)
            {
                var targetFpa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);
                shouldArmAlt = _altArmUnlocked && ((altError > 0f && targetFpa > 0f) || (altError < 0f && targetFpa < 0f));
            }

            if (gsArmed && shouldArmAlt)
                _verticalArmedMode = AutoFlightVerticalMode.AltGs;
            else if (gsArmed)
                _verticalArmedMode = AutoFlightVerticalMode.Gs;
            else if (shouldArmAlt)
                _verticalArmedMode = AutoFlightVerticalMode.Alt;
            else
                _verticalArmedMode = AutoFlightVerticalMode.None;
        }

        private void EnterAltStar(float targetAlt)
        {
            _capturedAltitudeFt = targetAlt;
            _verticalActiveMode = AutoFlightVerticalMode.AltStar;
            _verticalArmedMode = IsGsArmed() ? AutoFlightVerticalMode.Gs : AutoFlightVerticalMode.None;
            _altStarSettleTimer = 0f;
        }

        private void CheckSpeedProtectionReversion()
        {
            if (_verticalActiveMode != AutoFlightVerticalMode.Vs &&
                _verticalActiveMode != AutoFlightVerticalMode.Fpa)
            {
                return;
            }

            var vls = _ReadFloat(AvionicsBusFloatDataIds.v32NN_Frequent_FAC_1_LowestSelectableSpeed);
            var vMax = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_FAC_1_MaxSpeed);
            var hasValidVls = vls > 80f;
            var hasValidVmax = vMax > 120f;
            if (!hasValidVls && !hasValidVmax) return;

            var ias = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed);
            var iasTrend = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeedDetla);
            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);

            var isClimbing = _verticalActiveMode == AutoFlightVerticalMode.Vs
                ? _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm) > 0
                : _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg) > 0f;

            var isDescending = _verticalActiveMode == AutoFlightVerticalMode.Vs
                ? _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm) < 0
                : _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg) < 0f;

            if (hasValidVls && isClimbing && ias < vls + lowSpeedReversionMarginKt && iasTrend < -speedTrendTriggerKt)
            {
                if (targetAlt > currAlt)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpClb;
                    _verticalArmedMode = IsGsArmed() ? AutoFlightVerticalMode.AltGs : AutoFlightVerticalMode.Alt;
                    _altArmUnlocked = true;
                }
                else if (targetAlt < currAlt - 100f)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpDes;
                    _verticalArmedMode = IsGsArmed() ? AutoFlightVerticalMode.AltGs : AutoFlightVerticalMode.Alt;
                    _altArmUnlocked = true;
                }
                else
                {
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, 0);
                    _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, 0f);
                }

                return;
            }

            if (hasValidVmax && isDescending && ias > vMax - highSpeedReversionMarginKt && iasTrend > speedTrendTriggerKt)
            {
                if (targetAlt < currAlt)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpDes;
                    _verticalArmedMode = IsGsArmed() ? AutoFlightVerticalMode.AltGs : AutoFlightVerticalMode.Alt;
                    _altArmUnlocked = true;
                }
                else
                {
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, 0);
                    _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, 0f);
                }
            }
        }

        private void UpdateDerivedOutputs()
        {
            var grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            var raValid = IsRadioAltitudeValid(radioAlt);
            var anyAp = _ap1Active || _ap2Active;
            var bothAp = _ap1Active && _ap2Active;

            if (_verticalActiveMode == AutoFlightVerticalMode.OpClb ||
                _verticalActiveMode == AutoFlightVerticalMode.Srs)
            {
                _autoThrustRequestedMode = AutoThrustRequestedMode.ThrustClimb;
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.OpDes)
            {
                _autoThrustRequestedMode = AutoThrustRequestedMode.ThrustIdle;
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Flare &&
                     anyAp &&
                     raValid &&
                     radioAlt <= retardIdleRaFt)
            {
                _autoThrustRequestedMode = AutoThrustRequestedMode.ThrustIdle;
            }
            else
            {
                _autoThrustRequestedMode = AutoThrustRequestedMode.Speed;
            }

            // Approach & Landing Capability（仅在预位/接通进近方式后显示）
            var athrAvail = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise) ||
                            _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed);
            var approachGuidanceCaptured = IsLocEngaged() || IsGsEngaged();

            var rawCap = AutoFlightApproachCapability.None;
            if (IsGsArmed() || IsGsEngaged())
            {
                if (bothAp && athrAvail && raValid)
                    rawCap = AutoFlightApproachCapability.Cat3Dual;
                else if (bothAp && raValid)
                    rawCap = AutoFlightApproachCapability.Cat2;
                else if (anyAp && approachGuidanceCaptured && athrAvail && raValid)
                    rawCap = AutoFlightApproachCapability.Cat3Single;
                else if (anyAp && approachGuidanceCaptured && raValid)
                    rawCap = AutoFlightApproachCapability.Cat2;
                else
                    rawCap = AutoFlightApproachCapability.Cat1;
            }
            else if (IsLocEngaged() || _lateralArmedMode == AutoFlightLateralMode.Loc)
            {
                rawCap = AutoFlightApproachCapability.Cat1;
            }

            if (IsAutolandCommonMode() && anyAp && raValid && radioAlt < capabilityMemorizeRaFt)
            {
                if (_memorizedApproachCapability == AutoFlightApproachCapability.None &&
                    (rawCap == AutoFlightApproachCapability.Cat3Single ||
                     rawCap == AutoFlightApproachCapability.Cat3Dual))
                {
                    _memorizedApproachCapability = rawCap;
                }

                if (_memorizedApproachCapability == AutoFlightApproachCapability.Cat3Dual && !bothAp)
                {
                    _memorizedApproachCapability = AutoFlightApproachCapability.Cat3Single;
                }

                _approachCapability = _memorizedApproachCapability != AutoFlightApproachCapability.None
                    ? _memorizedApproachCapability
                    : rawCap;
            }
            else
            {
                _memorizedApproachCapability = AutoFlightApproachCapability.None;
                _approachCapability = rawCap;
            }

            // FD Valid Flags（FCOM DSC-22_30-20-30/40）
            var flags = FdCommandValidFlags.None;
            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode) &&
                _verticalActiveMode != AutoFlightVerticalMode.Srs &&
                _verticalActiveMode != AutoFlightVerticalMode.Flare &&
                _verticalActiveMode != AutoFlightVerticalMode.RollOut &&
                _lateralActiveMode != AutoFlightLateralMode.Flare &&
                _lateralActiveMode != AutoFlightLateralMode.RollOut)
            {
                flags = (byte)(flags | FdCommandValidFlags.FpdBirdMode);
            }

            var mmrFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            var yawGuidanceAvail = (mmrFlags & (byte)MmrStatusFlags.Tuned) != 0;

            if (_lateralActiveMode == AutoFlightLateralMode.RollOut)
            {
                if (yawGuidanceAvail)
                {
                    flags = (byte)(flags | FdCommandValidFlags.YawBarValid);
                }
            }
            else if (!grounded)
            {
                if (_verticalActiveMode == AutoFlightVerticalMode.Srs ||
                    _verticalActiveMode == AutoFlightVerticalMode.Flare ||
                    (_verticalActiveMode != AutoFlightVerticalMode.None && radioAlt >= fdMinRadioAltitudeFt))
                {
                    flags = (byte)(flags | FdCommandValidFlags.PitchBarValid);
                }

                if (_lateralActiveMode == AutoFlightLateralMode.Flare && radioAlt < fdYawBarMaxRaFt)
                {
                    if (yawGuidanceAvail)
                    {
                        flags = (byte)(flags | FdCommandValidFlags.YawBarValid);
                    }
                }
                else if (_lateralActiveMode != AutoFlightLateralMode.None && radioAlt >= fdMinRadioAltitudeFt)
                {
                    flags = (byte)(flags | FdCommandValidFlags.RollBarValid);
                }
            }

            _fdValidFlags = flags;

            if (!IsDashedLateralMode(_lateralActiveMode) || IsLandLocked())
            {
                _headingPreselectTimer = 0f;
            }
            _headingWindowDashed = IsDashedLateralMode(_lateralActiveMode) && _headingPreselectTimer <= 0f;
        }

        #endregion

        #region Helpers & Bus Sync

        private bool IsOwner() => _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership);

        private bool IsLocEngaged()
        {
            return _lateralActiveMode == AutoFlightLateralMode.LocStar ||
                   _lateralActiveMode == AutoFlightLateralMode.Loc ||
                   _lateralActiveMode == AutoFlightLateralMode.Land ||
                   _lateralActiveMode == AutoFlightLateralMode.Flare ||
                   _lateralActiveMode == AutoFlightLateralMode.RollOut;
        }

        private bool IsGsEngaged()
        {
            return _verticalActiveMode == AutoFlightVerticalMode.GsStar ||
                   _verticalActiveMode == AutoFlightVerticalMode.Gs ||
                   _verticalActiveMode == AutoFlightVerticalMode.Land ||
                   _verticalActiveMode == AutoFlightVerticalMode.Flare ||
                   _verticalActiveMode == AutoFlightVerticalMode.RollOut;
        }

        private bool IsGsArmed()
        {
            return _verticalArmedMode == AutoFlightVerticalMode.Gs ||
                   _verticalArmedMode == AutoFlightVerticalMode.AltGs;
        }

        private bool IsApproachArmedOrEngaged()
        {
            return _lateralArmedMode == AutoFlightLateralMode.Loc ||
                   IsGsArmed() ||
                   IsLocEngaged() ||
                   IsGsEngaged();
        }

        private bool IsLandLocked()
        {
            return _lateralActiveMode == AutoFlightLateralMode.Land ||
                   _verticalActiveMode == AutoFlightVerticalMode.Land ||
                   _lateralActiveMode == AutoFlightLateralMode.Flare ||
                   _verticalActiveMode == AutoFlightVerticalMode.Flare ||
                   _lateralActiveMode == AutoFlightLateralMode.RollOut ||
                   _verticalActiveMode == AutoFlightVerticalMode.RollOut;
        }

        private static bool IsRadioAltitudeValid(float radioAlt)
        {
            return radioAlt >= -5f && radioAlt < 2499f;
        }

        private bool IsAutolandCommonMode()
        {
            return _lateralActiveMode == AutoFlightLateralMode.Land ||
                   _lateralActiveMode == AutoFlightLateralMode.Flare ||
                   _lateralActiveMode == AutoFlightLateralMode.RollOut;
        }

        /// <summary>
        /// FCOM DSC-22_30-40-80-10/20：预位阶段仅要求 ILS 已调谐（接收机可用），
        /// 不要求已进入有效波束/距离扇区或位于正航道半平面（BackCourse 仅在捕获判定时拦截）。
        /// </summary>
        private bool IsMmrIlsTuned()
        {
            var flags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_MMR_1_StatusFlags);
            return (flags & (byte)MmrStatusFlags.Tuned) != 0;
        }

        private bool CanArmLoc(float radioAlt)
        {
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return false;
            if (radioAlt <= minApproachArmRaFt) return false;
            if (!IsMmrIlsTuned()) return false;
            if (_verticalActiveMode == AutoFlightVerticalMode.Srs) return false;

            return _lateralActiveMode == AutoFlightLateralMode.Hdg ||
                   _lateralActiveMode == AutoFlightLateralMode.Trk ||
                   _lateralActiveMode == AutoFlightLateralMode.Nav;
        }

        private bool CanArmGs(float radioAlt)
        {
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return false;
            if (radioAlt <= minApproachArmRaFt) return false;
            if (!IsMmrIlsTuned()) return false;
            if (_verticalActiveMode == AutoFlightVerticalMode.Srs) return false;

            return _lateralActiveMode != AutoFlightLateralMode.Rwy &&
                   _lateralActiveMode != AutoFlightLateralMode.RwyTrk &&
                   _lateralActiveMode != AutoFlightLateralMode.GaTrk;
        }

        private void DisarmGsOnly()
        {
            if (_verticalArmedMode == AutoFlightVerticalMode.AltGs)
            {
                _verticalArmedMode = AutoFlightVerticalMode.Alt;
            }
            else if (_verticalArmedMode == AutoFlightVerticalMode.Gs)
            {
                _verticalArmedMode = AutoFlightVerticalMode.None;
            }
        }

        private void LatchIlsTuning()
        {
            _hasLatchedIlsTuning = true;
            _latchedIlsIndex = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveNavaidIndex);
            _latchedIlsFreqKhz = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz);
            _latchedIlsCourseDeg = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveCourseDeg);
        }

        private bool HasIlsTuningChanged()
        {
            return _latchedIlsIndex != _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveNavaidIndex) ||
                   _latchedIlsFreqKhz != _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveFrequencyKhz) ||
                   _latchedIlsCourseDeg != _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_MMR_1_ActiveCourseDeg);
        }

        private void ClearApproachLatchAndTimers()
        {
            _hasLatchedIlsTuning = false;
            _locEstablishedTimer = 0f;
            _gsStarElapsedTimer = 0f;
            _locLossTimer = 0f;
            _gsLossTimer = 0f;
        }

        private static bool IsDashedLateralMode(AutoFlightLateralMode mode)
        {
            return mode != AutoFlightLateralMode.None &&
                   mode != AutoFlightLateralMode.Hdg &&
                   mode != AutoFlightLateralMode.Trk;
        }

        private void WriteSelectedHeading(int headingDeg)
        {
            _lastSelectedHeadingOrTrackDeg = headingDeg;
            _isWritingOwnFcuSelection = true;
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg, headingDeg);
            _isWritingOwnFcuSelection = false;
        }

        private void SyncHeadingWindowToCurrent(bool isTrkFpa)
        {
            var refDeg = isTrkFpa
                ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg)
                : _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);
            WriteSelectedHeading(NormalizeDegInt(refDeg));
        }

        private void RevertLateralToBasic(bool isTrkFpa)
        {
            SyncHeadingWindowToCurrent(isTrkFpa);
            _headingPreselectTimer = 0f;
            _lateralActiveMode = isTrkFpa ? AutoFlightLateralMode.Trk : AutoFlightLateralMode.Hdg;
            _lateralArmedMode = AutoFlightLateralMode.None;
            _locEstablishedTimer = 0f;
            _locLossTimer = 0f;
        }

        private void RevertVerticalToBasic(bool isTrkFpa)
        {
            SyncVerticalWindowToCurrent(isTrkFpa);
            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            _altArmUnlocked = Mathf.Abs(targetAlt - currAlt) > altArmUnlockDeltaFt;
            _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
            _verticalArmedMode = AutoFlightVerticalMode.None;
            _capturedAltitudeFt = 0f;
            _altStarSettleTimer = 0f;
            _gsStarElapsedTimer = 0f;
            _gsLossTimer = 0f;
        }

        private void DisarmOrRevertVerticalApproach(bool isTrkFpa)
        {
            if (IsGsArmed())
            {
                DisarmGsOnly();
            }
            else if (IsGsEngaged())
            {
                RevertVerticalToBasic(isTrkFpa);
            }
        }

        private bool IsGuidanceChannelActive()
        {
            return _ap1Active ||
                   _ap2Active ||
                   _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn) ||
                   _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn);
        }

        private void SyncVerticalWindowToCurrent(bool isTrkFpa)
        {
            if (isTrkFpa)
            {
                var fpa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg);
                var roundedFpa = Mathf.Clamp(Mathf.Round(fpa * 10f) * 0.1f, -9.9f, 9.9f);
                _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, roundedFpa);
            }
            else
            {
                var vs = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);
                var roundedVs = Mathf.Clamp(Mathf.RoundToInt(vs / 100f) * 100, -6000, 6000);
                _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, roundedVs);
            }
        }

        private float ConvertVsFpmToFpaDeg(float vsFpm)
        {
            var tasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt);
            var tasMps = Mathf.Max(tasKt / UnitConverterUtils.MetersPerSecondToKnots, 45f);
            var vsMps = vsFpm / (60f * UnitConverterUtils.FeetPerMeter);
            var fpaDeg = Mathf.Asin(Mathf.Clamp(vsMps / tasMps, -0.5f, 0.5f)) * Mathf.Rad2Deg;
            return Mathf.Clamp(Mathf.Round(fpaDeg * 10f) * 0.1f, -9.9f, 9.9f);
        }

        private int ConvertFpaDegToVsFpm(float fpaDeg)
        {
            var tasKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt);
            var tasMps = Mathf.Max(tasKt / UnitConverterUtils.MetersPerSecondToKnots, 45f);
            var vsMps = tasMps * Mathf.Sin(fpaDeg * Mathf.Deg2Rad);
            var vsFpm = vsMps * 60f * UnitConverterUtils.FeetPerMeter;
            return Mathf.Clamp(Mathf.RoundToInt(vsFpm / 100f) * 100, -6000, 6000);
        }

        private static int NormalizeDegInt(float deg)
        {
            var rounded = Mathf.RoundToInt(deg) % 360;
            if (rounded < 0) rounded += 360;
            return rounded;
        }

        private void ResetStateToDefault()
        {
            _lateralActiveMode = AutoFlightLateralMode.None;
            _lateralArmedMode = AutoFlightLateralMode.None;
            _verticalActiveMode = AutoFlightVerticalMode.None;
            _verticalArmedMode = AutoFlightVerticalMode.None;
            _autoThrustRequestedMode = AutoThrustRequestedMode.Speed;
            _fdValidFlags = FdCommandValidFlags.None;
            _apDisconnectReason = ApDisconnectReason.None;
            _approachCapability = AutoFlightApproachCapability.None;
            _ap1Active = false;
            _ap2Active = false;
            _ilsTuningFrozen = false;
            _headingWindowDashed = false;
            _capturedAltitudeFt = 0f;
            _srsTargetSpeedKt = 0f;
            _srsBaseV2Kt = 0f;
            _srsAccelAltFt = 0f;
            _isSrsGoAround = false;
            _wasGuidanceChannelActive = false;
            _airborneTime = 0f;
            _groundedTime = goAroundMaxGroundTimeSec;
            _wasGrounded = true;
            _wasAirborneBeforeTouchdown = false;
            _wasTogaDetent = false;
            _pilotOverrideTimer = 0f;
            ResetManualTrimOverrideTracking();
            _altChangeInhibitTimer = 0f;
            _altStarSettleTimer = 0f;
            _altArmUnlocked = true;
            _headingPreselectTimer = 0f;
            _memorizedApproachCapability = AutoFlightApproachCapability.None;
            _rollOutExitTimer = 0f;
            ClearApproachLatchAndTimers();
        }

        private void SyncCacheFromBus()
        {
            _lateralActiveMode = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            _lateralArmedMode = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode));
            _verticalActiveMode = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            _verticalArmedMode = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode));
            _autoThrustRequestedMode = (AutoThrustRequestedMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode));
            _fdValidFlags = _ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags);
            _apDisconnectReason = (ApDisconnectReason)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApDisconnectReason));
            _approachCapability = (AutoFlightApproachCapability)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability));
            _ap1Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active);
            _ap2Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active);
            _ilsTuningFrozen = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen);
            _headingWindowDashed = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed);
            _capturedAltitudeFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt);
            _srsTargetSpeedKt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt);

            _pubLateralActive = Convert.ToByte(_lateralActiveMode);
            _pubLateralArmed = Convert.ToByte(_lateralArmedMode);
            _pubVerticalActive = Convert.ToByte(_verticalActiveMode);
            _pubVerticalArmed = Convert.ToByte(_verticalArmedMode);
            _pubAthrMode = Convert.ToByte(_autoThrustRequestedMode);
            _pubFdFlags = _fdValidFlags;
            _pubDisconnectReason = Convert.ToByte(_apDisconnectReason);
            _pubApproachCapability = Convert.ToByte(_approachCapability);
            _pubAp1 = _ap1Active;
            _pubAp2 = _ap2Active;
            _pubAnyAp = _ap1Active || _ap2Active;
            _pubIlsTuningFrozen = _ilsTuningFrozen;
            _pubHeadingWindowDashed = _headingWindowDashed;
            _pubCapturedAlt = _capturedAltitudeFt;
            _pubSrsTargetSpeedKt = _srsTargetSpeedKt;
            _hasPublished = true;

            _headingPreselectTimer = (IsDashedLateralMode(_lateralActiveMode) && !_headingWindowDashed && !IsLandLocked())
                ? headingPreselectTimeoutSec
                : 0f;

            _lastSelectedHeadingOrTrackDeg = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg);
            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            _lastSelectedAltitudeFt = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            if (_verticalActiveMode == AutoFlightVerticalMode.Alt)
            {
                _altArmUnlocked = Mathf.Abs(targetAlt - _capturedAltitudeFt) >= 1f;
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Vs || _verticalActiveMode == AutoFlightVerticalMode.Fpa)
            {
                var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
                _altArmUnlocked = _verticalArmedMode == AutoFlightVerticalMode.Alt ||
                                  _verticalArmedMode == AutoFlightVerticalMode.AltGs ||
                                  Mathf.Abs(targetAlt - currAlt) > altArmUnlockDeltaFt;
            }
            else
            {
                _altArmUnlocked = true;
            }

            if (IsApproachArmedOrEngaged() && !_hasLatchedIlsTuning)
            {
                LatchIlsTuning();
            }
        }

        private void PublishIfChanged(bool force)
        {
            var latActive = Convert.ToByte(_lateralActiveMode);
            var latArmed = Convert.ToByte(_lateralArmedMode);
            var vertActive = Convert.ToByte(_verticalActiveMode);
            var vertArmed = Convert.ToByte(_verticalArmedMode);
            var athrMode = Convert.ToByte(_autoThrustRequestedMode);
            var fdFlags = _fdValidFlags;
            var discReason = Convert.ToByte(_apDisconnectReason);
            var approachCap = Convert.ToByte(_approachCapability);
            var anyAp = _ap1Active || _ap2Active;

            var doForce = force || !_hasPublished;

            if (doForce || _pubLateralActive != latActive)
            {
                _pubLateralActive = latActive;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode, latActive);
            }

            if (doForce || _pubLateralArmed != latArmed)
            {
                _pubLateralArmed = latArmed;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode, latArmed);
            }

            if (doForce || _pubVerticalActive != vertActive)
            {
                _pubVerticalActive = vertActive;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode, vertActive);
            }

            if (doForce || _pubVerticalArmed != vertArmed)
            {
                _pubVerticalArmed = vertArmed;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode, vertArmed);
            }

            if (doForce || _pubAthrMode != athrMode)
            {
                _pubAthrMode = athrMode;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode, athrMode);
            }

            if (doForce || _pubFdFlags != fdFlags)
            {
                _pubFdFlags = fdFlags;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags, fdFlags);
            }

            if (doForce || _pubDisconnectReason != discReason)
            {
                _pubDisconnectReason = discReason;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApDisconnectReason, discReason);
            }

            if (doForce || _pubApproachCapability != approachCap)
            {
                _pubApproachCapability = approachCap;
                _WriteAndNotifyByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_ApproachCapability, approachCap);
            }

            if (doForce || _pubAp1 != _ap1Active)
            {
                _pubAp1 = _ap1Active;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active, _ap1Active);
            }

            if (doForce || _pubAp2 != _ap2Active)
            {
                _pubAp2 = _ap2Active;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active, _ap2Active);
            }

            if (doForce || _pubAnyAp != anyAp)
            {
                _pubAnyAp = anyAp;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoPilot_Engaged, anyAp);
            }

            if (doForce || _pubIlsTuningFrozen != _ilsTuningFrozen)
            {
                _pubIlsTuningFrozen = _ilsTuningFrozen;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen, _ilsTuningFrozen);
            }

            if (doForce || _pubHeadingWindowDashed != _headingWindowDashed)
            {
                _pubHeadingWindowDashed = _headingWindowDashed;
                _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed, _headingWindowDashed);
            }

            if (doForce || !Mathf.Approximately(_pubCapturedAlt, _capturedAltitudeFt))
            {
                _pubCapturedAlt = _capturedAltitudeFt;
                _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt, _capturedAltitudeFt);
            }

            if (doForce || !Mathf.Approximately(_pubSrsTargetSpeedKt, _srsTargetSpeedKt))
            {
                _pubSrsTargetSpeedKt = _srsTargetSpeedKt;
                _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt, _srsTargetSpeedKt);
            }

            _hasPublished = true;
        }

        #endregion
    }
}
