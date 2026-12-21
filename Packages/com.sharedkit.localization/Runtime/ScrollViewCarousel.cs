using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Localization
{
    /// <summary>
    /// Makes a vertical UI Toolkit <see cref="ScrollView"/> a carousel, as <see cref="CarouselSnap"/> does a uGUI
    /// list. Its entries sit in grid rows of as many columns as the widest entry fits. Once a drag or fling slows,
    /// the nearest row eases to the viewport's middle; a list let go against either end rests there. A wheel tick
    /// moves a row, and a focused entry's row eases to the middle. <see cref="Centre"/> opens it with an entry there.
    /// </summary>
    /// <remarks>
    /// The carousel owns the scroll's content: it groups the entries given to <see cref="SetEntries"/> into rows
    /// (<see cref="RowClass"/>) of equal cells (<see cref="CellClass"/>), stretching each entry across its cell. It
    /// puts the scroll in vertical mode, hides the scrollers, clamps touch scrolling, takes the wheel and coasts a
    /// fling itself, so the scroll's own inertia is off; <see cref="Dispose"/> gives every setting back. Create it
    /// with the view and dispose it with the view.
    /// </remarks>
    public sealed class ScrollViewCarousel : IDisposable
    {
        public const string RowClass = "carousel-row";
        public const string CellClass = "carousel-cell";

        // As ScrollRect: how quickly the speed measured over a drag follows the finger, per second.
        private const float VelocityFollow = 10f;

        // How close to an end, in panel units, counts as resting on it.
        private const float EndTolerance = 0.5f;

        // How far a finger travels before the scroll drags, as ScrollView's touch threshold.
        private const float DragThreshold = 10f;

        private readonly ScrollView scroll;
        private readonly float settleSpeed;
        private readonly float settleSeconds;
        private readonly float decelerationRate;
        private readonly ScrollViewMode scrollMode;
        private readonly ScrollView.TouchScrollBehavior touchScrollBehavior;
        private readonly float scrollDeceleration;
        private readonly ScrollerVisibility verticalScroller;
        private readonly ScrollerVisibility horizontalScroller;
        private readonly CarouselMotion motion = new();
        private readonly List<VisualElement> entries = new();
        private readonly List<VisualElement> rows = new();
        private readonly List<float> rowCentres = new();
        private readonly IVisualElementScheduledItem ticker;
        private readonly EventCallback<PointerUpEvent> onPointerUp;
        private readonly EventCallback<PointerCancelEvent> onPointerCancel;
        private readonly EventCallback<PointerMoveEvent> onPointerMove;
        private readonly EventCallback<PointerUpEvent> shieldUp;
        private readonly EventCallback<PointerCancelEvent> shieldCancel;

        private VisualElement root;
        private VisualElement captor;
        private int columns = 1;
        private int mostColumns = int.MaxValue;
        private float entryWidth;
        private float widest = -1f;
        private int pendingCentre = -1;
        private int anchorEntry = -1;
        private float wheelTarget = float.NaN;
        private int pointerId = PointerId.invalidPointerId;
        private Vector2 pressAt;
        private float pressOffset;
        private bool fingerDrags;
        private bool following;
        private bool nativeDragLost;
        private bool laidOut;
        private bool held;
        private bool moved;
        private bool disposed;
        private float velocity;
        private float lastOffset;
        private double lastTime;

        /// <param name="scroll">The list; the carousel puts it in vertical mode.</param>
        /// <param name="settleSpeed">Below this speed, in panel units a second, a list let go of eases to its row.</param>
        /// <param name="settleSeconds">How long a row takes to ease to the middle, in unscaled seconds.</param>
        /// <param name="decelerationRate">The share of a fling's speed kept after a second, as ScrollRect's.</param>
        public ScrollViewCarousel(ScrollView scroll, float settleSpeed = 120f, float settleSeconds = 0.2f,
            float decelerationRate = 0.135f)
        {
            this.scroll = scroll ?? throw new ArgumentNullException(nameof(scroll));
            this.settleSpeed = settleSpeed;
            this.settleSeconds = settleSeconds;
            this.decelerationRate = decelerationRate;
            scrollMode = scroll.mode;
            touchScrollBehavior = scroll.touchScrollBehavior;
            scrollDeceleration = scroll.scrollDecelerationRate;
            verticalScroller = scroll.verticalScrollerVisibility;
            horizontalScroller = scroll.horizontalScrollerVisibility;
            scroll.mode = ScrollViewMode.Vertical;
            scroll.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
            scroll.scrollDecelerationRate = 0f;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            onPointerUp = OnPointerUp;
            onPointerCancel = OnPointerCancel;
            onPointerMove = OnPointerMove;
            shieldUp = Shield;
            shieldCancel = Shield;
            scroll.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            scroll.RegisterCallback(onPointerMove, TrickleDown.TrickleDown);
            scroll.RegisterCallback(shieldUp, TrickleDown.TrickleDown);
            scroll.RegisterCallback(shieldCancel, TrickleDown.TrickleDown);
            scroll.RegisterCallback<WheelEvent>(OnWheel, TrickleDown.TrickleDown);
            scroll.RegisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
            scroll.RegisterCallback<AttachToPanelEvent>(OnAttach);
            scroll.RegisterCallback<DetachFromPanelEvent>(OnDetach);
            // A button's capture bubbles here; the scroll's own drag captures here.
            scroll.contentContainer.RegisterCallback<PointerCaptureEvent>(OnCapture);
            // After the scroll's own handlers, which update its scrollable range first.
            scroll.contentViewport.RegisterCallback<GeometryChangedEvent>(OnViewportGeometry);
            scroll.contentContainer.RegisterCallback<GeometryChangedEvent>(OnContentGeometry);
            ticker = scroll.schedule.Execute(Tick).Every(1);
            ticker.Pause();
            if (scroll.panel != null)
            {
                Listen(scroll.panel.visualTree);
            }
        }

        /// <summary>How many entries share a row now.</summary>
        public int Columns => columns;

        /// <summary>How many rows the entries make.</summary>
        public int RowCount => rows.Count;

        /// <summary>The entries, in order, as given to <see cref="SetEntries"/>.</summary>
        public IReadOnlyList<VisualElement> Entries => entries;

        /// <summary>The most entries a row may hold, however wide the list. No limit by default.</summary>
        public int MostColumns
        {
            get => mostColumns;
            set
            {
                mostColumns = Mathf.Max(1, value);
                Refit();
            }
        }

        /// <summary>
        /// The width a column needs, margins included. Zero or less measures the widest entry: a text element's
        /// text, padding, border and margins, or any entry's min-width and margins if wider. An entry built of
        /// several elements isn't measured by its text: give it a min-width, or set this.
        /// </summary>
        public float EntryWidth
        {
            get => entryWidth;
            set
            {
                entryWidth = value;
                Refit();
            }
        }

        internal bool Moving => held || motion.Released || motion.Settling;

        private float Offset => scroll.scrollOffset.y;

        private float ViewportHeight => scroll.contentViewport.layout.height;

        private float MaxOffset => Mathf.Max(0f, scroll.contentContainer.layout.height - ViewportHeight);

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            Halt();
            Unlisten();
            scroll.UnregisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            scroll.UnregisterCallback(onPointerMove, TrickleDown.TrickleDown);
            scroll.UnregisterCallback(shieldUp, TrickleDown.TrickleDown);
            scroll.UnregisterCallback(shieldCancel, TrickleDown.TrickleDown);
            scroll.UnregisterCallback<WheelEvent>(OnWheel, TrickleDown.TrickleDown);
            scroll.UnregisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
            scroll.UnregisterCallback<AttachToPanelEvent>(OnAttach);
            scroll.UnregisterCallback<DetachFromPanelEvent>(OnDetach);
            scroll.contentContainer.UnregisterCallback<PointerCaptureEvent>(OnCapture);
            scroll.contentViewport.UnregisterCallback<GeometryChangedEvent>(OnViewportGeometry);
            scroll.contentContainer.UnregisterCallback<GeometryChangedEvent>(OnContentGeometry);
            foreach (var row in rows)
            {
                row.UnregisterCallback<GeometryChangedEvent>(OnRowGeometry);
            }

            scroll.mode = scrollMode;
            scroll.touchScrollBehavior = touchScrollBehavior;
            scroll.scrollDecelerationRate = scrollDeceleration;
            scroll.verticalScrollerVisibility = verticalScroller;
            scroll.horizontalScrollerVisibility = horizontalScroller;
        }

        /// <summary>Replaces the scroll's content with these entries, in rows.</summary>
        public void SetEntries(IEnumerable<VisualElement> list)
        {
            Halt();
            pendingCentre = -1;
            anchorEntry = -1;
            widest = -1f;
            entries.Clear();
            entries.AddRange(list);
            Build();
        }

        /// <summary>
        /// Puts the entry's row across the middle at once, as the list opens with the chosen entry there; if the
        /// list isn't laid out yet, as soon as it is. The entry stays across the middle as the rows regroup, until
        /// the list is moved.
        /// </summary>
        public void Centre(int entry)
        {
            Halt();
            if (entries.Count == 0)
            {
                return;
            }

            pendingCentre = anchorEntry = Mathf.Clamp(entry, 0, entries.Count - 1);
            ApplyPending();
        }

        /// <summary>The row an entry sits in.</summary>
        public int RowOf(int entry)
        {
            return entry / columns;
        }

        /// <summary>Measures the entries again, as after their text or font changes, and regroups the rows to fit.</summary>
        public void Relayout()
        {
            widest = -1f;
            Refit();
        }

        private void OnAttach(AttachToPanelEvent evt)
        {
            Listen(evt.destinationPanel.visualTree);
        }

        private void OnDetach(DetachFromPanelEvent evt)
        {
            Unlisten();
            Halt();
        }

        private void OnPointerDown(PointerDownEvent evt)
        {
            if (held && evt.pointerId != pointerId)
            {
                // One finger drives the list: another neither presses an entry nor disturbs the scroll's drag.
                evt.StopImmediatePropagation();
                return;
            }

            if (!evt.isPrimary)
            {
                return;
            }

            Halt();
            pendingCentre = -1;
            held = true;
            moved = false;
            pointerId = evt.pointerId;
            pressAt = evt.position;
            pressOffset = Offset;
            fingerDrags = evt.pointerType == UnityEngine.UIElements.PointerType.touch ||
                          evt.pointerType == UnityEngine.UIElements.PointerType.pen;
            following = false;
            nativeDragLost = false;
            lastOffset = Offset;
            lastTime = Time.unscaledTimeAsDouble;
            ticker.Resume();
        }

        // A captured pointer's lift goes only to the element holding it, not through the panel's root. Listen as it
        // trickles down there: the scroll stops its own drag's lift from going on.
        private void OnCapture(PointerCaptureEvent evt)
        {
            if (!held || evt.pointerId != pointerId)
            {
                return;
            }

            DropCaptor();
            captor = evt.target as VisualElement;
            // A scroll inside an entry that takes the finger drags itself, not the list.
            fingerDrags &= captor?.GetFirstAncestorOfType<ScrollView>() == scroll;
            captor?.RegisterCallback(onPointerMove, TrickleDown.TrickleDown);
            captor?.RegisterCallback(onPointerUp, TrickleDown.TrickleDown);
            captor?.RegisterCallback(onPointerCancel, TrickleDown.TrickleDown);
        }

        // The scroll drags itself after a finger, taking it from the entry pressed, but stops for good when any other
        // finger lifts. Only then does the carousel follow the driving finger itself, as the scroll does (vertical
        // travel past the same 10-unit threshold, from where it pressed), taking the finger from the entry if the
        // scroll hadn't yet. Touch and pen on a screen-space panel; a mouse drags no scroll.
        private void OnPointerMove(PointerMoveEvent evt)
        {
            if (!held)
            {
                return;
            }

            if (evt.pointerId != pointerId)
            {
                evt.StopImmediatePropagation();
                return;
            }

            var travel = evt.position.y - pressAt.y;
            if (!nativeDragLost || !fingerDrags || !following && travel * travel < DragThreshold * DragThreshold)
            {
                return;
            }

            if (!following)
            {
                following = true;
                if (!scroll.contentContainer.HasPointerCapture(pointerId))
                {
                    // So the entry pressed doesn't click as the finger lifts over it.
                    scroll.contentContainer.CapturePointer(pointerId);
                }
            }

            SetOffset(pressOffset - travel);
        }

        // Another finger's lifts in the list go no further while one finger drives it.
        private void Shield<T>(T evt) where T : PointerEventBase<T>, new()
        {
            if (held && evt.pointerId != pointerId)
            {
                evt.StopImmediatePropagation();
            }
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (!held)
            {
                return;
            }

            if (evt.pointerId == pointerId)
            {
                LetGo();
                return;
            }

            // The scroll ends its own drag on any finger's lift it sees at the panel's root, as this one.
            nativeDragLost = true;
        }

        private void OnPointerCancel(PointerCancelEvent evt)
        {
            if (held && evt.pointerId == pointerId)
            {
                LetGo();
            }
        }

        // A wheel tick moves the list to its next resting offset, from where it is or from where an earlier tick is
        // easing it. A wheel the list can't follow is left to the scrolls around it, and one over a scroll inside an
        // entry that can still move that way, to that scroll.
        private void OnWheel(WheelEvent evt)
        {
            var delta = evt.delta;
            if (held || !laidOut || rows.Count == 0 || evt.ctrlKey || evt.commandKey ||
                Mathf.Abs(delta.y) <= Mathf.Abs(delta.x) || InnerScrollTakes(evt.target as VisualElement, delta.y))
            {
                return;
            }

            var direction = Math.Sign(delta.y);
            var easing = !float.IsNaN(wheelTarget) && motion.Settling;
            var from = easing ? wheelTarget : Offset;
            var perTick = WheelEvent.scrollDeltaPerTick > 0f ? WheelEvent.scrollDeltaPerTick : 1f;
            var to = from;
            for (var tick = Mathf.Max(1, Mathf.RoundToInt(Mathf.Abs(delta.y) / perTick)); tick > 0; tick--)
            {
                var next = NextStop(to, direction);
                if (next == to)
                {
                    break;
                }

                to = next;
            }

            if (Mathf.Abs(to - from) < EndTolerance && !easing)
            {
                return;
            }

            evt.StopImmediatePropagation();
            StopMotion();
            pendingCentre = -1;
            anchorEntry = -1;
            wheelTarget = to;
            SettleToOffset(to);
        }

        private void OnFocusIn(FocusInEvent evt)
        {
            var entry = EntryOf(evt.target as VisualElement);
            if (held || entry < 0)
            {
                return;
            }

            anchorEntry = entry;
            if (!laidOut)
            {
                pendingCentre = entry;
                return;
            }

            Halt();
            SettleTo(RowOf(entry));
        }

        private void OnViewportGeometry(GeometryChangedEvent evt)
        {
            if (evt.oldRect.size == evt.newRect.size)
            {
                return;
            }

            // Keep the chosen entry, or the row across the middle, there as the viewport turns or opens; a settle
            // on its way to the old layout's offset would miss.
            if (!held)
            {
                if (laidOut && pendingCentre < 0 && evt.oldRect.height > 0f)
                {
                    pendingCentre = KeptEntry(evt.oldRect.height);
                }

                StopMotion();
            }

            if (!Mathf.Approximately(evt.oldRect.width, evt.newRect.width) && Regroup())
            {
                return;
            }

            ApplyPending();
        }

        private void OnContentGeometry(GeometryChangedEvent evt)
        {
            ApplyPending();
        }

        private void OnRowGeometry(GeometryChangedEvent evt)
        {
            if (!laidOut)
            {
                laidOut = true;
                if (Regroup())
                {
                    return;
                }
            }

            ApplyPending();
        }

        private void SetOffset(float offset)
        {
            scroll.scrollOffset = new Vector2(scroll.scrollOffset.x, offset);
        }

        private void Listen(VisualElement panelRoot)
        {
            Unlisten();
            root = panelRoot;
            // On the panel's root, as a finger nothing captured may lift outside the list.
            root.RegisterCallback(onPointerUp, TrickleDown.TrickleDown);
            root.RegisterCallback(onPointerCancel, TrickleDown.TrickleDown);
        }

        private void Unlisten()
        {
            if (root == null)
            {
                return;
            }

            root.UnregisterCallback(onPointerUp, TrickleDown.TrickleDown);
            root.UnregisterCallback(onPointerCancel, TrickleDown.TrickleDown);
            root = null;
        }

        private void DropCaptor()
        {
            if (captor == null)
            {
                return;
            }

            captor.UnregisterCallback(onPointerMove, TrickleDown.TrickleDown);
            captor.UnregisterCallback(onPointerUp, TrickleDown.TrickleDown);
            captor.UnregisterCallback(onPointerCancel, TrickleDown.TrickleDown);
            captor = null;
        }

        // Stops the list moving on its own, leaving any finger on it.
        private void StopMotion()
        {
            velocity = 0f;
            wheelTarget = float.NaN;
            motion.Stop();
            if (!held)
            {
                ticker.Pause();
            }
        }

        // Stops the list moving, and stops following a finger.
        private void Halt()
        {
            held = false;
            pointerId = PointerId.invalidPointerId;
            DropCaptor();
            StopMotion();
        }

        private void LetGo()
        {
            Sample();
            held = false;
            pointerId = PointerId.invalidPointerId;
            DropCaptor();
            if (!moved)
            {
                // A tap: the list stays where it is.
                Halt();
                return;
            }

            anchorEntry = -1;
            motion.Release();
        }

        private void Tick()
        {
            if (held)
            {
                Sample();
                return;
            }

            var now = Time.unscaledTimeAsDouble;
            var seconds = (float)(now - lastTime);
            lastTime = now;
            if (motion.Settling)
            {
                SetOffset(motion.Advance(seconds));
                if (!motion.Settling)
                {
                    StopMotion();
                }

                return;
            }

            Coast(seconds);
            if (!motion.Slowed(velocity, settleSpeed))
            {
                if (!motion.Released)
                {
                    StopMotion();
                }

                return;
            }

            if (AtAnEnd())
            {
                // Let go against an end: it rests there, showing the first or last row whole.
                StopMotion();
                return;
            }

            SettleTo(NearestRow());
        }

        // The scroll follows the finger itself; note whether and how fast it moved, for the fling.
        private void Sample()
        {
            var now = Time.unscaledTimeAsDouble;
            var seconds = (float)(now - lastTime);
            var offset = Offset;
            moved |= !Mathf.Approximately(offset, lastOffset);
            if (seconds > 0f)
            {
                velocity = Mathf.Lerp(velocity, (offset - lastOffset) / seconds, seconds * VelocityFollow);
                lastTime = now;
            }

            lastOffset = offset;
        }

        private void Coast(float seconds)
        {
            if (velocity == 0f || seconds <= 0f)
            {
                return;
            }

            velocity = CarouselMath.Coast(velocity, decelerationRate, seconds);
            var before = Offset;
            SetOffset(before + velocity * seconds);
            if (Mathf.Approximately(Offset, before))
            {
                // Against an end.
                velocity = 0f;
            }
        }

        private void SettleTo(int row)
        {
            if (row < 0 || !laidOut)
            {
                Halt();
                return;
            }

            SettleToOffset(OffsetForRow(row));
        }

        // Eases to the offset, or stays when it is there already.
        private void SettleToOffset(float target)
        {
            if (Mathf.Abs(target - Offset) < EndTolerance)
            {
                SetOffset(target);
                StopMotion();
                return;
            }

            motion.Begin(Offset, target, settleSeconds);
            lastTime = Time.unscaledTimeAsDouble;
            ticker.Resume();
        }

        private void ApplyPending()
        {
            if (pendingCentre < 0 || !laidOut || rows.Count == 0 || !(ViewportHeight > 0f))
            {
                return;
            }

            var wanted = OffsetForRow(RowOf(pendingCentre));
            SetOffset(wanted);
            lastOffset = Offset;
            // The scroll clamps to its range, which it updates after a layout; try again on the next if short.
            if (Mathf.Abs(Offset - wanted) < 0.5f)
            {
                pendingCentre = -1;
            }
        }

        private void Refit()
        {
            if (!Regroup())
            {
                ApplyPending();
            }
        }

        private bool Regroup()
        {
            var next = MeasureColumns();
            if (next == columns)
            {
                return false;
            }

            if (pendingCentre < 0 && laidOut && ViewportHeight > 0f)
            {
                pendingCentre = KeptEntry(ViewportHeight);
            }

            StopMotion();
            columns = next;
            Build();
            return true;
        }

        private void Build()
        {
            laidOut = false;
            foreach (var row in rows)
            {
                row.UnregisterCallback<GeometryChangedEvent>(OnRowGeometry);
            }

            rows.Clear();
            scroll.contentContainer.Clear();
            for (var first = 0; first < entries.Count; first += columns)
            {
                var row = new VisualElement();
                row.AddToClassList(RowClass);
                row.style.flexDirection = FlexDirection.Row;
                row.style.flexShrink = 0f;
                for (var column = 0; column < columns; column++)
                {
                    row.Add(Cell(first + column < entries.Count ? entries[first + column] : null));
                }

                row.RegisterCallback<GeometryChangedEvent>(OnRowGeometry);
                rows.Add(row);
                scroll.contentContainer.Add(row);
            }
        }

        // An equal share of the row; an empty one keeps the last row's entries as wide as the others.
        private static VisualElement Cell(VisualElement entry)
        {
            var cell = new VisualElement { pickingMode = PickingMode.Ignore };
            cell.AddToClassList(CellClass);
            cell.style.flexGrow = 1f;
            cell.style.flexShrink = 1f;
            cell.style.flexBasis = 0f;
            if (entry != null)
            {
                cell.Add(entry);
            }

            return cell;
        }

        private int MeasureColumns()
        {
            var viewport = scroll.contentViewport.contentRect.width;
            if (scroll.panel == null || entries.Count == 0 || !(viewport > 0f))
            {
                return columns;
            }

            var width = entryWidth > 0f ? entryWidth : Widest();
            if (!(width > 0f))
            {
                return columns;
            }

            var content = scroll.contentContainer.resolvedStyle;
            var available = viewport - content.marginLeft - content.marginRight - content.paddingLeft -
                            content.paddingRight - content.borderLeftWidth - content.borderRightWidth;
            return CarouselMath.Columns(available, width, mostColumns);
        }

        // Measured once all the entries are on the panel, and kept until they or their text change.
        private float Widest()
        {
            if (widest > 0f)
            {
                return widest;
            }

            var measured = 0f;
            var all = true;
            foreach (var entry in entries)
            {
                if (entry.panel == null)
                {
                    all = false;
                    continue;
                }

                measured = Mathf.Max(measured, OuterWidth(entry));
            }

            if (all)
            {
                widest = measured;
            }

            return measured;
        }

        private static float OuterWidth(VisualElement entry)
        {
            var style = entry.resolvedStyle;
            var text = entry is TextElement label && !string.IsNullOrEmpty(label.text)
                ? label.MeasureTextSize(label.text, 0f, VisualElement.MeasureMode.Undefined, 0f,
                    VisualElement.MeasureMode.Undefined).x
                : 0f;
            var own = text + style.paddingLeft + style.paddingRight + style.borderLeftWidth + style.borderRightWidth;
            return Mathf.Max(own, style.minWidth.value) + style.marginLeft + style.marginRight;
        }

        private int EntryOf(VisualElement element)
        {
            while (element != null && element != scroll)
            {
                var index = entries.IndexOf(element);
                if (index >= 0)
                {
                    return index;
                }

                element = element.parent;
            }

            return -1;
        }

        // The entry to keep across the middle through a change of layout: the one centred or focused, else the
        // first of the row nearest the middle of a viewport this tall.
        private int KeptEntry(float viewportHeight)
        {
            if (anchorEntry >= 0)
            {
                return anchorEntry;
            }

            var row = CarouselMath.Nearest(RowCentres(), Offset + viewportHeight * 0.5f);
            return row < 0 ? -1 : Mathf.Min(row * columns, entries.Count - 1);
        }

        // The nearest offset a row rests the list at past this one in the direction, or this one if none is. Rows
        // near an end share the end's offset, so a step goes past all of them.
        private float NextStop(float from, int direction)
        {
            var next = from;
            for (var row = 0; row < rows.Count; row++)
            {
                var stop = OffsetForRow(row);
                var beyond = (stop - from) * direction > EndTolerance;
                if (beyond && (next == from || (stop - next) * direction < 0f))
                {
                    next = stop;
                }
            }

            return next;
        }

        // Whether a scroll inside an entry under the wheel can still move its way, or keeps every wheel to itself.
        private bool InnerScrollTakes(VisualElement element, float deltaY)
        {
            for (; element != null && element != scroll; element = element.parent)
            {
                if (element is not ScrollView inner || inner.mode == ScrollViewMode.Horizontal)
                {
                    continue;
                }

                // The range is negative when the inner scroll's content fits it.
                var bar = inner.verticalScroller;
                var room = bar.highValue - bar.lowValue > EndTolerance && (deltaY > 0f
                    ? inner.scrollOffset.y < bar.highValue - EndTolerance
                    : inner.scrollOffset.y > bar.lowValue + EndTolerance);
                if (room || inner.nestedInteractionKind == ScrollView.NestedInteractionKind.StopScrolling)
                {
                    return true;
                }
            }

            return false;
        }

        private int NearestRow()
        {
            return CarouselMath.Nearest(RowCentres(), Offset + ViewportHeight * 0.5f);
        }

        private bool AtAnEnd()
        {
            return Offset <= EndTolerance || Offset >= MaxOffset - EndTolerance;
        }

        private float OffsetForRow(int row)
        {
            return CarouselMath.OffsetFor(RowCentre(rows[Mathf.Clamp(row, 0, rows.Count - 1)]), ViewportHeight,
                scroll.contentContainer.layout.height);
        }

        private static float RowCentre(VisualElement row)
        {
            return row.layout.y + row.layout.height * 0.5f;
        }

        // Each row's centre, down from the content's top.
        private List<float> RowCentres()
        {
            rowCentres.Clear();
            foreach (var row in rows)
            {
                rowCentres.Add(RowCentre(row));
            }

            return rowCentres;
        }
    }
}
