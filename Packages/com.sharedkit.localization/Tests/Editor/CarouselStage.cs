using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Shared.Localization.Tests
{
    /// <summary>
    ///     A carousel on a runtime panel 800 by 600 (400 by 300 at scale 2): a list 400 wide and 150 tall of 18
    ///     entries, each at least 90 wide and 50 tall with 5 of margin all round, so 4 to a row, 5 rows 60 tall
    ///     centred 30, 90, 150, 210 and 270 down content 300 tall, the last row half full. A row across the middle is
    ///     scrolled to 0, 15, 75, 135 or 150.
    /// </summary>
    internal sealed class CarouselStage : IDisposable
    {
        internal const float Near = 0.5f;

        /// <summary>The first finger's pointer.</summary>
        internal static readonly int Finger = PointerId.touchPointerIdBase;

        private const string Theme = "Packages/com.sharedkit.localization/Tests/Editor/CarouselTestTheme.tss";

        private readonly RenderTexture screen;
        private readonly PanelSettings settings;
        private readonly GameObject host;
        private bool disposed;

        internal CarouselStage(bool buttons = false, ScrollView scroll = null, float height = 150f,
            ScrollView parent = null, float scale = 1f)
        {
            screen = new RenderTexture(800, 600, 0);
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Theme);
            settings.scaleMode = PanelScaleMode.ConstantPixelSize;
            settings.scale = scale;
            settings.targetTexture = screen;
            host = new GameObject("Carousel test");
            host.SetActive(false);
            var document = host.AddComponent<UIDocument>();
            document.panelSettings = settings;
            host.SetActive(true);
            Root = document.rootVisualElement;

            Scroll = scroll ?? new ScrollView();
            Scroll.style.width = 400f;
            Scroll.style.height = height;
            Scroll.style.flexShrink = 0f;
            if (parent != null)
            {
                Root.Add(parent);
                parent.Add(Scroll);
            }
            else
            {
                Root.Add(Scroll);
            }
            for (var i = 0; i < 18; i++)
            {
                Items.Add(buttons ? Button(i) : Plain(i));
            }

            Carousel = new ScrollViewCarousel(Scroll, settleSeconds: 0.05f);
            Carousel.SetEntries(Items);
        }

        internal VisualElement Root { get; }

        internal ScrollView Scroll { get; }

        internal ScrollViewCarousel Carousel { get; }

        internal List<VisualElement> Items { get; } = new();

        internal int[] Clicks { get; } = new int[18];

        internal float Offset
        {
            get => Scroll.scrollOffset.y;
            set => Scroll.scrollOffset = new Vector2(0f, value);
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            Carousel.Dispose();
            Object.Destroy(host);
            Object.Destroy(settings);
            screen.Release();
            Object.Destroy(screen);
        }

        internal static IEnumerator Frames(int count = 3)
        {
            for (var frame = 0; frame < count; frame++)
            {
                yield return null;
            }
        }

        /// <summary>A scroll 40 tall inside an entry, of content this tall.</summary>
        internal static ScrollView InnerScroll(VisualElement entry, float content)
        {
            var inner = new ScrollView();
            inner.style.height = 40f;
            var text = new VisualElement();
            text.style.height = content;
            text.style.flexShrink = 0f;
            inner.Add(text);
            entry.Add(inner);
            return inner;
        }

        internal IEnumerator Rest()
        {
            yield return new WaitUntil(() => !Carousel.Moving, TimeSpan.FromSeconds(5),
                () => Assert.Fail("the list kept moving"));
        }

        /// <summary>A mouse press or lift at the middle of an element where it shows; a mouse drags no scroll.</summary>
        internal static void Mouse<T>(VisualElement target, EventType type) where T : PointerEventBase<T>, new()
        {
            var system = new Event { type = type, mousePosition = target.worldBound.center, button = 0, clickCount = 1 };
            using var evt = PointerEventBase<T>.GetPooled(system);
            target.SendEvent(evt);
        }

        /// <summary>A touch event dispatched by the panel at a position, so capture decides where it goes.</summary>
        internal void Touch<T>(Vector2 position, int finger = 0, bool pressed = true)
            where T : PointerEventBase<T>, new()
        {
            var pointer = new FakePointer(PointerId.touchPointerIdBase + finger, position, finger == 0,
                typeof(T) == typeof(PointerMoveEvent) ? -1 : 0, pressed ? 1 : 0);
            using var evt = PointerEventBase<T>.GetPooled(pointer);
            Root.panel.visualTree.SendEvent(evt);
        }

        internal void Wheel(VisualElement target, float ticks, bool ctrl = false, bool sideways = false)
        {
            var delta = ticks * WheelEvent.scrollDeltaPerTick;
            using var wheel = WheelEvent.GetPooled(new Event
            {
                type = EventType.ScrollWheel,
                delta = sideways ? new Vector2(delta, 0f) : new Vector2(0f, delta),
                mousePosition = target.worldBound.center,
                modifiers = ctrl ? EventModifiers.Control : EventModifiers.None
            });
            target.SendEvent(wheel);
        }

        private static VisualElement Plain(int i)
        {
            var item = new VisualElement { name = $"entry{i}", focusable = true };
            Size(item);
            return item;
        }

        private VisualElement Button(int i)
        {
            var button = new Button(() => Clicks[i]++) { name = $"entry{i}", text = $"B{i}" };
            Size(button);
            button.style.paddingLeft = button.style.paddingRight = button.style.paddingTop =
                button.style.paddingBottom = 0f;
            return button;
        }

        private static void Size(VisualElement item)
        {
            item.style.height = 50f;
            item.style.minWidth = 90f;
            item.style.marginLeft = item.style.marginRight = item.style.marginTop = item.style.marginBottom = 5f;
        }

        private sealed class FakePointer : IPointerEvent
        {
            internal FakePointer(int id, Vector2 at, bool primary, int pressedButton, int pressed)
            {
                pointerId = id;
                position = at;
                localPosition = at;
                isPrimary = primary;
                button = pressedButton;
                pressedButtons = pressed;
            }

            public int pointerId { get; }
            public string pointerType => UnityEngine.UIElements.PointerType.touch;
            public bool isPrimary { get; }
            public int button { get; }
            public int pressedButtons { get; }
            public Vector3 position { get; }
            public Vector3 localPosition { get; }
            public Vector3 deltaPosition => Vector3.zero;
            public float deltaTime => 0f;
            public int clickCount => 1;
            public float pressure => 1f;
            public float tangentialPressure => 0f;
            public float altitudeAngle => 0f;
            public float azimuthAngle => 0f;
            public float twist => 0f;
            public Vector2 tilt => Vector2.zero;
            public PenStatus penStatus => PenStatus.None;
            public Vector2 radius => Vector2.zero;
            public Vector2 radiusVariance => Vector2.zero;
            public EventModifiers modifiers => EventModifiers.None;
            public bool shiftKey => false;
            public bool ctrlKey => false;
            public bool commandKey => false;
            public bool altKey => false;
            public bool actionKey => false;
        }
    }
}
