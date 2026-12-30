namespace VAU.V320NeoNext.Runtime.Systems.AutoFlight.Common
{
    /// <summary>
    /// 横向自动飞行方式（对应 <c>V32NN_Infrequent_AutoFlight_Sync_Lateral*Mode</c>）。
    /// Phase 1 启用 None / Hdg / Trk；其余枚举位预留给 Phase 2 (APPR) 与 Phase 3 (FMGC/SRS/LAND)。
    /// </summary>
    public enum AutoFlightLateralMode
    {
        None = 0,
        Hdg = 1,
        Trk = 2,
        Nav = 3,
        LocStar = 4,
        Loc = 5,
        Rwy = 6,
        RwyTrk = 7,
        GaTrk = 8,
        Land = 9,
        RollOut = 10,
        Flare = 11
    }

    /// <summary>
    /// 纵向自动飞行方式（对应 <c>V32NN_Infrequent_AutoFlight_Sync_Vertical*Mode</c>）。
    /// Phase 1 启用 None / Alt / AltStar / Vs / Fpa / OpClb / OpDes；其余枚举位预留给后续阶段。
    /// </summary>
    public enum AutoFlightVerticalMode
    {
        None = 0,
        Alt = 1,
        AltStar = 2,
        Vs = 3,
        Fpa = 4,
        OpClb = 5,
        OpDes = 6,
        Clb = 7,
        Des = 8,
        GsStar = 9,
        Gs = 10,
        Srs = 11,
        Exped = 12,
        Flare = 13,
        Land = 14,
        AltGs = 15,
        RollOut = 16
    }

    /// <summary>
    /// 进近与着陆能力等级（对应 <c>V32NN_Infrequent_AutoFlight_Sync_ApproachCapability</c>）。
    /// Phase 2 实现 Cat1；Cat2/Cat3 枚举位预留给后续飞控支持 Autoland 后接入。
    /// </summary>
    public enum AutoFlightApproachCapability
    {
        None = 0,
        Cat1 = 1,
        Cat2 = 2,
        Cat3Single = 3,
        Cat3Dual = 4
    }

    /// <summary>
    /// 由飞行方式状态机请求自动推力执行的工作模式。
    /// </summary>
    public enum AutoThrustRequestedMode
    {
        Speed = 0,
        ThrustClimb = 1,
        ThrustIdle = 2
    }

    /// <summary>
    /// FCU 面板向 Owner 侧 <c>FlightModeController</c> 发送的操作意图类型。
    /// </summary>
    public enum FcuCommandType
    {
        None = 0,
        PullHeading = 1,
        PushHeading = 2,
        PullAltitude = 3,
        PushAltitude = 4,
        PullVerticalSpeed = 5,
        PushVerticalSpeed = 6,
        PullSpeed = 7,
        PushSpeed = 8,
        ToggleTrkFpa = 9,
        PressAp1 = 10,
        PressAp2 = 11,
        PressLoc = 12,
        PressAppr = 13,
        PressExped = 14,
        TurnHeading = 15,
        TurnAltitude = 16,
        TurnVerticalSpeed = 17,
        DisconnectAp = 18
    }

    /// <summary>
    /// 自动驾驶断开原因，供告警、音效与调试监视使用。
    /// </summary>
    public enum ApDisconnectReason
    {
        None = 0,
        ManualFcu = 1,
        PilotOverride = 2,
        Touchdown = 3,
        HighAoAProtection = 4,
        HighSpeedProtection = 5,
        AttitudeLimit = 6,
        OwnershipLost = 7,
        RollOutExit = 8,
        InstinctiveDisconnect = 9
    }

    /// <summary>
    /// 飞行指引显示有效性与模式位图常量（对应 <c>V32NN_Infrequent_AutoFlight_Sync_FdCommandValidFlags</c>）。
    /// UdonSharp 不支持对 enum 直接做按位运算，因此使用 <c>byte</c> 常量类。
    /// </summary>
    public static class FdCommandValidFlags
    {
        public const byte None = 0;
        public const byte PitchBarValid = 1 << 0;
        public const byte RollBarValid = 1 << 1;
        public const byte YawBarValid = 1 << 2;
        public const byte FpdBirdMode = 1 << 3;
    }
}
