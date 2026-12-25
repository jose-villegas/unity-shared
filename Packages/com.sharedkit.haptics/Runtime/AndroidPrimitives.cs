namespace Shared.Haptics
{
    /// <summary>
    /// Since when Android knows each primitive. Android 11 says yes to any it is asked for, also to those that came
    /// later, and then refuses to play them.
    /// </summary>
    internal static class AndroidPrimitives
    {
        internal const int CompositionApi = 30;
        internal const int LaterApi = 31;

        /// <summary>Whether this version of Android knows the primitive; its motor may still not have it.</summary>
        internal static bool Knows(int sdk, HapticPrimitive primitive)
        {
            return primitive switch
            {
                HapticPrimitive.Thud or HapticPrimitive.Spin or HapticPrimitive.LowTick => sdk >= LaterApi,
                HapticPrimitive.Click or HapticPrimitive.QuickRise or HapticPrimitive.SlowRise or HapticPrimitive.QuickFall
                    or HapticPrimitive.Tick => sdk >= CompositionApi,
                _ => false
            };
        }
    }
}
