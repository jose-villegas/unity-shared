using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace Shared.Localization.Tests
{
    /// <summary>
    ///     A carousel on a runtime panel: a list 400 wide and 150 tall of 18 entries, each at least 90 wide and 50
    ///     tall with 5 of margin all round, so 4 to a row, 5 rows 60 tall centred 30, 90, 150, 210 and 270 down
    ///     content 300 tall. A row across the middle is scrolled to 0, 15, 75, 135 or 150.
    /// </summary>
    public class ScrollViewCarouselTests
    {
        private const string Theme = "Packages/com.sharedkit.localization/Tests/Editor/CarouselTestTheme.tss";
        private const float Near = 0.5f;

        [UnityTest]
        public IEnumerator Entries_SitInEqualCells_InRowsOfAsManyAsFit()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();

            Assert.That(stage.Carousel.Columns, Is.EqualTo(4));
            Assert.That(stage.Carousel.RowCount, Is.EqualTo(5));
            var content = stage.Scroll.contentContainer;
            for (var i = 0; i < stage.Items.Count; i++)
            {
                Assert.That(stage.Items[i].parent.parent, Is.SameAs(content[i / 4]), $"entry {i}");
                Assert.That(stage.Carousel.RowOf(i), Is.EqualTo(i / 4));
            }

            var last = content[4];
            Assert.That(last.childCount, Is.EqualTo(4), "the last row keeps four cells");
            Assert.That(last[2].childCount + last[3].childCount, Is.Zero, "two of them empty");
            Assert.That(stage.Items[17].layout.width, Is.EqualTo(stage.Items[0].layout.width).Within(Near),
                "so its entries are as wide as the others");
            Assert.That(last.layout.height, Is.EqualTo(60f).Within(Near));
            Assert.That(stage.Scroll.verticalScroller.resolvedStyle.display, Is.EqualTo(DisplayStyle.None),
                "no scroller shows");
        }

        [UnityTest]
        public IEnumerator Columns_FollowTheWidestEntry_AGivenWidth_AndTheLimit()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();

            stage.Items[3].style.minWidth = 190f;
            yield return null;
            stage.Carousel.Relayout();
            yield return stage.Layout();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(2), "the widest is 200 with its margins");
            Assert.That(stage.Carousel.RowCount, Is.EqualTo(9));

            stage.Carousel.EntryWidth = 130f;
            yield return stage.Layout();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(3), "a given width wins over the measured one");

            stage.Carousel.MostColumns = 2;
            yield return stage.Layout();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(2));

            stage.Carousel.EntryWidth = 500f;
            yield return stage.Layout();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(1), "one, even if none fits");
        }

        [UnityTest]
        public IEnumerator Centre_OnOpen_PutsTheEntryAcrossTheMiddle_OrRestsOnAnEnd()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            stage.Carousel.Centre(17);
            yield return stage.Layout();
            Assert.That(stage.Offset, Is.EqualTo(150f).Within(Near), "the last row rests the list on its bottom");

            stage.Carousel.Centre(9);
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near), "row 2 across the middle");

            stage.Carousel.Centre(0);
            Assert.That(stage.Offset, Is.EqualTo(0f).Within(Near), "the first row rests it on its top");
        }

        [UnityTest]
        public IEnumerator ADragLetGoSlowly_SettlesTheNearestRow()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();

            Press<PointerDownEvent>(stage.Items[0], EventType.MouseDown);
            yield return null;
            stage.Offset = 100f;
            yield return new WaitForSecondsRealtime(0.4f);
            Press<PointerUpEvent>(stage.Items[0], EventType.MouseUp);
            yield return stage.Rest();

            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near), "the middle 175 down is nearest row 2");
        }

        [UnityTest]
        public IEnumerator AFling_CoastsOn_AndLandsOnARow()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();

            Press<PointerDownEvent>(stage.Items[0], EventType.MouseDown);
            for (var step = 1; step <= 3; step++)
            {
                yield return null;
                stage.Offset = step * 20f;
            }

            yield return null;
            Press<PointerUpEvent>(stage.Items[0], EventType.MouseUp);
            yield return stage.Rest();

            Assert.That(new[] { 75f, 135f, 150f }, Has.Some.EqualTo(stage.Offset).Within(Near),
                $"let go at 60 moving down, it rests on a row further down, not at {stage.Offset}");
        }

        [UnityTest]
        public IEnumerator ATap_LeavesTheListWhereItIs()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();
            stage.Offset = 100f;

            Press<PointerDownEvent>(stage.Items[5], EventType.MouseDown);
            yield return null;
            Press<PointerUpEvent>(stage.Items[5], EventType.MouseUp);
            yield return null;
            yield return null;

            Assert.That(stage.Carousel.Moving, Is.False);
            Assert.That(stage.Offset, Is.EqualTo(100f).Within(Near));
        }

        [UnityTest]
        public IEnumerator AWheelTick_MovesOneRow()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();
            stage.Carousel.Centre(9);

            using (var wheel = WheelEvent.GetPooled(new Event
                   {
                       type = EventType.ScrollWheel, delta = new Vector2(0f, 1f),
                       mousePosition = stage.Items[9].worldBound.center
                   }))
            {
                stage.Items[9].SendEvent(wheel);
            }

            yield return stage.Rest();
            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "row 3 across the middle");
        }

        [UnityTest]
        public IEnumerator AFocusedEntry_ComesToTheMiddle()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();

            stage.Items[13].Focus();
            yield return null;
            yield return stage.Rest();

            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "entry 13 is in row 3");
        }

        [UnityTest]
        public IEnumerator AWiderList_RegroupsTheRows_AndKeepsTheMiddleEntry()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            yield return stage.Layout();
            stage.Carousel.Centre(9);

            stage.Scroll.style.width = 600f;
            yield return stage.Layout();
            yield return stage.Rest();

            Assert.That(stage.Carousel.Columns, Is.EqualTo(6));
            Assert.That(stage.Carousel.RowOf(8), Is.EqualTo(1), "the middle row began with entry 8");
            Assert.That(stage.Offset, Is.EqualTo(15f).Within(Near), "row 1 of 3, centred 90 down in 180");
        }

        private static void Press<T>(VisualElement target, EventType type) where T : PointerEventBase<T>, new()
        {
            var system = new Event { type = type, mousePosition = target.worldBound.center, button = 0, clickCount = 1 };
            using var evt = PointerEventBase<T>.GetPooled(system);
            target.SendEvent(evt);
        }

        private sealed class Stage : IDisposable
        {
            private readonly RenderTexture screen;
            private readonly PanelSettings settings;
            private readonly GameObject host;

            internal Stage()
            {
                screen = new RenderTexture(800, 600, 0);
                settings = ScriptableObject.CreateInstance<PanelSettings>();
                settings.themeStyleSheet = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(Theme);
                settings.scaleMode = PanelScaleMode.ConstantPixelSize;
                settings.scale = 1f;
                settings.targetTexture = screen;
                host = new GameObject("Carousel test");
                host.SetActive(false);
                var document = host.AddComponent<UIDocument>();
                document.panelSettings = settings;
                host.SetActive(true);

                Scroll = new ScrollView();
                Scroll.style.width = 400f;
                Scroll.style.height = 150f;
                Scroll.style.flexShrink = 0f;
                document.rootVisualElement.Add(Scroll);
                for (var i = 0; i < 18; i++)
                {
                    var item = new VisualElement { name = $"entry{i}", focusable = true };
                    item.style.height = 50f;
                    item.style.minWidth = 90f;
                    item.style.marginLeft = item.style.marginRight = item.style.marginTop = item.style.marginBottom = 5f;
                    Items.Add(item);
                }

                Carousel = new ScrollViewCarousel(Scroll, settleSeconds: 0.05f);
                Carousel.SetEntries(Items);
            }

            internal ScrollView Scroll { get; }

            internal ScrollViewCarousel Carousel { get; }

            internal List<VisualElement> Items { get; } = new();

            internal float Offset
            {
                get => Scroll.scrollOffset.y;
                set => Scroll.scrollOffset = new Vector2(0f, value);
            }

            public void Dispose()
            {
                Carousel.Dispose();
                Object.Destroy(host);
                Object.Destroy(settings);
                screen.Release();
                Object.Destroy(screen);
            }

            internal IEnumerator Layout()
            {
                for (var frame = 0; frame < 3; frame++)
                {
                    yield return null;
                }
            }

            internal IEnumerator Rest()
            {
                yield return new WaitUntil(() => !Carousel.Moving, TimeSpan.FromSeconds(5),
                    () => Assert.Fail("the list kept moving"));
            }
        }
    }
}
