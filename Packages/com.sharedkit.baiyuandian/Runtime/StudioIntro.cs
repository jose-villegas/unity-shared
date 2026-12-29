using System;
using UnityEngine;

namespace Shared.Baiyuandian
{
    [AddComponentMenu("")]
    internal sealed class StudioIntro : BaiyuandianIntro
    {
        protected override bool PrepareEarly => true;
        protected override bool FinishWhenDisabled => true;

        protected override void OnPlaybackEnded()
        {
            StudioOpening.Finish();
        }

        protected override void OnUnavailable()
        {
            StudioOpening.Finish();
        }
    }

    /// <summary>The standalone studio scene's handoff. The game decides what to launch next.</summary>
    public static class StudioOpening
    {
        public static bool Finished { get; private set; }
        public static event Action FinishedChanged;

        internal static void Finish()
        {
            if (Finished)
            {
                return;
            }
            Finished = true;
            FinishedChanged?.Invoke();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Reset()
        {
            Finished = false;
            FinishedChanged = null;
        }
    }
}
