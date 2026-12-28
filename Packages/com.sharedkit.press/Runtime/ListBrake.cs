using System;
using System.Runtime.CompilerServices;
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
        // As long as this without a move of the list, and the finger has rested. A slow frame alone is no rest.
        private const double RestSeconds = 0.1;
        private const int RestFrames = 2;

        private const float Slack = 0.01f;

        // Lists that may have speed left, and whether they stand still with it. Kept with the list, as it may move to
        // another root meanwhile, and does not outlive it.
        private static readonly ConditionalWeakTable<ScrollView, object> Left = new();
        private static readonly object Runs = new();
        private static readonly object Stands = new();

        private readonly VisualElement root;

        // The list that slides under a finger, and that finger.
        private ScrollView list;
        private VisualElement content;
        private int finger;
        private double moved;
        private int frame;
        private bool lifted;

        public ListBrake(VisualElement root)
        {
            this.root = root;
            root.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCaptureEvent>(Take, TrickleDown.TrickleDown);
        }

        public void Dispose()
        {
            root.UnregisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            root.UnregisterCallback<PointerCaptureEvent>(Take, TrickleDown.TrickleDown);
            Forget();
        }

        // Before the list hears of it, as the root lies above: the list looks at its speed in this very event.
        private void Land(PointerDownEvent evt)
        {
            if (evt.pointerType == UnityEngine.UIElements.PointerType.mouse || !evt.isPrimary)
            {
                return;
            }

            for (var element = evt.target as VisualElement; element != null; element = element.hierarchy.parent)
            {
                // One that still moves stays noted: a list around it may take this tap, and it runs on to its end.
                if (element is ScrollView under && Left.TryGetValue(under, out var how) && (how == Stands || AtItsEnd(under)))
                {
                    Left.Remove(under);
                    Stop(under);
                }

                if (element == root)
                {
                    return;
                }
            }
        }

        // Once a list slides its content holds the finger, and is the only one to hear of it.
        private void Take(PointerCaptureEvent evt)
        {
            var target = evt.target as VisualElement;
            var owner = target?.GetFirstAncestorOfType<ScrollView>();
            if (owner == null || owner.contentContainer != target || owner.scrollDecelerationRate <= 0f)
            {
                return;
            }

            Forget();
            list = owner;
            content = target;
            finger = evt.pointerId;
            lifted = false;
            Note(0f);
            list.horizontalScroller.valueChanged += Note;
            list.verticalScroller.valueChanged += Note;
            content.RegisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
            content.RegisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
            content.RegisterCallback<PointerCaptureOutEvent>(Lose);
            content.RegisterCallback<DetachFromPanelEvent>(Leave);
        }

        private void Forget()
        {
            if (content == null)
            {
                return;
            }

            list.horizontalScroller.valueChanged -= Note;
            list.verticalScroller.valueChanged -= Note;
            content.UnregisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
            content.UnregisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
            content.UnregisterCallback<PointerCaptureOutEvent>(Lose);
            content.UnregisterCallback<DetachFromPanelEvent>(Leave);
            content = null;
            list = null;
        }

        // By the list, not by the finger: one that trembles across the list does not move it, and Unity keeps the old speed.
        private void Note(float offset)
        {
            moved = Time.unscaledTimeAsDouble;
            frame = Time.frameCount;
        }

        private void Lift(PointerUpEvent evt)
        {
            LetGo(evt.pointerId);
        }

        private void Cancel(PointerCancelEvent evt)
        {
            LetGo(evt.pointerId);
        }

        private void LetGo(int pointer)
        {
            if (pointer != finger || lifted)
            {
                return;
            }

            lifted = true;
            if (Time.unscaledTimeAsDouble - moved >= RestSeconds && Time.frameCount - frame > RestFrames)
            {
                Stop(list);
            }
            else
            {
                Mark(list, Runs);
            }
        }

        private void Lose(PointerCaptureOutEvent evt)
        {
            if (evt.target == content && evt.pointerId == finger)
            {
                End();
            }
        }

        // Unity tells of the lost finger only when the list has gone, and then it is not heard.
        private void Leave(DetachFromPanelEvent evt)
        {
            End();
        }

        private void End()
        {
            // Taken from under the finger, by another control or as the list leaves the screen: Unity does not let it run
            // out then, and keeps the speed. Nothing is changed now, as it may be detaching.
            if (!lifted)
            {
                Mark(list, Stands);
            }

            Forget();
        }

        private static void Mark(ScrollView list, object how)
        {
            Left.Remove(list);
            Left.Add(list, how);
        }

        // Only a clamped list keeps its speed there.
        private static bool AtItsEnd(ScrollView list)
        {
            var offset = list.scrollOffset;
            return list.touchScrollBehavior == ScrollView.TouchScrollBehavior.Clamped
                && AtItsEnd(offset.x, list.horizontalScroller.highValue)
                && AtItsEnd(offset.y, list.verticalScroller.highValue);
        }

        private static bool AtItsEnd(float offset, float most)
        {
            return offset <= Slack || offset >= most - Slack;
        }

        // ScrollTo is the one public call that clears the speed at once.
        private static void Stop(ScrollView list)
        {
            var offset = list.scrollOffset;
            // Stretched beyond its end an elastic list springs back, and Unity clears the speed itself.
            if (list.contentContainer.panel == null || Beyond(offset.x, list.horizontalScroller.highValue)
                || Beyond(offset.y, list.verticalScroller.highValue))
            {
                return;
            }

            // Without a layout yet it counts as in view, so nothing moves. While the panel waits for its layout Unity would
            // scroll there again later, but gives that up once the element is gone.
            var here = new VisualElement();
            list.contentContainer.hierarchy.Add(here);
            list.ScrollTo(here);
            here.RemoveFromHierarchy();
            if (list.scrollOffset != offset)
            {
                list.scrollOffset = offset;
            }
        }

        private static bool Beyond(float offset, float most)
        {
            return offset < -Slack || offset > Mathf.Max(0f, most) + Slack;
        }
    }
}
