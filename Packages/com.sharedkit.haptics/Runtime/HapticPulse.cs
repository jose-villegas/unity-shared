using System;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>One short vibration a game plays for an event.</summary>
    [Serializable]
    public struct HapticPulse
    {
        public HapticPrimitive Primitive;

        [Tooltip("How strong at full intensity; 0 plays nothing.")]
        [Range(0f, 1f)] public float Strength;

        [Tooltip("How long it lasts: a blast's or a swell's length, the plain vibration's where the phone has no " +
            "primitives, and the least time a weaker pulse can't cut it short.")]
        [Min(0)] public int Milliseconds;

        public HapticPulse(HapticPrimitive primitive, float strength, int milliseconds)
        {
            Primitive = primitive;
            Strength = strength;
            Milliseconds = milliseconds;
        }

        internal readonly bool Plays => Strength > 0f && Milliseconds > 0;
    }
}
