using System;
using TMPro;
using UdonSharp;
using UnityEngine;
using UnityEngine.UI;
using VAU.V320NeoNext.Runtime.Bus;
using VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common;
using VAU.V320NeoNext.Runtime.Systems.IndicatingRecording.DisplaySystem;

namespace VAU.V320NeoNext.Runtime.Systems.LegacyInstrument.FCU.Scripts
{
    /// <summary>
    /// FCU 飞行控制组件面板接口（纯 AvionicsBus 驱动）。
    /// 只负责采集面板交互意图、更新面板窗口/灯显并将设定值写入总线；
    /// 飞行方式状态机由 Owner 侧 <c>FlightModeController</c> 裁决，网络同步由 <c>FcuAvionicsBusSync</c> 负责。
    /// </summary>
    [UdonBehaviourSyncMode(BehaviourSyncMode.None)]
    public class FCU : AbstractAvionicsBusClient
    {
        private const int DefaultSpeedKt = 250;
        private const float DefaultMach = 0.78f;
        private const int DefaultHeadingDeg = 0;
        private const int DefaultAltitudeFt = 3000;
        private const int DefaultVsFpm = 0;
        private const float DefaultFpaDeg = 0f;

        private const int MinSpeedKt = 100;
        private const int MaxSpeedKt = 390;
        private const float MinMach = 0.10f;
        private const float MaxMach = 0.99f;
        private const int MinAltitudeFt = 100;
        private const int MaxAltitudeFt = 49000;
        private const int MinVsFpm = -6000;
        private const int MaxVsFpm = 6000;
        private const float MinFpaDeg = -9.9f;
        private const float MaxFpaDeg = 9.9f;

        private readonly int AP1_HASH = Animator.StringToHash("IsAP1On");
        private readonly int AP2_HASH = Animator.StringToHash("IsAP2On");
        private readonly int ATHR_HASH = Animator.StringToHash("IsAutoThrustOn");

        private bool _isBusReady;
        private bool _isDisplayDirty;

        #region UI Elements

        [Header("--- UI TEXT COMPONENTS (Safe Null Handled) ---")]
        public Animator cockpitAnimator;
        public DisplayRenderScheduler displayScheduler;

        // 兼容 Legacy Text
        public Text SpeedText;
        public Text HeadingText;
        public Text AltitudeText;
        public Text VerticalSpeedText;

        public TextMeshProUGUI SpeedTextTMP;
        public TextMeshProUGUI HeadingTextTMP;
        public TextMeshProUGUI AltitudeTextTMP;
        public TextMeshProUGUI VerticalSpeedTextTMP;

        [Header("--- UI LIGHTS & DOTS (Safe Null Handled) ---")]
        public GameObject SpeedModeIndicate;
        public GameObject MachModeIndicate;
        public GameObject SpeedManagedIndicate;

        public GameObject HeadingModeIndicate;
        public GameObject TrackModeIndicate;
        public GameObject GPSModeIndicate;
        public GameObject HeadingManagedIndicate;

        public GameObject HDGVSModeIndicate1;
        public GameObject HDGVSModeIndicate2;

        public GameObject TRKFPAModeIndicate1;
        public GameObject TRKFPAModeIndicate2;

        public GameObject VerticalSpeedManagedIndicate;
        public GameObject VerticalSpeedModeIndicate;
        public GameObject FPAModeIndicate;

        public GameObject ap1Light;
        public GameObject ap2Light;
        public GameObject fd1Light;
        public GameObject fd2Light;
        public GameObject athrLight;
        public GameObject locLight;
        public GameObject apprLight;
        public GameObject expedLight;

        #endregion

        #region Bus-Backed Read Properties

