using UnityEngine;

namespace Shared.Cheats
{
    internal readonly struct MenuLayout
    {
        internal const float Target = 48;
        internal readonly float Scale;
        internal readonly Rect Safe;
        internal readonly bool Portrait;
        internal readonly Rect Sheet;

        internal MenuLayout(Vector2 pixels, Rect safe, float dpi, float platformScale, int percent, float fraction)
        {
            Scale = Mathf.Max(1, Mathf.Max(dpi / 160, platformScale * 44 / Target)) * Mathf.Clamp(percent, 100, 130) / 100;
            if (safe.width <= 0 || safe.height <= 0)
            {
                safe = new Rect(Vector2.zero, pixels);
            }
            Safe = new Rect(safe.x / Scale, (pixels.y - safe.yMax) / Scale, safe.width / Scale, safe.height / Scale);
            Portrait = pixels.x < pixels.y;
            var height = Safe.height;
            var width = Safe.width;
            if (Portrait)
            {
                height = Mathf.Min(height, Mathf.Clamp(height * fraction, 3 * Target + 24, height * 0.85f));
            }
            else
            {
                width = Mathf.Min(width, Mathf.Max(252, width * 0.4f));
            }
            Sheet = new Rect(Safe.xMax - width, Safe.yMax - height, width, height);
        }
    }
}
