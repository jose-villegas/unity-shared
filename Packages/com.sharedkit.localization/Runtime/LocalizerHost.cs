using System;

namespace Shared.Localization
{
    /// <summary>
    /// The app's <see cref="ILocalizer"/> for what nothing hands one to: fixed labels in scenes and prefabs
    /// (<see cref="LocalizedText"/>). The language is app-wide, so the game attaches its localizer once, as it starts,
    /// and detaches it when it goes; code the game constructs can take the localizer directly instead.
    /// </summary>
    public static class LocalizerHost
    {
        private static ILocalizer current;

        /// <summary>The app's localizer; null until the game attaches one, as in the Editor out of play.</summary>
        public static ILocalizer Current => current;

        /// <summary>Raised when a localizer is attached or detached (null).</summary>
        public static event Action<ILocalizer> Changed;

        public static void Attach(ILocalizer localizer)
        {
            if (current == localizer)
            {
                return;
            }

            current = localizer;
            Changed?.Invoke(localizer);
        }

        /// <summary>Detaches the localizer if it is the attached one; any other is left in place.</summary>
        public static void Detach(ILocalizer localizer)
        {
            if (current == localizer && localizer != null)
            {
                Attach(null);
            }
        }

        /// <summary>
        /// Calls <paramref name="write"/> with the app's localizer now, if there is one, and again whenever its
        /// language changes or another is attached, until the returned handle is disposed.
        /// </summary>
        public static IDisposable Watch(Action<ILocalizer> write)
        {
            return new Watcher(write);
        }

        private sealed class Watcher : IDisposable
        {
            private readonly Action<ILocalizer> write;

            private ILocalizer watched;
            private bool disposed;

            internal Watcher(Action<ILocalizer> write)
            {
                this.write = write;
                Changed += Follow;
                Follow(current);
            }

            public void Dispose()
            {
                if (disposed)
                {
                    return;
                }

                disposed = true;
                Changed -= Follow;
                Follow(null);
            }

            private void Follow(ILocalizer localizer)
            {
                if (watched != null)
                {
                    watched.LanguageChanged -= OnLanguageChanged;
                }

                watched = localizer;
                if (watched == null)
                {
                    return;
                }

                watched.LanguageChanged += OnLanguageChanged;
                write(watched);
            }

            private void OnLanguageChanged(Language language)
            {
                write(watched);
            }
        }
    }
}
