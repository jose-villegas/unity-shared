using System;
using System.Runtime.CompilerServices;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Press
{
    /// <summary>
    /// One panel's landing: its far edge runs on, rounding out, and draws back, once. Meanwhile it draws its background
    /// itself, bent, in place of the usual one. What lies on it does not move.
    /// </summary>
    internal sealed class Landing
    {
        private const int CornerSteps = 8;
        private const int EdgeSteps = 20;

        // Clear, but not as a game would write it, so that a panel made clear meanwhile is told from this.
        private static readonly StyleColor Hidden = new(new Color(0f, 0f, 1f / 512f, 0f));

        // Kept with the panel for its next landing, which may be another object: after it left and came back, or with other
        // Presses.
        private static readonly ConditionalWeakTable<VisualElement, Colors> Known = new();

        private readonly VisualElement element;
        private readonly Colors colors;
        private readonly Action<MeshGenerationContext> draw;
        private readonly float[] corners = new float[4];
        private LandFeel feel;
        private Growth growth;
        private StyleColor ownFace;
        private StyleColor ownLip;
        private Vector2 size;
        private float lipHeight;
        private double started;
        private float from;
        private float level;

        internal Landing(VisualElement element)
        {
            this.element = element;
            if (!Known.TryGetValue(element, out colors))
            {
                colors = new Colors();
                Known.Add(element, colors);
            }

            draw = Draw;
            element.generateVisualContent = draw + element.generateVisualContent;
        }

        internal bool Resting { get; private set; } = true;

        internal void Start(LandFeel feel, Growth growth, double now)
        {
            this.feel = feel;
            this.growth = growth;
            started = now;
            // Again before it is over, it goes on from where it is.
            from = level;
            size = element.layout.size;
            element.MarkDirtyRepaint();
            if (!Resting)
            {
                return;
            }

            Resting = false;
            var style = element.resolvedStyle;
            ownFace = element.style.backgroundColor;
            ownLip = element.style.borderBottomColor;
            colors.Face = Current(ownFace, style.backgroundColor, colors.Face);
            colors.Lip = Current(ownLip, style.borderBottomColor, colors.Lip);
            lipHeight = style.borderBottomWidth;
            corners[0] = style.borderTopLeftRadius;
            corners[1] = style.borderTopRightRadius;
            corners[2] = style.borderBottomRightRadius;
            corners[3] = style.borderBottomLeftRadius;
            element.style.backgroundColor = Hidden;
            element.style.borderBottomColor = Hidden;
        }

        internal void Tick(double now)
        {
            TakeColors();
            var passed = (float)(now - started);
            if (passed >= feel.In + feel.Out)
            {
                Finish();
                return;
            }

            var left = passed < feel.In ? 1f - passed / feel.In : 1f - (passed - feel.In) / feel.Out;
            level = passed < feel.In ? Mathf.Lerp(1f, from, left * left * left) : left * left;
            size = element.layout.size;
            element.MarkDirtyRepaint();
        }

        /// <summary>Back to rest at once.</summary>
        internal void Finish()
        {
            if (Resting)
            {
                return;
            }

            TakeColors();
            Resting = true;
            level = 0f;
            element.style.backgroundColor = ownFace;
            element.style.borderBottomColor = ownLip;
            element.MarkDirtyRepaint();
        }

        /// <summary>It leaves the panel as it found it.</summary>
        internal void Close()
        {
            Finish();
            element.generateVisualContent -= draw;
        }

        /// <summary>Where a point of the panel is now.</summary>
        internal Vector2 Bend(Vector2 point)
        {
            var x = point.x / size.x;
            var y = point.y / size.y;
            // Both 0 at the edge it grew from and 1 at the far one.
            var u = growth == Growth.Left ? 1f - x : x;
            var v = growth == Growth.Up ? 1f - y : y;
            if (growth is Growth.Up or Growth.Down)
            {
                var run = level * feel.Reach * v * v * Round(x);
                return point + new Vector2(0f, growth == Growth.Up ? -run : run);
            }

            // A roll gets thinner halfway and swells at its end.
            var reach = level * feel.Reach * u * u * Round(y);
            var swell = level * Mathf.Min(feel.Thin, size.y / 4f) * (u * u * u - 0.9f * Mathf.Sin(Mathf.PI * u)) * (2f * y - 1f);
            return point + new Vector2(growth == Growth.Left ? -reach : reach, swell);
        }

        // Most in the middle of the edge, little at its corners.
        private static float Round(float along)
        {
            var off = 2f * along - 1f;
            return 1f - 0.8f * off * off;
        }

        // After another landing a colour from a style sheet reads as hidden until the panel's styles are updated: then it is
        // the one of before.
        private Color Current(StyleColor own, Color resolved, Color before)
        {
            if (own.keyword == StyleKeyword.Undefined)
            {
                return own.value;
            }

            return resolved == Hidden.value ? before : resolved;
        }

        // The game gave the panel another colour meanwhile: that is the one to draw, and to leave behind.
        private void TakeColors()
        {
            var style = element.style;
            if (style.backgroundColor != Hidden)
            {
                ownFace = style.backgroundColor;
                colors.Face = ownFace.keyword == StyleKeyword.Undefined ? ownFace.value : colors.Face;
                style.backgroundColor = Hidden;
            }

            if (style.borderBottomColor != Hidden)
            {
                ownLip = style.borderBottomColor;
                colors.Lip = ownLip.keyword == StyleKeyword.Undefined ? ownLip.value : colors.Lip;
                style.borderBottomColor = Hidden;
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            if (Resting)
            {
                return;
            }

            size = element.layout.size;
            if (!(size.x > 0f && size.y > 0f))
            {
                return;
            }

            // As Unity does it: the face goes on below the lower edge, which matters where both are seen through.
            var painter = context.painter2D;
            FillFace(painter);
            if (lipHeight > 0f)
            {
                FillLip(painter);
            }
        }

        private void FillFace(Painter2D painter)
        {
            var width = size.x;
            var height = size.y;
            var (a, b, c, d) = Corners(height);
            painter.fillColor = colors.Face;
            painter.BeginPath();
            painter.MoveTo(Bend(new Vector2(0f, a)));
            Corner(painter, new Vector2(a, a), a, 180f, 270f);
            Edge(painter, new Vector2(a, 0f), new Vector2(width - b, 0f));
            Corner(painter, new Vector2(width - b, b), b, 270f, 360f);
            Edge(painter, new Vector2(width, b), new Vector2(width, height - c));
            Corner(painter, new Vector2(width - c, height - c), c, 0f, 90f);
            Edge(painter, new Vector2(width - c, height), new Vector2(d, height));
            Corner(painter, new Vector2(d, height - d), d, 90f, 180f);
            Edge(painter, new Vector2(0f, height - d), new Vector2(0f, a));
            painter.ClosePath();
            painter.Fill();
        }

        // Down its right end, along the bottom and back along the face. As Unity does it, the inner corners are as wide as the
        // outer ones and flatter by the edge, and square where the edge is thicker than they are round.
        private void FillLip(Painter2D painter)
        {
            var width = size.x;
            var height = size.y;
            var inner = height - lipHeight;
            var (_, _, c, d) = Corners(height);
            var right = c > lipHeight ? new Vector2(c, c - lipHeight) : Vector2.zero;
            var left = d > lipHeight ? new Vector2(d, d - lipHeight) : Vector2.zero;
            painter.fillColor = colors.Lip;
            painter.BeginPath();
            painter.MoveTo(Bend(new Vector2(width, inner - right.y)));
            painter.LineTo(Bend(new Vector2(width, height - c)));
            Corner(painter, new Vector2(width - c, height - c), c, 0f, 90f);
            Edge(painter, new Vector2(width - c, height), new Vector2(d, height));
            Corner(painter, new Vector2(d, height - d), d, 90f, 180f);
            painter.LineTo(Bend(new Vector2(0f, inner - left.y)));
            Corner(painter, new Vector2(left.x, inner - left.y), left, 180f, 90f);
            Edge(painter, new Vector2(left.x, inner), new Vector2(width - right.x, inner));
            Corner(painter, new Vector2(width - right.x, inner - right.y), right, 90f, 0f);
            painter.ClosePath();
            painter.Fill();
        }

        private (float, float, float, float) Corners(float height)
        {
            var most = Mathf.Max(0f, Mathf.Min(size.x, height) / 2f);
            return (Mathf.Min(corners[0], most), Mathf.Min(corners[1], most), Mathf.Min(corners[2], most),
                Mathf.Min(corners[3], most));
        }

        private void Corner(Painter2D painter, Vector2 center, float radius, float start, float end)
        {
            Corner(painter, center, new Vector2(radius, radius), start, end);
        }

        private void Corner(Painter2D painter, Vector2 center, Vector2 radius, float start, float end)
        {
            for (var i = 1; i <= CornerSteps; i++)
            {
                var angle = Mathf.Lerp(start, end, (float)i / CornerSteps) * Mathf.Deg2Rad;
                painter.LineTo(Bend(center + Vector2.Scale(radius, new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)))));
            }
        }

        private void Edge(Painter2D painter, Vector2 start, Vector2 end)
        {
            for (var i = 1; i <= EdgeSteps; i++)
            {
                painter.LineTo(Bend(Vector2.Lerp(start, end, (float)i / EdgeSteps)));
            }
        }

        private sealed class Colors
        {
            internal Color Face;
            internal Color Lip;
        }
    }
}
