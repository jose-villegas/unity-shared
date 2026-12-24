using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Press
{
    /// <summary>One control's shape: at rest, going in, held or coming back.</summary>
    internal sealed class Press
    {
        // Points of the control that stay above a finger on its upper edge.
        private const float Above = 1f;

        private readonly VisualElement element;
        private readonly Action<VisualElement, float> moved;
        private readonly Action<MeshGenerationContext> draw;
        private VisualElement face;
        private PressFeel feel;
        private StyleScale ownScale;
        private StyleTransformOrigin ownOrigin;
        private Vector2 usual;
        private Vector2 dentAt;
        private double started;
        private float from;
        private float level;
        private float dent;
        private float drawn;
        private float lost;
        private float sides;
        private int held;
        private bool refused;
        private Phase phase;

        internal Press(VisualElement element, Action<VisualElement, float> moved)
        {
            this.element = element;
            this.moved = moved;
            draw = Draw;
        }

        private enum Phase
        {
            Rest,
            In,
            Held,
            Out
        }

        internal VisualElement Element => element;

        internal VisualElement Face => face;

        /// <summary>The hollow's middle on the face, and its radius at its largest: 0 without one.</summary>
        internal (Vector2 At, float Radius) Hollow => (dentAt, dent);

        /// <summary>
        /// How far the upper edge may sink before it leaves the finger. Unity looks for the control under a lifted finger
        /// before anyone hears of it, so a control that had sunk from under it would lose the click.
        /// </summary>
        internal float Room { get; set; } = float.PositiveInfinity;

        internal bool Resting => phase == Phase.Rest;

        /// <summary>What gives way; only at rest, as the game may have built the control anew since.</summary>
        internal void Use(VisualElement next)
        {
            if (face == next)
            {
                return;
            }

            if (face != null)
            {
                face.generateVisualContent -= draw;
            }

            face = next;
            // Before the control's own, which is its text.
            face.generateVisualContent = draw + face.generateVisualContent;
        }

        /// <param name="finger">Where on the panel; none for a key, which leaves no hollow.</param>
        internal void Down(PressFeel feel, double now, Vector2? finger)
        {
            held++;
            if (held > 1 && this.feel == feel)
            {
                return;
            }

            if (phase == Phase.Rest)
            {
                // A scale of its own stays, and this one comes on top.
                var scale = face.resolvedStyle.scale.value;
                usual = new Vector2(scale.x, scale.y);
                ownScale = face.style.scale;
                ownOrigin = face.style.transformOrigin;
                Room = float.PositiveInfinity;
                FindSides(feel);
            }

            this.feel = feel;
            refused = false;
            if (finger.HasValue && feel.Dent > 0f)
            {
                Hollows(face.WorldToLocal(finger.Value));
            }

            Enter(Phase.In, now);
            element.AddToClassList(Presses.PressedClass);
        }

        internal void Up()
        {
            held = Mathf.Max(0, held - 1);
        }

        internal void Refuse()
        {
            refused = true;
        }

        /// <summary>How far the upper edge may sink for a finger here on the panel.</summary>
        internal float RoomAt(Vector2 finger)
        {
            var parent = element.hierarchy.parent;
            return face != element || parent == null
                ? float.PositiveInfinity
                : Mathf.Max(0f, parent.WorldToLocal(finger).y - element.resolvedStyle.translate.y - element.layout.y - Above);
        }

        /// <summary>Whether the upper edge has sunk below a finger that may sink it this far.</summary>
        internal bool IsBelow(float room)
        {
            return !Resting && lost > room + Above;
        }

        /// <summary>The shape for the present room, at once.</summary>
        internal void Follow()
        {
            if (!Resting)
            {
                Shape();
            }
        }

        internal void Tick(double now)
        {
            if (phase == Phase.In && Since(now, feel.In) >= 1f)
            {
                Enter(Phase.Held, started + feel.In);
            }

            // Only once it is all the way in, so that the quickest tap is seen.
            if (phase == Phase.Held && held == 0)
            {
                Enter(Phase.Out, now);
                element.RemoveFromClassList(Presses.PressedClass);
            }

            var back = refused ? feel.RefusedOut : feel.Out;
            if (phase == Phase.Out && Since(now, back) >= 1f)
            {
                Finish();
            }

            switch (phase)
            {
                case Phase.In:
                    level = Mathf.Lerp(1f, from, Cube(1f - Since(now, feel.In)));
                    break;
                case Phase.Held:
                    level = Mathf.Lerp(Mathf.Max(from, 1f + feel.Sink), from, Square(1f - Since(now, feel.SinkSeconds)));
                    break;
                case Phase.Out:
                    level = from * Square(1f - Since(now, back));
                    break;
                default:
                    return;
            }

            Shape();
            // Last, as the game may do anything there.
            moved(element, level);
        }

        /// <summary>Back to rest at once.</summary>
        internal void Finish()
        {
            if (Resting)
            {
                return;
            }

            held = 0;
            level = 0f;
            lost = 0f;
            dent = 0f;
            phase = Phase.Rest;
            face.style.scale = ownScale;
            face.style.transformOrigin = ownOrigin;
            face.MarkDirtyRepaint();
            element.RemoveFromClassList(Presses.PressedClass);
            moved(element, 0f);
        }

        /// <summary>It leaves the control as it found it.</summary>
        internal void Close()
        {
            Finish();
            if (face != null)
            {
                face.generateVisualContent -= draw;
                face = null;
            }
        }

        private static float Square(float value) => value * value;

        private static float Cube(float value) => value * value * value;

        // It swells as far on each side as the list it lies in shows, so that no side is cut off straight.
        private void FindSides(PressFeel feel)
        {
            var place = face.worldBound;
            var left = float.PositiveInfinity;
            var right = float.PositiveInfinity;
            for (var area = element.hierarchy.parent; area != null; area = area.hierarchy.parent)
            {
                if (area is ScrollView || area.ClassListContains(Presses.SlidesClass))
                {
                    var window = area is ScrollView view ? view.contentViewport.worldBound : area.worldBound;
                    left = Mathf.Min(left, place.xMin - window.xMin);
                    right = Mathf.Min(right, window.xMax - place.xMax);
                }
            }

            // Held, it swells a little more.
            left = Mathf.Clamp(left / (1f + feel.Sink), 0f, feel.Wide);
            right = Mathf.Clamp(right / (1f + feel.Sink), 0f, feel.Wide);
            sides = left + right;
            var still = sides > 0f ? 100f * left / sides : 50f;
            face.style.transformOrigin = new TransformOrigin(Length.Percent(still), Length.Percent(100f));
        }

        private void Hollows(Vector2 finger)
        {
            // The lower edge is the side of the clay, not its face.
            var size = face.layout.size - new Vector2(0f, face.resolvedStyle.borderBottomWidth);
            if (size.x > 0f && size.y > 0f)
            {
                dent = Dent.RadiusIn(size, feel.DentRadius);
                drawn = -1f;
                dentAt = Dent.Fit(finger, size, face.resolvedStyle.borderTopLeftRadius, dent);
            }
        }

        private void Draw(MeshGenerationContext context)
        {
            if (dent > 0f && level > 0f)
            {
                var share = Mathf.Min(1f, level);
                Dent.Draw(context, dentAt, dent * (0.8f + 0.2f * share), feel.Dent * share, feel);
            }
        }

        private void Enter(Phase next, double now)
        {
            // Held starts from all the way in, even if a slow frame never drew that.
            if (next == Phase.Held)
            {
                level = Mathf.Max(1f, from);
            }

            from = level;
            phase = next;
            started = now;
        }

        private float Since(double now, float seconds)
        {
            return seconds <= 0f ? 1f : Mathf.Clamp01((float)((now - started) / seconds));
        }

        private void Shape()
        {
            var size = face.layout.size;
            if (!(size.x > 0f && size.y > 0f))
            {
                return;
            }

            // Two by two, as three at once would make an array.
            lost = Mathf.Min(Mathf.Min(feel.Depth * level, Room), feel.MostHeight * size.y);
            var flatter = lost / size.y;
            var wider = Mathf.Min(sides * level / size.x, flatter);
            face.style.scale = new Scale(new Vector2(usual.x * (1f + wider), usual.y * (1f - flatter)));
            // Held, the hollow only sinks with the face.
            if (dent > 0f && drawn != Mathf.Min(1f, level))
            {
                drawn = Mathf.Min(1f, level);
                face.MarkDirtyRepaint();
            }
        }
    }
}
