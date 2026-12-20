using System;
using UnityEngine;

namespace Shared.Sound
{
    /// <summary>
    /// A sound a game plays and how it behaves, serialized where the game tunes it. Keep one for each sound rather
    /// than making one per play: <see cref="Spacing"/> and <see cref="Voices"/> count the plays of this object.
    /// </summary>
    [Serializable]
    public sealed class Sound
    {
        public AudioClip Clip;

        [Tooltip("The volume group it belongs to; empty is the player's first.")]
        public string Group = "";

        [Range(0f, 1f)] public float Volume = 1f;

        [Tooltip("How far each play's pitch strays from 1, either way, so repeats don't sound identical.")]
        [Range(0f, 0.5f)] public float PitchVariation;

        [Tooltip("Seconds before it plays again: plays asked for sooner are dropped.")]
        [Min(0f)] public float Spacing;

        [Tooltip("How many of it sound at once: one more replaces its oldest. 0 is as many as there are voices. " +
            "A loop has one.")]
        [Min(0)] public int Voices = 4;

        [Tooltip("With every voice taken, it replaces the least important sound that is no more important than it, " +
            "and is dropped if there is none.")]
        public int Priority;

        [Tooltip("Plays until stopped, once however many times it is asked for, and no other sound takes its voice.")]
        public bool Loop;

        [Min(0f)] public float FadeIn;

        [Tooltip("Seconds it fades for when stopped, or at Max Seconds.")]
        [Min(0f)] public float FadeOut;

        [Tooltip("Seconds it plays before it fades out by itself; 0 plays the whole clip.")]
        [Min(0f)] public float MaxSeconds;
    }
}
