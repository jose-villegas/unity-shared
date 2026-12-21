using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Localization
{
    /// <summary>
    /// Makes a vertical UI Toolkit <see cref="ScrollView"/> a carousel, as <see cref="CarouselSnap"/> does a uGUI
    /// list. Its entries sit in grid rows of as many columns as the widest entry fits. Once a drag or fling slows,
    /// the nearest row eases to the viewport's middle, or a row near either end rests the list on that end. A wheel
    /// tick moves a row, and a focused entry's row eases to the middle. <see cref="Centre"/> opens it with an entry
    /// there.
    /// </summary>
    /// <remarks>
    /// The carousel owns the scroll's content: it groups the entries given to <see cref="SetEntries"/> into rows
    /// (<see cref="RowClass"/>) of equal cells (<see cref="CellClass"/>), stretching each entry across its cell. It
    /// hides the scrollers, clamps touch scrolling and coasts a fling itself, so the scroll's own inertia is off until
    /// <see cref="Dispose"/>. Create it with the view and dispose it with the view.
    /// </remarks>
    public sealed class ScrollViewCarousel : IDisposable
    {
        public const string RowClass = "carousel-row";
        public const string CellClass = "carousel-cell";

        // As ScrollRect: how quickly the speed measured over a drag follows the finger, per second.
        private const float VelocityFollow = 10f;

        private readonly ScrollView scroll;
        private readonly float settleSpeed;
        private readonly float settleSeconds;
        private readonly float decelerationRate;
        private readonly float scrollDeceleration;
        private readonly ScrollerVisibility verticalScroller;
        private readonly ScrollerVisibility horizontalScroller;
        private readonly CarouselMotion motion = new();
        private readonly List<VisualElement> entries = new();
        private readonly List<VisualElement> rows = new();
        private readonly List<float> rowCentres = new();
        private readonly IVisualElementScheduledItem ticker;

        private VisualElement root;
        private int columns = 1;
        private int mostColumns = int.MaxValue;
        private float entryWidth;
        private int pendingCentre = -1;
        private bool laidOut;
        private bool held;
        private bool moved;
        private float velocity;
        private float lastOffset;
        private double lastTime;
        private int wheelDirection;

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
            scrollDeceleration = scroll.scrollDecelerationRate;
            verticalScroller = scroll.verticalScrollerVisibility;
            horizontalScroller = scroll.horizontalScrollerVisibility;
            scroll.mode = ScrollViewMode.Vertical;
            scroll.touchScrollBehavior = ScrollView.TouchScrollBehavior.Clamped;
            scroll.scrollDecelerationRate = 0f;
            scroll.verticalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.horizontalScrollerVisibility = ScrollerVisibility.Hidden;
            scroll.RegisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            scroll.RegisterCallback<WheelEvent>(OnWheel, TrickleDown.TrickleDown);
            scroll.RegisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
            scroll.RegisterCallback<AttachToPanelEvent>(OnAttach);
            scroll.RegisterCallback<DetachFromPanelEvent>(OnDetach);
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
                Relayout();
            }
        }

        /// <summary>
        /// The width a column needs, margins included. Zero or less measures the widest entry: its text, padding,
        /// border and margins, or its min-width if that is wider.
        /// </summary>
        public float EntryWidth
        {
            get => entryWidth;
            set
            {
                entryWidth = value;
                Relayout();
            }
        }

        internal bool Moving => held || motion.Released || motion.Settling;

        private float Offset => scroll.scrollOffset.y;

        private float ViewportHeight => scroll.contentViewport.layout.height;

        public void Dispose()
        {
            ticker.Pause();
            Unlisten();
            scroll.UnregisterCallback<PointerDownEvent>(OnPointerDown, TrickleDown.TrickleDown);
            scroll.UnregisterCallback<WheelEvent>(OnWheel, TrickleDown.TrickleDown);
            scroll.UnregisterCallback<FocusInEvent>(OnFocusIn, TrickleDown.TrickleDown);
            scroll.UnregisterCallback<AttachToPanelEvent>(OnAttach);
            scroll.UnregisterCallback<DetachFromPanelEvent>(OnDetach);
            scroll.contentViewport.UnregisterCallback<GeometryChangedEvent>(OnViewportGeometry);
            scroll.contentContainer.UnregisterCallback<GeometryChangedEvent>(OnContentGeometry);
            foreach (var row in rows)
            {
                row.UnregisterCallback<GeometryChangedEvent>(OnRowGeometry);
            }

            scroll.scrollDecelerationRate = scrollDeceleration;
            scroll.verticalScrollerVisibility = verticalScroller;
            scroll.horizontalScrollerVisibility = horizontalScroller;
        }

        /// <summary>Replaces the scroll's content with these entries, in rows.</summary>
        public void SetEntries(IEnumerable<VisualElement> list)
        {
            Halt();
            pendingCentre = -1;
            entries.Clear();
            entries.AddRange(list);
            Build();
        }

        /// <summary>
        /// Puts the entry's row across the middle at once, as the list opens with the chosen entry there; if the
        /// list isn't laid out yet, as soon as it is.
        /// </summary>
        public void Centre(int entry)
        {
            Halt();
            if (entries.Count == 0)
            {
                return;
            }

            pendingCentre = Mathf.Clamp(entry, 0, entries.Count - 1);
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
            if (Regroup())
            {
                return;
            }

            ApplyPending();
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
            if (!evt.isPrimary)
            {
                return;
            }

            Halt();
            pendingCentre = -1;
            held = true;
            moved = false;
            lastOffset = Offset;
            lastTime = Time.unscaledTimeAsDouble;
            ticker.Resume();
        }

        private void OnPointerUp(PointerUpEvent evt)
        {
            if (evt.isPrimary)
            {
                LetGo();
            }
        }

        private void OnPointerCancel(PointerCancelEvent evt)
        {
            LetGo();
        }

        private void OnWheel(WheelEvent evt)
        {
            if (held)
            {
                return;
            }

            // The scroll moves by the wheel after this; the list then settles a row on in the wheel's direction.
            Halt();
            pendingCentre = -1;
            wheelDirection = Math.Sign(evt.delta.y);
            motion.Release();
            lastTime = Time.unscaledTimeAsDouble;
            ticker.Resume();
        }

        private void OnFocusIn(FocusInEvent evt)
        {
            var entry = EntryOf(evt.target as VisualElement);
            if (held || entry < 0)
            {
                return;
            }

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

            // Keep the entry across the middle there as the viewport turns or opens.
            if (pendingCentre < 0 && laidOut && !held && evt.oldRect.height > 0f)
            {
                pendingCentre = MiddleEntry(evt.oldRect.height);
            }

            Relayout();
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
            // On the panel's root, as a finger may lift outside the list.
            root.RegisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
            root.RegisterCallback<PointerCancelEvent>(OnPointerCancel, TrickleDown.TrickleDown);
        }

        private void Unlisten()
        {
            if (root == null)
            {
                return;
            }

            root.UnregisterCallback<PointerUpEvent>(OnPointerUp, TrickleDown.TrickleDown);
            root.UnregisterCallback<PointerCancelEvent>(OnPointerCancel, TrickleDown.TrickleDown);
            root = null;
        }

        private void Halt()
        {
            held = false;
            velocity = 0f;
            wheelDirection = 0;
            motion.Stop();
            ticker.Pause();
        }

        private void LetGo()
        {
            if (!held)
            {
                return;
            }

            held = false;
            if (!moved)
            {
                // A tap: the list stays where it is.
                Halt();
                return;
            }

            motion.Release();
        }

        private void Tick()
        {
            var now = Time.unscaledTimeAsDouble;
            var seconds = (float)(now - lastTime);
            lastTime = now;
            if (held)
            {
                Follow(seconds);
                return;
            }

            if (motion.Settling)
            {
                SetOffset(motion.Advance(seconds));
                if (!motion.Settling)
                {
                    ticker.Pause();
                }

                return;
            }

            Coast(seconds);
            if (motion.Slowed(velocity, settleSpeed))
            {
                velocity = 0f;
                SettleTo(NearestRow(wheelDirection));
                wheelDirection = 0;
            }
            else if (!motion.Released)
            {
                ticker.Pause();
            }
        }

        // The scroll follows the finger itself; measure how fast, for the fling.
        private void Follow(float seconds)
        {
            if (seconds <= 0f)
            {
                return;
            }

            var offset = Offset;
            moved |= !Mathf.Approximately(offset, lastOffset);
            velocity = Mathf.Lerp(velocity, (offset - lastOffset) / seconds, seconds * VelocityFollow);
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

            motion.Begin(Offset, OffsetForRow(row), settleSeconds);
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

        private bool Regroup()
        {
            var next = MeasureColumns();
            if (next == columns)
            {
                return false;
            }

            if (pendingCentre < 0 && laidOut && ViewportHeight > 0f)
            {
                pendingCentre = MiddleEntry(ViewportHeight);
            }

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

            var widest = entryWidth > 0f ? entryWidth : Widest();
            if (!(widest > 0f))
            {
                return columns;
            }

            var content = scroll.contentContainer.resolvedStyle;
            var available = viewport - content.marginLeft - content.marginRight - content.paddingLeft -
                            content.paddingRight - content.borderLeftWidth - content.borderRightWidth;
            return CarouselMath.Columns(available, widest, mostColumns);
        }

        private float Widest()
        {
            var widest = 0f;
            foreach (var entry in entries)
            {
                if (entry.panel != null)
                {
                    widest = Mathf.Max(widest, OuterWidth(entry));
                }
            }

            return widest;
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

        // The first entry of the row nearest the middle of a viewport this tall at the current offset.
        private int MiddleEntry(float viewportHeight)
        {
            var row = CarouselMath.Nearest(RowCentres(), Offset + viewportHeight * 0.5f);
            return row < 0 ? -1 : Mathf.Min(row * columns, entries.Count - 1);
        }

        private int NearestRow(int direction)
        {
            var centres = RowCentres();
            var middle = Offset + ViewportHeight * 0.5f;
            var nearest = CarouselMath.Nearest(centres, middle);
            if (direction == 0 || nearest < 0)
            {
                return nearest;
            }

            return CarouselMath.Nearest(centres, middle + direction * rows[nearest].layout.height * 0.5f);
        }

        private float OffsetForRow(int row)
        {
            var centres = RowCentres();
            var centre = centres[Mathf.Clamp(row, 0, centres.Count - 1)];
            return CarouselMath.OffsetFor(centre, ViewportHeight, scroll.contentContainer.layout.height);
        }

        // Each row's centre, down from the content's top.
        private List<float> RowCentres()
        {
            rowCentres.Clear();
            foreach (var row in rows)
            {
                rowCentres.Add(row.layout.y + row.layout.height * 0.5f);
            }

            return rowCentres;
        }
    }
}
