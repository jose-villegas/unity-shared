using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using UnityEngine.UIElements;
using Is = UnityEngine.TestTools.Constraints.Is;
using Object = UnityEngine.Object;

namespace Shared.Cheats.Tests
{
    public sealed class SheetTests
    {
        private const string Look = "Packages/com.sharedkit.cheats/Look/";

        [UnityTearDown]
        public IEnumerator Leave()
        {
            if (Application.isPlaying)
            {
                yield return new ExitPlayMode();
            }
        }

        [Test]
        public void AGameSkinCanOverrideOneSlotAndRejectsCircularDefaults()
        {
            var skin = ScriptableObject.CreateInstance<CheatSkin>();
            try
            {
                var defaults = Load<CheatSkin>("Default.asset");
                skin.Defaults = defaults;
                skin.Style = ScriptableObject.CreateInstance<StyleSheet>();
                skin.Overrides = new[]
                {
                    new CheatSkin.Slot { Kind = Template.Button, Tree = Load<VisualTreeAsset>("Tag.uxml") },
                    new CheatSkin.Slot { Kind = Template.Stepper, Tree = Load<VisualTreeAsset>("Chip.uxml") }
                };
                var styles = new List<StyleSheet>();
                var errors = new List<string>();
                var templates = new Templates(errors.Add);
                Assert.AreSame(defaults.Panel, skin.Resolve(templates, styles));
                CollectionAssert.AreEqual(new[] { defaults.Style, skin.Style }, styles);
                Assert.AreEqual(1, errors.Count);
                var root = new VisualElement();
                Assert.IsTrue(templates.Add(Template.Button, root).ClassListContains("cheats-tag"));
                Assert.IsNotNull(templates.Add(Template.Stepper, root).Q<IntegerField>("value"));
                skin.Defaults = skin;
                Assert.Throws<InvalidOperationException>(() => skin.Resolve(templates, styles));
            }
            finally
            {
                Object.DestroyImmediate(skin.Style);
                Object.DestroyImmediate(skin);
            }
        }

        [Test]
        public void EverySlotHasNamedPartsAndBrokenOverridesKeepTheDefault()
        {
            var problems = new List<string>();
            var templates = new Templates(problems.Add);
            foreach (Template kind in Enum.GetValues(typeof(Template)))
            {
                templates.Set(kind, Load<VisualTreeAsset>(kind + ".uxml"));
            }
            Assert.IsEmpty(problems);
            templates.Set(Template.Button, Load<VisualTreeAsset>("Reading.uxml"));
            Assert.AreEqual(1, problems.Count);
            var root = new VisualElement();
            templates.Add(Template.Button, root);
            Assert.IsNotNull(root.Q<Button>("action"));
            templates.Set(Template.Button, Load<VisualTreeAsset>("Tag.uxml"));
            Assert.IsTrue(templates.Add(Template.Button, root).ClassListContains("cheats-tag"));
        }

        [UnityTest]
        public IEnumerator IdleMenuHasNoRegisteredPanelEvenBeforeItsFirstOpen()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var initialized = typeof(PanelSettings).GetProperty("isInitialized",
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            Assert.IsNotNull(initialized);
            Assert.IsFalse((bool)initialized.GetValue(stage.Menu.Panel));
            Assert.IsNull(stage.Document.panelSettings);
            stage.Menu.Open();
            Assert.IsTrue((bool)initialized.GetValue(stage.Menu.Panel));
            stage.Menu.RestoreStars(new[] { "system.frame" });
            string[] saved = null;
            stage.Menu.Closed += () => saved = stage.Menu.ExportStars();
            stage.Menu.Close();
            yield return Frames();
            CollectionAssert.AreEqual(new[] { "system.frame" }, saved);
            Assert.IsTrue((bool)initialized.GetValue(stage.Menu.Panel));
            stage.Menu.RestoreStars(Array.Empty<string>());
            yield return Frames();
            Assert.IsNull(stage.Document.panelSettings);
            Assert.IsFalse((bool)initialized.GetValue(stage.Menu.Panel));
            stage.Menu.Open();
            stage.Menu.Close();
            yield return Frames();
            Assert.IsFalse((bool)initialized.GetValue(stage.Menu.Panel));
            stage.Menu.Open();
            stage.Menu.RestoreStars(new[] { "system.memory" });
            stage.Menu.Dispose();
            CollectionAssert.AreEqual(new[] { "system.memory" }, saved);
        }

        [UnityTest]
        public IEnumerator AReadingCanRemoveItsOwnSceneWhileMountingChips()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var menu = stage.Menu;
            var stale = 0;
            IDisposable owner = null;
            owner = menu.Register(Diagnostic.Reading("first", "Data", "First", () =>
            {
                owner.Dispose();
                return "gone";
            }), Diagnostic.Reading("second", "Data", "Second", () => (++stale).ToString()));
            menu.RestoreStars(new[] { "first", "second" });
            menu.Open();
            Assert.DoesNotThrow(menu.Close);
            yield return Frames();
            Assert.AreEqual(0, stale);
            Assert.IsFalse(stage.Document.enabled);
        }

