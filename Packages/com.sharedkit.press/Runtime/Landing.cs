using System;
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

        private static readonly StyleColor Hidden = new(Color.clear);

        private readonly VisualElement element;
        private readonly Action<MeshGenerationContext> draw;
        private readonly float[] corners = new float[4];
        private LandFeel feel;
        private Growth growth;
        private StyleColor ownFace;
        private StyleColor ownLip;
        private Color face;
        private Color lip;
        private Vector2 size;
        private float lipHeight;
        private double started;
        private float from;
        private float level;

        internal Landing(VisualElement element)
        {
            this.element = element;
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
            // Right after another landing the style still says clear.
            if (style.backgroundColor.a > 0f)
            {
                face = style.backgroundColor;
                lip = style.borderBottomColor;
            }

            lipHeight = style.borderBottomWidth;
            corners[0] = style.borderTopLeftRadius;
            corners[1] = style.borderTopRightRadius;
            corners[2] = style.borderBottomRightRadius;
            corners[3] = style.borderBottomLeftRadius;
            ownFace = element.style.backgroundColor;
            ownLip = element.style.borderBottomColor;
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

        // The game gave the panel another colour meanwhile: that is the one to draw, and to leave behind.
        private void TakeColors()
        {
            var style = element.style;
            if (style.backgroundColor != Hidden)
            {
                ownFace = style.backgroundColor;
                face = ownFace.keyword == StyleKeyword.Undefined ? ownFace.value : face;
                style.backgroundColor = Hidden;
            }

            if (style.borderBottomColor != Hidden)
            {
                ownLip = style.borderBottomColor;
                lip = ownLip.keyword == StyleKeyword.Undefined ? ownLip.value : lip;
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
            painter.fillColor = face;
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

        // Down its right end, along the bottom and back along the face.
        private void FillLip(Painter2D painter)
        {
            var width = size.x;
            var height = size.y;
            var inner = height - lipHeight;
            var (_, _, c, d) = Corners(height - lipHeight);
            painter.fillColor = lip;
            painter.BeginPath();
            painter.MoveTo(Bend(new Vector2(width, inner - c)));
            painter.LineTo(Bend(new Vector2(width, height - c)));
            Corner(painter, new Vector2(width - c, height - c), c, 0f, 90f);
            Edge(painter, new Vector2(width - c, height), new Vector2(d, height));
            Corner(painter, new Vector2(d, height - d), d, 90f, 180f);
            painter.LineTo(Bend(new Vector2(0f, inner - d)));
            Corner(painter, new Vector2(d, inner - d), d, 180f, 90f);
            Edge(painter, new Vector2(d, inner), new Vector2(width - c, inner));
            Corner(painter, new Vector2(width - c, inner - c), c, 90f, 0f);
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
            for (var i = 1; i <= CornerSteps; i++)
            {
                var angle = Mathf.Lerp(start, end, (float)i / CornerSteps) * Mathf.Deg2Rad;
                painter.LineTo(Bend(center + radius * new Vector2(Mathf.Cos(angle), Mathf.Sin(angle))));
            }
        }

        private void Edge(Painter2D painter, Vector2 start, Vector2 end)
        {
            for (var i = 1; i <= EdgeSteps; i++)
            {
                painter.LineTo(Bend(Vector2.Lerp(start, end, (float)i / EdgeSteps)));
            }
        }
    }
}
