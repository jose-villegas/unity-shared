using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Scripting;

// Only the startup callback reaches this optional assembly. Let the linker discover it.
[assembly: AlwaysLinkAssembly]

namespace Shared.Cheats
{
    internal static class MenuDevices
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
        private static void Connect()
        {
            MenuInput.ReadDevice = Read;
        }

        private static (bool, int) Read()
        {
            var screen = Touchscreen.current;
            var count = 0;
            if (screen != null)
            {
                var slots = screen.touches;
                for (var i = 0; i < slots.Count && count < 3; i++)
                {
                    if (slots[i].isInProgress)
                    {
                        count++;
                    }
                }
            }
            return (Keyboard.current?.backquoteKey.wasPressedThisFrame == true, count);
        }
    }
}
