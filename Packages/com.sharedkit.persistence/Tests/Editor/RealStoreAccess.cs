namespace Shared.Persistence.Tests
{
    /// <summary>For the few tests about the real PlayerPrefs, which clean up after themselves.</summary>
    internal static class RealStoreAccess
    {
        // Outside Unity nobody guards anything.
        private static readonly bool IsGuarded;

        // Before anything here changes it.
        static RealStoreAccess()
        {
            IsGuarded = RealStore.IsRefused;
        }

        internal static void Open()
        {
            RealStore.Allow();
        }

        internal static void Restore()
        {
            if (IsGuarded)
            {
                RealStore.Refuse(UnityEngine.Application.persistentDataPath);
            }
            else
            {
                RealStore.Allow();
            }
        }
    }
}
