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

        private void OnDisable()
        {
            Owner?.Dispose();
        }
    }
}
