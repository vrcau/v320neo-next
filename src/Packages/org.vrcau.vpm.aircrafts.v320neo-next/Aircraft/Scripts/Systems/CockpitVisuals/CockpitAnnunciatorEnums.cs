namespace VAU.V320NeoNext.Runtime.Systems.CockpitVisuals
{
    public enum CockpitAnnunciatorBusType : byte
    {
        None = 0,
        Bool = 1,
        Int = 2,
        Byte = 3,
        Float = 4
    }

    public static class CockpitAnnunciatorBusTypes
    {
        public const byte None = 0;
        public const byte Bool = 1;
        public const byte Int = 2;
        public const byte Byte = 3;
        public const byte Float = 4;
    }

    public enum CockpitAnnunciatorCondition : byte
    {
        BoolTrue = 0,
        BoolFalse = 1,
        IntEquals = 2,
        IntNotEquals = 3,
        ByteEquals = 4,
        ByteBitMaskAny = 5,
        FloatGreater = 6,
        FloatLess = 7,
        ManualOnly = 8,
        FcuLocArmedOrActive = 9,
        FcuApprArmedOrActive = 10,
        FcuExpedActive = 11,
        FcuAthrActive = 12,
        AutoBrakeDecelForMode = 13,
        IntBitMaskAny = 14,
        Rmp1SelectedRadioPowered = 15,
        Rmp2SelectedRadioPowered = 16
    }

    public static class CockpitAnnunciatorConditions
    {
        public const byte BoolTrue = 0;
        public const byte BoolFalse = 1;
        public const byte IntEquals = 2;
        public const byte IntNotEquals = 3;
        public const byte ByteEquals = 4;
        public const byte ByteBitMaskAny = 5;
        public const byte FloatGreater = 6;
        public const byte FloatLess = 7;
        public const byte ManualOnly = 8;
        public const byte FcuLocArmedOrActive = 9;
        public const byte FcuApprArmedOrActive = 10;
        public const byte FcuExpedActive = 11;
        public const byte FcuAthrActive = 12;
        public const byte AutoBrakeDecelForMode = 13;
        public const byte IntBitMaskAny = 14;
        public const byte Rmp1SelectedRadioPowered = 15;
        public const byte Rmp2SelectedRadioPowered = 16;
    }
}
