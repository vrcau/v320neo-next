using System;

namespace VAU.V320NeoNext.Runtime.InputSystem.CockpitInteraction
{
    public enum CockpitControlKind : byte
    {
        PushButton = 0,
        ToggleButton = 1,
        MultiSwitch = 2,
        RotaryEncoder = 3,
        PushPullKnob = 4,
        AxisLever = 5,
        GuardedButton = 6
    }

    public enum CockpitBindingMode : byte
    {
        None = 0,
        BusBool = 1,
        BusInt = 2,
        BusFloat = 3,
        BusByte = 4,
        Handler = 5,
        LegacyEvents = 6,
        BusLocalEvent = 7,
        BusOwnerEvent = 8
    }

    public enum CockpitControlAction : byte
    {
        PrimaryPress = 0,
        PrimaryRelease = 1,
        SecondaryPress = 2,
        Increment = 3,
        Decrement = 4,
        SetAxisDelta = 5,
        ToggleGuard = 6
    }

    public enum CockpitHighlightShape : byte
    {
        None = 0,
        Box = 1,
        Cylinder = 2,
        Sphere = 3,
        CustomMesh = 4
    }

    public enum CockpitSoundType : byte
    {
        None = 0,
        PushButton = 1,
        ToggleSwitch = 2,
        RotaryClick = 3,
        LeverDetent = 4,
        GuardCover = 5
    }

    public enum CockpitLegacyNetworkTarget : byte
    {
        Local = 0,
        All = 1,
        Owner = 2
    }

    public enum CockpitVrHandMode : byte
    {
        None = 0,
        LeftHandOnly = 1,
        RightHandOnly = 2,
        BothHands = 3
    }

    /// <summary>
    /// Byte constants for UdonSharp-safe comparisons without enum boxing.
    /// </summary>
    public static class CockpitControlKinds
    {
        public const byte PushButton = 0;
        public const byte ToggleButton = 1;
        public const byte MultiSwitch = 2;
        public const byte RotaryEncoder = 3;
        public const byte PushPullKnob = 4;
        public const byte AxisLever = 5;
        public const byte GuardedButton = 6;
    }

    public static class CockpitBindingModes
    {
        public const byte None = 0;
        public const byte BusBool = 1;
        public const byte BusInt = 2;
        public const byte BusFloat = 3;
        public const byte BusByte = 4;
        public const byte Handler = 5;
        public const byte LegacyEvents = 6;
        public const byte BusLocalEvent = 7;
        public const byte BusOwnerEvent = 8;
    }

    public static class CockpitControlActions
    {
        public const byte PrimaryPress = 0;
        public const byte PrimaryRelease = 1;
        public const byte SecondaryPress = 2;
        public const byte Increment = 3;
        public const byte Decrement = 4;
        public const byte SetAxisDelta = 5;
        public const byte ToggleGuard = 6;
    }

    public static class CockpitHighlightShapes
    {
        public const byte None = 0;
        public const byte Box = 1;
        public const byte Cylinder = 2;
        public const byte Sphere = 3;
        public const byte CustomMesh = 4;
    }

    public static class CockpitSoundTypes
    {
        public const byte None = 0;
        public const byte PushButton = 1;
        public const byte ToggleSwitch = 2;
        public const byte RotaryClick = 3;
        public const byte LeverDetent = 4;
        public const byte GuardCover = 5;
    }

    public static class CockpitLegacyNetworkTargets
    {
        public const byte Local = 0;
        public const byte All = 1;
        public const byte Owner = 2;
    }

    public static class CockpitControlFlags
    {
        public const byte None = 0;
        public const byte WrapAround = 1 << 0;
        public const byte Holdable = 1 << 1;
        public const byte HasGuardBus = 1 << 2;
        public const byte FollowTargetTransform = 1 << 3;
        public const byte VrTwistAcceleration = 1 << 4;
    }

    public static class CockpitVrHandModes
    {
        public const byte None = 0;
        public const byte LeftHandOnly = 1;
        public const byte RightHandOnly = 2;
        public const byte BothHands = 3;
    }
}
