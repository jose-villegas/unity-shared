using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Odometer
{
    /// <summary>
    /// Rolls changed digits in an already formatted single-line label. The label always contains
    /// the latest value, including while its previous digits are rotating out of sight.
    /// </summary>
    public sealed class NumberDrum : IDisposable
    {
        private readonly Label _label;
        private readonly Label _outgoing;
        private readonly Drum _drum;
        private string _current;
        private string _previous;
        private int _direction;
        private float _progress = 1;

        public NumberDrum(Label label, float seconds = 0.18f)
        {
            _label = label;
            _outgoing = new Label { pickingMode = PickingMode.Ignore };
            var style = _outgoing.style;
            style.position = Position.Absolute;
            style.left = style.right = style.top = style.bottom = 0;
            style.marginLeft = style.marginRight = style.marginTop = style.marginBottom = 0;
            style.whiteSpace = WhiteSpace.NoWrap;
            style.display = DisplayStyle.None;
            label.Add(_outgoing);
            label.PostProcessTextVertices += Incoming;
            _outgoing.PostProcessTextVertices += Outgoing;
            _drum = new Drum(label, seconds, Render);
        }

        public void Dispose()
        {
            _drum.Dispose();
            _label.PostProcessTextVertices -= Incoming;
            _outgoing.PostProcessTextVertices -= Outgoing;
            _outgoing.RemoveFromHierarchy();
        }

        public void Show(string formatted, int direction = 1)
        {
            if (direction == 0 || _current == null)
            {
                _label.text = _current = formatted;
                _drum.Finish();
                return;
            }
            if (_current == formatted)
            {
                return;
            }
            // Fast counters can publish a new target every frame. Keep turning toward the
            // newest face until this turn finishes, without restarting it or queueing old values.
            if (_drum.Progress >= 1)
            {
                _previous = _current;
                _direction = Math.Sign(direction);
                _outgoing.text = _previous;
                _outgoing.style.display = DisplayStyle.Flex;
                var layout = _label.resolvedStyle;
                _outgoing.style.unityTextAlign = layout.unityTextAlign;
                _outgoing.style.paddingLeft = layout.paddingLeft;
                _outgoing.style.paddingRight = layout.paddingRight;
                _outgoing.style.paddingTop = layout.paddingTop;
                _outgoing.style.paddingBottom = layout.paddingBottom;
                _drum.Start();
            }
            _label.text = _current = formatted;
        }

        private void Render(float progress)
        {
            _progress = progress;
            _label.MarkDirtyRepaint();
            if (progress >= 1)
            {
                _outgoing.style.display = DisplayStyle.None;
                _previous = null;
            }
            else
            {
                _outgoing.MarkDirtyRepaint();
            }
        }

        private void Incoming(TextElement.GlyphsEnumerable glyphs)
        {
            if (_progress < 1)
            {
                Roll(glyphs, _current, _previous, false);
            }
        }

        private void Outgoing(TextElement.GlyphsEnumerable glyphs)
        {
            if (_progress < 1)
            {
                Roll(glyphs, _previous, _current, true);
            }
        }

        private void Roll(TextElement.GlyphsEnumerable glyphs, string text, string other, bool outgoing)
        {
            var pose = new DrumPose(_direction * (outgoing ? -_progress : 1 - _progress));
            foreach (var glyph in glyphs)
            {
                var index = glyph.textRange.start;
                if (!Changed(text, other, index))
                {
                    if (outgoing)
                    {
                        glyph.SetTints(Color.clear, Color.clear);
                    }
                    continue;
                }
                var vertices = glyph.vertices;
                if (vertices.Length < 4)
                {
                    continue;
                }
                var bottom = vertices[0].position.y;
                var top = vertices[2].position.y;
                var center = (top + bottom) * 0.5f;
                for (var i = 0; i < vertices.Length; i++)
                {
                    var vertex = vertices[i];
                    vertex.position.y = center + (vertex.position.y - center) * pose.Height +
                        Mathf.Abs(bottom - top) * 0.45f * pose.Offset;
                    vertex.tint.a = (byte)(vertex.tint.a * pose.Opacity);
                    vertices[i] = vertex;
                }
            }
        }

        private static bool Changed(string text, string other, int index)
        {
            if ((uint)index >= text.Length || !char.IsDigit(text[index]))
            {
                return false;
            }
            // Align from the units column across carries, keeping currency and punctuation still.
            var match = other.Length - text.Length + index;
            return (uint)match >= other.Length || text[index] != other[match];
        }
    }
}
