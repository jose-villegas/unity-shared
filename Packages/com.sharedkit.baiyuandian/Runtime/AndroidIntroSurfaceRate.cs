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
        private volatile bool disposed;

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
            disposed = true;
            try
            {
                activity.Call("runOnUiThread", (AndroidJavaRunnable)Detach);
            }
            catch (Exception)
            {
                // The window can already be gone when Unity shuts down.
            }
        }

        [Preserve]
        public void surfaceCreated(AndroidJavaObject unused) { }

        [Preserve]
        public void surfaceChanged(AndroidJavaObject unused, int format, int width, int height)
        {
            // Unity can rebuild the surface as the game switches to landscape during startup.
            Apply(rate);
        }

        [Preserve]
        public void surfaceDestroyed(AndroidJavaObject unused)
        {
            voted = false;
        }

        private void Attach()
        {
            if (disposed)
            {
                return;
            }
            try
            {
                using var view = unityPlayer.Call<AndroidJavaObject>("getSurfaceView");
                holder = view?.Call<AndroidJavaObject>("getHolder");
                holder?.Call("addCallback", this);
                Apply(rate);
            }
            catch (Exception)
            {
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
                if (voted)
                {
                    Apply(0);
                }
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

        private void Apply(int fps)
        {
            if (holder == null || (disposed && fps != 0))
            {
                return;
            }
            try
            {
                using var surface = holder.Call<AndroidJavaObject>("getSurface");
                if (surface != null && surface.Call<bool>("isValid"))
                {
                    surface.Call("setFrameRate", (float)fps, fps == 0 ? DefaultCompatibility : FixedSource, SeamlessOnly);
                    voted = fps != 0;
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