        [UnityTest]
        public IEnumerator InvalidatedGroupsNeverCallRemainingGetters()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var menu = stage.Menu;
            var stale = 0;
            IDisposable owner = null;
            string Remove()
            {
                owner.Dispose();
                return "gone";
            }
            string Stale() => (++stale).ToString();
            owner = menu.Register(Diagnostic.Reading("one", "Test", "One", Remove),
                Diagnostic.Reading("two", "Test", "Two", Stale));
            menu.Open(MenuTab.Diagnostics);
            yield return Frames();
            Assert.AreEqual(0, stale);
            owner = menu.Register(new CheatRow("one", "Test", "One").Label(Remove),
                new CheatRow("two", "Test", "Two").Label(Stale));
            menu.Open(MenuTab.Cheats);
            yield return Frames();
            Assert.AreEqual(0, stale);
            Assert.IsNull(stage.Root.Q(className: "cheats-row"));
            owner = menu.Register(new CheatRow("inline", "Test", "Inline").Inline(group =>
                group.Switch(Remove, () => ++stale > 0, _ => { }).Label(Stale)));
            yield return Frames();
            Assert.AreEqual(0, stale);
        }

        [UnityTest]
        public IEnumerator VerticalTouchOnStepOrSliderScrollsWithoutUsingACheat()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage(dpi: 160);
            stage.Rotate();
            var count = 0;
            var angle = 0f;
            var menu = stage.Menu;
            menu.Register(new CheatRow("mix", "Tools", "Mix")
                .Stepper("Steps", () => count, n => count = n)
                .Slider("Angle", 0, 100, () => angle, n => angle = n));
            AddRows(menu);
            menu.Open();
            yield return Frames();
            var root = stage.Root;
            var scroll = root.Q<ScrollView>();
            scroll.scrollDecelerationRate = 0;
            var slider = root.Q<Slider>("value");
            foreach (var target in new VisualElement[] { root.Q<Button>("more"), slider })
            {
                scroll.scrollOffset = Vector2.zero;
                yield return Frames();
                var at = target.worldBound.center;
                Assert.IsTrue(scroll.contentViewport.worldBound.Contains(at), target.name);
                Touch(root, at, TouchPhase.Began);
                var usedOnDown = menu.AnyCheatUsed;
                Touch(root, at - Vector2.up * 35, TouchPhase.Moved);
                Touch(root, at - Vector2.up * 55, TouchPhase.Moved);
                Touch(root, at - Vector2.up * 55, TouchPhase.Ended);
                yield return Frames();
                Assert.IsFalse(usedOnDown, target.name);
                Assert.IsFalse(menu.AnyCheatUsed, target.name);
                Assert.Greater(scroll.scrollOffset.y, 0, target.name);
            }
            Assert.AreEqual(0, count);
            Assert.AreEqual(0, angle);
            scroll.scrollOffset = Vector2.zero;
            yield return Frames();
            var point = slider.worldBound.center;
            Touch(root, point, TouchPhase.Began);
            Touch(root, point, TouchPhase.Canceled);
            Assert.AreEqual(0, angle);
            Touch(root, point, TouchPhase.Began);
            Touch(root, point, TouchPhase.Ended);
            Assert.That(angle, Is.InRange(45f, 55f));
            Touch(root, point, TouchPhase.Began);
            Touch(root, point + Vector2.right * 24, TouchPhase.Moved);
            Touch(root, point + Vector2.right * 24, TouchPhase.Ended);
            Assert.Greater(angle, 50);
        }

        [UnityTest]
        public IEnumerator ASecondFingerCanSlideAndRestartAfterALostLift()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage(dpi: 160);
            var value = 0f;
            stage.Menu.Register(new CheatRow("level", "Tools", "Level")
                .Slider("Level", 0, 100, () => value, n => value = n));
            stage.Menu.Open();
            yield return Frames();
            var root = stage.Root;
            var center = root.Q<Slider>("value").worldBound.center;
            Touch(root, center, TouchPhase.Began, 1);
            Touch(root, center + Vector2.right * 24, TouchPhase.Moved, 1);
            Touch(root, center + Vector2.right * 24, TouchPhase.Ended, 1);
            Assert.Greater(value, 50);
            Touch(root, center, TouchPhase.Began, 1);
            Touch(root, center + Vector2.up * 15, TouchPhase.Moved, 1);
            Touch(root, center, TouchPhase.Began, 1);
            Touch(root, center, TouchPhase.Ended, 1);
            Assert.That(value, Is.InRange(45f, 55f));
        }

        [UnityTest]
        public IEnumerator FocusLossAndPauseKeepTheSheetAndFocusedField()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage(dpi: 160);
            var menu = stage.Menu;
            menu.Register(new CheatRow("level", "Tools", "Level").Stepper("Level", () => 7, _ => { }));
            menu.Open();
            yield return Frames();
            Submit(stage.Root.Q<Button>("Find"));
            yield return Frames();
            var search = stage.Root.Q<TextField>("search");
            search.value = "Lev";
            yield return Frames();
            CheckField(search, "Lev");
            var number = stage.Root.Q<IntegerField>("value");
            number.SetValueWithoutNotify(42);
            CheckField(number, "42");

            void CheckField<T>(TextInputBaseField<T> field, string text)
            {
                field.Focus();
                var focused = stage.Root.focusController.focusedElement as VisualElement;
                Assert.IsNotNull(focused);
                Assert.IsTrue(focused == field || field.Contains(focused));
                var host = stage.Document.gameObject;
                host.SendMessage("OnApplicationFocus", false);
                CheckEdit();
                host.SendMessage("OnApplicationFocus", true);
                host.SendMessage("OnApplicationPause", true);
                CheckEdit();
                host.SendMessage("OnApplicationPause", false);

                void CheckEdit()
                {
                    Assert.IsTrue(menu.IsOpen);
                    Assert.IsTrue(menu.Input.Held);
                    Assert.IsTrue(stage.Root.Contains(field));
                    Assert.AreSame(focused, stage.Root.focusController.focusedElement);
                    Assert.AreEqual(text, field.text);
                }
            }
        }

        [UnityTest]
        public IEnumerator InterruptionsCancelGesturesAndReleaseOnlyAClosingHold()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage(dpi: 160);
            var count = 0;
            var angle = 0f;
            var releases = 0;
            var menu = stage.Menu;
            menu.Closed += () => releases++;
            menu.Register(new CheatRow("mix", "Tools", "Mix")
                .Stepper("Steps", () => count, n => count = n)
                .Slider("Angle", 0, 100, () => angle, n => angle = n));
            menu.Open();
            yield return Frames();
            var root = stage.Root;
            var point = root.Q<Button>("more").worldBound.center;
            Touch(root, point, TouchPhase.Began);
            var track = root.Q<Slider>("value").worldBound.center;
            Touch(root, track, TouchPhase.Began, 1);
            menu.Document.gameObject.SendMessage("OnApplicationFocus", false);
            Assert.AreEqual(0, releases);
            Assert.IsTrue(menu.IsOpen);
            menu.Document.gameObject.SendMessage("OnApplicationFocus", true);
            yield return new WaitForSecondsRealtime(0.45f);
            Touch(root, point, TouchPhase.Ended);
            Touch(root, track, TouchPhase.Ended, 1);
            Assert.AreEqual(0, count);
            Assert.AreEqual(0, angle);
            Touch(root, point, TouchPhase.Began);
            Touch(root, point, TouchPhase.Ended);
            Assert.AreEqual(1, count);
            menu.Input.Triggered(false, 3);
            menu.Close();
            Assert.IsTrue(menu.Input.Held);
            menu.Input.Record(true, false);
            menu.Document.gameObject.SendMessage("OnApplicationPause", true);
            Assert.AreEqual(1, releases);
            Assert.IsFalse(menu.Input.SuppressTouches);
            menu.Document.gameObject.SendMessage("OnApplicationPause", false);
            yield return Frames();
            Assert.IsFalse(menu.IsOpen);
            Assert.AreEqual(1, releases);
        }

        [UnityTest]
        public IEnumerator AStepClicksOnLiftOrRepeatsUntilLiftWithoutAnExtraClick()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var count = 0;
            stage.Menu.Register(new CheatRow("n", "Tools", "N").Stepper("N", () => count, n => count = n));
            stage.Menu.Open();
            yield return Frames();
            var root = stage.Root;
            var point = root.Q<Button>("more").worldBound.center;
            Touch(root, point, TouchPhase.Began);
            Touch(root, point, TouchPhase.Ended);
            Assert.AreEqual(1, count);
            Touch(root, point, TouchPhase.Began);
            yield return new WaitForSecondsRealtime(0.55f);
            var held = count;
            Touch(root, point, TouchPhase.Ended);
            Assert.Greater(held, 1);
            yield return new WaitForSecondsRealtime(0.15f);
            Assert.AreEqual(held, count);
            Touch(root, point, TouchPhase.Began);
            Touch(root, point, TouchPhase.Canceled);
            yield return new WaitForSecondsRealtime(0.45f);
            Assert.AreEqual(held, count);
            Touch(root, point, TouchPhase.Began);
            root.CapturePointer(PointerId.touchPointerIdBase);
            Touch(root, point, TouchPhase.Moved);
            yield return new WaitForSecondsRealtime(0.45f);
            Touch(root, point, TouchPhase.Ended);
            Assert.AreEqual(held, count);
        }

        [UnityTest]
        public IEnumerator TabOffsetsSurviveAShorterListAndAReopen()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            AddRows(stage.Menu);
            stage.Menu.Open();
            yield return Frames();
            stage.Root.Q<ScrollView>().scrollOffset = new Vector2(0, 270);
            yield return Frames();
            stage.Menu.Open(MenuTab.Log);
            yield return Frames();
            stage.Menu.Open(MenuTab.Cheats);
            yield return Frames();
            Assert.AreEqual(270, stage.Root.Q<ScrollView>().scrollOffset.y, 1);
            stage.Menu.Close();
            stage.Menu.Open();
            yield return Frames();
            Assert.AreEqual(270, stage.Root.Q<ScrollView>().scrollOffset.y, 1);
        }

        [UnityTest]
        public IEnumerator AnotherScreenKeepsTheOpenSheetItsSearchScrollStarsAndHold()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var menu = stage.Menu;
            var holds = 0;
            menu.Opened += () => holds++;
            menu.Closed += () => holds -= 10;
            Assert.Throws<ArgumentException>(() => menu.Enter(" "));
            menu.Register(new CheatRow("general", "Tools", "General row").Button(() => { }));
            var map = menu.Enter("Map", Rows("map").Append(Diagnostic.Reading("load", "Tools", "Load", () => "1")));
            menu.RestoreStars(new[] { "map3", "load" });
            menu.Open();
            yield return Frames();
            var root = stage.Root;
            var sheet = root.Q("sheet");
            CollectionAssert.AreEqual(new[] { "Map", "Everywhere" }, Headings(root));
            Assert.AreEqual("map3", FirstRow(root));
            var scroll = root.Q<ScrollView>();
            scroll.scrollOffset = new Vector2(0, 270);
            yield return Frames();

            // Nothing is shown between two scenes, and the list is too short to hold the place.
            map.Dispose();
            yield return Frames();
            CollectionAssert.IsEmpty(Headings(root));
            Assert.AreEqual(0, scroll.scrollOffset.y);
            var shop = menu.Enter("Shop", Rows("shop"));
            yield return Frames();
            CollectionAssert.AreEqual(new[] { "Shop", "Everywhere" }, Headings(root));
            Assert.AreEqual("shop0", FirstRow(root));
            Assert.AreEqual(0, scroll.scrollOffset.y, "A new screen starts at its top");
            scroll.scrollOffset = new Vector2(0, 90);
            yield return Frames();
            shop.Dispose();
            map = menu.Enter("Map", Rows("map"));
            yield return Frames();
            Assert.AreEqual(270, scroll.scrollOffset.y, 1, "Every screen has its own place");
            Assert.AreEqual("map3", FirstRow(root));

            Submit(root.Q<Button>("Find"));
            yield return Frames();
            var search = root.Q<TextField>("search");
            search.value = "row 2";
            search.Focus();
            var focused = root.focusController.focusedElement;
            yield return Frames();
            Assert.AreEqual("map2", FirstRow(root));
            shop = menu.Enter("Shop", Rows("shop"));
            yield return Frames();
            Assert.AreSame(search, root.Q<TextField>("search"));
            Assert.AreEqual("row 2", search.value);
            Assert.AreSame(focused, root.focusController.focusedElement);
            Assert.AreEqual("shop2", FirstRow(root));
            Assert.AreSame(sheet, root.Q("sheet"));
            Assert.IsTrue(menu.IsOpen);
            Assert.AreEqual(1, holds);
            CollectionAssert.AreEqual(new[] { "load", "map3" }, menu.ExportStars());

            menu.Close();
            yield return Frames();
            Assert.IsNull(root.Q(className: "cheats-chip"));
            map.Dispose();
            shop.Dispose();
            using var again = menu.Enter("Map", Diagnostic.Reading("load", "Tools", "Load", () => "1"));
            yield return Frames();
            Assert.AreEqual("load", stage.Root.Q(className: "cheats-chip").userData);
        }

        [UnityTest]
        public IEnumerator NoScreenHasAPlaceOfItsOwnToo()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            AddRows(stage.Menu);
            stage.Menu.Open();
            yield return Frames();
            var scroll = stage.Root.Q<ScrollView>();
            scroll.scrollOffset = new Vector2(0, 120);
            yield return Frames();
            for (var visit = 0; visit < 2; visit++)
            {
                var map = stage.Menu.Enter("Map", Rows("map"));
                yield return Frames();
                Assert.AreEqual(visit * 270, scroll.scrollOffset.y, 1);
                scroll.scrollOffset = new Vector2(0, 270);
                yield return Frames();
                map.Dispose();
                yield return Frames();
                Assert.AreEqual(120, scroll.scrollOffset.y, 1);
            }
        }

        [UnityTest]
        public IEnumerator ATagAndAFoldBelongToTheScreenTheyWereChosenOn()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var menu = stage.Menu;
            using var map = menu.Enter("Map", new CheatRow("a", "Tools", "First", "A").Button(() => { }),
                new CheatRow("b", "Tools", "Second").Button(() => { }));
            menu.Open();
            yield return Frames();
            var root = stage.Root;
            Submit(root.Q<Button>("Find"));
            yield return Frames();
            Submit(root.Query<Button>(className: "cheats-tag").ToList().Single(button => button.text == "A"));
            yield return Frames();
            Assert.AreEqual(1, root.Query(className: "cheats-row").ToList().Count);
            Submit(root.Q<Button>(className: "cheats-group"));
            yield return Frames();
            Assert.IsNull(root.Q(className: "cheats-row"));
            var shop = menu.Enter("Shop", new CheatRow("c", "Tools", "Third", "A").Button(() => { }),
                new CheatRow("d", "Tools", "Fourth").Button(() => { }));
            yield return Frames();
            CollectionAssert.AreEqual(new[] { "c", "d" }, root.Query(className: "cheats-row").ToList().Select(row => row.userData),
                "Neither the tag nor the fold reaches another screen, even one that knows the tag");
            shop.Dispose();
            yield return Frames();
            Submit(root.Q<Button>(className: "cheats-group"));
            yield return Frames();
            Assert.AreEqual("a", root.Query(className: "cheats-row").ToList().Single().userData);
            Submit(root.Q<Button>("Find"));
            yield return Frames();
            Assert.AreEqual(2, root.Query(className: "cheats-row").ToList().Count, "Hiding the search clears the tag");
        }

        [UnityTest]
        public IEnumerator BrokenChipBoundsWarnOnceAndLeaveTheSafeAreaAvailable()
        {
            yield return new EnterPlayMode();
            var warnings = new List<string>();
            using var stage = new Stage(() => throw new InvalidOperationException("bounds"), warnings.Add);
            stage.Menu.RestoreStars(new[] { "system.frame" });
            yield return new WaitForSecondsRealtime(0.6f);
            Assert.AreEqual(1, warnings.Count);
            StringAssert.Contains("bounds", warnings[0]);
            var chip = stage.Root.Q(className: "cheats-chip");
            Assert.AreEqual(stage.Root.worldBound.width, chip.parent.worldBound.width, 1);
        }

        [UnityTest]
        public IEnumerator LiveLogKeepsExpandedDetailsAndCopiesPlainText()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            const string line = "Message with <b>literal</b> markup";
            Debug.Log(line);
            stage.Menu.Open(MenuTab.Log);
            yield return Frames();
            var row = stage.Root.Query(className: "cheats-message").ToList()
                .First(element => element.Q<Button>("fold").text == line);
            var detail = row.Q<Label>("trace");
            Submit(row.Q<Button>("fold"));
            Debug.Log("Newer entry");
            yield return new WaitForSecondsRealtime(0.35f);
            Assert.IsNotNull(detail.panel);
            Assert.AreEqual(DisplayStyle.Flex, detail.resolvedStyle.display);
            Assert.IsFalse(detail.enableRichText);
            StringAssert.StartsWith(line, detail.text);
            string copied = null;
            stage.Menu.Log.Copy = text => copied = text;
            Submit(row.Q<Button>("copy"));
            Assert.AreEqual(detail.text, copied);
            Assert.IsFalse(stage.Menu.AnyCheatUsed);
        }

        [UnityTest]
        public IEnumerator IdleFramesDoNotAllocateOrReadAndTheVisibleCadenceIsLimited()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var menu = stage.Menu;
            var reads = 0;
            menu.Register(Diagnostic.Reading("count", "Sample", "Count", builder => builder.Append(++reads)));
            TestDelegate frame = menu.Tick;
            frame();
            Assert.That(frame, Is.Not.AllocatingGCMemory());
            Assert.AreEqual(0, reads);
            menu.Open(MenuTab.Diagnostics);
            frame();
            Assert.That(frame, Is.Not.AllocatingGCMemory());
            for (var i = 0; i < 50; i++)
            {
                frame();
            }
            Assert.AreEqual(1, reads);
            yield return new WaitForSecondsRealtime(0.35f);
            Assert.Greater(reads, 1);
            menu.Close();
            yield return Frames();
            Assert.That(frame, Is.Not.AllocatingGCMemory());
        }

        [UnityTest]
        public IEnumerator OnlyUserCheatsCountAndTheClosedPanelStopsSampling()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var menu = stage.Menu;
            var reads = 0;
            var mode = 0;
            var runs = 0;
            var scene = menu.Register(
                new CheatRow("run", "Tools", "Run").Button(() => runs++),
                Diagnostic.Reading("read", "Data", "Sample", () => (++reads).ToString()),
                Diagnostic.Overlay("mode", "Data", "Overlay", new[] { "Off", "Wire" }, () => mode, n => mode = n));
            yield return Frames();
            Assert.IsFalse(stage.Document.enabled);
            Assert.AreEqual(0, reads);
            menu.Open(MenuTab.Diagnostics);
            yield return Frames();
            Submit(stage.Root.Query<Button>(className: "cheats-option").ToList()[1]);
            Assert.AreEqual(1, mode);
            var sample = stage.Root.Query(className: "cheats-reading").ToList().Single(r => (string)r.userData == "read");
            Submit(sample.Q<Button>("star"));
            yield return Frames();
            CollectionAssert.Contains(menu.ExportStars(), "read");
            menu.Close();
            yield return Frames();
            var chip = stage.Root.Q(className: "cheats-chip");
            Assert.IsNotNull(chip);
            Assert.IsNull(stage.Root.panel.Pick(chip.worldBound.center));
            var seen = reads;
            yield return new WaitForSecondsRealtime(0.35f);
            Assert.Greater(reads, seen);
            Assert.AreEqual(1, mode);
            menu.Open(MenuTab.Log);
            yield return Frames();
            Submit(stage.Root.Q<Button>("Cheats"));
            yield return Frames();
            Assert.IsFalse(menu.AnyCheatUsed);
            var run = stage.Root.Q<Button>(className: "cheats-button");
            Submit(run);
            Assert.IsTrue(menu.AnyCheatUsed);
            Assert.AreEqual(1, runs);
            scene.Dispose();
            Submit(run);
            Assert.AreEqual(1, runs);
            menu.Close();
            seen = reads;
            yield return new WaitForSecondsRealtime(0.35f);
            Assert.AreEqual(seen, reads);
            Assert.IsFalse(stage.Document.enabled);
        }

        [UnityTest]
        public IEnumerator FieldsAndPresetsUseTheCurrentValueAndNeverWriteDuringRefresh()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var flag = true;
            var steps = 4;
            var slider = 30f;
            var selected = 0;
            var presets = 0;
            var menu = stage.Menu;
            menu.Register(new CheatRow("mix", "Tools", "Mix")
                .Inline(row => row.Switch("Enabled", () => flag, value => flag = value).Button("Reset", () => steps = 1))
                .Stepper("Steps", () => steps, n => steps = n, 1, 10)
                .Slider("Phase", 0, 360, () => slider, n => slider = n, new SliderBand(330, 60, Color.blue))
                .Dropdown("Mode", new[] { "A", "B" }, () => selected, n => selected = n)
                .Buttons(new[] { "Repeat" }, _ => presets++));
            menu.Open();
            yield return Frames();
            var root = stage.Root;
            Assert.AreEqual(2, root.Query(className: "cheats-band").ToList().Count);
            Assert.IsTrue(root.Q<Toggle>().value);
            Assert.AreEqual(30, root.Q<Slider>().value);
            Assert.IsFalse(menu.AnyCheatUsed);
            root.Q<Toggle>().value = false;
            Assert.IsFalse(flag);
            Assert.IsTrue(menu.AnyCheatUsed);
            root.Q<IntegerField>().value = 55;
            Assert.AreEqual(10, steps);
            root.Q<Slider>().value = 75;
            Assert.AreEqual(75, slider);
            var dropdown = root.Q(className: "cheats-dropdown");
            Submit(dropdown.Q<Button>("fold"));
            Submit(dropdown.Q("options").Query<Button>().ToList()[1]);
            Assert.AreEqual(1, selected);
            Assert.AreEqual(DisplayStyle.None, dropdown.Q("options").style.display.value);
            var repeat = root.Query<Button>().ToList().Single(b => b.Q<Label>("face")?.text == "Repeat");
            Submit(repeat);
            Submit(repeat);
            Assert.AreEqual(2, presets);
        }

        [UnityTest]
        public IEnumerator InsetFacesKeepTheFullHitAreaAndAnUnbrokenCurve()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            stage.Menu.Register(new CheatRow("run", "Tools", "Run").Button(() => { }));
            stage.Menu.Open();
            yield return Frames();
            var hit = stage.Root.Q<Button>(className: "cheats-button");
            var face = hit.Q<Label>("face");
            Assert.IsNotNull(face);
            Assert.AreEqual("Run", face.text);
            var box = hit.worldBound;
            Assert.GreaterOrEqual(box.height, 47.5f);
            Assert.AreEqual(3, face.worldBound.yMin - box.yMin, 0.5f);
            Assert.AreEqual(3, box.yMax - face.worldBound.yMax, 0.5f);
            Assert.AreSame(hit, hit.panel.Pick(new Vector2(box.center.x, box.yMin + 1)));
            Assert.AreSame(hit, hit.panel.Pick(box.center));
            Assert.AreEqual(0, hit.resolvedStyle.backgroundColor.a);
            Assert.AreEqual(0, hit.resolvedStyle.borderTopWidth);
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                CheckCorner(stage.Menu.Panel, face);
            }
            hit.Focus();
            yield return Frames();
            Assert.AreEqual(0, hit.resolvedStyle.borderTopWidth);
            Assert.Greater(face.resolvedStyle.borderTopColor.a, 0);
            Assert.AreEqual(face.resolvedStyle.borderTopColor, face.resolvedStyle.borderLeftColor);
            // UI Toolkit snaps the two-point ring to whole device pixels.
            var scale = stage.Menu.Panel.scale;
            Assert.AreEqual(2 * scale, face.resolvedStyle.borderLeftWidth * scale, 0.5f);
            hit.SetEnabled(false);
            yield return Frames();
            Assert.Less(face.resolvedStyle.opacity, 1);
        }

        [UnityTest]
        public IEnumerator AControlOnSeveralLinesKeepsItsButtonsApart(
            [Values("Choice", "Dropdown", "Inline", "Stepper")] string kind)
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            stage.Rotate();
            var labels = new[] { "x1", "x4", "x16", "x64", "x256", "x1024" };
            var row = new CheatRow("load", "Tools", "Load");
            stage.Menu.Register((kind switch
            {
                "Choice" => row.Choice("Amount", labels, () => 0, _ => { }),
                "Dropdown" => row.Dropdown("Amount", labels, () => 0, _ => { }),
                "Inline" => row.Inline(line =>
                {
                    foreach (var label in labels)
                    {
                        line.Button(label, () => { });
                    }
                }),
                _ => row.Stepper("Amount in every step", () => 0, _ => { })
            }).Button("Next", () => { }));
            stage.Menu.Open();
            yield return Frames();
            var controls = stage.Root.Q(className: "cheats-row").Q("controls");
            if (kind == "Dropdown")
            {
                var fold = controls.Q<Button>("fold");
                CheckFace(fold);
                Submit(fold);
                yield return Frames();
            }
            Assert.Greater(controls[0].layout.height, 60, "The control has to need several lines");
            var hits = controls.Query<Button>(className: "cheats-hit").ToList();
            var own = kind switch { "Stepper" => 2, "Dropdown" => labels.Length + 1, _ => labels.Length };
            Assert.AreEqual(own + 1, hits.Count);
            for (var i = 0; i < hits.Count; i++)
            {
                var face = CheckFace(hits[i]);
                for (var other = 0; other < i; other++)
                {
                    var covered = hits[other].Q<Label>(className: "cheats-face");
                    Assert.IsFalse(face.worldBound.Overlaps(covered.worldBound), $"{face.text} covers {covered.text}");
                }
            }
        }

        [UnityTest]
        public IEnumerator RemovingTheSceneReleasesBothCustomViewsAndBalancesTheHold()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var menu = stage.Menu;
            var holds = 0;
            menu.Opened += () => holds++;
            menu.Closed += () => holds--;
            var tree = Load<VisualTreeAsset>("Label.uxml");
            var row = new Counter();
            var panel = new Counter();
            Action mark = null;
            var owner = menu.Register(new CheatRow("extra", "Tools", "Extra").Custom(tree, (_, used) =>
                {
                    mark = used;
                    return row;
                }),
                Diagnostic.Panel("panel", "Panel", tree, _ => panel));
            menu.Open();
            yield return Frames();
            Assert.Greater(row.Reads, 0);
            Assert.AreEqual(1, holds);
            Submit(stage.Root.Q<Button>("Diagnostics"));
            yield return Frames();
            Assert.AreEqual(1, row.Releases);
            Assert.IsFalse(menu.AnyCheatUsed);
            mark();
            Assert.IsTrue(menu.AnyCheatUsed);
            Assert.Greater(panel.Reads, 0);
            owner.Dispose();
            Assert.AreEqual(1, panel.Releases);
            menu.Dispose();
            Assert.AreEqual(0, holds);
            Assert.AreEqual(1, panel.Releases);
        }

        [UnityTest]
        public IEnumerator MovingTheChipAreaFollowsTheGameWithoutReopening()
        {
            yield return new EnterPlayMode();
            var area = new Rect(0.25f, 0.1f, 0.75f, 0.9f);
            using var stage = new Stage(() => area);
            stage.Menu.RestoreStars(new[] { "system.frame" });
            yield return Frames();
            var root = stage.Root;
            var chip = root.Q(className: "cheats-chip");
            Assert.GreaterOrEqual(chip.worldBound.xMin, root.worldBound.width * area.x);
            Assert.GreaterOrEqual(chip.worldBound.yMin, root.worldBound.height * area.y);
            area = new Rect(0.5f, 0.3f, 0.5f, 0.7f);
            yield return new WaitForSecondsRealtime(0.4f);
            Assert.GreaterOrEqual(chip.worldBound.xMin, root.worldBound.width * area.x);
            Assert.GreaterOrEqual(chip.worldBound.yMin, root.worldBound.height * area.y);
            Assert.IsNull(root.panel.Pick(chip.worldBound.center));
            Assert.IsFalse(stage.Menu.IsOpen);
        }

        [UnityTest]
        public IEnumerator SearchOpensFromOtherTabsAndReturnsTheSpaceWhenDismissed()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            stage.Menu.Register(new CheatRow("a", "Tools", "First", "A").Button(() => { }),
                new CheatRow("b", "Tools", "Second", "B").Button(() => { }));
            stage.Menu.RestoreStars(new[] { "b" });
            stage.Menu.Open(MenuTab.Diagnostics);
            yield return Frames();
            var root = stage.Root;
            Submit(root.Q<Button>("Find"));
            yield return Frames();
            var tag = root.Query<Button>(className: "cheats-tag").ToList().Single(button => button.text == "A");
            Submit(tag);
            yield return Frames();
            Assert.AreEqual("a", root.Query(className: "cheats-row").ToList().Single().userData);
            Submit(root.Q<Button>("Find"));
            yield return Frames();
            Assert.IsNull(root.Q<TextField>("search"));
            Assert.IsNull(root.Q(className: "cheats-tags"));
            var rows = root.Query(className: "cheats-row").ToList();
            CollectionAssert.AreEqual(new[] { "b", "a" }, rows.Select(row => row.userData));
            Assert.AreEqual(1, root.Query(className: "cheats-group").ToList().Count);
            Submit(root.Q<Button>("Close"));
            Assert.IsFalse(stage.Menu.IsOpen);
            Assert.IsFalse(stage.Menu.AnyCheatUsed);
        }

        [UnityTest]
        public IEnumerator PickingStaysInsideTheSheetAndRotationKeepsTheFilterAndSize()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            stage.Menu.Register(new CheatRow("first", "Tools", "First", "A").Button(() => { }),
                new CheatRow("second", "Tools", "Second", "B").Button(() => { }));
            stage.Menu.Open();
            yield return Frames();
            var root = stage.Root;
            var sheet = root.Q("sheet");
            Assert.IsNull(root.panel.Pick(new Vector2(12, 12)));
            Assert.IsNotNull(root.panel.Pick(sheet.worldBound.center));
            Assert.IsFalse(stage.Menu.ContainsScreenPoint(new Vector2(30, 375)));
            Assert.IsTrue(stage.Menu.ContainsScreenPoint(new Vector2(1100, 375)));
            var close = root.Q<Button>("Close");
            Assert.AreEqual("Close", close.tooltip);
            Assert.IsTrue(string.IsNullOrEmpty(close.text));
            Assert.AreEqual(48, close.layout.width, 0.5f);
            Assert.AreEqual(48, close.layout.height, 0.5f);
            Assert.IsNull(root.Q<TextField>("search"));
            Submit(root.Q<Button>("Find"));
            root.Q<TextField>("search").value = "first";
            yield return Frames();
            Assert.AreEqual(1, root.Query(className: "cheats-row").ToList().Count);
            var group = root.Q<Button>(className: "cheats-group");
            Submit(group);
            yield return Frames();
            Assert.IsNull(root.Q(className: "cheats-row"));
            stage.Rotate();
            yield return new WaitForSecondsRealtime(0.4f);
            yield return Frames();
            Assert.AreEqual("first", stage.Root.Q<TextField>("search").value);
            Assert.IsNull(stage.Root.Q(className: "cheats-row"));
            Assert.Greater(stage.Root.Q("sheet").layout.y, 100);
            var handle = stage.Root.Q("handle");
            Assert.GreaterOrEqual(handle.layout.height, 47.5f);
            Assert.IsNull(stage.Root.panel.Pick(new Vector2(50, 20)));
            Assert.IsTrue(stage.Menu.ContainsScreenPoint(new Vector2(375, 100)));
            Assert.IsFalse(stage.Menu.ContainsScreenPoint(new Vector2(375, 1200)));
            var from = handle.worldBound.center;
            var to = from - Vector2.up * 70;
            var height = sheet.layout.height;
            Touch(root, from, TouchPhase.Began);
            Touch(root, to, TouchPhase.Moved);
            Touch(root, to, TouchPhase.Ended);
            yield return Frames();
            Assert.AreEqual(height + 70, sheet.layout.height, 1);
            stage.Menu.Close();
            stage.Menu.Open();
            yield return Frames();
            Assert.AreEqual(height + 70, stage.Root.Q("sheet").layout.height, 1);
        }

        [UnityTest]
        public IEnumerator SignedStepsClampAndAFoldKeepsNavigationFocus()
        {
            yield return new EnterPlayMode();
            using var stage = new Stage();
            var count = int.MinValue;
            stage.Menu.Register(new CheatRow("level", "Progress", "Level")
                .Stepper("Level", () => count, n => count = n));
            stage.Menu.Open();
            yield return Frames();
            var root = stage.Root;
            var row = root.Q(className: "cheats-row");
            Assert.AreEqual(int.MinValue, row.Q<IntegerField>().value);
            Submit(row.Q<Button>("less"));
            Assert.IsFalse(stage.Menu.AnyCheatUsed);
            Submit(row.Q<Button>("more"));
            Assert.AreEqual(int.MinValue + 1, count);
            Assert.IsTrue(stage.Menu.AnyCheatUsed);
            var fold = root.Q<Button>("fold");
            fold.Focus();
            Submit(fold);
            yield return Frames();
            Assert.IsNull(root.Q(className: "cheats-row"));
            Assert.AreSame(root.Q<Button>("fold"), root.focusController.focusedElement);
            using var cancel = NavigationCancelEvent.GetPooled();
            cancel.target = root.Q<Button>("fold");
            root.Q<Button>("fold").SendEvent(cancel);
            Assert.IsFalse(stage.Menu.IsOpen);
        }

        private static Label CheckFace(Button hit)
        {
            var face = hit.Q<Label>(className: "cheats-face");
            var box = hit.worldBound;
            Assert.AreEqual(48, box.height, 0.5f, face.text);
            Assert.AreEqual(3, face.worldBound.yMin - box.yMin, 0.5f, face.text);
            Assert.AreEqual(3, box.yMax - face.worldBound.yMax, 0.5f, face.text);
            return face;
        }

        private static void CheckCorner(PanelSettings panel, VisualElement face)
        {
            var target = panel.targetTexture;
            var scale = panel.scale;
            var radius = Mathf.RoundToInt(face.resolvedStyle.borderTopLeftRadius * scale);
            Assert.Greater(radius, 4);
            var previous = RenderTexture.active;
            var image = new Texture2D(radius + 4, radius, TextureFormat.RGB24, false);
            try
            {
                RenderTexture.active = target;
                var left = Mathf.RoundToInt(face.worldBound.xMin * scale);
                var top = target.height - Mathf.RoundToInt(face.worldBound.yMin * scale);
                image.ReadPixels(new Rect(left, top - radius, image.width, radius), 0, 0);
                var outside = image.GetPixel(0, radius - 1).b;
                var inside = image.GetPixel(radius, 0).b;
                Assert.Greater(inside, outside);
                // A rounded corner crosses the fill threshold only once on each scan line.
                for (var y = 1; y < radius - 1; y++)
                {
                    var entered = false;
                    for (var x = 0; x < image.width; x++)
                    {
                        var filled = image.GetPixel(x, y).b > (inside + outside) / 2;
                        if (entered && !filled)
                        {
                            Assert.Fail($"Gap in the rounded face at {x}, {y}");
                        }
                        entered |= filled;
                    }
                }
            }
            finally
            {
                RenderTexture.active = previous;
                Object.Destroy(image);
            }
        }

        private static void AddRows(CheatMenu menu)
        {
            menu.Register(Enumerable.Range(0, 15).Select(i =>
                new CheatRow("row" + i, "Tools", "Row " + i).Button(() => { })));
        }

        private static MenuEntry[] Rows(string name) => Enumerable.Range(0, 15).Select(i =>
            (MenuEntry)new CheatRow(name + i, "Tools", "Row " + i).Button(() => { })).ToArray();

        private static string[] Headings(VisualElement root) => root.Query<Label>(className: "cheats-context").ToList()
            .Select(label => label.text).ToArray();

        private static object FirstRow(VisualElement root) => root.Q(className: "cheats-row").userData;

        private static void Touch(VisualElement root, Vector2 position, TouchPhase phase, int id = 0)
        {
            var touch = new Touch { fingerId = id, position = position, rawPosition = position, phase = phase };
            using EventBase pointer = phase switch
            {
                TouchPhase.Began => PointerDownEvent.GetPooled(touch, EventModifiers.None),
                TouchPhase.Moved => PointerMoveEvent.GetPooled(touch, EventModifiers.None),
                TouchPhase.Canceled => PointerCancelEvent.GetPooled(touch, EventModifiers.None),
                _ => PointerUpEvent.GetPooled(touch, EventModifiers.None)
            };
            root.panel.visualTree.SendEvent(pointer);
        }

        private static T Load<T>(string file) where T : Object => AssetDatabase.LoadAssetAtPath<T>(Look + file);

        private static IEnumerator Frames()
        {
            for (var i = 0; i < 5; i++)
            {
                yield return null;
            }
        }

        private static void Submit(VisualElement element)
        {
            Assert.IsNotNull(element);
            using var submit = NavigationSubmitEvent.GetPooled();
            submit.target = element;
            element.SendEvent(submit);
        }

        private sealed class Counter : ICheatBinding
        {
            internal int Reads;
            internal int Releases;

            public void Refresh() => Reads++;
            public void Dispose() => Releases++;
        }

        private sealed class Stage : IDisposable
        {
            private readonly RenderTexture _landscape = new(1334, 750, 24);
            private readonly RenderTexture _portrait = new(750, 1334, 24);

            internal CheatMenu Menu { get; }
            internal UIDocument Document => Menu.Document;
            internal VisualElement Root => Document.rootVisualElement;

            internal Stage(Func<Rect> area = null, Action<string> warn = null, int dpi = 326)
            {
                Menu = CheatMenu.Create(Load<CheatSkin>("Default.asset"),
                    new CheatOptions { Dpi = dpi, UiPercent = 130, ChipArea = area, Log = warn });
                Menu.Panel.targetTexture = _landscape;
            }

            public void Dispose()
            {
                Menu.Dispose();
                Object.Destroy(_landscape);
                Object.Destroy(_portrait);
            }

            internal void Rotate() => Menu.Panel.targetTexture = _portrait;
        }
    }
}
