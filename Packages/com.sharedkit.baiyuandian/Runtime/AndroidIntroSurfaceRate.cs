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

        private readonly AndroidJavaObject activity;
        private readonly AndroidJavaObject unityPlayer;
        private readonly int rate;
        private readonly bool debugBuild;
        private AndroidJavaObject holder;
        private AndroidJavaObject votedSurface;
        private bool everVoted;
        private int reported;
        private bool warned;
        private readonly SurfaceVoteRelease release = new();

        internal bool Released => release.IsReleased;

        private AndroidIntroSurfaceRate(AndroidJavaObject activity, AndroidJavaObject unityPlayer, int rate, bool debugBuild)
            : base("android.view.SurfaceHolder$Callback")
        {
            this.activity = activity;
            this.unityPlayer = unityPlayer;
            this.rate = rate;
            this.debugBuild = debugBuild;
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

                // Request runs on Unity's main thread; the SurfaceHolder callbacks do not.
                var request = new AndroidIntroSurfaceRate(activity, unityPlayer, rate, Debug.isDebugBuild);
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
                Report("surface replaced or gone before the clear could be queued.");
            }
        }

        internal void CancelPendingClear()
        {
            if (release.TryAbandon())
            {
                WriteDiagnostic(LogType.Warning, "abandoned a queued Android surface clear; the next owner must vote on this surface.");
                Report("clear was abandoned before the UI thread claimed it.");
            }
        }

        internal void ReportTimeout()
        {
            Report("clear had not returned at handoff.");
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
            // SurfaceView is destroying this layer, so its native vote goes with it.
            ForgetSurface();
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
            if (!release.TryClaim())
            {
                Detach();
                return;
            }
            try
            {
                if (!everVoted)
                {
                    Report("never applied.");
                }
                else if (votedSurface == null || !votedSurface.Call<bool>("isValid"))
                {
                    Report("surface replaced or gone.");
                }
                else if (TryClear(votedSurface))
                {
                    Report("cleared.");
                }
                else
                {
                    Report("clear failed.");
                }
            }
            catch (Exception)
            {
                Report("surface replaced or gone.");
            }
            finally
            {
                release.Complete();
                Detach();
            }
        }

        private void Detach()
        {
            ForgetSurface();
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
            }
        }

        private void ForgetSurface()
        {
            votedSurface?.Dispose();
            votedSurface = null;
        }

        private void Report(string outcome)
        {
            if (debugBuild && Interlocked.Exchange(ref reported, 1) == 0)
            {
                WriteDiagnostic(LogType.Log, "Android surface vote " + outcome);
            }
        }

        private static void WriteDiagnostic(LogType level, string message)
        {
            try
            {
                Debug.unityLogger.Log(level, "Baiyuandian intro: " + message);
            }
            catch (Exception)
            {
                // Diagnostics must not interrupt a native clear or change its result.
            }
        }

        private bool TryClear(AndroidJavaObject surface)
        {
            try
            {
                surface.Call("setFrameRate", 0f, DefaultCompatibility, SeamlessOnly);
                return true;
            }
            catch (Exception exception)
            {
                if (!warned)
                {
                    warned = true;
                    WriteDiagnostic(LogType.Warning, "Android surface vote could not be cleared: " + exception.Message);
                }
                return false;
            }
        }

        private void ApplyVote()
        {
            if (holder == null || !release.CanVote)
            {
                return;
            }
            AndroidJavaObject surface = null;
            try
            {
                surface = holder.Call<AndroidJavaObject>("getSurface");
                if (surface != null && surface.Call<bool>("isValid") && release.CanVote)
                {
                    if (votedSurface != null && !votedSurface.Call<bool>("equals", surface))
                    {
                        // A different Java Surface can still leave the old live layer voting.
                        // Keep the old reference for release if its clear fails here.
                        if (votedSurface.Call<bool>("isValid") && !TryClear(votedSurface))
                        {
                            return;
                        }
                        ForgetSurface();
                    }
                    surface.Call("setFrameRate", (float)rate, FixedSource, SeamlessOnly);
                    ForgetSurface();
                    votedSurface = surface;
                    surface = null;
                    everVoted = true;
                }
            }
            catch (Exception)
            {
                // The refresh vote is optional; a surface change must not interrupt playback.
            }
            finally
            {
                surface?.Dispose();
            }
        }
    }
}
#endif
