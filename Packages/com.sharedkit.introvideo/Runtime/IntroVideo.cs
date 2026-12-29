using System;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Shared.IntroVideo
{
    /// <summary>
    /// A video played once as the app opens (a studio's logo, say), over the first screen, which loads behind it. Its
    /// backdrop hides what is under it and takes its taps until it ends; the picture shows from its first frame. It
    /// plays only at the app's first opening of a scene with it, and not on the web, where a clip can't play from the
    /// build and no sound may play before the player's first tap. If its first frame isn't ready in
    /// <see cref="StartGrace"/> seconds, or it hasn't ended a moment after the clip's length from there, it goes
    /// anyway: a phone can take seconds to ready the decoder while the game loads, so the clip's time counts from its
    /// first frame. A game's subclass says when else not to play (<see cref="ShouldPlay"/>: a benchmark or a bot, say)
    /// and routes <see cref="Sound"/> (its mixer group, its volume). Built into a scene by IntroVideoBuilder.
    /// </summary>
    public class IntroVideo : MonoBehaviour
    {
        /// <summary>Seconds for the first frame: a video that never starts must not leave the screen covered.</summary>
        public const float StartGrace = 10f;

        // Past the clip's end, for a frame or two dropped on the way.
        private const float EndGrace = 1f;

        [SerializeField] private VideoPlayer player;
        [SerializeField] private AudioSource sound;
        [SerializeField] private RawImage screen;

        private static bool played;

        private float deadline;
        private (int FrameRate, int VSync)? previousPacing;
        private bool ended;

        /// <summary>Raised once when playback ends, including when a refresh-rate override is interrupted.</summary>
        public event Action Ended;

        /// <summary>Where the video's sound plays, for the game to route.</summary>
        public AudioSource Sound => sound;

        /// <summary>Whether a video has played since the app opened.</summary>
        public static bool Played => played;

        protected virtual void Awake()
        {
            if (!Plays(played, player != null, Application.platform) || !ShouldPlay() || !SetSource(player))
            {
                // Inactive first, so its Start never runs.
                gameObject.SetActive(false);
                Destroy(gameObject);
                return;
            }

            played = true;
        }

        protected virtual void Start()
        {
            BeginPlayback(PlaybackRefreshRate);
            try
            {
                player.Play();
            }
            catch
            {
                End();
                throw;
            }
        }

        protected virtual void Update()
        {
            if (Time.unscaledTime > deadline)
            {
                IntroVideoLog.LogWarn("The intro video didn't finish in time; going on without it.");
                End();
            }
        }

        protected virtual void OnDisable()
        {
            if (previousPacing.HasValue)
            {
                End();
            }
        }

        /// <summary>The refresh rate to request during playback, or zero to keep the app's settings.</summary>
        protected virtual int PlaybackRefreshRate => 0;

        /// <summary>Whether the video plays at this opening, beyond the package's own conditions. Read in Awake.</summary>
        protected virtual bool ShouldPlay()
        {
            return true;
        }

        /// <summary>Override to assign a build-generated video URL. Return false to skip an unavailable source.</summary>
        protected virtual bool SetSource(VideoPlayer source)
        {
            return source.clip != null;
        }

        /// <summary>Whether a video plays: once an app opening, with a clip, and not on the web.</summary>
        internal static bool Plays(bool playedAlready, bool hasClip, RuntimePlatform platform)
        {
            return !playedAlready && hasClip && platform != RuntimePlatform.WebGLPlayer;
        }

        internal void BeginPlayback(int refreshRate)
        {
            deadline = Time.unscaledTime + StartGrace;
            player.started += OnStarted;
            player.loopPointReached += OnFinished;
            player.errorReceived += OnError;
            if (refreshRate > 0)
            {
                previousPacing = (Application.targetFrameRate, QualitySettings.vSyncCount);
                if (!Application.isMobilePlatform)
                {
                    // Desktop ignores targetFrameRate with VSync; one VBlank gives native pacing.
                    QualitySettings.vSyncCount = 1;
                }
                Application.targetFrameRate = refreshRate;
            }
        }

        // Enter Play Mode Options can keep statics between play sessions, and each one is an app opening.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearOnPlay()
        {
            played = false;
        }

        // The screen stays hidden over the backdrop until the first frame is ready.
        private void OnStarted(VideoPlayer source)
        {
            screen.texture = source.texture;
            screen.enabled = true;
            var duration = source.length;
            deadline = Time.unscaledTime + (duration > 0 && !double.IsInfinity(duration)
                ? (float)duration : StartGrace) + EndGrace;
        }

        private void OnFinished(VideoPlayer source)
        {
            End();
        }

        private void OnError(VideoPlayer source, string message)
        {
            IntroVideoLog.LogWarn("The intro video can't play: " + message);
            End();
        }

        private void End()
        {
            if (ended)
            {
                return;
            }

            ended = true;
            if (previousPacing is { } pacing)
            {
                previousPacing = null;
                Application.targetFrameRate = pacing.FrameRate;
                if (!Application.isMobilePlatform)
                {
                    QualitySettings.vSyncCount = pacing.VSync;
                }
            }
            if (player != null)
            {
                player.started -= OnStarted;
                player.loopPointReached -= OnFinished;
                player.errorReceived -= OnError;
                player.Stop();
            }
            Destroy(gameObject);
            Ended?.Invoke();
        }
    }
}
