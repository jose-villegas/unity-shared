using System;
using UnityEngine;

namespace Shared.Press
{
    /// <summary>The way a panel grew, and so the edge that gives way as it lands.</summary>
    public enum Growth
    {
        Up,
        Down,
        Left,
        Right
    }

    /// <summary>
    /// How a panel lands, serialized where the game tunes it. Lengths are in the panel's points, so a large one moves no
    /// more than a small one, and times in unscaled seconds. The defaults are as deep as a press.
    /// </summary>
    [Serializable]
    public sealed class LandFeel
    {
        [Tooltip("How far the edge it grew towards runs on in its middle; its corners hardly do.")]
        [Min(0f)] public float Reach = 4f;

        [Tooltip("How much a panel that grew sideways narrows halfway on each side, and swells at its end, like a roll of " +
            "clay. One that grew up or down keeps its sides in place.")]
        [Min(0f)] public float Thin = 1.8f;

        [Tooltip("Seconds to run on: fast, then slowing.")]
        [Min(0f)] public float In = 0.09f;

        [Tooltip("Seconds to draw back: slowing down, and never past its shape at rest.")]
        [Min(0f)] public float Out = 0.42f;
    }
}
