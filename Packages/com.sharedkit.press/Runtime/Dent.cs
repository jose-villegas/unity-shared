using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Press
{
    /// <summary>
    /// The hollow a finger leaves: dark, with light caught on its lower rim. Drawn with colours alone, so it needs no
    /// texture and joins the draw call of the control.
    /// </summary>
    internal static class Dent
    {
        private const int Segments = 24;

        // Its light comes from above, so the upper wall is the dark one. Shares of the two colours along the radius: in the
        // middle of the hollow's height, and what the top has more and the bottom less.
        // Two shapes, as one that went from dark to light would be grey in between, all the way round.
        private static readonly float[] DarkRings = { 0.2f, 0.4f, 0.6f, 0.7f, 0.78f };
        private static readonly float[] Dark = { 0.89f, 0.74f, 0.43f, 0.22f, 0f };
        private static readonly float[] DarkTilt = { 0.11f, 0.19f, 0.16f, 0.07f, 0f };
        private static readonly float[] LightRings = { 0.72f, 0.81f, 0.9f, 1f };
        private static readonly float[] Light = { 0f, 0.37f, 0.26f, 0f };
        private static readonly float[] LightTilt = { 0f, 0.63f, 0.5f, 0f };

        /// <summary>The middle of a hollow inside a rounded face that is as close to the finger as fits.</summary>
        internal static Vector2 Fit(Vector2 finger, Vector2 size, float corner, float radius)
        {
            // Two points of face stay beside it, and one above and below.
            var middle = size / 2f;
            var room = Vector2.Max(middle - new Vector2(radius + 2f, radius + 1f), Vector2.zero);
            var round = Mathf.Clamp(corner - radius, 0f, Mathf.Min(room.x, room.y));
            var off = Limit(finger - middle, room);
            var inner = Limit(off, room - new Vector2(round, round));
            return middle + inner + Vector2.ClampMagnitude(off - inner, round);
        }

        internal static float RadiusIn(Vector2 size, float wanted)
        {
            return Mathf.Max(0f, Mathf.Min(wanted, Mathf.Min(size.x / 2f - 2f, size.y / 2f - 1f)));
        }

        internal static void Draw(MeshGenerationContext context, Vector2 center, float radius, float share, PressFeel feel)
        {
            var bands = DarkRings.Length + LightRings.Length - 2;
            var mesh = context.Allocate(1 + (DarkRings.Length + LightRings.Length) * Segments, (1 + 2 * bands) * Segments * 3);
            mesh.SetNextVertex(At(center, Faded(feel.DentDark, 0.92f * share)));
            // Down is positive, and the light falls on the lower rim.
            Rings(mesh, center, radius, DarkRings, Dark, DarkTilt, -1f, Faded(feel.DentDark, share));
            Rings(mesh, center, radius, LightRings, Light, LightTilt, 1f, Faded(feel.DentLight, share));
            for (var i = 0; i < Segments; i++)
            {
                Triangle(mesh, 0, 1 + i, 1 + (i + 1) % Segments);
            }

            Bands(mesh, 1, DarkRings.Length);
            Bands(mesh, 1 + DarkRings.Length * Segments, LightRings.Length);
        }

        private static void Rings(MeshWriteData mesh, Vector2 center, float radius, float[] rings, float[] shares,
            float[] tilts, float down, Color color)
        {
            for (var ring = 0; ring < rings.Length; ring++)
            {
                for (var i = 0; i < Segments; i++)
                {
                    var angle = i * 2f * Mathf.PI / Segments;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    var share = Mathf.Max(0f, shares[ring] + tilts[ring] * down * direction.y);
                    mesh.SetNextVertex(At(center + direction * (radius * rings[ring]), Faded(color, share)));
                }
            }
        }

        private static void Bands(MeshWriteData mesh, int first, int rings)
        {
            for (var ring = 1; ring < rings; ring++)
            {
                var outer = first + ring * Segments;
                var inner = outer - Segments;
                for (var i = 0; i < Segments; i++)
                {
                    var next = (i + 1) % Segments;
                    Triangle(mesh, inner + i, outer + i, outer + next);
                    Triangle(mesh, inner + i, outer + next, inner + next);
                }
            }
        }

        private static Vector2 Limit(Vector2 value, Vector2 most)
        {
            return Vector2.Max(-most, Vector2.Min(most, value));
        }

        private static Color Faded(Color color, float share)
        {
            color.a *= share;
            return color;
        }

        private static Vertex At(Vector2 position, Color tint)
        {
            return new Vertex { position = new Vector3(position.x, position.y, Vertex.nearZ), tint = tint };
        }

        private static void Triangle(MeshWriteData mesh, int a, int b, int c)
        {
            mesh.SetNextIndex((ushort)a);
            mesh.SetNextIndex((ushort)b);
            mesh.SetNextIndex((ushort)c);
        }
    }
}
