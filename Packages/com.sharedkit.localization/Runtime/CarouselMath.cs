using System.Collections.Generic;
using UnityEngine;

namespace Shared.Localization
{
    /// <summary>
    /// The sums of a carousel list, shared by the uGUI <see cref="CarouselSnap"/> and the UI Toolkit
    /// <see cref="ScrollViewCarousel"/>. Distances run down from the content's top: a row's centre and the scroll
    /// offset are zero or more.
    /// </summary>
    public static class CarouselMath
    {
        /// <summary>
        /// How far the content is scrolled to put a row's centre across the viewport's middle, within the scroll's
        /// ends.
        /// </summary>
        public static float OffsetFor(float rowCentre, float viewportHeight, float contentHeight)
        {
            return Mathf.Clamp(rowCentre - viewportHeight * 0.5f, 0f, Mathf.Max(0f, contentHeight - viewportHeight));
        }

        /// <summary>The row whose centre is nearest the given middle; -1 when there are none. Ties go to the first.</summary>
        public static int Nearest(IReadOnlyList<float> rowCentres, float middle)
        {
            return Nearest(rowCentres, -1f, middle, 0f);
        }

        /// <summary>
        /// The row nearest the viewport's middle with centres measured along <paramref name="direction"/>: down for
        /// -1, up from a uGUI pivot for 1. Summed in 0.1.0's order, so a near tie resolves as it did.
        /// </summary>
        internal static int Nearest(IReadOnlyList<float> rowCentres, float direction, float offset, float halfViewport)
        {
            var nearest = -1;
            var nearestDistance = float.MaxValue;
            for (var i = 0; i < rowCentres.Count; i++)
            {
                var distance = Mathf.Abs(direction * rowCentres[i] + offset + halfViewport);
                if (distance < nearestDistance)
                {
                    nearest = i;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        /// <summary>The share of the way a settle has eased at this share of its time: fast, then slowing (cubic out).</summary>
        public static float Ease(float progress)
        {
            var left = 1f - Mathf.Clamp01(progress);
            return 1f - left * left * left;
        }

        /// <summary>
        /// How many entries share a row: as many of the widest as fit the available width, at least one and at most
        /// <paramref name="most"/>. Entries of no width share none.
        /// </summary>
        public static int Columns(float availableWidth, float widestEntry, int most = int.MaxValue)
        {
            var fit = widestEntry > 0f ? Mathf.FloorToInt(availableWidth / widestEntry + 1e-4f) : 1;
            return Mathf.Clamp(fit, 1, Mathf.Max(1, most));
        }

        /// <summary>The speed a let-go list keeps after coasting for some seconds, as <c>ScrollRect</c> slows.</summary>
        public static float Coast(float velocity, float decelerationRate, float seconds)
        {
            return velocity * Mathf.Pow(Mathf.Clamp01(decelerationRate), Mathf.Max(0f, seconds));
        }
    }
}
