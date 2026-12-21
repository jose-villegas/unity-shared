using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;
using static Shared.Localization.Tests.CarouselStage;

namespace Shared.Localization.Tests
{
    /// <summary>The carousel's rows, columns, centring and what it borrows from the scroll (see <see cref="CarouselStage"/>).</summary>
    public class ScrollViewCarouselTests
    {
        [UnityTest]
        public IEnumerator Entries_SitInEqualCells_InRowsOfAsManyAsFit()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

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
            using var stage = new CarouselStage();
            yield return Frames();

            stage.Items[3].style.minWidth = 190f;
            yield return null;
            stage.Carousel.Relayout();
            yield return Frames();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(2), "the widest is 200 with its margins");
            Assert.That(stage.Carousel.RowCount, Is.EqualTo(9));

            stage.Carousel.EntryWidth = 130f;
            yield return Frames();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(3), "a given width wins over the measured one");

            stage.Carousel.MostColumns = 2;
            yield return Frames();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(2));

            stage.Carousel.EntryWidth = 500f;
            yield return Frames();
            Assert.That(stage.Carousel.Columns, Is.EqualTo(1), "one, even if none fits");
        }

        [UnityTest]
        public IEnumerator Columns_MeasureAButtonsText_ButNotAComposite()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            var button = new Button { text = "Português (Brasil)" };
            button.style.marginLeft = button.style.marginRight = 5f;
            var composite = new VisualElement();
            composite.Add(new Label(new string('W', 200)));
            stage.Items[0] = button;
            stage.Items[1] = composite;
            stage.Carousel.SetEntries(stage.Items);
            yield return Frames();

            var style = button.resolvedStyle;
            var text = button.MeasureTextSize(button.text, 0f, VisualElement.MeasureMode.Undefined, 0f,
                VisualElement.MeasureMode.Undefined).x;
            var widest = Mathf.Max(100f, text + style.paddingLeft + style.paddingRight + style.borderLeftWidth +
                                         style.borderRightWidth + 10f);
            Assert.That(widest, Is.GreaterThan(100f), "the button's text is the widest entry");
            Assert.That(stage.Carousel.Columns, Is.EqualTo(CarouselMath.Columns(400f, widest)),
                "the composite's label isn't measured: it needs a min-width or EntryWidth");
        }

        [UnityTest]
        public IEnumerator Centre_OnOpen_PutsTheEntryAcrossTheMiddle_OrRestsOnAnEnd()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            stage.Carousel.Centre(17);
            yield return Frames();
            Assert.That(stage.Offset, Is.EqualTo(150f).Within(Near), "the last row rests the list on its bottom");

            stage.Carousel.Centre(9);
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near), "row 2 across the middle");

            stage.Carousel.Centre(0);
            Assert.That(stage.Offset, Is.EqualTo(0f).Within(Near), "the first row rests it on its top");
        }

        [UnityTest]
        public IEnumerator AWiderList_RegroupsTheRows_AndKeepsTheMiddleRow()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();
            stage.Offset = 75f;

            stage.Scroll.style.width = 600f;
            yield return Frames();
            yield return stage.Rest();

            Assert.That(stage.Carousel.Columns, Is.EqualTo(6));
            Assert.That(stage.Offset, Is.EqualTo(15f).Within(Near),
                "entry 8 began the middle row; it is in row 1 of 3, centred 90 down in 180");
        }

        [UnityTest]
        public IEnumerator ANarrowerList_KeepsTheCentredEntry_NotItsRowsFirst()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            stage.Carousel.Centre(11);
            yield return Frames();
            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));

            stage.Scroll.style.width = 300f;
            yield return Frames();
            yield return stage.Rest();

            Assert.That(stage.Carousel.Columns, Is.EqualTo(3));
            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "entry 11 is now in row 3 of 6");
        }

        [UnityTest]
        public IEnumerator ANarrowerList_WhileAFocusedEntryEases_EndsOnThatEntry()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            stage.Items[11].Focus();
            yield return null;
            stage.Scroll.style.width = 300f;
            yield return Frames();
            yield return stage.Rest();

            Assert.That(stage.Carousel.Columns, Is.EqualTo(3));
            Assert.That(stage.Offset, Is.EqualTo(135f).Within(Near), "entry 11 is now in row 3 of 6");
        }

        [UnityTest]
        public IEnumerator Dispose_GivesBackEveryScrollSetting_Once()
        {
            yield return new EnterPlayMode();
            var scroll = new ScrollView(ScrollViewMode.Horizontal)
            {
                touchScrollBehavior = ScrollView.TouchScrollBehavior.Elastic,
                scrollDecelerationRate = 0.3f,
                verticalScrollerVisibility = ScrollerVisibility.AlwaysVisible,
                horizontalScrollerVisibility = ScrollerVisibility.Auto
            };
            using var stage = new CarouselStage(scroll: scroll);
            yield return Frames();
            Assert.That(scroll.mode, Is.EqualTo(ScrollViewMode.Vertical));
            Assert.That(scroll.scrollDecelerationRate, Is.Zero);

            stage.Carousel.Dispose();
            scroll.scrollDecelerationRate = 0.5f;
            stage.Carousel.Dispose();

            Assert.That(scroll.mode, Is.EqualTo(ScrollViewMode.Horizontal));
            Assert.That(scroll.touchScrollBehavior, Is.EqualTo(ScrollView.TouchScrollBehavior.Elastic));
            Assert.That(scroll.scrollDecelerationRate, Is.EqualTo(0.5f), "a second dispose changes nothing");
            Assert.That(scroll.verticalScrollerVisibility, Is.EqualTo(ScrollerVisibility.AlwaysVisible));
            Assert.That(scroll.horizontalScrollerVisibility, Is.EqualTo(ScrollerVisibility.Auto));
        }

        [UnityTest]
        public IEnumerator AListTakenOffThePanelAndBack_StillSettles()
        {
            yield return new EnterPlayMode();
            using var stage = new CarouselStage();
            yield return Frames();

            stage.Scroll.RemoveFromHierarchy();
            yield return null;
            stage.Root.Add(stage.Scroll);
            yield return Frames();

            Mouse<PointerDownEvent>(stage.Items[0], EventType.MouseDown);
            yield return null;
            stage.Offset = 100f;
            yield return new WaitForSecondsRealtime(0.4f);
            Mouse<PointerUpEvent>(stage.Items[0], EventType.MouseUp);
            yield return stage.Rest();

            Assert.That(stage.Offset, Is.EqualTo(75f).Within(Near));
        }
    }
}
