#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Threading;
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
        private const int Active = 0;
        private const int ClearQueued = 1;
        private const int Clearing = 2;
        private const int ClearAbandoned = 3;
        private const int ClearFinished = 4;

        private readonly AndroidJavaObject activity;
        private readonly AndroidJavaObject unityPlayer;
        private readonly int rate;
        private AndroidJavaObject holder;
        private bool voted;
        private int releaseState;

        internal bool Released => Volatile.Read(ref releaseState) == ClearFinished;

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
            if (Interlocked.CompareExchange(ref releaseState, ClearQueued, Active) != Active)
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
                Volatile.Write(ref releaseState, ClearFinished);
            }
        }

        internal void CancelPendingClear()
        {
            if (Interlocked.CompareExchange(ref releaseState, ClearAbandoned, ClearQueued) == ClearQueued &&
                Debug.isDebugBuild)
            {
                Debug.Log("Baiyuandian intro: Android surface clear did not reach the UI thread before handoff.");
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
            if (Volatile.Read(ref releaseState) != Active)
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
                if (!voted || holder == null || Volatile.Read(ref releaseState) != ClearQueued)
                {
                    return;
                }
                using var surface = holder.Call<AndroidJavaObject>("getSurface");
                if (surface != null && surface.Call<bool>("isValid") &&
                    Interlocked.CompareExchange(ref releaseState, Clearing, ClearQueued) == ClearQueued)
                {
                    surface.Call("setFrameRate", 0f, DefaultCompatibility, SeamlessOnly);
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
                Volatile.Write(ref releaseState, ClearFinished);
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
            if (holder == null || Volatile.Read(ref releaseState) != Active)
            {
                return;
            }
            try
            {
                using var surface = holder.Call<AndroidJavaObject>("getSurface");
                if (surface != null && surface.Call<bool>("isValid") && Volatile.Read(ref releaseState) == Active)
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
