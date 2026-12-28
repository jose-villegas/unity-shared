using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Press
{
    /// <summary>
    /// Stops the speed a <see cref="ScrollView"/> has left once it stands still at its end, or once the finger rested on it
    /// before it lifted. Unity keeps that speed for a second or two, and gives the next tap to the list instead of the button
    /// under it. A list let go while it slides still runs out, and a tap still stops it while it moves. Covers every list
    /// under a root, also those added later. One that has no run-out of its own is left alone.
    /// </summary>
    public sealed class ListBrake : IDisposable
    {
        // As long as this without a move, and the finger has rested. A slow frame alone is no rest.
        private const double RestSeconds = 0.1;
        private const int RestFrames = 2;

        // Longer than a step of the list's own animation, which does not come in every frame.
        private const double StillSeconds = 0.05;

        private readonly Dictionary<ScrollView, Brake> brakes = new();
        private readonly VisualElement root;

        public ListBrake(VisualElement root)
        {
            this.root = root;
            root.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
        }

        public void Dispose()
        {
            root.UnregisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            foreach (var brake in brakes.Values)
            {
                brake.Close();
            }

            brakes.Clear();
        }

        // Before the list hears of it, as the root lies above.
        private void Land(PointerDownEvent evt)
        {
            if (evt.pointerType == UnityEngine.UIElements.PointerType.mouse || !evt.isPrimary)
            {
                return;
            }

            for (var element = evt.target as VisualElement; element != null; element = element.hierarchy.parent)
            {
                if (element is ScrollView list)
                {
                    if (!brakes.TryGetValue(list, out var brake))
                    {
                        brake = new Brake(list);
                        brakes.Add(list, brake);
                    }

                    brake.Release();
                }

                if (element == root)
                {
                    return;
                }
            }
        }

        private sealed class Brake
        {
            private readonly ScrollView list;
            private readonly VisualElement content;
            private readonly IVisualElementScheduledItem timer;
            private Vector2 offset;
            private double moved;
            private double still;
            private float own;
            private int frame;
            private bool on;

            internal Brake(ScrollView list)
            {
                this.list = list;
                content = list.contentContainer;
                timer = list.schedule.Execute(Look).Every(1);
                timer.Pause();
                // Once the list slides its content holds the finger, and is the only one to hear of it.
                content.RegisterCallback<PointerCaptureEvent>(Take);
                content.RegisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
                content.RegisterCallback<PointerCaptureOutEvent>(LetGo);
            }

            internal void Close()
            {
                Release();
                content.UnregisterCallback<PointerCaptureEvent>(Take);
                content.UnregisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
                content.UnregisterCallback<PointerCaptureOutEvent>(LetGo);
            }

            /// <summary>The list has its own run-out again.</summary>
            internal void Release()
            {
                timer.Pause();
                // Unless the game gave it another one meanwhile.
                if (on && list.scrollDecelerationRate == 0f)
                {
                    list.scrollDecelerationRate = own;
                }

                on = false;
            }

            // Without run-out Unity clears the speed itself, in the next step of the list's animation.
            private void Stop()
            {
                timer.Pause();
                own = list.scrollDecelerationRate;
                on = own > 0f;
                list.scrollDecelerationRate = 0f;
            }

            private void Take(PointerCaptureEvent evt)
            {
                if (evt.target == content)
                {
                    Note();
                }
            }

            private void Follow(PointerMoveEvent evt)
            {
                Note();
            }

            private void Note()
            {
                moved = Time.unscaledTimeAsDouble;
                frame = Time.frameCount;
            }

            private void LetGo(PointerCaptureOutEvent evt)
            {
                if (evt.target != content || list.scrollDecelerationRate <= 0f)
                {
                    return;
                }

                var now = Time.unscaledTimeAsDouble;
                if (now - moved >= RestSeconds && Time.frameCount - frame > RestFrames)
                {
                    Stop();
                    return;
                }

                offset = list.scrollOffset;
                still = now;
                timer.Resume();
            }

            private void Look()
            {
                var now = Time.unscaledTimeAsDouble;
                if (offset != list.scrollOffset)
                {
                    offset = list.scrollOffset;
                    still = now;
                }
                else if (now - still >= StillSeconds)
                {
                    Stop();
                }
            }
        }
    }
}
