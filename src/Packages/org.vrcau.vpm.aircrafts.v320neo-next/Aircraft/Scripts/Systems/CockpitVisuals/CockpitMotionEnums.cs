namespace VAU.V320NeoNext.Runtime.Systems.CockpitVisuals
{
    public enum CockpitMotionBusType : byte
    {
        None = 0,
        Bool = 1,
        Int = 2,
        Byte = 3,
        Float = 4,
        Vector3 = 5,
        LocalEvent = 6,
        OwnerEvent = 7
    }

    public static class CockpitMotionBusTypes
    {
        public const byte None = 0;
        public const byte Bool = 1;
        public const byte Int = 2;
        public const byte Byte = 3;
        public const byte Float = 4;
        public const byte Vector3 = 5;
        public const byte LocalEvent = 6;
        public const byte OwnerEvent = 7;
    }

    public enum CockpitMotionDriveMode : byte
    {
        Continuous = 0,
        DiscreteState = 1,
        MomentaryPulse = 2,
        RotaryIncremental = 3,
        LocalActionPulse = 4,
        ManualReserved = 5
    }

    public static class CockpitMotionDriveModes
    {
        public const byte Continuous = 0;
        public const byte DiscreteState = 1;
        public const byte MomentaryPulse = 2;
        public const byte RotaryIncremental = 3;
        public const byte LocalActionPulse = 4;
        public const byte ManualReserved = 5;
    }

    public enum CockpitMotionVector3Axis : byte
    {
        X = 0,
        Y = 1,
        Z = 2
    }

    public static class CockpitMotionVector3Axes
    {
        public const byte X = 0;
        public const byte Y = 1;
        public const byte Z = 2;
    }
}
