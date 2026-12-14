namespace Shared.Haptics
{
    /// <summary>The device's own vibration, made once and shared by every <see cref="Haptics"/>.</summary>
    public static class HapticsOutputs
    {
        private static IHapticsOutput platform;

        /// <summary>
        /// Android's vibrator in an Android player, the browser's in a web player, and nothing elsewhere. In the
        /// Editor it is supported and silent, so a game's settings show as they do on a phone.
        /// </summary>
        public static IHapticsOutput ForThisPlatform => platform ??= Create();

        private static IHapticsOutput Create()
        {
#if UNITY_EDITOR
            return new SilentHapticsOutput(true);
#elif UNITY_ANDROID
            return new AndroidHapticsOutput();
#elif UNITY_WEBGL
            return new WebHapticsOutput();
#else
            return new SilentHapticsOutput(false);
#endif
        }
    }
}
