using System.Collections.Generic;
using UnityEngine;

namespace Shared.Haptics
{
    /// <summary>
    /// A pattern as one waveform, for a motor that has several strengths but not every primitive of the pattern: each
    /// pulse for its length at its strength, a blast and a swell in their own shape.
    /// </summary>
    internal static class PatternWaveform
    {
        private const int FullAmplitude = 255;

        /// <param name="scale">How strong the whole pattern is, above 0 and at most 1.</param>
        /// <param name="timings">How long each step lasts, in milliseconds.</param>
        /// <param name="amplitudes">How strong each step is, 1 to 255.</param>
        internal static void Build(HapticPattern pattern, float scale, out long[] timings, out int[] amplitudes)
        {
            var lengths = new List<long>();
            var strengths = new List<int>();
            foreach (var pulse in pattern.Pulses)
            {
                if (!pulse.Plays)
                {
                    continue;
                }

                var level = Mathf.Clamp01(pulse.Strength) * scale;
                if (ShapedWaveform.Has(pulse.Primitive))
                {
                    ShapedWaveform.Build(pulse.Primitive, level, ShapedWaveform.WholeSteps(pulse.Milliseconds),
                        out var steps, out var shape);
                    lengths.AddRange(steps);
                    strengths.AddRange(shape);
                    continue;
                }

                lengths.Add(pulse.Milliseconds);
                strengths.Add(Mathf.Clamp(Mathf.RoundToInt(level * FullAmplitude), 1, FullAmplitude));
            }

            timings = lengths.ToArray();
            amplitudes = strengths.ToArray();
        }
    }
}
