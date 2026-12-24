using System;
using UdonSharp;
using UnityEngine;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;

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
        public float altCaptureDecelG = 0.08f;
        public float altCaptureResponseTimeSec = 3.5f;
        public float minCaptureLeadFt = 100f;
        public float maxCaptureLeadFt = 1500f;
        public float altStarExitDeltaFt = 250f;
        public float altLockBandFt = 40f;
        public float altLockMaxVsFpm = 150f;
        public float altStarSettleBandFt = 50f;
        public float altStarSettleTimeSec = 1.5f;
        public float captureInhibitClearDistanceFt = 300f;

        [Header("--- AP Engagement & Protection ---")]
        public float minAirborneTimeForApSec = 2.0f;
        public float pilotOverrideThreshold = 0.5f;
        public float pilotOverrideYawThreshold = 0.6f;
        public float pilotOverrideHoldSec = 0.15f;
        public float apMaxPitchUpDeg = 25f;
        public float apMaxPitchDownDeg = -15f;
        public float apMaxBankDeg = 45f;
        public float fdMinRadioAltitudeFt = 30f;

        [Header("--- Speed Protection Reversion ---")]
        public float lowSpeedReversionMarginKt = 2f;
        public float highSpeedReversionMarginKt = 2f;
        public float speedTrendTriggerKt = 0.5f;

        // Owner 内部状态缓存
        private AutoFlightLateralMode _lateralActiveMode;
        private AutoFlightLateralMode _lateralArmedMode;
        private AutoFlightVerticalMode _verticalActiveMode;
        private AutoFlightVerticalMode _verticalArmedMode;
        private AutoThrustRequestedMode _autoThrustRequestedMode;
        private byte _fdValidFlags;
        private ApDisconnectReason _apDisconnectReason;
        private bool _ap1Active;
        private bool _ap2Active;
        private float _capturedAltitudeFt;

        // 上次已发布到总线的镜像（仅变更时 Notify）
        private bool _hasPublished;
        private byte _pubLateralActive;
        private byte _pubLateralArmed;
        private byte _pubVerticalActive;
        private byte _pubVerticalArmed;
        private byte _pubAthrMode;
        private byte _pubFdFlags;
        private byte _pubDisconnectReason;
        private bool _pubAp1;
        private bool _pubAp2;
        private bool _pubAnyAp;
        private float _pubCapturedAlt;

        // 运行时追踪
        private bool _isPostStarted;
        private bool _wasGuidanceChannelActive;
        private float _airborneTime;
        private float _pilotOverrideTimer;
        private bool _hasInhibitedCaptureAlt;
        private float _inhibitCaptureAltFt;
        private float _altStarSettleTimer;

        protected override void _OnAvionicsBusStart()
        {
            ResetStateToDefault();
            PublishIfChanged(true);

            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_CommandSequence,
                nameof(_OnFcuCommandReceived));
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
        }

        public void _OnFlightDirectorSwitchChanged()
        {
            if (!_isPostStarted) return;
            if (!IsOwner()) return;

            EvaluateGuidanceChannelTransition();
            UpdateDerivedOutputs();
            PublishIfChanged(false);
        }

        public void _OnFcuCommandReceived()
        {
            if (!_isPostStarted) return;
            if (!IsOwner()) return;

            var cmd = (FcuCommandType)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_FCU_PendingCommand));
            HandleFcuCommand(cmd);
            EvaluateGuidanceChannelTransition();
            UpdateDerivedOutputs();
            PublishIfChanged(false);
        }

        private void FixedUpdate()
        {
            if (!_isPostStarted) return;
            if (!IsOwner()) return;

            var dt = Time.fixedDeltaTime;
            var grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            _airborneTime = grounded ? 0f : (_airborneTime + dt);

            EvaluateGuidanceChannelTransition();

            if (_ap1Active || _ap2Active)
            {
                CheckApAutoDisconnect(dt, grounded);
                EvaluateGuidanceChannelTransition();
            }

            if (IsGuidanceChannelActive())
            {
                UpdateAltitudeCaptureAndArm();
                CheckSpeedProtectionReversion();
            }

            UpdateDerivedOutputs();
            PublishIfChanged(false);
        }

        #region Command Handling

        private void HandleFcuCommand(FcuCommandType cmd)
        {
            switch (cmd)
            {
                case FcuCommandType.PushHeading:
                    // Phase 1 无 FMS：通过钩子忽略 Managed 请求，保持 Selected 模式与窗口
                    if (!CanEngageManagedLateral()) return;
                    break;

                case FcuCommandType.PushAltitude:
                    if (!CanEngageManagedVertical()) return;
                    break;

                case FcuCommandType.PushSpeed:
                    if (!CanEngageManagedSpeed()) return;
                    break;

                case FcuCommandType.PullHeading:
                    HandlePullHeading();
                    break;

                case FcuCommandType.PullAltitude:
                    HandlePullAltitude();
                    break;

                case FcuCommandType.PullVerticalSpeed:
                    HandlePullVerticalSpeed();
                    break;

                case FcuCommandType.PushVerticalSpeed:
                    HandlePushVerticalSpeed();
                    break;

                case FcuCommandType.TurnAltitude:
                    HandleTurnAltitude();
                    break;

                case FcuCommandType.ToggleTrkFpa:
                    HandleToggleTrkFpa();
                    break;

                case FcuCommandType.PressAp1:
                    HandlePressAp(true);
                    break;

                case FcuCommandType.PressAp2:
                    HandlePressAp(false);
                    break;

                case FcuCommandType.PressLoc:
                case FcuCommandType.PressAppr:
                case FcuCommandType.PressExped:
                    // Phase 2/3 预留：LOC / APPR / EXPED
                    break;
            }
        }

        // 未来 FMS/LNAV 接入时扩展这三个钩子
        private bool CanEngageManagedLateral() => false;
        private bool CanEngageManagedVertical() => false;
        private bool CanEngageManagedSpeed() => false;

        private void HandlePullHeading()
        {
            if (!IsGuidanceChannelActive()) return;
            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            _lateralActiveMode = isTrkFpa ? AutoFlightLateralMode.Trk : AutoFlightLateralMode.Hdg;
            _lateralArmedMode = AutoFlightLateralMode.None;
        }

        private void HandlePullAltitude()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;

            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);

            _hasInhibitedCaptureAlt = false;
            _altStarSettleTimer = 0f;

            if (Mathf.Abs(targetAlt - currAlt) <= altImmediateHoldBandFt)
            {
                _capturedAltitudeFt = targetAlt;
                _verticalActiveMode = AutoFlightVerticalMode.Alt;
                _verticalArmedMode = AutoFlightVerticalMode.None;
            }
            else
            {
                _capturedAltitudeFt = 0f;
                _verticalActiveMode = targetAlt > currAlt
                    ? AutoFlightVerticalMode.OpClb
                    : AutoFlightVerticalMode.OpDes;
                _verticalArmedMode = AutoFlightVerticalMode.Alt;
            }
        }

        private void HandlePullVerticalSpeed()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;

            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            var vsFpm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);
            var captureLeadFt = ComputeCaptureLeadFt(vsFpm);

            if (_verticalActiveMode == AutoFlightVerticalMode.AltStar ||
                Mathf.Abs(targetAlt - currAlt) <= captureLeadFt)
            {
                _hasInhibitedCaptureAlt = true;
                _inhibitCaptureAltFt = targetAlt;
                _capturedAltitudeFt = 0f;
                _altStarSettleTimer = 0f;
            }

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            if (_verticalActiveMode != AutoFlightVerticalMode.Vs &&
                _verticalActiveMode != AutoFlightVerticalMode.Fpa)
            {
                SyncVerticalWindowToCurrent(isTrkFpa);
            }

            _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
        }

        private void HandlePushVerticalSpeed()
        {
            if (!IsGuidanceChannelActive()) return;
            if (_ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded)) return;

            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            _hasInhibitedCaptureAlt = true;
            _inhibitCaptureAltFt = targetAlt;
            _capturedAltitudeFt = 0f;
            _altStarSettleTimer = 0f;

            var isTrkFpa = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, 0);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, 0f);
            _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
        }

        private void HandleTurnAltitude()
        {
            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);

            if (_hasInhibitedCaptureAlt && !Mathf.Approximately(targetAlt, _inhibitCaptureAltFt))
            {
                _hasInhibitedCaptureAlt = false;
            }

            // ALT 保持期间仅改预选高度窗，不动 _capturedAltitudeFt
            if (_verticalActiveMode == AutoFlightVerticalMode.Alt) return;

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

            if (nextTrkFpa)
            {
                if (_lateralActiveMode == AutoFlightLateralMode.Hdg)
                {
                    var track = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg);
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg,
                        NormalizeDegInt(track));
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
                    var hdg = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg,
                        NormalizeDegInt(hdg));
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

            // 接通 AP 时若某通道为 None，自动进入 Basic Mode
            EngageMissingBasicModes();
        }

        private bool IsApproachDualApAllowed()
        {
            return _verticalArmedMode == AutoFlightVerticalMode.Gs ||
                   _verticalActiveMode == AutoFlightVerticalMode.GsStar ||
                   _verticalActiveMode == AutoFlightVerticalMode.Gs;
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
                // 双 FD 全关且无 AP 接通：彻底复位全部方式并将 A/THR 回退到 SPEED
                _lateralActiveMode = AutoFlightLateralMode.None;
                _lateralArmedMode = AutoFlightLateralMode.None;
                _verticalActiveMode = AutoFlightVerticalMode.None;
                _verticalArmedMode = AutoFlightVerticalMode.None;
                _capturedAltitudeFt = 0f;
                _autoThrustRequestedMode = AutoThrustRequestedMode.Speed;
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
                var refDeg = isTrkFpa
                    ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg)
                    : _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);
                _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg,
                    NormalizeDegInt(refDeg));
                _lateralActiveMode = isTrkFpa ? AutoFlightLateralMode.Trk : AutoFlightLateralMode.Hdg;
                _lateralArmedMode = AutoFlightLateralMode.None;
            }

            if (_verticalActiveMode == AutoFlightVerticalMode.None)
            {
                SyncVerticalWindowToCurrent(isTrkFpa);
                _verticalActiveMode = isTrkFpa ? AutoFlightVerticalMode.Fpa : AutoFlightVerticalMode.Vs;
            }
        }

        private void CheckApAutoDisconnect(float dt, bool grounded)
        {
            if (grounded)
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

        private void DisconnectAllAp(ApDisconnectReason reason)
        {
            _ap1Active = false;
            _ap2Active = false;
            _apDisconnectReason = reason;
            _pilotOverrideTimer = 0f;
        }

        private float ComputeCaptureLeadFt(float vsFpm)
        {
            var absVsFps = Mathf.Abs(vsFpm) / 60f;
            var decelFtPerSec2 = Mathf.Max(altCaptureDecelG, 0.02f) * 9.80665f * UnitConverterUtils.FeetPerMeter;
            var kinematicLeadFt = (absVsFps * absVsFps) / (2f * decelFtPerSec2) + absVsFps * altCaptureResponseTimeSec;
            return Mathf.Clamp(kinematicLeadFt, minCaptureLeadFt, maxCaptureLeadFt);
        }

        private void UpdateAltitudeCaptureAndArm()
        {
            var targetAlt = (float)_ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt);
            var currAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet);
            var vsFpm = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute);
            var altError = targetAlt - currAlt;

            if (_hasInhibitedCaptureAlt &&
                Mathf.Abs(currAlt - _inhibitCaptureAltFt) > captureInhibitClearDistanceFt)
            {
                _hasInhibitedCaptureAlt = false;
            }

            var isInhibited = _hasInhibitedCaptureAlt && Mathf.Approximately(targetAlt, _inhibitCaptureAltFt);
            var captureLeadFt = ComputeCaptureLeadFt(vsFpm);

            if (_verticalActiveMode == AutoFlightVerticalMode.OpClb)
            {
                // 包括接近目标高度及已轻微过冲（altError < 0）的情况
                if (altError <= captureLeadFt)
                {
                    EnterAltStar(targetAlt);
                    return;
                }
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.OpDes)
            {
                // 包括接近目标高度及已轻微过冲（altError > 0）的情况
                if (altError >= -captureLeadFt)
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
                var approaching = (altError > 0f && vsFpm > 30f) ||
                                  (altError < 0f && vsFpm < -30f);

                if (!isInhibited && commandedTowardTarget && approaching && Mathf.Abs(altError) <= captureLeadFt)
                {
                    EnterAltStar(targetAlt);
                    return;
                }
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
                }

                _verticalArmedMode = AutoFlightVerticalMode.None;
                return;
            }

            // ALT 预位条件
            if (_verticalActiveMode == AutoFlightVerticalMode.OpClb ||
                _verticalActiveMode == AutoFlightVerticalMode.OpDes)
            {
                _verticalArmedMode = AutoFlightVerticalMode.Alt;
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Vs)
            {
                var targetVs = _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm);
                var commandedTowardTarget = (altError > 0f && targetVs > 0) || (altError < 0f && targetVs < 0);
                _verticalArmedMode = (!isInhibited && commandedTowardTarget)
                    ? AutoFlightVerticalMode.Alt
                    : AutoFlightVerticalMode.None;
            }
            else if (_verticalActiveMode == AutoFlightVerticalMode.Fpa)
            {
                var targetFpa = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg);
                var commandedTowardTarget = (altError > 0f && targetFpa > 0f) || (altError < 0f && targetFpa < 0f);
                _verticalArmedMode = (!isInhibited && commandedTowardTarget)
                    ? AutoFlightVerticalMode.Alt
                    : AutoFlightVerticalMode.None;
            }
            else
            {
                _verticalArmedMode = AutoFlightVerticalMode.None;
            }
        }

        private void EnterAltStar(float targetAlt)
        {
            _capturedAltitudeFt = targetAlt;
            _verticalActiveMode = AutoFlightVerticalMode.AltStar;
            _verticalArmedMode = AutoFlightVerticalMode.None;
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
            if (vls <= 80f || vMax <= 120f) return;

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

            if (isClimbing && ias < vls + lowSpeedReversionMarginKt && iasTrend < -speedTrendTriggerKt)
            {
                if (targetAlt > currAlt)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpClb;
                    _verticalArmedMode = AutoFlightVerticalMode.Alt;
                }
                else if (targetAlt < currAlt - 100f)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpDes;
                    _verticalArmedMode = AutoFlightVerticalMode.Alt;
                }
                else
                {
                    _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, 0);
                    _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, 0f);
                }

                return;
            }

            if (isDescending && ias > vMax - highSpeedReversionMarginKt && iasTrend > speedTrendTriggerKt)
            {
                if (targetAlt < currAlt)
                {
                    _verticalActiveMode = AutoFlightVerticalMode.OpDes;
                    _verticalArmedMode = AutoFlightVerticalMode.Alt;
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
            if (_verticalActiveMode == AutoFlightVerticalMode.OpClb)
                _autoThrustRequestedMode = AutoThrustRequestedMode.ThrustClimb;
            else if (_verticalActiveMode == AutoFlightVerticalMode.OpDes)
                _autoThrustRequestedMode = AutoThrustRequestedMode.ThrustIdle;
            else
                _autoThrustRequestedMode = AutoThrustRequestedMode.Speed;

            var flags = FdCommandValidFlags.None;
            if (_ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode))
            {
                flags = (byte)(flags | FdCommandValidFlags.FpdBirdMode);
            }

            var grounded = _ReadBool(AvionicsBusBoolDataIds.Sim_Frequent_Grounded);
            var radioAlt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_RA_1_RadioAltitude);
            if (!grounded && radioAlt >= fdMinRadioAltitudeFt)
            {
                if (_verticalActiveMode != AutoFlightVerticalMode.None)
                    flags = (byte)(flags | FdCommandValidFlags.PitchBarValid);
                if (_lateralActiveMode != AutoFlightLateralMode.None)
                    flags = (byte)(flags | FdCommandValidFlags.RollBarValid);
            }

            _fdValidFlags = flags;
        }

        #endregion

        #region Helpers & Bus Sync

        private bool IsOwner() => _ReadBool(AvionicsBusBoolDataIds.Sim_Infrequent_HaveAircraftOwnership);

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
            _ap1Active = false;
            _ap2Active = false;
            _capturedAltitudeFt = 0f;
            _wasGuidanceChannelActive = false;
            _airborneTime = 0f;
            _pilotOverrideTimer = 0f;
            _hasInhibitedCaptureAlt = false;
            _inhibitCaptureAltFt = 0f;
            _altStarSettleTimer = 0f;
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
            _ap1Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active);
            _ap2Active = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active);
            _capturedAltitudeFt = _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt);

            _pubLateralActive = Convert.ToByte(_lateralActiveMode);
            _pubLateralArmed = Convert.ToByte(_lateralArmedMode);
            _pubVerticalActive = Convert.ToByte(_verticalActiveMode);
            _pubVerticalArmed = Convert.ToByte(_verticalArmedMode);
            _pubAthrMode = Convert.ToByte(_autoThrustRequestedMode);
            _pubFdFlags = _fdValidFlags;
            _pubDisconnectReason = Convert.ToByte(_apDisconnectReason);
            _pubAp1 = _ap1Active;
            _pubAp2 = _ap2Active;
            _pubAnyAp = _ap1Active || _ap2Active;
            _pubCapturedAlt = _capturedAltitudeFt;
            _hasPublished = true;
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

            if (doForce || !Mathf.Approximately(_pubCapturedAlt, _capturedAltitudeFt))
            {
                _pubCapturedAlt = _capturedAltitudeFt;
                _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt, _capturedAltitudeFt);
            }

            _hasPublished = true;
        }

        #endregion
    }
}
