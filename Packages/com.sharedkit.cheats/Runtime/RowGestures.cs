using System;
using UnityEngine;
using UnityEngine.UIElements;
using PointerType = UnityEngine.UIElements.PointerType;

namespace Shared.Cheats
{
    // Match ScrollView's touch threshold. A drag can start anywhere in a row.
    internal static class RowGestures
    {
        private const float DragThreshold = 10;

        internal static void Cancel(VisualElement rows)
        {
            var panel = rows.panel;
            for (var id = 0; panel != null && id < PointerId.maxPointers; id++)
            {
                if (panel.GetCapturingElement(id) is not VisualElement target || !rows.Contains(target))
                {
                    continue;
                }
                if (target is Button or Slider || target.GetFirstAncestorOfType<Slider>() != null)
                {
                    // ReleasePointer alone defers capture loss until the next pointer event.
                    target.ReleasePointer(id);
                    using var lost = PointerCaptureOutEvent.GetPooled(target, null, id);
                    target.SendEvent(lost);
                }
            }
        }

        internal static void Step(Button button, Action step)
        {
            button.clickable = new StepClick(button, step);
        }

        internal static void Slide(Slider slider)
        {
            var touch = new SliderTouch(slider);
            slider.RegisterCallback<PointerDownEvent>(touch.Down, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerMoveEvent>(touch.Move, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerUpEvent>(touch.Up, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerCaptureOutEvent>(evt => touch.End(evt.pointerId));
            slider.RegisterCallback<PointerCancelEvent>(evt => touch.End(evt.pointerId));
            slider.RegisterCallback<DetachFromPanelEvent>(_ => touch.Cancel());
        }

        private sealed class StepClick : Clickable
        {
            private readonly Button _button;
            private readonly Action _step;
            private IVisualElementScheduledItem _repeat;
            private Vector2 _start;
            private bool _skipClick;

            internal StepClick(Button button, Action step) : base(step)
            {
                _button = button;
                _step = step;
                button.RegisterCallback<PointerDownEvent>(Restart, TrickleDown.TrickleDown);
                button.RegisterCallback<DetachFromPanelEvent>(_ => _repeat?.Pause());
            }

            protected override void ProcessDownEvent(EventBase evt, Vector2 position, int pointerId)
            {
                base.ProcessDownEvent(evt, position, pointerId);
                _start = position;
                _skipClick = false;
                _repeat ??= _button.schedule.Execute(Repeat).Every(70);
                _repeat.ExecuteLater(350);
            }

            protected override void ProcessMoveEvent(EventBase evt, Vector2 position)
            {
                base.ProcessMoveEvent(evt, position);
                if (!_button.ContainsPoint(position) || Mathf.Abs(position.y - _start.y) >= DragThreshold)
                {
                    _skipClick = true;
                    _repeat.Pause();
                }
            }

            protected override void ProcessUpEvent(EventBase evt, Vector2 position, int pointerId)
            {
                _repeat.Pause();
                if (_skipClick)
                {
                    base.ProcessCancelEvent(evt, pointerId);
                    return;
                }
                base.ProcessUpEvent(evt, position, pointerId);
            }

            protected override void ProcessCancelEvent(EventBase evt, int pointerId)
            {
                _repeat?.Pause();
                base.ProcessCancelEvent(evt, pointerId);
            }

            private void Restart(PointerDownEvent evt)
            {
                // Clickable otherwise ignores a reused ID when the previous lift was lost.
                if (active && evt.button == 0 && _button.HasPointerCapture(evt.pointerId))
                {
                    ProcessDownEvent(evt, evt.localPosition, evt.pointerId);
                }
            }

            private void Repeat()
            {
                if (!_button.enabledInHierarchy || !active)
                {
                    _repeat.Pause();
                    return;
                }
                _skipClick = true;
                _step();
            }
        }

        private sealed class SliderTouch
        {
            private readonly Slider _slider;
            private readonly VisualElement _track;
            private readonly VisualElement _thumb;
            private int _pointer = -1;
            private Vector2 _start;
            private float? _grab;
            private bool _sliding;
            private bool _scrolling;

            internal SliderTouch(Slider slider)
            {
                _slider = slider;
                _track = slider.Q(className: BaseSlider<float>.dragContainerUssClassName);
                _thumb = slider.Q(className: BaseSlider<float>.draggerUssClassName);
            }

            internal void Down(PointerDownEvent evt)
            {
                if (evt.pointerType != PointerType.touch && evt.pointerType != PointerType.pen)
                {
                    return;
                }
                // The native dragger jumps on down. Wait for a tap or horizontal intent.
                evt.StopImmediatePropagation();
                if ((_pointer < 0 || _pointer == evt.pointerId) && evt.button == 0)
                {
                    _start = evt.position;
                    var thumb = _thumb.worldBound;
                    _grab = thumb.Contains(_start) ? _start.x - thumb.center.x : null;
                    _pointer = evt.pointerId;
                    _sliding = _scrolling = false;
                    _slider.CapturePointer(_pointer);
                }
            }

            internal void Move(PointerMoveEvent evt)
            {
                if (_pointer != evt.pointerId || _scrolling)
                {
                    return;
                }
                var drag = (Vector2)evt.position - _start;
                if (!_sliding && Mathf.Abs(drag.y) >= DragThreshold && Mathf.Abs(drag.y) >= Mathf.Abs(drag.x))
                {
                    _scrolling = true;
                    return;
                }
                if (_sliding || Mathf.Abs(drag.x) >= DragThreshold)
                {
                    _sliding = true;
                    evt.StopImmediatePropagation();
                    Set(evt.position.x);
                }
            }

            internal void Up(PointerUpEvent evt)
            {
                if (_pointer == evt.pointerId && !_scrolling && (_sliding || !_grab.HasValue))
                {
                    Set(evt.position.x);
                }
                End(evt.pointerId);
            }

            internal void Cancel()
            {
                if (_pointer >= 0)
                {
                    End(_pointer);
                }
            }

            internal void End(int pointer)
            {
                if (pointer == _pointer)
                {
                    _pointer = -1;
                    if (_slider.HasPointerCapture(pointer))
                    {
                        _slider.ReleasePointer(pointer);
                    }
                }
            }

            private void Set(float x)
            {
                var track = _track.worldBound;
                var inset = _thumb.worldBound.width / 2;
                var fraction = Mathf.InverseLerp(track.xMin + inset, track.xMax - inset, x - _grab.GetValueOrDefault());
                _slider.value = Mathf.Lerp(_slider.lowValue, _slider.highValue, _slider.inverted ? 1 - fraction : fraction);
            }
        }
    }
}
