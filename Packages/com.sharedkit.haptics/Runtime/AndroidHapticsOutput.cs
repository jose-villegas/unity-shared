#if UNITY_ANDROID && !UNITY_EDITOR
using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>
    /// Android's vibrator. A pulse plays as its primitive where the phone has it (Android 11 and later, on a motor
    /// that supports it), a blast or a swell as a waveform of its length to the nearest 25 ms (Android 8 and
    /// later, on a motor with more than one strength); else as a one-shot of its length at its strength (Android 8 and later), shortened instead where the motor has
    /// one strength; else as a plain vibration of its length. A pattern plays as one composition where the phone has all
    /// its primitives, else as one waveform, or as one shortened vibration where the motor has one strength. Each effect
    /// is made once per strength step and kept, and played through a cached JNI method, so a pulse allocates nothing.
    /// A composition that can't be made plays as if the phone lacked its primitives.
    /// Pulses play as media (a game's, on Android 8 to 12): Android files a vibration that names no usage as touch
    /// feedback, which a phone with Touch feedback off drops, though the game's own setting asks for it.
    /// </summary>
    internal sealed class AndroidHapticsOutput : IHapticsOutput
    {
        private const int Steps = 20;
        private const int EffectApi = 26;
        private const int VibrationAttributesApi = 33;
        private const int UsageMedia = 19;
        private const int UsageGame = 14;
        private const int PrimitiveIds = 9;
        private const long Composed = 1L << 62;
        private const long Shaped = 1L << 61;

        private readonly Dictionary<long, AndroidJavaObject> effects = new();
        private readonly Dictionary<HapticPattern, AndroidJavaObject[]> patterns = new();
        private readonly bool[] primitives = new bool[PrimitiveIds];
        private readonly int[] lengths = new int[PrimitiveIds];
        private readonly jvalue[] args = new jvalue[2];
        private readonly AndroidJavaObject vibrator;
        private readonly AndroidJavaClass effectClass;
        private readonly AndroidJavaObject usage;
        private readonly IntPtr vibrate;
        private readonly bool amplitude;

        internal AndroidHapticsOutput()
        {
            try
            {
                using var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = player.GetStatic<AndroidJavaObject>("currentActivity");
                vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                if (vibrator == null || !vibrator.Call<bool>("hasVibrator"))
                {
                    return;
                }

                using var version = new AndroidJavaClass("android.os.Build$VERSION");
                var sdk = version.GetStatic<int>("SDK_INT");
                if (sdk >= EffectApi)
                {
                    effectClass = new AndroidJavaClass("android.os.VibrationEffect");
                    amplitude = vibrator.Call<bool>("hasAmplitudeControl");
                    usage = Usage(sdk);
                    var attributes = sdk >= VibrationAttributesApi ? "Landroid/os/VibrationAttributes;" : "Landroid/media/AudioAttributes;";
                    vibrate = AndroidJNI.GetMethodID(vibrator.GetRawClass(), "vibrate", "(Landroid/os/VibrationEffect;" + attributes + ")V");
                    args[1].l = usage.GetRawObject();
                }

                for (var id = 1; id < PrimitiveIds; id++)
                {
                    primitives[id] = AndroidPrimitives.Knows(sdk, (HapticPrimitive)id) &&
                        vibrator.Call<bool>("areAllPrimitivesSupported", new object[] { new[] { id } });
                }

                if (sdk >= AndroidPrimitives.LaterApi)
                {
                    ReadLengths();
                }

                Supported = true;
            }
            catch (Exception exception)
            {
                HapticsLog.LogWarn("The vibrator couldn't be reached: " + exception.Message);
            }
        }

        public bool Supported { get; private set; }

        public int MillisecondsOf(in HapticPulse pulse)
        {
            var length = Has(pulse.Primitive) ? lengths[(int)pulse.Primitive] : 0;
            return length > 0 ? length : pulse.Milliseconds;
        }

        public int MillisecondsOf(HapticPattern pattern)
        {
            if (!Composes(pattern))
            {
                return pattern.Milliseconds;
            }

            var milliseconds = 0;
            foreach (var pulse in pattern.Pulses)
            {
                milliseconds += pulse.Plays ? MillisecondsOf(pulse) : 0;
            }

            return milliseconds;
        }

        public void Play(HapticPrimitive primitive, float scale, int milliseconds)
        {
            if (!Supported)
            {
                return;
            }

            try
            {
                if (vibrate == IntPtr.Zero)
                {
                    vibrator.Call("vibrate", (long)milliseconds);
                    return;
                }

                Vibrate(Effect(primitive, Step(scale), milliseconds));
            }
            catch (Exception exception)
            {
                TurnOff(exception);
            }
        }

        public void Play(HapticPattern pattern, float scale)
        {
            if (!Supported)
            {
                return;
            }

            try
            {
                if (vibrate == IntPtr.Zero)
                {
                    vibrator.Call("vibrate", (long)pattern.ShortenedMilliseconds(scale));
                    return;
                }

                Vibrate(Effect(pattern, Step(scale)));
            }
            catch (Exception exception)
            {
                TurnOff(exception);
            }
        }

        private static int Step(float scale)
        {
            return Mathf.Clamp(Mathf.RoundToInt(scale * Steps), 1, Steps);
        }

        private static AndroidJavaObject Usage(int sdk)
        {
            if (sdk >= VibrationAttributesApi)
            {
                using var attributes = new AndroidJavaClass("android.os.VibrationAttributes");
                return attributes.CallStatic<AndroidJavaObject>("createForUsage", UsageMedia);
            }

            using var builder = new AndroidJavaObject("android.media.AudioAttributes$Builder");
            using var withUsage = builder.Call<AndroidJavaObject>("setUsage", UsageGame);
            return builder.Call<AndroidJavaObject>("build");
        }

        // Without them every pulse is taken to last as long as it says.
        private void ReadLengths()
        {
            try
            {
                var ids = new int[PrimitiveIds - 1];
                for (var i = 0; i < ids.Length; i++)
                {
                    ids[i] = i + 1;
                }

                var read = vibrator.Call<int[]>("getPrimitiveDurations", new object[] { ids });
                for (var i = 0; i < ids.Length && i < read.Length; i++)
                {
                    lengths[ids[i]] = read[i];
                }
            }
            catch (Exception exception)
            {
                HapticsLog.LogWarn("The motor doesn't say how long its primitives take: " + exception.Message);
            }
        }

        private void Vibrate(AndroidJavaObject effect)
        {
            args[0].l = effect.GetRawObject();
            AndroidJNI.CallVoidMethod(vibrator.GetRawObject(), vibrate, args);
            var thrown = AndroidJNI.ExceptionOccurred();
            if (thrown != IntPtr.Zero)
            {
                AndroidJNI.ExceptionClear();
                AndroidJNI.DeleteLocalRef(thrown);
                throw new InvalidOperationException("the vibrator refused a pulse");
            }
        }

        private void TurnOff(Exception exception)
        {
            Supported = false;
            HapticsLog.LogWarn("Haptics are off: " + exception.Message);
        }

        private bool Has(HapticPrimitive primitive)
        {
            var id = (int)primitive;
            return id > 0 && id < PrimitiveIds && primitives[id];
        }

        private bool Composes(HapticPattern pattern)
        {
            foreach (var pulse in pattern.Pulses)
            {
                if (pulse.Plays && !Has(pulse.Primitive))
                {
                    return false;
                }
            }

            return true;
        }

        private AndroidJavaObject Effect(HapticPattern pattern, int step)
        {
            if (!patterns.TryGetValue(pattern, out var steps))
            {
                patterns[pattern] = steps = new AndroidJavaObject[Steps + 1];
            }

            return steps[step] ??= Make(pattern, step / (float)Steps);
        }

        private AndroidJavaObject Make(HapticPattern pattern, float level)
        {
            if (Composes(pattern) && Compose(pattern.Pulses, level) is { } composition)
            {
                return composition;
            }

            if (!amplitude)
            {
                // -1 is VibrationEffect.DEFAULT_AMPLITUDE.
                return effectClass.CallStatic<AndroidJavaObject>("createOneShot", (long)pattern.ShortenedMilliseconds(level), -1);
            }

            // -1: the waveform plays once.
            PatternWaveform.Build(pattern, level, out var timings, out var amplitudes);
            return effectClass.CallStatic<AndroidJavaObject>("createWaveform", timings, amplitudes, -1);
        }

        // Null if Android won't have it.
        private AndroidJavaObject Compose(ReadOnlySpan<HapticPulse> pulses, float level)
        {
            try
            {
                using var composition = effectClass.CallStatic<AndroidJavaObject>("startComposition");
                foreach (var pulse in pulses)
                {
                    if (pulse.Plays)
                    {
                        using var added = composition.Call<AndroidJavaObject>("addPrimitive", (int)pulse.Primitive,
                            Mathf.Clamp01(pulse.Strength) * level);
                    }
                }

                return composition.Call<AndroidJavaObject>("compose");
            }
            catch (Exception exception)
            {
                HapticsLog.LogWarn("A plain vibration plays in place of a composition: " + exception.Message);
                return null;
            }
        }

        private AndroidJavaObject Effect(HapticPrimitive primitive, int step, int milliseconds)
        {
            var id = (int)primitive;
            var composed = Has(primitive);
            var shaped = ShapedWaveform.Has(primitive) && amplitude;
            var level = step / (float)Steps;
            if (!composed && !amplitude)
            {
                milliseconds = Mathf.Max(1, Mathf.RoundToInt(milliseconds * level));
            }

            if (shaped)
            {
                milliseconds = ShapedWaveform.WholeSteps(milliseconds);
            }

            var key = composed ? Composed | ((long)id << 8) | (long)step : ((long)milliseconds << 8) | (long)step;
            if (shaped)
            {
                // Above any length a pulse has, below Composed's bit.
                key |= Shaped | ((long)id << 48);
            }

            if (effects.TryGetValue(key, out var effect))
            {
                return effect;
            }

            if (composed)
            {
                effect = Compose(new[] { new HapticPulse(primitive, 1f, milliseconds) }, level);
                if (effect == null)
                {
                    primitives[id] = false;
                    return Effect(primitive, step, milliseconds);
                }
            }
            else if (shaped)
            {
                // -1: the waveform plays once.
                ShapedWaveform.Build(primitive, level, milliseconds, out var timings, out var amplitudes);
                effect = effectClass.CallStatic<AndroidJavaObject>("createWaveform", timings, amplitudes, -1);
            }
            else
            {
                // -1 is VibrationEffect.DEFAULT_AMPLITUDE, for a motor with one strength.
                var strength = amplitude ? Mathf.Clamp(Mathf.RoundToInt(level * 255f), 1, 255) : -1;
                effect = effectClass.CallStatic<AndroidJavaObject>("createOneShot", (long)milliseconds, strength);
            }

            effects[key] = effect;
            return effect;
        }
    }
}
#endif
