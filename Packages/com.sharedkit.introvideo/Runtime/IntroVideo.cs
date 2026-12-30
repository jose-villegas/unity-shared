using System;
using System.Threading;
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
        private const double ReleaseGraceSeconds = 0.25;
        private const double ReleaseLimitSeconds = 1;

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
        private bool startRequested;
        private bool prepared;

        /// <summary>Raised once on completion, timeout or playback error. Never raised during teardown.</summary>
        public event Action Ended;

        /// <summary>Where the video's sound plays, for the game to route.</summary>
        public AudioSource Sound => sound;

        /// <summary>Whether a video has played since the app opened.</summary>
        public static bool Played => played;

        protected virtual void Awake()
        {
            if (!TryOpen())
            {
                // Inactive first, so its Start never runs.
                gameObject.SetActive(false);
                Destroy(gameObject);
                OnUnavailable();
                return;
            }

            played = true;
            if (PrepareEarly)
            {
                WatchPlayback();
                Prepare();
            }
        }

        private bool TryOpen()
        {
            try
            {
                return Plays(played, player != null, Application.platform) && ShouldPlay() && SetSource(player);
            }
            catch (Exception exception)
            {
                IntroVideoLog.LogWarn("The intro source is unavailable: " + exception.Message);
                return false;
            }
        }

        protected virtual void Start()
        {
            if (ended)
            {
                return;
            }
            BeginPlayback(PlaybackRefreshRate);
            startRequested = true;
            if (!retryPending && (!PrepareEarly || prepared))
            {
                Play();
            }
        }

        protected virtual void Update()
        {
            if (ended)
            {
                return;
            }
            if (Time.unscaledTime > deadline)
            {
                IntroVideoLog.LogWarn("The intro video didn't finish in time; going on without it.");
                End();
            }
            else if (retryPending)
            {
                retryPending = false;
                if (PrepareEarly)
                {
                    Prepare();
                }
                else
                {
                    Play();
                }
            }
        }

        protected virtual void OnDisable()
        {
            if (playing)
            {
                End(notify: FinishWhenDisabled && !Application.exitCancellationToken.IsCancellationRequested, raiseEnded: false);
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

        /// <summary>Start decoder preparation during Awake, before the first scene frame.</summary>
        protected virtual bool PrepareEarly => false;

        /// <summary>A standalone presentation must hand off when disabled instead of leaving its host waiting.</summary>
        protected virtual bool FinishWhenDisabled => false;

        /// <summary>The opening has no playable source on this platform or in this session.</summary>
        protected virtual void OnUnavailable() { }

        /// <summary>Apply playback resources immediately before calling Play.</summary>
        protected virtual void OnPlaybackStarting() { }

        /// <summary>Set up the player output just before playback, after any early preparation.</summary>
        protected virtual void PrepareOutput(VideoPlayer source) { }

        /// <summary>Retain the visible picture instead of destroying its view on handoff.</summary>
        protected virtual bool HoldPicture(VideoPlayer source) => false;

        /// <summary>Playback reached a terminal state and its resources and pacing have been restored.</summary>
        protected virtual void OnPlaybackEnded() { }

        /// <summary>No playback release can still modify pacing after handoff.</summary>
        protected virtual bool PlaybackReleased => true;

        /// <summary>Abandon a queued release; an already claimed release must complete.</summary>
        protected virtual void CancelPendingRelease() { }

        /// <summary>A claimed release missed the handoff deadline.</summary>
        protected virtual void OnReleaseTimedOut() { }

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
            if (!playing)
            {
                WatchPlayback();
            }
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

        private void WatchPlayback()
        {
            playing = true;
            deadline = Time.unscaledTime + StartGrace;
            sentFrameEvents = player.sendFrameReadyEvents;
            player.frameReady += OnFirstFrame;
            player.sendFrameReadyEvents = true;
            player.loopPointReached += OnFinished;
            player.errorReceived += OnError;
            if (PrepareEarly)
            {
                player.prepareCompleted += OnPrepared;
            }
        }

        private void Prepare()
        {
            try
            {
                player.Prepare();
            }
            catch (Exception exception)
            {
                OnError(player, exception.Message);
            }
        }

        private void OnPrepared(VideoPlayer source)
        {
            if (retryPending || ended)
            {
                return;
            }
            prepared = true;
            if (startRequested)
            {
                Play();
            }
        }

        private void Play()
        {
            try
            {
                PrepareOutput(player);
                OnPlaybackStarting();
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
            screen.texture = source.renderMode == VideoRenderMode.RenderTexture ? source.targetTexture : source.texture;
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
                prepared = false;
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

        private void End(bool notify = true, bool raiseEnded = true)
        {
            if (ended)
            {
                return;
            }

            ended = true;
            playing = false;
            if (notify && Debug.isDebugBuild)
            {
                Debug.Log("IntroVideo: playback-ending");
            }
            ReleasePlayback();
            if (player != null)
            {
                if (!firstFrame)
                {
                    UnwatchFirstFrame();
                }
                player.loopPointReached -= OnFinished;
                player.errorReceived -= OnError;
                if (PrepareEarly)
                {
                    player.prepareCompleted -= OnPrepared;
                }
            }
            var holding = false;
            if (notify && firstFrame && isActiveAndEnabled)
            {
                try
                {
                    holding = HoldPicture(player);
                }
                catch (Exception exception)
                {
                    IntroVideoLog.LogWarn("The intro picture could not be held: " + exception.Message);
                }
            }
            if (!holding)
            {
                Destroy(gameObject);
            }
            if (!notify || PlaybackReleased)
            {
                RestorePacing();
                if (notify)
                {
                    NotifyEnded(raiseEnded);
                }
                return;
            }
            FinishAfterRelease(Application.exitCancellationToken, raiseEnded);
        }

        // The player can be disabled or destroyed while Android's UI thread owns the pending clear.
        private async void FinishAfterRelease(CancellationToken quit, bool raiseEnded)
        {
            try
            {
                var began = Time.realtimeSinceStartupAsDouble;
                var until = began + ReleaseGraceSeconds;
                while (!PlaybackReleased && Time.realtimeSinceStartupAsDouble < until)
                {
                    await Awaitable.NextFrameAsync(quit);
                }
                if (!PlaybackReleased)
                {
                    CancelPendingRelease();
                }
                while (!PlaybackReleased)
                {
                    // Give a claimed native clear time to finish, but never block game startup indefinitely.
                    if (Time.realtimeSinceStartupAsDouble >= began + ReleaseLimitSeconds)
                    {
                        IntroVideoLog.LogWarn("Playback rate release did not finish within one second; continuing.");
                        OnReleaseTimedOut();
                        break;
                    }
                    await Awaitable.NextFrameAsync(quit);
                }
            }
            catch (OperationCanceledException) when (quit.IsCancellationRequested)
            {
                CancelPendingRelease();
                return;
            }
            finally
            {
                RestorePacing();
            }
            if (!quit.IsCancellationRequested)
            {
                NotifyEnded(raiseEnded);
            }
        }

        private void NotifyEnded(bool raiseEnded)
        {
            OnPlaybackEnded();
            if (raiseEnded)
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
