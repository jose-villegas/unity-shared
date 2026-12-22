using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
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
            var owner = menu.Register(new CheatRow("extra", "Tools", "Extra").Custom(tree, (_, _) => row),
                Diagnostic.Panel("panel", "Panel", tree, _ => panel));
            menu.Open();
            yield return Frames();
            Assert.Greater(row.Reads, 0);
            Assert.AreEqual(1, holds);
            Submit(stage.Root.Q<Button>("Diagnostics"));
            yield return Frames();
            Assert.AreEqual(1, row.Releases);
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

        private static void Touch(VisualElement root, Vector2 position, TouchPhase phase)
        {
            var touch = new Touch { fingerId = 0, position = position, rawPosition = position, phase = phase };
            using EventBase pointer = phase switch
            {
                TouchPhase.Began => PointerDownEvent.GetPooled(touch, EventModifiers.None),
                TouchPhase.Moved => PointerMoveEvent.GetPooled(touch, EventModifiers.None),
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

            internal Stage(Func<Rect> area = null)
            {
                Menu = CheatMenu.Create(Load<CheatSkin>("Default.asset"),
                    new CheatOptions { Dpi = 326, UiPercent = 130, ChipArea = area });
                Menu.Panel.targetTexture = _landscape;
            }

            internal CheatMenu Menu { get; }
            internal UIDocument Document => Menu.Document;
            internal VisualElement Root => Document.rootVisualElement;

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
