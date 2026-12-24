using System;
using UnityEngine;

namespace Shared.Press
{
    /// <summary>
    /// How a control gives way under a finger, serialized where the game tunes it. Lengths are in the panel's points,
    /// times in unscaled seconds. A change is felt from the next frame on. The defaults are soft clay.
    /// </summary>
    [Serializable]
    public sealed class PressFeel
    {
        [Tooltip("How far the top sinks.")]
        [Min(0f)] public float Depth = 4f;

        [Tooltip("How far each side swells at most: what the height loses the width gains, up to this.")]
        [Min(0f)] public float Wide = 2.5f;

        [Tooltip("The most of its height a low control loses, whatever the depth.")]
        [Range(0f, 0.5f)] public float MostHeight = 0.25f;

        [Tooltip("Seconds to go in: fast, then slowing. A quick tap goes in all the way too.")]
        [Min(0f)] public float In = 0.08f;

        [Tooltip("Seconds to come back: slowing down, and never past its shape at rest.")]
        [Min(0f)] public float Out = 0.38f;

        [Tooltip("Seconds to come back from a press that was refused.")]
        [Min(0f)] public float RefusedOut = 0.14f;

        [Tooltip("How much deeper it sinks while held, as a share of the depth.")]
        [Range(0f, 1f)] public float Sink = 0.15f;

        [Tooltip("Seconds it takes to sink that much.")]
        [Min(0f)] public float SinkSeconds = 0.4f;

        [Tooltip("How much of the hollow under the finger is seen, below the words; 0 draws none.")]
        [Range(0f, 1f)] public float Dent = 0.9f;

        [Tooltip("The hollow's radius; a small control gets a smaller one.")]
        [Min(0f)] public float DentRadius = 21f;

        [Tooltip("The hollow at its darkest.")]
        public Color DentDark = new(0.055f, 0.047f, 0.157f, 0.41f);

        [Tooltip("The light on its lower rim.")]
        public Color DentLight = new(1f, 0.973f, 0.886f, 0.37f);

        [Tooltip("Seconds a finger rests on a control in a list before the press is reported, as it may be about to " +
            "slide the list.")]
        [Min(0f)] public float Rest = 0.08f;

        [Tooltip("How far a finger moves in such a list before it slides the list and no longer presses.")]
        [Min(0f)] public float SlideReach = 8f;
    }
}
