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
            style.marginLeft = style.marginRight = style.marginTop = style.marginBottom = 0;
            style.paddingLeft = style.paddingRight = style.paddingTop = style.paddingBottom = 0;
            style.whiteSpace = WhiteSpace.NoWrap;
            style.display = DisplayStyle.None;
            // A child prevents Yoga from measuring a label by its text. Keep the overlay a sibling.
            label.RegisterCallback<GeometryChangedEvent>(OnLayout);
            label.RegisterCallback<DetachFromPanelEvent>(OnDetach);
            _outgoing.RegisterCallback<AttachToPanelEvent>(OnOutgoingAttach);
            label.PostProcessTextVertices += Incoming;
            _outgoing.PostProcessTextVertices += Outgoing;
            _drum = new Drum(label, seconds, Render);
        }

        public void Dispose()
        {
            _drum.Dispose();
            _label.UnregisterCallback<GeometryChangedEvent>(OnLayout);
            _label.UnregisterCallback<DetachFromPanelEvent>(OnDetach);
            _outgoing.UnregisterCallback<AttachToPanelEvent>(OnOutgoingAttach);
            _label.PostProcessTextVertices -= Incoming;
            _outgoing.PostProcessTextVertices -= Outgoing;
            _outgoing.RemoveFromHierarchy();
            if (_progress < 1)
            {
                _label.MarkDirtyRepaint();
            }
        }

        public void Show(string formatted, int direction = 1)
        {
            if (direction == 0 || _current == null || _label.parent == null || _drum.Detached)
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
                if (_outgoing.parent != _label.parent)
                {
                    _label.parent.Add(_outgoing);
                }
                _outgoing.text = _previous;
                _outgoing.style.display = DisplayStyle.Flex;
                var layout = _label.resolvedStyle;
                _outgoing.style.unityTextAlign = layout.unityTextAlign;
                _outgoing.style.unityFont = layout.unityFont;
                _outgoing.style.unityFontDefinition = layout.unityFontDefinition;
                _outgoing.style.unityFontStyleAndWeight = layout.unityFontStyleAndWeight;
                _outgoing.style.fontSize = layout.fontSize;
                _outgoing.style.color = layout.color;
                Align();
                _drum.Start();
            }
            _label.text = _current = formatted;
        }

        private void OnDetach(DetachFromPanelEvent evt)
        {
            _progress = 1;
            _previous = null;
            // If only the label leaves, its sibling would still be visible on the old panel.
            if (_label.parent == null && _outgoing.parent?.IndexOf(_outgoing) >= 0)
            {
                _outgoing.RemoveFromHierarchy();
            }
        }

        private void OnOutgoingAttach(AttachToPanelEvent evt)
        {
            // Moving the label while off panel sends no second detach.
            if (_outgoing.parent != _label.parent)
            {
                _outgoing.style.display = DisplayStyle.None;
            }
        }

        private void OnLayout(GeometryChangedEvent evt)
        {
            if (_progress < 1)
            {
                Align();
            }
        }

        private void Align()
        {
            var rect = _label.contentRect;
            var parent = _label.parent.resolvedStyle;
            _outgoing.style.left = _label.layout.x + rect.x - parent.borderLeftWidth;
            _outgoing.style.top = _label.layout.y + rect.y - parent.borderTopWidth;
            _outgoing.style.width = rect.width;
            _outgoing.style.height = rect.height;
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
                        Hide(glyph);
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

        private static void Hide(TextElement.Glyph glyph)
        {
            glyph.SetTints(Color.clear, Color.clear);
            var vertices = glyph.vertices;
            for (var i = 0; i < vertices.Length; i++)
            {
                var vertex = vertices[i];
                vertex.tint.a = 0;
                vertices[i] = vertex;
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
