#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using UnityEngine;
using UnityEngine.Android;
using UnityEngine.Scripting;

namespace Shared.Baiyuandian
{
    internal sealed class AndroidIntroSurfaceRate : AndroidJavaProxy, IDisposable
    {
        private const int GameDefaultSdk = 35;
        private const int DefaultCompatibility = 0;
        private const int FixedSource = 1;
        private const int SeamlessOnly = 0;

        private readonly AndroidJavaObject activity;
        private readonly AndroidJavaObject unityPlayer;
        private readonly int rate;
        private AndroidJavaObject holder;
        private bool voted;
        private readonly SurfaceVoteRelease release = new();

        internal bool Released => release.IsReleased;

        private AndroidIntroSurfaceRate(AndroidJavaObject activity, AndroidJavaObject unityPlayer, int rate)
            : base("android.view.SurfaceHolder$Callback")
        {
            this.activity = activity;
            this.unityPlayer = unityPlayer;
            this.rate = rate;
        }

        internal static AndroidIntroSurfaceRate Request(int rate)
        {
            try
            {
                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                var activity = AndroidApplication.currentActivity;
                var unityPlayer = AndroidApplication.unityPlayer;
                if (version.GetStatic<int>("SDK_INT") < GameDefaultSdk || activity == null || unityPlayer == null)
                {
                    return null;
                }

                var request = new AndroidIntroSurfaceRate(activity, unityPlayer, rate);
                activity.Call("runOnUiThread", (AndroidJavaRunnable)request.Attach);
                return request;
            }
            catch (Exception)
            {
                return null;
            }
        }

        public void Dispose()
        {
            if (!release.Queue())
            {
                return;
            }
            try
            {
                activity.Call("runOnUiThread", (AndroidJavaRunnable)ReleaseOnUiThread);
            }
            catch (Exception)
            {
                // The window can already be gone when Unity shuts down.
                release.Complete();
            }
        }

        internal void CancelPendingClear()
        {
            if (release.TryAbandon())
            {
                Debug.LogWarning("Baiyuandian intro: abandoned a queued Android surface clear; the next owner must vote on this surface.");
            }
        }

        [Preserve]
        public void surfaceCreated(AndroidJavaObject unused) { }

        [Preserve]
        public void surfaceChanged(AndroidJavaObject unused, int format, int width, int height)
        {
            // Unity can rebuild the surface as the game switches to landscape during startup.
            ApplyVote();
        }

        [Preserve]
        public void surfaceDestroyed(AndroidJavaObject unused)
        {
            voted = false;
        }

        private void Attach()
        {
            if (!release.CanVote)
            {
                return;
            }
            try
            {
                using var view = unityPlayer.Call<AndroidJavaObject>("getSurfaceView");
                holder = view?.Call<AndroidJavaObject>("getHolder");
                holder?.Call("addCallback", this);
                ApplyVote();
            }
            catch (Exception)
            {
                Detach();
            }
        }

        private void ReleaseOnUiThread()
        {
            try
            {
                if (!voted || holder == null || release.IsReleased)
                {
                    return;
                }
                using var surface = holder.Call<AndroidJavaObject>("getSurface");
                if (surface != null && surface.Call<bool>("isValid") &&
                    release.TryClaim())
                {
                    try
                    {
                        surface.Call("setFrameRate", 0f, DefaultCompatibility, SeamlessOnly);
                    }
                    catch (Exception exception)
                    {
                        Debug.LogWarning("Baiyuandian intro: Android surface vote could not be cleared: " + exception.Message);
                        return;
                    }
                    if (Debug.isDebugBuild)
                    {
                        Debug.Log("Baiyuandian intro: Android surface vote cleared.");
                    }
                }
            }
            catch (Exception)
            {
                // A destroyed surface no longer contributes a vote.
            }
            finally
            {
                release.Complete();
                Detach();
            }
        }

        private void Detach()
        {
            if (holder == null)
            {
                return;
            }
            try
            {
                holder.Call("removeCallback", this);
            }
            catch (Exception)
            {
                // A destroyed surface no longer contributes a vote.
            }
            finally
            {
                holder.Dispose();
                holder = null;
                voted = false;
            }
        }

        private void ApplyVote()
        {
            if (holder == null || !release.CanVote)
            {
                return;
            }
            try
            {
                using var surface = holder.Call<AndroidJavaObject>("getSurface");
                if (surface != null && surface.Call<bool>("isValid") && release.CanVote)
                {
                    surface.Call("setFrameRate", (float)rate, FixedSource, SeamlessOnly);
                    voted = true;
                }
            }
            catch (Exception)
            {
                // The refresh vote is optional; a surface change must not interrupt playback.
            }
        }
    }
}
#endif
