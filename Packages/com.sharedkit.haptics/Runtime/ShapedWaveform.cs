using System;

namespace Shared.Haptics
{
    /// <summary>
    /// The steps of the pulses that last as long as they are asked to: a <see cref="HapticPrimitive.Blast"/> is at full
    /// strength at first, then fades to nothing by its end, and a <see cref="HapticPrimitive.Swell"/> rises to full
    /// strength at its end.
    /// </summary>
    internal static class ShapedWaveform
    {
        private const int StepMilliseconds = 25;
        private const float BlastFullFor = 0.25f;
        private const int FullAmplitude = 255;

        internal static bool Has(HapticPrimitive primitive)
        {
            return primitive is HapticPrimitive.Blast or HapticPrimitive.Swell;
        }

        /// <summary>The length in whole steps, at least one, so a game's pulses of any length share a few effects.</summary>
        internal static int WholeSteps(int milliseconds)
        {
            return Math.Max(1, (milliseconds + StepMilliseconds / 2) / StepMilliseconds) * StepMilliseconds;
        }

        /// <param name="level">How strong at its strongest, above 0 and at most 1.</param>
        /// <param name="milliseconds">The length, in whole steps (<see cref="WholeSteps"/>).</param>
        /// <param name="timings">How long each step lasts, in milliseconds.</param>
        /// <param name="amplitudes">How strong each step is, 1 to 255.</param>
        internal static void Build(HapticPrimitive primitive, float level, int milliseconds, out long[] timings,
            out int[] amplitudes)
        {
            var count = milliseconds / StepMilliseconds;
            timings = new long[count];
            amplitudes = new int[count];
            for (var i = 0; i < count; i++)
            {
                timings[i] = StepMilliseconds;
                var share = primitive == HapticPrimitive.Blast
                    ? Math.Min(1f, (1f - i / (float)count) / (1f - BlastFullFor))
                    : (i + 1) / (float)count;
                amplitudes[i] = Math.Min(FullAmplitude, Math.Max(1, (int)Math.Round(level * share * FullAmplitude)));
            }
        }
    }
}
