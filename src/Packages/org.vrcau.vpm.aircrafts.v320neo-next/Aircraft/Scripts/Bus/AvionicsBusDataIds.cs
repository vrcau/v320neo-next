namespace VAU.V320NeoNext.Runtime.Bus
{
    /// <summary>
    /// 航电总线的数据 id 定义。
    /// <para>
    /// 参数命名约定：<c>飞机名称_更新频繁程度_系统_自定义变量名</c>，例如
    /// <c>V32NN_Frequent_ADR_AltitudeFeet</c>：
    /// <list type="bullet">
    /// <item><description>飞机名称：V32NN</description></item>
    /// <item><description>更新频繁程度：Frequent_ / Infrequent_</description></item>
    /// <item><description>系统：例如 ADR</description></item>
    /// <item><description>自定义变量名：例如 AltitudeFeet</description></item>
    /// </list>
    /// </para>
    /// <para>
    /// 每个 enum 的成员值即 AvionicsBus 中对应数组的下标，末尾的 <c>Count</c> 是分配数组用的哨兵，
    /// 必须始终放在最后且不要给它赋值以外的用途。
    /// </para>
    /// </summary>
    public enum AvionicsBusFloatDataIds
    {
        Sim_Frequent_Sync_IndicatedAirSpeedInMeter,

        // ATA22_40. Auto Flight / Flight Augmentation / FAC
        V32NN_Frequent_FAC_1_Stall_Warning_Speed,
        V32NN_Frequent_FAC_1_MaxAoa,
        V32NN_Frequent_FAC_1_ProtectionAoa,
        V32NN_Frequent_FAC_1_AlphaProtectionSpeed,
        V32NN_Frequent_FAC_1_MaxAlphaSpeed,
        v32NN_Frequent_FAC_1_LowestSelectableSpeed,
        V32NN_Frequent_FAC_1_MaxSpeed,

        // ATA32. Landing Gear / Brake
        V32NN_Frequent_Brake_Sync_PedalInput,
        V32NN_Frequent_Brake_Sync_AutoBrakeInput,
        V32NN_Frequent_Brake_FinalBrakeInput,

        // ATA34. Navigation / ADIRS / ADR
        V32NN_Frequent_ADIRS_ADR_1_AltitudeFeet,
        V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeed,
        V32NN_Frequent_ADIRS_ADR_1_IndicatedAirspeedDetla,
        V32NN_Frequent_ADIRS_ADR_1_VerticalSpeedFeetPerMinute,
        V32NN_Frequent_ADIRS_ADR_1_MachNumber,
        V32NN_Frequent_ADIRS_ADR_1_AoA,
        V32NN_Frqeuent_ADIRS_ADR_1_DynamicPressure,

        // ATA34. Navigation / ADIRS / IR
        V32NN_Frequent_ADIRS_IR_1_Vertical_G_Load,
        V32NN_Frequent_ADIRS_IR_1_Lateral_G_Load,
        V32NN_Frequent_ADIRS_IR_1_Pitch,
        V32NN_Frequent_ADIRS_IR_1_PitchRateInDegPerSecond,
        V32NN_Frequent_ADIRS_IR_1_Roll,
        V32NN_Frequent_ADIRS_IR_1_RollRateInDegPerSecond,
        V32NN_Frequent_ADIRS_IR_1_Beta,
        V32NN_Frequent_ADIRS_IR_1_YawRate,

        // ATA34. Navigation / Radio Altimeter
        V32NN_Frequent_RA_1_RadioAltitude,

        // ATA70. Engine
        V32NN_Frequent_Engine_Both_ThrustLever,

        // ATA27. Flight Control / FlyByWire Debug
        V32NN_Frequent_FlyByWireDebug_DirectWeight,
        V32NN_Frequent_FlyByWireDebug_PitchRateWeight,

        V32NN_Frequent_FlyByWireDebug_FlareWeight,
        V32NN_Frequent_FlyByWireDebug_NormalWeight,
        V32NN_Frequent_FlyByWireDebug_AoAWeight,

        V32NN_Frequent_FlyByWireDebug_PitchRateOutput,

        V32NN_Frequent_FlyByWireDebug_HighAoAProtectionOutput,
        V32NN_Frequent_FlyByWireDebug_HighAoAProtectionTargetAoA,
        V32NN_Frequent_FlyByWireDebug_HighAoAProtectionIntegrator,
        V32NN_Frequent_FlyByWireDebug_NormalLawOutput,
        V32NN_Frequent_FlyByWireDebug_NormalLawTargetCStar,
        V32NN_Frequent_FlyByWireDebug_NormalLawCurrentCStar,
        V32NN_Frequent_FlyByWireDebug_NormalLawIntegrator,
        V32NN_Frequent_FlyByWireDebug_PitchRateTarget,
        V32NN_Frequent_FlyByWireDebug_AutoTrimFilteredElevator,
        V32NN_Frequent_FlyByWireDebug_AutoTrimRateDegPerSec,
        
        V32NN_Frequent_FlyByWire_Internal_TargetRollRate,

        V32NN_Frequent_FlyByWireDebug_YawLawTargetBeta,
        V32NN_Frequent_FlyByWireDebug_YawLawTargetYawRate,
        V32NN_Frequent_FlyByWireDebug_YawLawOutput,

        // ATA27. Flight Control / Flaps & Elevator Trim
        // 襟翼移动期间每帧都会变：只写不 Notify，由 FlapFlightMenuController 轮询后自行算状态文本
        V32NN_Frequent_Flap_SlatAngle,
        V32NN_Frequent_Flap_FlapAngle,

        // 配平位置（THS 角度，单位 deg，-4.0 DN ~ +13.5 UP）：总线上的这个变量就是配平状态本身。
        // 自动配平控制律、桌面按键与菜单 bridge（ElevatorTrimFlightMenuController）都直接写它，
        // 非 owner 读到的是网络同步下来的值。每帧都可能变化，所以只写不 Notify，消费方轮询；
        // 网络镜像由 ElevatorTrimAvionicsBusContinuousSync 负责。
        V32NN_Frequent_ElevatorTrim_Sync_TrimPosition,
        V32NN_Frequent_ElevatorTrim_ManualInputTimestamp,

        // ATA34. Navigation / MMR 1 (ILS + ILS-DME)
        // 跑道航向道物理磁航向（0~360°），换台时更新并 Notify
        V32NN_Infrequent_MMR_1_LocalizerCourseDeg,
        // 标称下滑角（度，如 3.0°），换台时更新并 Notify
        V32NN_Infrequent_MMR_1_GlideSlopeAngleDeg,
        // LOC 角度偏差（度，Fly-Right 为正，未截断）；Frequent 只写不 Notify
        V32NN_Frequent_MMR_1_LocalizerDeviationDeg,
        // G/S 角度偏差（度，Fly-Up 为正，未截断）；Frequent 只写不 Notify
        V32NN_Frequent_MMR_1_GlideSlopeDeviationDeg,
        // ILS-DME 斜距（海里 NM）；Frequent 只写不 Notify
        V32NN_Frequent_MMR_1_DmeDistanceNm,

        // ATA34. Navigation / VOR 1 & 2 (VOR + VOR-DME)
        // 飞机到 VOR 台磁方位（0~360°）与相对机头方位（0~360°）
        V32NN_Frequent_VOR_1_MagneticBearingDeg,
        V32NN_Frequent_VOR_1_RelativeBearingDeg,
        // VOR 航道偏差（度，Fly-Right 为正，未截断）
        V32NN_Frequent_VOR_1_CourseDeviationDeg,
        V32NN_Frequent_VOR_1_DmeDistanceNm,

        V32NN_Frequent_VOR_2_MagneticBearingDeg,
        V32NN_Frequent_VOR_2_RelativeBearingDeg,
        V32NN_Frequent_VOR_2_CourseDeviationDeg,
        V32NN_Frequent_VOR_2_DmeDistanceNm,

        // ATA34. Navigation / ADF 1 (NDB)
        V32NN_Frequent_ADF_1_MagneticBearingDeg,
        V32NN_Frequent_ADF_1_RelativeBearingDeg,

        // ATA34. Navigation / ADIRS (AutoFlight additions)
        V32NN_Frequent_ADIRS_ADR_1_TrueAirspeedKt,
        V32NN_Frequent_ADIRS_IR_1_GroundSpeedKt,
        V32NN_Frequent_ADIRS_IR_1_MagneticHeadingDeg,
        V32NN_Frequent_ADIRS_IR_1_MagneticTrackDeg,
        V32NN_Frequent_ADIRS_IR_1_FlightPathAngleDeg,

        // ATA22. Auto Flight / FCU
        V32NN_Infrequent_FCU_Sync_SelectedMach,
        V32NN_Infrequent_FCU_Sync_SelectedFpaDeg,

        // ATA22. Auto Flight / Mode Logic
        V32NN_Infrequent_AutoFlight_Sync_CapturedAltitudeFt,

        // ATA22. Auto Flight / Flight Director Guidance Outputs
        V32NN_Frequent_FlightDirector_TargetPitchDeg,
        V32NN_Frequent_FlightDirector_TargetRollDeg,
        V32NN_Frequent_FlightDirector_TargetFpaDeg,
        V32NN_Frequent_FlightDirector_PitchErrorDeg,
        V32NN_Frequent_FlightDirector_RollErrorDeg,
        V32NN_Frequent_FlightDirector_PitchBarNormalized,
        V32NN_Frequent_FlightDirector_RollBarNormalized,
        V32NN_Frequent_FlightDirector_YawBarNormalized,

        // ATA22. Auto Flight / Debug
        V32NN_Frequent_AutoFlightDebug_TargetVsFpm,
        V32NN_Frequent_AutoFlightDebug_AltErrorFt,
        V32NN_Frequent_AutoFlightDebug_SpeedErrorKt,
        V32NN_Frequent_AutoFlightDebug_ApPitchCmd,
        V32NN_Frequent_AutoFlightDebug_ApRollCmd,
        V32NN_Frequent_AutoFlightDebug_LocCrossTrackM,
        V32NN_Frequent_AutoFlightDebug_GsVertErrM,

        // ATA22. Auto Flight / Mode Logic (Phase 3 SRS)
        V32NN_Infrequent_AutoFlight_Sync_SrsTargetSpeedKt,

        // ATA27. Flight Control / FlyByWire Debug (Flare Law)
        V32NN_Frequent_FlyByWireDebug_FlareMemorizedPitchDeg,
        V32NN_Frequent_FlyByWireDebug_FlareTargetPitchDeg,
        V32NN_Frequent_FlyByWireDebug_FlareAttitudeCmd,
        V32NN_Frequent_FlyByWireDebug_FlareDampingCmd,
        V32NN_Frequent_FlyByWireDebug_FlareOutput,

        // ATA22_40. Auto Flight / Flight Augmentation / FAC (appended to preserve enum ids)
        // VFE Next (kt, <= 0 when hidden)
        V32NN_Frequent_FAC_1_VfeNext,

        // Sim / SaccAirVehicle (appended to preserve enum ids)
        // 由 AvionicsBusSaccAirVehicleAdapter 在 owner 端写入，SaccSimBusContinuousSync 同步给远端
        Sim_Frequent_Sync_AngleOfAttackPitch,
        Sim_Frequent_Sync_AngleOfAttackYaw,

        V32NN_Frequent_Flap_CurrentSpeedLimit,
        V32NN_Frequent_Flap_TargetSpeedLimit,

        // Avionics Bus
        Count
    }

    public enum AvionicsBusIntDataIds
    {
        // ATA20_10. Auto Flight / Pilot Interface / FCU
        V32NN_Infrequent_FCU_Sync_SelectedAirspeedInKt,

        // ATA27. Flight Control / Flaps
        V32NN_Infrequent_Flap_Sync_TargetDetentIndex,
        V32NN_Frequent_Flap_SFCC_1_ActualFlapPosition,

        V32NN_Frequent_ADR_HeadingDegrees,
        V32NN_Frequent_ADIRS_AlignmentState,

        // --- FlightMenu (InputSystem/FlightMenuController) ---
        // 说明：总线只承载「系统需要的值」与「对任何总线客户端都有意义的系统状态」。
        // 用户输入（含长按 hold）由 <X>FlightMenuController 解读成这些值后再写入，
        // 不使用 pulse / 事件型变量，飞机系统也不感知原始输入。
        // 每帧变化的量标 Frequent 且只写不 Notify（消费方轮询）；很少变化的量才用事件通知。

        // ATA27. Flight Control / Flaps
        V32NN_Infrequent_Flap_Sync_LeverIndex,

        // ATA32. Landing Gear / Auto Brake
        // 总线即状态本身（0=Off 1=Low 2=Med 3=Max），由 AutoBrakeAvionicsBusSync 做网络同步
        V32NN_Infrequent_AutoBrake_Sync_Mode,

        // ATA23. Communication / VHF
        V32NN_Infrequent_VHF_ChannelKhz,

        // ATA34. Navigation / FMGC Radio Nav Tuning Source (双源隔离 - FMGC 侧)
        // 索引 -1 表示未调谐；航道 0~359（ILS 航道 -1 表示自动采用跑道物理航向）
        V32NN_Infrequent_FMGC_RadNav_Sync_Ils1NavaidIndex,
        V32NN_Infrequent_FMGC_RadNav_Sync_Ils1CourseDeg,
        V32NN_Infrequent_FMGC_RadNav_Sync_Vor1NavaidIndex,
        V32NN_Infrequent_FMGC_RadNav_Sync_Vor1CourseDeg,
        V32NN_Infrequent_FMGC_RadNav_Sync_Vor2NavaidIndex,
        V32NN_Infrequent_FMGC_RadNav_Sync_Vor2CourseDeg,
        V32NN_Infrequent_FMGC_RadNav_Sync_Adf1NavaidIndex,

        // ATA34. Navigation / DRAIMS Backup Nav Tuning Source (双源隔离 - DRAIMS 备用侧)
        // ILS/VOR 频率单位为 kHz（如 110500 = 110.50 MHz，0 = 未设）；
        // ADF 频率单位为 Hz（如 350500 = 350.5 kHz，0 = 未设）
        V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1FrequencyKhz,
        V32NN_Infrequent_DRAIMS_BackupNav_Sync_Ils1CourseDeg,
        V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1FrequencyKhz,
        V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor1CourseDeg,
        V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2FrequencyKhz,
        V32NN_Infrequent_DRAIMS_BackupNav_Sync_Vor2CourseDeg,
        V32NN_Infrequent_DRAIMS_BackupNav_Sync_Adf1FrequencyHz,

        // ATA34. Navigation / Receivers Active Tuned Metadata (非 Sync，本地仲裁结果)
        V32NN_Infrequent_MMR_1_ActiveNavaidIndex,
        V32NN_Infrequent_MMR_1_ActiveFrequencyKhz,
        V32NN_Infrequent_MMR_1_ActiveCourseDeg,

        V32NN_Infrequent_VOR_1_ActiveNavaidIndex,
        V32NN_Infrequent_VOR_1_ActiveFrequencyKhz,
        V32NN_Infrequent_VOR_1_ActiveCourseDeg,

        V32NN_Infrequent_VOR_2_ActiveNavaidIndex,
        V32NN_Infrequent_VOR_2_ActiveFrequencyKhz,
        V32NN_Infrequent_VOR_2_ActiveCourseDeg,

        V32NN_Infrequent_ADF_1_ActiveNavaidIndex,
        V32NN_Infrequent_ADF_1_ActiveFrequencyHz,

        // ATA22. Auto Flight / FCU
        V32NN_Infrequent_FCU_Sync_SelectedHeadingOrTrackDeg,
        V32NN_Infrequent_FCU_Sync_SelectedAltitudeFt,
        V32NN_Infrequent_FCU_Sync_SelectedVerticalSpeedFpm,

        // ATA34. Navigation / Standby Instruments / ISIS
        // QNH 气压基准（hPa，900~1099，默认 1013）；驾驶舱交互等系统通过修改此 Bus 变量控制 ISIS
        V32NN_Infrequent_ISIS_Sync_BaroQnhHpa,
        V32NN_Infrequent_ISIS_Sync_SpdBugs01,
        V32NN_Infrequent_ISIS_Sync_SpdBugs23,
        V32NN_Infrequent_ISIS_Sync_AltBugs01,

        V32NN_Infrequent_EFIS_Left_Sync_BaroQnhHpa,
        V32NN_Infrequent_EFIS_Right_Sync_BaroQnhHpa,

        // ATA27. Flight Control / FlyByWire Debug
        V32NN_Frequent_FlyByWireDebug_AutoTrimFreezeReason,

        V32NN_Infrequent_RMP_Sync_Vhf1ActiveKhz,
        V32NN_Infrequent_RMP_Sync_Vhf1StandbyKhz,
        V32NN_Infrequent_RMP_Sync_Vhf2ActiveKhz,
        V32NN_Infrequent_RMP_Sync_Vhf2StandbyKhz,
        V32NN_Infrequent_RMP_Sync_Vhf3ActiveKhz,
        V32NN_Infrequent_RMP_Sync_Vhf3StandbyKhz,
        V32NN_Infrequent_ACP_1_Sync_RxEnabledMask,
        V32NN_Infrequent_ACP_2_Sync_RxEnabledMask,
        V32NN_Infrequent_ACP_3_Sync_RxEnabledMask,
        V32NN_Infrequent_ACP_1_Sync_RxVolumePacked,
        V32NN_Infrequent_ACP_2_Sync_RxVolumePacked,
        V32NN_Infrequent_ACP_3_Sync_RxVolumePacked,

        Count
    }

    public enum AvionicsBusByteDataIds
    {
        // ATA31. Indicating Recording / EFIS Control
        // Left EFIS
        V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayFilter,
        V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayPage,
        V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayRange,
        V32NN_Infrequent_EFIS_Left_Sync_NavigationDisplayVorAdfSelector,

        // Right EFIS
        V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayFilter,
        V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayPage,
        V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayRange,
        V32NN_Infrequent_EFIS_Right_Sync_NavigationDisplayVorAdfSelector,

        // ATA34. Navigation / Receivers Status & Active Tuning Source (非 Sync，仅变化时 Notify)
        V32NN_Infrequent_MMR_1_StatusFlags,
        V32NN_Infrequent_MMR_1_ActiveTuningSource,

        V32NN_Infrequent_VOR_1_StatusFlags,
        V32NN_Infrequent_VOR_1_ActiveTuningSource,

        V32NN_Infrequent_VOR_2_StatusFlags,
        V32NN_Infrequent_VOR_2_ActiveTuningSource,

        V32NN_Infrequent_ADF_1_StatusFlags,
        V32NN_Infrequent_ADF_1_ActiveTuningSource,

        // ATA22. Auto Flight / Mode Logic
        V32NN_Infrequent_AutoFlight_Sync_LateralActiveMode,
        V32NN_Infrequent_AutoFlight_Sync_LateralArmedMode,
        V32NN_Infrequent_AutoFlight_Sync_VerticalActiveMode,
        V32NN_Infrequent_AutoFlight_Sync_VerticalArmedMode,
        V32NN_Infrequent_AutoFlight_Sync_AutoThrustRequestedMode,
        V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags,
        V32NN_Infrequent_AutoFlight_Sync_ApDisconnectReason,
        V32NN_Infrequent_AutoFlight_Sync_ApproachCapability,
        V32NN_Infrequent_LandingGear_IndicatorFlags,
        V32NN_Infrequent_ECAM_ActivePage,

        V32NN_Infrequent_RMP_1_Sync_SelectedRadio,
        V32NN_Infrequent_RMP_2_Sync_SelectedRadio,
        V32NN_Infrequent_ACP_1_Sync_TxSelectedChannel,
        V32NN_Infrequent_ACP_2_Sync_TxSelectedChannel,
        V32NN_Infrequent_ACP_3_Sync_TxSelectedChannel,
        V32NN_Infrequent_ACP_1_Sync_IntRadSwitch,
        V32NN_Infrequent_ACP_2_Sync_IntRadSwitch,
        V32NN_Infrequent_ACP_3_Sync_IntRadSwitch,
        V32NN_Infrequent_COMM_Sync_AudioSwitchingMode,
        V32NN_Infrequent_COMM_Sync_CaptLoudspeakerVol,
        V32NN_Infrequent_COMM_Sync_FoLoudspeakerVol,

        // Avionics Bus
        Count
    }

    public enum AvionicsBusBoolDataIds
    {
        Sim_Infrequent_HaveAircraftOwnership,
        Sim_Infrequent_HasPilot,
        Sim_Infrequent_IsPilot,
        Sim_Frequent_Grounded,

        // ATA31. Indicating Recording / EFIS Control
        // Left EFIS
        V32NN_Infrequent_EFIS_Left_Sync_FlightDirectorOn,
        V32NN_Infrequent_EFIS_Left_Sync_LandingSystemOn,
        V32NN_Infrequent_EFIS_Left_Sync_BaroIsStd,
        V32NN_Infrequent_EFIS_Left_Sync_BaroIsInHg,
        V32NN_Infrequent_EFIS_Left_Sync_MetricAltOn,

        // Right EFIS
        V32NN_Infrequent_EFIS_Right_Sync_FlightDirectorOn,
        V32NN_Infrequent_EFIS_Right_Sync_LandingSystemOn,
        V32NN_Infrequent_EFIS_Right_Sync_BaroIsStd,
        V32NN_Infrequent_EFIS_Right_Sync_BaroIsInHg,
        V32NN_Infrequent_EFIS_Right_Sync_MetricAltOn,

        // ATA32. Landing Gear
        V32NN_Infrequent_LandingGear_Sync_GearLeverUp,

        // ATA32. Landing Gear / Brake
        V32NN_Infrequent_Brake_Sync_ParkBrakeSet,

        // ATA70. Engine
        V32NN_Infrequent_Engine_Engine_1_Sync_ReverserLeverOn,
        V32NN_Infrequent_Engine_Engine_2_Sync_ReverserLeverOn,

        // ATA49. APU / Auto Start (FlightMenu)
        V32NN_Infrequent_AutoStart_Sync_Start,
        V32NN_Infrequent_AutoStart_IndicatorActivated,

        // ATA22. Auto Flight / Auto Thrust (FlightMenu)
        V32NN_Infrequent_AutoPilot_Engaged,
        V32NN_Infrequent_AutoThrust_Cruise,

        // Armed：本机「已预位或已在巡航」状态，bridge 用它算反值
        V32NN_Infrequent_AutoThrust_Armed,

        // ATA23. Communication / VHF (FlightMenu)
        // 无 _Sync_ —— SFEXT_URC_VHF 自己负责网络同步，总线不重复同步。
        // 只有按下菜单的客户端会写自己的本地总线，也就只有它的 Adapter 会应用。
        V32NN_Infrequent_VHF_RequestedRxOn,
        V32NN_Infrequent_VHF_RequestedTxOn,
        V32NN_Infrequent_VHF_RxPower,
        V32NN_Infrequent_VHF_TxPower,

        // ATA32. Landing Gear / Auto Brake (FlightMenu)
        V32NN_Infrequent_AutoBrake_Active,
        V32NN_Infrequent_AutoBrake_ReachDecelTarget,

        // ATA34. Navigation / DRAIMS Backup Nav Switch (双源隔离仲裁开关)
        // false = 接收机采用 FMGC 调谐源；true = 接收机切至 DRAIMS 备用调谐源
        V32NN_Infrequent_DRAIMS_Sync_BackupNavActive,

        // ATA22. Auto Flight / FCU & Mode Logic
        V32NN_Infrequent_FCU_Sync_IsTrkFpaMode,
        V32NN_Infrequent_FCU_Sync_IsMachMode,
        V32NN_Infrequent_FCU_Sync_AltitudeStepIs100,
        V32NN_Infrequent_AutoFlight_Sync_Ap1Active,
        V32NN_Infrequent_AutoFlight_Sync_Ap2Active,
        // FCOM: 进近模式接通且低于 700ft RA 时冻结 MMR LS 调谐选择
        V32NN_Infrequent_AutoFlight_Sync_IlsTuningFrozen,
        // FCOM: 横向非 HDG/TRK 方式（LOC*/LOC/LAND/NAV 等）且未预选航向时，FCU 航向窗显示 "---"
        V32NN_Infrequent_AutoFlight_Sync_HeadingWindowDashed,

        // ATA34. Navigation / Standby Instruments / ISIS
        V32NN_Infrequent_ISIS_Sync_IsStdBaro,
        V32NN_Infrequent_ISIS_Sync_IsLsEnabled,
        V32NN_Infrequent_FWS_MasterWarningLight,
        V32NN_Infrequent_FWS_MasterCautionLight,
        V32NN_Infrequent_FWS_Eng1FireLight,
        V32NN_Infrequent_FWS_Eng2FireLight,
        V32NN_Infrequent_Engine_Engine_1_Agent1Disch,
        V32NN_Infrequent_Engine_Engine_2_Agent1Disch,
        V32NN_Infrequent_APU_MasterOn,
        V32NN_Infrequent_APU_StarterOn,
        V32NN_Infrequent_APU_Avail,
        V32NN_Infrequent_Engine_Engine_1_MasterSwitchOn,
        V32NN_Infrequent_Engine_Engine_2_MasterSwitchOn,

        V32NN_Infrequent_RMP_1_Sync_PowerOn,
        V32NN_Infrequent_RMP_2_Sync_PowerOn,
        V32NN_Infrequent_RMP_SelIndicatorOn,

        // Avionics Bus
        Count
    }

    public enum AvionicsBusStringDataIds
    {
        V32NN_Infrequent_ECAM_ActiveMessage = 0,

        // ATA34. Navigation / Receivers Active Identity (非 Sync，换台时 Notify)
        V32NN_Infrequent_MMR_1_Identity,
        V32NN_Infrequent_VOR_1_Identity,
        V32NN_Infrequent_VOR_2_Identity,
        V32NN_Infrequent_ADF_1_Identity,

        Count
    }

    public enum AvionicsBusVector3DataIds
    {
        // ATA27. Flight Control
        V32NN_Frequent_FlightControl_LocalPilotInput,
        V32NN_Frequent_FlightControl_AutoPilotInput,
        V32NN_Frequent_FlightControl_FinalPilotInputToSacc,

        V32NN_Infrequent_ND_WindVector,

        Count
    }
}