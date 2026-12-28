using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Press
{
    public sealed partial class Presses
    {
        private sealed class LockedTap
        {
            private const double TapSeconds = 0.45;

            private readonly VisualElement root;
            private readonly PressFeel feel;
            private readonly Func<double> clock;
            private readonly EventCallback<DetachFromPanelEvent> onDetach;
            private readonly EventCallback<PointerDownEvent> onOtherTouch;
            private VisualElement tree;
            private Vector2 start;
            private double deadline;
            private int pointer;

            internal Action<VisualElement, PressSource> Report;
            internal VisualElement Control { get; private set; }

            internal LockedTap(VisualElement root, PressFeel feel, Func<double> clock)
            {
                this.root = root;
                this.feel = feel;
                this.clock = clock;
                onDetach = OnDetach;
                onOtherTouch = OnOtherTouch;
            }

            internal bool Begin(VisualElement element, PointerDownEvent evt)
            {
                var panel = element?.panel;
                if (panel == null || element.enabledInHierarchy || !evt.isPrimary)
                {
                    return false;
                }

                Clear();
                Control = element;
                tree = panel.visualTree;
                start = evt.position;
                pointer = evt.pointerId;
                deadline = clock() + TapSeconds;
                element.RegisterCallback(onDetach);
                tree.RegisterCallback(onOtherTouch, TrickleDown.TrickleDown);
                return true;
            }

            internal VisualElement ForPointer(int id) => id == pointer ? Control : null;

            internal void Check(double now)
            {
                if (Control != null && !CanFinish(now))
                {
                    Clear();
                }
            }

            internal void Follow(PointerMoveEvent evt, bool? inside = null)
            {
                var element = ForPointer(evt.pointerId);
                if (element != null && (Slid(start, evt.position, feel.SlideReach) ||
                    !(inside ?? IsOver(element, evt.position))))
                {
                    Clear();
                }
            }

            internal VisualElement Release(PointerUpEvent evt)
            {
                var element = ForPointer(evt.pointerId);
                if (element == null)
                {
                    return null;
                }

                // A scrolling list can take the pointer on down and get the up before the next Tick.
                var hit = evt.button == 0 && !Slid(start, evt.position, feel.SlideReach) &&
                    CanFinish(clock()) && Holds(element, root.panel.Pick(evt.position));
                Clear();
                return hit ? element : null;
            }

            internal void Cancel(int id)
            {
                if (id == pointer)
                {
                    Clear();
                }
            }

            internal void Clear()
            {
                if (Control != null)
                {
                    Control.UnregisterCallback(onDetach);
                    tree.UnregisterCallback(onOtherTouch, TrickleDown.TrickleDown);
                    Control = null;
                    tree = null;
                }
            }

            private bool CanFinish(double now)
            {
                return now <= deadline && root.enabledInHierarchy && !Control.enabledInHierarchy &&
                    root.Contains(Control) && !CapturedElsewhere(root.panel, Control, pointer);
            }

            private void OnDetach(DetachFromPanelEvent evt)
            {
                Clear();
            }

            // A second touch can begin anywhere in the panel, including outside this root.
            private void OnOtherTouch(PointerDownEvent evt)
            {
                if (evt.pointerId != pointer && evt.pointerType == UnityEngine.UIElements.PointerType.touch)
                {
                    Clear();
                }
            }
        }
    }
}
