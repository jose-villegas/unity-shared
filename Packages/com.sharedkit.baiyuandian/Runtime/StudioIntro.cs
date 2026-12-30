using System;
using System.Threading;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Video;

namespace Shared.Baiyuandian
{
    [AddComponentMenu("")]
    internal class StudioIntro : BaiyuandianIntro
    {
        internal const double MaxPictureHoldSeconds = 5;

        protected override bool PrepareEarly => true;
        protected override bool FinishWhenDisabled => true;
        private RenderTexture picture;
        private Canvas heldCanvas;

        internal Func<CancellationToken, Awaitable> EndOfSceneFrame { get; set; } = Awaitable.EndOfFrameAsync;

        protected override void PrepareOutput(VideoPlayer source)
        {
            if (picture == null && source.width > 0 && source.height > 0)
            {
                picture = new RenderTexture((int)source.width, (int)source.height, 0) { name = "Studio picture" };
                if (!picture.Create())
                {
                    Destroy(picture);
                    picture = null;
                    return;
                }
                source.renderMode = VideoRenderMode.RenderTexture;
                source.targetTexture = picture;
            }
        }

        protected override bool HoldPicture(VideoPlayer source)
        {
            if (source == null || picture == null || !picture.IsCreated())
            {
                return false;
            }

            // The owned texture stays in the canvas when the decoder and studio scene go away.
            source.targetTexture = null;
            source.Stop();
            GetComponent<AudioListener>().enabled = false;
            var canvas = GetComponent<Canvas>() ?? throw new InvalidOperationException("The studio canvas is missing.");
            var backdrop = new GameObject("Studio backdrop", typeof(RectTransform), typeof(Image)).GetComponent<Image>();
            backdrop.color = Color.black;
            backdrop.raycastTarget = false;
            backdrop.rectTransform.SetParent(transform, false);
            backdrop.rectTransform.SetAsFirstSibling();
            backdrop.rectTransform.anchorMin = Vector2.zero;
            backdrop.rectTransform.anchorMax = Vector2.one;
            backdrop.rectTransform.offsetMin = Vector2.zero;
            backdrop.rectTransform.offsetMax = Vector2.zero;
            DontDestroyOnLoad(gameObject);
            heldCanvas = canvas;
            return true;
        }

        private async void RetireAfterSceneFrame(Scene scene, LoadSceneMode mode)
        {
            SceneManager.sceneLoaded -= RetireAfterSceneFrame;
            heldCanvas.sortingOrder = short.MaxValue;
            var quit = destroyCancellationToken;
            try
            {
                await EndOfSceneFrame(quit);
                RetirePicture();
            }
            catch (OperationCanceledException) when (quit.IsCancellationRequested)
            {
            }
        }

        private async void RetireAtDeadline()
        {
            var until = Time.realtimeSinceStartupAsDouble + MaxPictureHoldSeconds;
            var quit = destroyCancellationToken;
            try
            {
                while (heldCanvas != null && Time.realtimeSinceStartupAsDouble < until)
                {
                    await Awaitable.NextFrameAsync(quit);
                }
                if (heldCanvas != null)
                {
                    Debug.LogWarning($"Baiyuandian intro: held picture reached its {MaxPictureHoldSeconds:0}-second limit; removing it.");
                    RetirePicture();
                }
            }
            catch (OperationCanceledException) when (quit.IsCancellationRequested)
            {
            }
        }

        private void RetirePicture()
        {
            SceneManager.sceneLoaded -= RetireAfterSceneFrame;
            if (heldCanvas == null)
            {
                return;
            }
            heldCanvas.enabled = false;
            heldCanvas = null;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            SceneManager.sceneLoaded -= RetireAfterSceneFrame;
            if (picture != null)
            {
                Destroy(picture);
            }
        }

        protected override void OnPlaybackEnded()
        {
            if (heldCanvas != null)
            {
                SceneManager.sceneLoaded += RetireAfterSceneFrame;
                RetireAtDeadline();
            }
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
