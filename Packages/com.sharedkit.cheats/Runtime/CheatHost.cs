using UnityEngine;

namespace Shared.Cheats
{
    [DefaultExecutionOrder(-10000)]
    internal sealed class CheatHost : MonoBehaviour
    {
        internal CheatMenu Owner;

        private void Update()
        {
            Owner?.Tick();
        }

        private void OnApplicationPause(bool paused)
        {
            if (paused)
            {
                Owner?.Interrupt();
            }
        }

        private void OnApplicationFocus(bool focused)
        {
            if (!focused)
            {
                Owner?.Interrupt();
            }
        }

        private void OnDisable()
        {
            Owner?.Dispose();
        }
    }
}
