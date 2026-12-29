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
        private (int Previous, int Requested)? frameRateOverride;
        private int? previousVSync;
        private bool sentFrameEvents;
        private bool playing;
        private bool firstFrame;
        private bool retried;
        private bool retryPending;
        private bool ended;

        /// <summary>Raised once on completion, timeout or playback error. Never raised during teardown.</summary>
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
            Play();
        }

        protected virtual void Update()
        {
            if (Time.unscaledTime > deadline)
            {
                IntroVideoLog.LogWarn("The intro video didn't finish in time; going on without it.");
                End();
            }
            else if (retryPending)
            {
                retryPending = false;
                Play();
            }
        }

        protected virtual void OnDisable()
        {
            if (playing)
            {
                End(notify: false);
            }
        }

        protected virtual void OnApplicationQuit()
        {
            if (playing)
            {
                End(notify: false);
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

        /// <summary>Assign a fallback source after a startup error. The original startup deadline still applies.</summary>
        protected virtual bool TrySetFallbackSource(VideoPlayer source)
        {
            return false;
        }

        /// <summary>Release playback-scoped resources before pacing is restored and any Ended listener runs.</summary>
        protected virtual void ReleasePlayback()
        {
        }

        internal virtual void PlayVideo(VideoPlayer source)
        {
            source.Play();
        }

        /// <summary>Whether a video plays: once an app opening, with a clip, and not on the web.</summary>
        internal static bool Plays(bool playedAlready, bool hasClip, RuntimePlatform platform)
        {
            return !playedAlready && hasClip && platform != RuntimePlatform.WebGLPlayer;
        }

        internal void BeginPlayback(int refreshRate)
        {
            playing = true;
            deadline = Time.unscaledTime + StartGrace;
            sentFrameEvents = player.sendFrameReadyEvents;
            player.frameReady += OnFirstFrame;
            player.sendFrameReadyEvents = true;
            player.loopPointReached += OnFinished;
            player.errorReceived += OnError;
            if (refreshRate > 0)
            {
                frameRateOverride = (Application.targetFrameRate, refreshRate);
                if (!Application.isMobilePlatform)
                {
                    // Desktop ignores targetFrameRate with VSync; one VBlank gives native pacing.
                    previousVSync = QualitySettings.vSyncCount;
                    QualitySettings.vSyncCount = 1;
                }
                Application.targetFrameRate = refreshRate;
            }
        }

        private void Play()
        {
            try
            {
                PlayVideo(player);
            }
            catch (Exception exception)
            {
                OnError(player, exception.Message);
            }
        }

        // Enter Play Mode Options can keep statics between play sessions, and each one is an app opening.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ClearOnPlay()
        {
            played = false;
        }

        // The started event only means Play was called; a decoder can still fail before producing a picture.
        private void OnFirstFrame(VideoPlayer source, long frame)
        {
            if (retryPending || ended)
            {
                return;
            }
            firstFrame = true;
            UnwatchFirstFrame();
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
            if (ended || retryPending)
            {
                return;
            }
            if (!firstFrame && !retried && Time.unscaledTime < deadline)
            {
                retried = true;
                retryPending = true;
                try
                {
                    if (TrySetFallbackSource(source))
                    {
                        // Restart outside the native callback; any intervening errors belong to the old attempt.
                        return;
                    }
                }
                catch (Exception exception)
                {
                    message = exception.Message;
                }
                retryPending = false;
            }
            IntroVideoLog.LogWarn("The intro video can't play: " + message);
            End();
        }

        private void UnwatchFirstFrame()
        {
            player.frameReady -= OnFirstFrame;
            player.sendFrameReadyEvents = sentFrameEvents;
        }

        private void End(bool notify = true)
        {
            if (ended)
            {
                return;
            }

            ended = true;
            playing = false;
            ReleasePlayback();
            RestorePacing();
            if (player != null)
            {
                if (!firstFrame)
                {
                    UnwatchFirstFrame();
                }
                player.loopPointReached -= OnFinished;
                player.errorReceived -= OnError;
            }
            // Destroy the view and player together so the last shown texture stays intact until they leave.
            Destroy(gameObject);
            if (notify)
            {
                Ended?.Invoke();
            }
        }

        private void RestorePacing()
        {
            // A game can take either setting back independently while the intro is playing.
            if (frameRateOverride is { } rate && Application.targetFrameRate == rate.Requested)
            {
                Application.targetFrameRate = rate.Previous;
            }
            if (previousVSync is { } sync && QualitySettings.vSyncCount == 1)
            {
                QualitySettings.vSyncCount = sync;
            }
        }
    }
}
