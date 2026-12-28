using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Press
{
    /// <summary>What pressed a control.</summary>
    public enum PressSource
    {
        Touch,
        Mouse,

        /// <summary>A keyboard or a gamepad.</summary>
        Keys
    }

    /// <summary>
    /// Every <see cref="Button"/> and slider under a root gives way like clay while it is pressed, the ones added later
    /// included. It only follows what happens: a control does its work exactly when it would without it. Nothing around
    /// a control moves, as only its scale changes. Make one for each root, after the game's own callbacks on that root,
    /// and none for a root inside another.
    /// </summary>
    public sealed partial class Presses : IDisposable
    {
        /// <summary>Makes any other element give way.</summary>
        public const string PressClass = "press";

        /// <summary>Leaves a control alone.</summary>
        public const string NoneClass = "press-none";

        /// <summary>The one child that gives way in place of the whole control.</summary>
        public const string FaceClass = "press-face";

        /// <summary>An area the game slides under the finger itself. A <see cref="ScrollView"/> needs none.</summary>
        public const string SlidesClass = "press-slides";

        /// <summary>On a control while it is pressed in, for a style sheet to colour.</summary>
        public const string PressedClass = "pressed";

        private readonly Dictionary<VisualElement, Press> presses = new();
        private readonly Dictionary<VisualElement, Landing> landings = new();
        private readonly List<Landing> landingNow = new();
        private readonly List<Press> moving = new();
        // Out of their shape when they left the panel. A style must not change while its screen detaches, so they are put
        // right by the next tick, which is the first one after the screen is back.
        private readonly List<Press> leftPresses = new();
        private readonly List<Landing> leftLandings = new();
        private readonly Finger[] fingers = new Finger[PointerId.maxPointers];
        private readonly VisualElement root;
        private readonly PressFeel feel;
        private readonly PressFeel off;
        private readonly Func<double> clock;
        private readonly Action<VisualElement, float> raiseMoved;
        private readonly IVisualElementScheduledItem timer;
        private VisualElement tree;
        private Press latest;
        private LockedTap lockedTap;
        private bool disposed;

        /// <param name="off">How a disabled control gives way; null leaves it as it is.</param>
        public Presses(VisualElement root, PressFeel feel, PressFeel off = null)
            : this(root, feel, off, () => Time.unscaledTimeAsDouble)
        {
        }

        internal Presses(VisualElement root, PressFeel feel, PressFeel off, Func<double> clock)
        {
            this.root = root;
            this.feel = feel ?? throw new ArgumentNullException(nameof(feel));
            this.off = off;
            this.clock = clock;
            raiseMoved = (element, level) => Moved?.Invoke(element, level);
            timer = root.schedule.Execute(Tick).Every(1);
            timer.Pause();
            root.RegisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationSubmitEvent>(Submit, TrickleDown.TrickleDown);
            root.RegisterCallback<AttachToPanelEvent>(Open);
            root.RegisterCallback<DetachFromPanelEvent>(Close);
            ListenTo(root.panel?.visualTree);
        }

        /// <summary>
        /// An enabled control was pressed, once for each press: the moment for a haptic. In a list it waits until the
        /// finger has rested or tapped, so sliding the list reports nothing.
        /// </summary>
        public event Action<VisualElement, PressSource> Pressed;

        /// <summary>
        /// A pointer completed a short tap on a disabled control. This is separate from activating the control
        /// and does not require a disabled press animation.
        /// </summary>
        public event Action<VisualElement, PressSource> Locked
        {
            add
            {
                if (!disposed && value != null)
                {
                    lockedTap ??= new LockedTap(root, feel, clock);
                    lockedTap.Report += value;
                }
            }
            remove
            {
                if (lockedTap != null)
                {
                    lockedTap.Report -= value;
                    if (lockedTap.Report == null)
                    {
                        lockedTap.Clear();
                        lockedTap = null;
                    }
                }
            }
        }

        /// <summary>
        /// How far in a control is, each frame it moves: 0 at rest, 1 all the way, a little more while held. For a game that
        /// colours by it. A control always ends at 0, one that was removed a frame later, and one whose screen left once that is
        /// back.
        /// </summary>
        public event Action<VisualElement, float> Moved;

        /// <summary>Whether any control or panel is out of its usual shape.</summary>
        public bool Moving => moving.Count > 0 || landingNow.Count > 0 || leftPresses.Count > 0 || leftLandings.Count > 0;

        /// <summary>
        /// Every control is back in its shape at once, and nothing gives way any more. Never call it from a
        /// <see cref="DetachFromPanelEvent"/> callback, as it changes styles and classes.
        /// </summary>
        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            LetGo();
            root.UnregisterCallback<PointerDownEvent>(Land, TrickleDown.TrickleDown);
            root.UnregisterCallback<NavigationSubmitEvent>(Submit, TrickleDown.TrickleDown);
            root.UnregisterCallback<AttachToPanelEvent>(Open);
            root.UnregisterCallback<DetachFromPanelEvent>(Close);
            ListenTo(null);
            foreach (var press in presses.Values)
            {
                Forget(press.Element);
                press.Close();
            }

            foreach (var (element, landing) in landings)
            {
                element.UnregisterCallback<DetachFromPanelEvent>(LeaveLanding);
                landing.Close();
            }

            presses.Clear();
            landings.Clear();
            Pressed = null;
            lockedTap = null;
            Moved = null;
        }

        /// <summary>The game refused the latest press. If its control is still on the way, it comes back quickly.</summary>
        public void Refuse()
        {
            latest?.Refuse();
        }

        /// <summary>The same for one control, where two fingers may press two.</summary>
        public void Refuse(VisualElement control)
        {
            if (presses.TryGetValue(control, out var press))
            {
                press.Refuse();
            }
        }

        /// <summary>
        /// A panel that has just unfolded gives way like clay: the edge it grew towards runs on a little, rounding out, and
        /// draws back slowly, once. Call it at that moment, with the sound and haptic of the game; it reports nothing and
        /// changes no input. Only the background colour, the lower edge and the rounding of the element are bent, and
        /// everything on it stays still.
        /// </summary>
        public void Land(VisualElement element, LandFeel how, Growth growth)
        {
            if (how == null)
            {
                throw new ArgumentNullException(nameof(how));
            }

            // A finger on it already does more.
            if (disposed || element.panel == null || presses.TryGetValue(element, out var press) && !press.Resting)
            {
                return;
            }

            PutRight();
            if (!landings.TryGetValue(element, out var landing))
            {
                landing = new Landing(element);
                landings.Add(element, landing);
                element.RegisterCallback<DetachFromPanelEvent>(LeaveLanding);
            }

            if (landing.Resting)
            {
                landingNow.Add(landing);
            }

            landing.Start(how, growth, clock());
            timer.Resume();
        }

        /// <summary>
        /// Every control is back in its shape at once, whatever fingers are on it. Never call it from a
        /// <see cref="DetachFromPanelEvent"/> callback, as it changes styles and classes.
        /// </summary>
        public void LetGo()
        {
            lockedTap?.Clear();
            Array.Clear(fingers, 0, fingers.Length);
            // One by one, as the game hears of each and may remove others.
            while (moving.Count > 0)
            {
                var press = moving[^1];
                moving.RemoveAt(moving.Count - 1);
                press.Finish();
            }

            while (landingNow.Count > 0)
            {
                var landing = landingNow[^1];
                landingNow.RemoveAt(landingNow.Count - 1);
                landing.Finish();
            }

            PutRight();
            latest = null;
            timer.Pause();
        }

        internal void Tick()
        {
            PutRight();
            // A disabled root hears no finger lift.
            if (!root.enabledInHierarchy)
            {
                for (var i = 0; i < fingers.Length; i++)
                {
                    Drop(i);
                }
            }

            var now = clock();
            lockedTap?.Check(now);
            for (var i = 0; i < fingers.Length; i++)
            {
                if (fingers[i].Press == null)
                {
                    continue;
                }

                // A moving list that a tap stops takes the finger before its card hears of it.
                if (CapturedElsewhere(root.panel, fingers[i].Press.Element, i))
                {
                    Drop(i);
                }
                else if (fingers[i].Waiting && now - fingers[i].Since >= feel.Rest)
                {
                    Report(i);
                }
            }

            // Backwards, as those at rest leave. The game hears of each and may remove any.
            for (var i = moving.Count - 1; i >= 0; i--)
            {
                if (i >= moving.Count)
                {
                    continue;
                }

                var press = moving[i];
                press.Tick(now);
                if (press.Resting)
                {
                    moving.Remove(press);
                }
            }

            for (var i = landingNow.Count - 1; i >= 0; i--)
            {
                landingNow[i].Tick(now);
                if (landingNow[i].Resting)
                {
                    landingNow.RemoveAt(i);
                }
            }

            if (!Moving && !AnyFinger() && lockedTap?.Control == null)
            {
                timer.Pause();
            }
        }

        // One by one, as the game hears of each and may remove others.
        private void PutRight()
        {
            while (leftPresses.Count > 0)
            {
                var press = leftPresses[^1];
                leftPresses.RemoveAt(leftPresses.Count - 1);
                press.Close();
            }

            while (leftLandings.Count > 0)
            {
                var landing = leftLandings[^1];
                leftLandings.RemoveAt(leftLandings.Count - 1);
                landing.Close();
            }
        }

        private static bool Slides(VisualElement element)
        {
            for (var area = element.hierarchy.parent; area != null; area = area.hierarchy.parent)
            {
                if (area.ClassListContains(SlidesClass) ||
                    area is ScrollView view && (view.verticalScroller.highValue > 0f || view.horizontalScroller.highValue > 0f))
                {
                    return true;
                }
            }

            return false;
        }

        // By its place in the layout: its shape while pressed is smaller.
        private static bool IsOver(VisualElement element, Vector2 position)
        {
            var parent = element.hierarchy.parent;
            return parent != null &&
                element.layout.Contains(parent.WorldToLocal(position) - (Vector2)element.resolvedStyle.translate);
        }

        private static PressSource SourceOf(IPointerEvent evt)
        {
            return evt.pointerType == UnityEngine.UIElements.PointerType.mouse ? PressSource.Mouse : PressSource.Touch;
        }

        private static bool Holds(VisualElement element, VisualElement other)
        {
            return other == element || element.Contains(other);
        }

        private static bool CapturedElsewhere(IPanel panel, VisualElement element, int pointer)
        {
            return panel?.GetCapturingElement(pointer) is VisualElement taker && !Holds(element, taker);
        }

        private static bool IsSlider(VisualElement element)
        {
            return element is Slider or SliderInt;
        }

        private VisualElement Find(VisualElement element)
        {
            for (; element != null; element = element.hierarchy.parent)
            {
                // A scroll bar is a slider too.
                if (element is Scroller || element.ClassListContains(NoneClass))
                {
                    return null;
                }

                if (element is Button || IsSlider(element) && element.hierarchy.parent is not Scroller ||
                    element.ClassListContains(PressClass))
                {
                    return element;
                }

                if (element == root)
                {
                    return null;
                }
            }

            return null;
        }

        private void Land(PointerDownEvent evt)
        {
            // The game's own callback on the root may have kept the finger for something else, such as a pinch.
            if (disposed || evt.isPropagationStopped || evt.button != 0)
            {
                return;
            }

            Drop(evt.pointerId);
            var element = Find(evt.target as VisualElement);
            var trackingLocked = lockedTap?.Begin(element, evt) == true;
            var press = element == null ? null : Down(element, evt.position);
            if (press == null)
            {
                if (trackingLocked)
                {
                    timer.Resume();
                }

                return;
            }

            fingers[evt.pointerId] = new Finger
            {
                Press = press, Start = evt.position, Position = evt.position, Since = clock(),
                Source = SourceOf(evt), Inside = true, Waiting = !trackingLocked,
                Slides = !IsSlider(element) && Slides(element)
            };
            press.Room = RoomOf(press);
            if (!fingers[evt.pointerId].Slides)
            {
                Report(evt.pointerId);
            }
        }

        private static bool Slid(Vector2 start, Vector2 position, float reach)
        {
            return (position - start).sqrMagnitude > reach * reach;
        }

        private void Follow(PointerMoveEvent evt)
        {
            ref var finger = ref fingers[evt.pointerId];
            if (finger.Press == null)
            {
                lockedTap?.Follow(evt);
                return;
            }

            // The extra move of LookAgain is not where the finger is. Unity delivers it only after the present event.
            if (finger.Extra == (Vector2)evt.position)
            {
                return;
            }

            finger.Extra = null;

            if (finger.Slides && Slid(finger.Start, evt.position, feel.SlideReach))
            {
                Drop(evt.pointerId);
                return;
            }

            // A slider follows the finger wherever it goes.
            var element = finger.Press.Element;
            var slider = IsSlider(element);
            var inside = slider || IsOver(element, evt.position);
            lockedTap?.Follow(evt, slider ? null : inside);
            finger.Position = evt.position;
            if (inside != finger.Inside)
            {
                // Off it lets go, and back on it is pressed again, as the control sees it.
                finger.Inside = inside;
                if (inside)
                {
                    Down(element, evt.position);
                }
                else
                {
                    finger.Press.Up();
                }
            }

            if (!inside)
            {
                return;
            }

            var press = finger.Press;
            press.Room = RoomOf(press);
            if (press.IsBelow(press.RoomAt(evt.position)))
            {
                press.Follow();
                LookAgain(evt);
            }
        }

        // Unity has just looked for what is under the finger, found nothing there, and for all but a mouse keeps to that until
        // it is on another point: lifted here, it would lose the click. One more move, a point lower, makes it look.
        private void LookAgain(PointerMoveEvent evt)
        {
            // A move made from PenData cannot say which pen it is, so it is always the first one's.
            var pen = evt.pointerType == UnityEngine.UIElements.PointerType.pen;
            if (evt.pointerType == UnityEngine.UIElements.PointerType.mouse || pen && evt.pointerId != PointerId.penPointerIdBase)
            {
                return;
            }

            var lower = (Vector2)evt.position + Vector2.up;
            using var again = pen
                ? PointerMoveEvent.GetPooled(new PenData { position = lower, penStatus = evt.penStatus, pressure = 1f })
                : PointerMoveEvent.GetPooled(new Touch
                {
                    fingerId = evt.pointerId - PointerId.touchPointerIdBase, phase = TouchPhase.Moved, position = lower,
                    pressure = 1f, maximumPossiblePressure = 1f
                });
            fingers[evt.pointerId].Extra = lower;
            tree.SendEvent(again);
        }

        // The finger nearest to its upper edge decides.
        private float RoomOf(Press press)
        {
            var room = float.PositiveInfinity;
            foreach (var finger in fingers)
            {
                if (finger.Press == press && finger.Inside)
                {
                    room = Mathf.Min(room, press.RoomAt(finger.Position));
                }
            }

            return room;
        }

        private void Lift(PointerUpEvent evt)
        {
            var lockedControl = lockedTap?.Release(evt);
            var finger = fingers[evt.pointerId];
            if (finger.Press != null)
            {
                if (finger.Inside && finger.Waiting)
                {
                    Report(evt.pointerId);
                }

                Drop(evt.pointerId);
            }

            if (lockedControl != null)
            {
                lockedTap?.Report?.Invoke(lockedControl, SourceOf(evt));
            }
        }

        private void Cancel(PointerCancelEvent evt)
        {
            Drop(evt.pointerId);
        }

        // A list that starts to slide takes the finger, and so may the game: the control loses it, or never had it.
        private void Lose(PointerCaptureOutEvent evt)
        {
            var element = fingers[evt.pointerId].Press?.Element ?? lockedTap?.ForPointer(evt.pointerId);
            if (element != null && evt.target is VisualElement loser && Holds(element, loser))
            {
                Drop(evt.pointerId);
            }
        }

        private void Yield(PointerCaptureEvent evt)
        {
            var element = fingers[evt.pointerId].Press?.Element ?? lockedTap?.ForPointer(evt.pointerId);
            if (element != null && evt.target is VisualElement taker && !Holds(element, taker))
            {
                Drop(evt.pointerId);
            }
        }

        private void Submit(NavigationSubmitEvent evt)
        {
            if (disposed || evt.isPropagationStopped)
            {
                return;
            }

            var element = Find(evt.target as VisualElement);
            var press = element == null || IsSlider(element) ? null : Down(element, null);
            if (press != null)
            {
                press.Up();
                if (element.enabledInHierarchy)
                {
                    Pressed?.Invoke(element, PressSource.Keys);
                }
            }
        }

        private Press Down(VisualElement element, Vector2? finger)
        {
            var how = element.enabledInHierarchy ? feel : off;
            if (how == null)
            {
                return null;
            }

            PutRight();
            if (!presses.TryGetValue(element, out var press))
            {
                press = new Press(element, raiseMoved);
                presses.Add(element, press);
                Listen(element);
            }

            if (press.Resting)
            {
                press.Use((IsSlider(element) ? element.Q("unity-dragger") : element.Q(className: FaceClass)) ?? element);
            }

            // One movement at a time, and a finger comes first.
            if (landings.TryGetValue(element, out var landing) && !landing.Resting)
            {
                landing.Finish();
                landingNow.Remove(landing);
            }

            if (press.Resting)
            {
                moving.Add(press);
            }

            // A slider brings its handle under the finger.
            press.Down(how, clock(), IsSlider(element) ? press.Face.worldBound.center : finger);
            latest = press;
            timer.Resume();
            return press;
        }

        // A control that holds the finger, as a button does, is the only one to hear what the finger does next.
        private void Listen(VisualElement element)
        {
            element.RegisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
            element.RegisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
            element.RegisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
            element.RegisterCallback<PointerCaptureOutEvent>(Lose, TrickleDown.TrickleDown);
            element.RegisterCallback<DetachFromPanelEvent>(Leave);
        }

        private void Forget(VisualElement element)
        {
            element.UnregisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
            element.UnregisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
            element.UnregisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
            element.UnregisterCallback<PointerCaptureOutEvent>(Lose, TrickleDown.TrickleDown);
            element.UnregisterCallback<DetachFromPanelEvent>(Leave);
        }

        private void Report(int pointer)
        {
            ref var finger = ref fingers[pointer];
            finger.Waiting = false;
            var element = finger.Press.Element;
            if (element.enabledInHierarchy)
            {
                Pressed?.Invoke(element, finger.Source);
            }
        }

        private void Drop(int pointer)
        {
            lockedTap?.Cancel(pointer);
            var finger = fingers[pointer];
            fingers[pointer] = default;
            if (finger.Press != null && finger.Inside)
            {
                finger.Press.Up();
            }
        }

        private bool AnyFinger()
        {
            foreach (var finger in fingers)
            {
                if (finger.Press != null)
                {
                    return true;
                }
            }

            return false;
        }

        private void Leave(DetachFromPanelEvent evt)
        {
            var element = (VisualElement)evt.currentTarget;
            Forget(element);
            if (!presses.Remove(element, out var press))
            {
                return;
            }

            for (var i = 0; i < fingers.Length; i++)
            {
                if (fingers[i].Press == press)
                {
                    fingers[i] = default;
                }
            }

            moving.Remove(press);
            latest = latest == press ? null : latest;
            if (press.Resting)
            {
                press.Close();
                return;
            }

            leftPresses.Add(press);
            ResumeIfHere();
        }

        private void LeaveLanding(DetachFromPanelEvent evt)
        {
            var element = (VisualElement)evt.currentTarget;
            element.UnregisterCallback<DetachFromPanelEvent>(LeaveLanding);
            if (!landings.Remove(element, out var landing))
            {
                return;
            }

            landingNow.Remove(landing);
            if (landing.Resting)
            {
                landing.Close();
                return;
            }

            leftLandings.Add(landing);
            ResumeIfHere();
        }

        private void ResumeIfHere()
        {
            if (tree != null)
            {
                timer.Resume();
            }
        }

        private void Open(AttachToPanelEvent evt)
        {
            ListenTo(evt.destinationPanel.visualTree);
            if (Moving)
            {
                timer.Resume();
            }
        }

        // Every control and panel leaves too, and hears of it itself.
        private void Close(DetachFromPanelEvent evt)
        {
            lockedTap?.Clear();
            Array.Clear(fingers, 0, fingers.Length);
            timer.Pause();
            ListenTo(null);
        }

        // A finger that nothing holds is heard on what lies under it, which may be nothing of this root.
        private void ListenTo(VisualElement next)
        {
            if (tree == next)
            {
                return;
            }

            if (tree != null)
            {
                tree.UnregisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
                tree.UnregisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
                tree.UnregisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
                tree.UnregisterCallback<PointerCaptureEvent>(Yield, TrickleDown.TrickleDown);
                tree.UnregisterCallback<PointerCaptureOutEvent>(Lose, TrickleDown.TrickleDown);
            }

            tree = next;
            if (tree != null)
            {
                tree.RegisterCallback<PointerMoveEvent>(Follow, TrickleDown.TrickleDown);
                tree.RegisterCallback<PointerUpEvent>(Lift, TrickleDown.TrickleDown);
                tree.RegisterCallback<PointerCancelEvent>(Cancel, TrickleDown.TrickleDown);
                tree.RegisterCallback<PointerCaptureEvent>(Yield, TrickleDown.TrickleDown);
                tree.RegisterCallback<PointerCaptureOutEvent>(Lose, TrickleDown.TrickleDown);
            }
        }

        private struct Finger
        {
            internal Press Press;
            internal Vector2 Start;
            internal Vector2 Position;
            internal double Since;
            internal PressSource Source;
            internal bool Inside;
            internal bool Slides;
            internal bool Waiting;
            internal Vector2? Extra;
        }
    }
}