        public int TargetSpeedKt => _isBusReady ? _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt) : DefaultSpeedKt;
        public float TargetMach => _isBusReady ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach) : DefaultMach;
        public bool IsMachMode => _isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode);
        public int TargetHeadingOrTrackDeg => _isBusReady ? _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg) : DefaultHeadingDeg;
        public int TargetAltitudeFt => _isBusReady ? _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt) : DefaultAltitudeFt;
        public int AltitudeStepFt => (_isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100)) ? 100 : 1000;
        public bool IsMetricAltOn => _isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn);
        public int TargetVsFpm => _isBusReady ? _ReadInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm) : DefaultVsFpm;
        public float TargetFpaDeg => _isBusReady ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg) : DefaultFpaDeg;
        public bool IsTrkFpaMode => _isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode);
        public bool IsHeadingWindowDashed => _isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed);

        public bool IsAp1Active => _isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active);
        public bool IsAp2Active => _isBusReady && _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active);
        public bool IsAthrActive => _isBusReady && (
            _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise) ||
            _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed)
        );

        public bool IsLocArmedOrActive
        {
            get
            {
                if (!_isBusReady) return false;
                if (IsApprArmedOrActive) return false;
                var active = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
                var armed = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode));
                return active == AutoFlightLateralMode.Loc || active == AutoFlightLateralMode.LocStar ||
                       armed == AutoFlightLateralMode.Loc;
            }
        }

        public bool IsApprArmedOrActive
        {
            get
            {
                if (!_isBusReady) return false;
                var vActive = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
                var vArmed = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode));
                var lActive = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
                return vActive == AutoFlightVerticalMode.Gs || vActive == AutoFlightVerticalMode.GsStar ||
                       vActive == AutoFlightVerticalMode.Land || vActive == AutoFlightVerticalMode.Flare ||
                       vArmed == AutoFlightVerticalMode.Gs || vArmed == AutoFlightVerticalMode.AltGs ||
                       lActive == AutoFlightLateralMode.Land || lActive == AutoFlightLateralMode.RollOut;
            }
        }

        public bool IsExpedActive
        {
            get
            {
                if (!_isBusReady) return false;
                var vActive = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
                return vActive == AutoFlightVerticalMode.Exped;
            }
        }

        #endregion

        #region AvionicsBus Lifecycle

        protected override void _OnAvionicsBusStart()
        {
            _isBusReady = true;

            // 先写默认值（早于 FcuAvionicsBusSync 在 _OnAvionicsBusPostStart 的订阅）
            WriteDefaultFcuValues();

            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt, nameof(_OnDisplayStateChanged));
            _SubscribeFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach, nameof(_OnDisplayStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg, nameof(_OnDisplayStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt, nameof(_OnDisplayStateChanged));
            _SubscribeInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, nameof(_OnDisplayStateChanged));
            _SubscribeFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, nameof(_OnDisplayStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode, nameof(_OnDisplayStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode, nameof(_OnDisplayStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100, nameof(_OnDisplayStateChanged));

            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap1Active, nameof(_OnDisplayStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_Ap2Active, nameof(_OnDisplayStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Cruise, nameof(_OnDisplayStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoThrust_Armed, nameof(_OnDisplayStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode, nameof(_OnDisplayStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode, nameof(_OnDisplayStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode, nameof(_OnDisplayStateChanged));
            _SubscribeByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode, nameof(_OnDisplayStateChanged));
            _SubscribeBool(AvionicsBusBoolDataIds.V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed, nameof(_OnDisplayStateChanged));

            UpdateFCUDisplay();
        }

        protected override void _OnAvionicsBusRespawn_RunInOwner()
        {
            ResetFCU();
        }

        public void _OnDisplayStateChanged()
        {
            _isDisplayDirty = true;
        }

        private void LateUpdate()
        {
            if (!_isBusReady || !_isDisplayDirty) return;
            _isDisplayDirty = false;
            UpdateFCUDisplay();
        }

        private void WriteDefaultFcuValues()
        {
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt, DefaultSpeedKt);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach, DefaultMach);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg, DefaultHeadingDeg);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt, DefaultAltitudeFt);
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, DefaultVsFpm);
            _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, DefaultFpaDeg);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsTrkFpaMode, false);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode, false);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100, false);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn, false);
        }

        private void PublishFcuEvent(AvionicsBusOwnerEventIds id)
        {
            if (!_isBusReady) return;
            _PublishOwnerEvent(id);
        }

        #endregion

        #region Speed Knob Events

        public void TurnSpeedKnob(float delta)
        {
            if (!_isBusReady) return;

            if (IsMachMode)
            {
                var nextMach = Mathf.Clamp(TargetMach + delta * 0.01f, MinMach, MaxMach);
                nextMach = Mathf.Round(nextMach * 100f) * 0.01f;
                _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedMach, nextMach);
            }
            else
            {
                var nextSpeed = Mathf.Clamp(TargetSpeedKt + Mathf.RoundToInt(delta), MinSpeedKt, MaxSpeedKt);
                _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt, nextSpeed);
            }
        }

        public void PushSpeedKnob() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushSpeed);
        public void PullSpeedKnob() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullSpeed);

        public void TurnSpeedKnobPlus10() => TurnSpeedKnob(10f);
        public void TurnSpeedKnobPlus1() => TurnSpeedKnob(1f);
        public void TurnSpeedKnobMinus10() => TurnSpeedKnob(-10f);
        public void TurnSpeedKnobMinus1() => TurnSpeedKnob(-1f);

        public void ToggleSpdMach()
        {
            if (!_isBusReady) return;
            var nextMachMode = !IsMachMode;
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_IsMachMode, nextMachMode);
            _isDisplayDirty = true;
        }

        #endregion

        #region Heading Knob Events

        public void TurnHeadingKnob(float delta)
        {
            if (!_isBusReady) return;

            var latActive = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            if (latActive == AutoFlightLateralMode.Land ||
                latActive == AutoFlightLateralMode.Flare ||
                latActive == AutoFlightLateralMode.RollOut)
            {
                return;
            }

            int baseDeg;
            if (IsHeadingWindowDashed)
            {
                var currDeg = IsTrkFpaMode
                    ? _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg)
                    : _ReadFloat(AvionicsBusFloatDataIds.V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg);
                baseDeg = Mathf.RoundToInt(currDeg) % 360;
                if (baseDeg < 0) baseDeg += 360;
            }
            else
            {
                baseDeg = TargetHeadingOrTrackDeg;
            }

            var next = (baseDeg + Mathf.RoundToInt(delta)) % 360;
            if (next < 0) next += 360;
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg, next);
        }

        public void PushHeadingKnob() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushHeading);
        public void PullHeadingKnob() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullHeading);

        public void TurnHeadingKnobPlus10() => TurnHeadingKnob(10f);
        public void TurnHeadingKnobPlus1() => TurnHeadingKnob(1f);
        public void TurnHeadingKnobMinus10() => TurnHeadingKnob(-10f);
        public void PushHeadingKnobMinus1() => TurnHeadingKnob(-1f);

        public void ToggleHdgTrkMode() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_ToggleTrkFpa);

        #endregion

        #region Altitude & VS Knob Events

        public void TurnAltitudeKnob(float delta)
        {
            if (!_isBusReady) return;
            var step = AltitudeStepFt;
            var nextAlt = Mathf.Clamp(
                TargetAltitudeFt + Mathf.RoundToInt(delta * step),
                MinAltitudeFt,
                MaxAltitudeFt
            );
            _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt, nextAlt);
        }

        public void ToggleAltitudeStep()
        {
            if (!_isBusReady) return;
            var currentIs100 = _ReadBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100);
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_AltitudeStepIs100, !currentIs100);
        }

        public void ToggleMetricAlt()
        {
            if (!_isBusReady) return;
            _WriteAndNotifyBool(AvionicsBusBoolDataIds.V32NN_Infrequent_FCU_Sync_MetricAltOn, !IsMetricAltOn);
        }

        public void PushAltitudeKnob() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushAltitude);
        public void PullAltitudeKnob() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullAltitude);

        public void TurnVSKnob(float delta)
        {
            if (!_isBusReady) return;

            if (IsTrkFpaMode)
            {
                var nextFpa = Mathf.Clamp(TargetFpaDeg + delta * 0.1f, MinFpaDeg, MaxFpaDeg);
                nextFpa = Mathf.Round(nextFpa * 10f) * 0.1f;
                _WriteAndNotifyFloat(AvionicsBusFloatDataIds.V32NN_Infrequent_FCU_Sync_SelectedFpaDeg, nextFpa);
            }
            else
            {
                var nextVs = Mathf.Clamp(
                    TargetVsFpm + Mathf.RoundToInt(delta * 100f),
                    MinVsFpm,
                    MaxVsFpm
                );
                _WriteAndNotifyInt(AvionicsBusIntDataIds.V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm, nextVs);
            }

        }

        public void PushVSKnobToLevelOff() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PushVerticalSpeed);
        public void PullVSKnob() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PullVerticalSpeed);

        public void TurnAltitudeKnobPlus1k() => TurnAltitudeKnob(AltitudeStepFt == 1000 ? 1f : 10f);
        public void TurnAltitudeKnobMinus1k() => TurnAltitudeKnob(AltitudeStepFt == 1000 ? -1f : -10f);
        public void TurnAltitudeKnobPlus1h() => TurnAltitudeKnob(AltitudeStepFt == 100 ? 1f : 0.1f);
        public void TurnAltitudeKnobMinus1h() => TurnAltitudeKnob(AltitudeStepFt == 100 ? -1f : -0.1f);

        public void TurnVSKnoblus5h() => TurnVSKnob(5f);
        public void TurnVSKnobPlus1h() => TurnVSKnob(1f);
        public void TurnVSKnobMinus5h() => TurnVSKnob(-5f);
        public void TurnVSKnobbMinus1h() => TurnVSKnob(-1f);

        #endregion

        #region FCU Buttons

        public void PressAP1() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressAp1);
        public void PressAP2() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressAp2);

        public void PressATHR() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_AutoThrust_Toggle);

        public void PressLOC() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressLoc);
        public void PressAPPR() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressAppr);
        public void PressEXPED() => PublishFcuEvent(AvionicsBusOwnerEventIds.V32NN_Event_FCU_PressExped);

        #endregion

        #region Display & Reset

        public void UpdateFCUDisplay()
        {
            if (!_isBusReady) return;

            var isMach = IsMachMode;
            var isTrkFpa = IsTrkFpaMode;
            var verticalMode = (AutoFlightVerticalMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode));
            var lateralActive = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode));
            var lateralArmed = (AutoFlightLateralMode)Convert.ToInt32(_ReadByte(AvionicsBusByteDataIds.V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode));
            var isHeadingDashed = IsHeadingWindowDashed;
            var isAp1On = IsAp1Active;
            var isAp2On = IsAp2Active;
            var isAthrOn = IsAthrActive;

            // Phase 1 无 FMS Managed 模式，速度窗口始终显示 Selected 数值
            var spdStr = isMach ? TargetMach.ToString("F2") : TargetSpeedKt.ToString("D3");
            SetText(SpeedTextTMP, SpeedText, spdStr);

            var hdgStr = isHeadingDashed ? "---" : TargetHeadingOrTrackDeg.ToString("D3");
            SetText(HeadingTextTMP, HeadingText, hdgStr);

            var altStr = TargetAltitudeFt.ToString("D5");
            SetText(AltitudeTextTMP, AltitudeText, altStr);

            string vsStr;
            if (verticalMode == AutoFlightVerticalMode.Vs)
            {
                var vs = TargetVsFpm;
                vsStr = (vs >= 0 ? "+" : "-") + Mathf.Abs(vs).ToString("D4");
            }
            else if (verticalMode == AutoFlightVerticalMode.Fpa)
            {
                var fpa = TargetFpaDeg;
                vsStr = (fpa >= 0f ? "+" : "-") + Mathf.Abs(fpa).ToString("F1");
            }
            else
            {
                vsStr = "-----";
            }
            SetText(VerticalSpeedTextTMP, VerticalSpeedText, vsStr);

            SetActiveSafe(SpeedModeIndicate, !isMach);
            SetActiveSafe(MachModeIndicate, isMach);
            SetActiveSafe(SpeedManagedIndicate, false);

            SetActiveSafe(HeadingModeIndicate, !isTrkFpa);
            SetActiveSafe(TrackModeIndicate, isTrkFpa);
            var isLatManagedDotOn = lateralActive == AutoFlightLateralMode.Nav || lateralArmed == AutoFlightLateralMode.Nav;
            SetActiveSafe(HeadingManagedIndicate, isLatManagedDotOn);

            SetActiveSafe(VerticalSpeedManagedIndicate, false);
            SetActiveSafe(VerticalSpeedModeIndicate, !isTrkFpa);
            SetActiveSafe(FPAModeIndicate, isTrkFpa);

            SetActiveSafe(ap1Light, isAp1On);
            SetActiveSafe(ap2Light, isAp2On);
            SetActiveSafe(athrLight, isAthrOn);
            SetActiveSafe(locLight, IsLocArmedOrActive);
            SetActiveSafe(apprLight, IsApprArmedOrActive);
            SetActiveSafe(expedLight, IsExpedActive);

            SetActiveSafe(HDGVSModeIndicate1, !isTrkFpa);
            SetActiveSafe(HDGVSModeIndicate2, !isTrkFpa);
            SetActiveSafe(TRKFPAModeIndicate1, isTrkFpa);
            SetActiveSafe(TRKFPAModeIndicate2, isTrkFpa);

            if (cockpitAnimator != null)
            {
                cockpitAnimator.SetBool(AP1_HASH, isAp1On);
                cockpitAnimator.SetBool(AP2_HASH, isAp2On);
                cockpitAnimator.SetBool(ATHR_HASH, isAthrOn);
            }

            if (displayScheduler != null)
            {
                displayScheduler._MarkDirty();
            }
        }

        public void ResetFCU()
        {
            if (!_isBusReady) return;
            WriteDefaultFcuValues();
            UpdateFCUDisplay();
        }

        private static void SetText(TextMeshProUGUI tmpText, Text legacyText, string value)
        {
            if (tmpText != null) tmpText.text = value;
            if (legacyText != null) legacyText.text = value;
        }

        private static void SetActiveSafe(GameObject obj, bool active)
        {
            if (obj != null && obj.activeSelf != active)
            {
                obj.SetActive(active);
            }
        }

        #endregion
    }
}
