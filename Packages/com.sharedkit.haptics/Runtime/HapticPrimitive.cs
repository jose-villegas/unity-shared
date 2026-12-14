namespace Shared.Haptics
{
    /// <summary>
    /// The feel of a pulse: Android's haptic primitives, crisp effects tuned to the phone's motor. A phone without
    /// them plays a plain vibration of the pulse's length instead.
    /// </summary>
    public enum HapticPrimitive
    {
        /// <summary>A sharp click, as of a button.</summary>
        Click = 1,

        /// <summary>A heavy, low knock.</summary>
        Thud = 2,

        /// <summary>A spinning rumble.</summary>
        Spin = 3,

        /// <summary>A short swell.</summary>
        QuickRise = 4,

        /// <summary>A long swell.</summary>
        SlowRise = 5,

        /// <summary>A short fade.</summary>
        QuickFall = 6,

        /// <summary>A very light tick, for something that happens often.</summary>
        Tick = 7,

        /// <summary>A lower, softer tick.</summary>
        LowTick = 8,
    }
}
