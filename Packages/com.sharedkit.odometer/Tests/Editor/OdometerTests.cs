using System.Collections;
using NUnit.Framework;
using TMPro;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shared.Odometer.Tests
{
    public class OdometerTests
    {
        [UnityTest]
        public IEnumerator InactiveTextSnapsThenRollsTheNextChange()
        {
            yield return new EnterPlayMode();
            var canvas = new GameObject("Canvas", typeof(Canvas));
            try
            {
                canvas.GetComponent<Canvas>().renderMode = RenderMode.ScreenSpaceOverlay;
                var child = new GameObject("Counter", typeof(RectTransform));
                child.transform.SetParent(canvas.transform, false);
                var text = child.AddComponent<TextMeshProUGUI>();
                text.enabled = false;
                var counter = child.AddComponent<RollingCounter>();
                counter.SetThousands(5);
                counter.SetThousands(10);
                yield return null;
                text.enabled = true;
                yield return null;
                Assert.AreEqual("10", text.text);
                counter.SetThousands(9);
                var rolled = false;
                var deadline = Time.realtimeSinceStartup + 3;
                while (Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                    if (text.text != "9" || text.textInfo.characterCount != 1)
                    {
                        continue;
                    }
                    var alpha = text.textInfo.meshInfo[0].colors32[0].a;
                    if (alpha == 255 && rolled)
                    {
                        break;
                    }
                    rolled |= alpha < 255;
                }
                Assert.IsTrue(rolled);
                Assert.AreEqual(255, text.textInfo.meshInfo[0].colors32[0].a);
            }
            finally
            {
                Object.Destroy(canvas);
            }
        }

        [UnityTest]
        public IEnumerator LivePanelReversesIconsAndSettlesRapidUpdates()
        {
            yield return new EnterPlayMode();
            using (var panel = new TestPanel())
            {
                var host = new VisualElement();
                var first = new VisualElement();
                var second = new VisualElement();
                var label = new Label();
                label.style.unityFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                label.style.unityTextAlign = TextAnchor.MiddleCenter;
                label.style.fontSize = 20;
                host.style.height = label.style.height = 32;
                panel.Root.Add(host);
                host.Add(first);
                host.Add(second);
                panel.Root.Add(label);
                using var icons = new IconDrum(host, first, second, 0.6f);
                using var digits = new NumberDrum(label, 0.6f);
                icons.Show(false);
                digits.Show("9%");
                yield return null;
                yield return null;
                icons.Show(true);
                digits.Show("10%");
                Assert.AreEqual(0, label.childCount);
                var previous = (Label)label.parent[2];
                var punctuation = -1;
                var number = -1;
                previous.PostProcessTextVertices += glyphs =>
                {
                    foreach (var glyph in glyphs)
                    {
                        if (glyph.textRange.start == 1)
                        {
                            punctuation = glyph.vertices[0].tint.a;
                        }
                        else
                        {
                            number = glyph.vertices[0].tint.a;
                        }
                    }
                };
                var deadline = Time.realtimeSinceStartup + 3;
                while (second.style.opacity.value < 0.2f && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                var height = second.style.scale.value.value.y;
                Assert.That(height, Is.InRange(0.01f, 0.99f));
                icons.Show(false);
                Assert.AreEqual(height, second.style.scale.value.value.y, 0.001f);
                digits.Show("11%");
                Assert.AreEqual("11%", label.text);
                Assert.AreEqual(0, punctuation);
                Assert.Greater(number, 0);
                Assert.AreEqual("9%", previous.text);
                Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);
                while (previous.style.display.value == DisplayStyle.Flex && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.AreEqual(DisplayStyle.None, previous.style.display.value);
                Assert.AreEqual(1, first.style.opacity.value, 0.001f);
            }
        }

        [UnityTest]
        public IEnumerator DetachingMidRollLeavesStylesAloneUntilReattach()
        {
            yield return new EnterPlayMode();
            using var panel = new TestPanel();
            var view = new VisualElement();
            var first = new VisualElement();
            var second = new VisualElement();
            var label = new Label();
            view.style.height = label.style.height = 32;
            view.Add(first);
            view.Add(second);
            view.Add(label);
            panel.Root.Add(view);
            using var icons = new IconDrum(view, first, second);
            using var digits = new NumberDrum(label);
            icons.Show(false);
            digits.Show("9");
            yield return null;
            yield return null;

            icons.Show(true);
            digits.Show("10");
            var previous = (Label)view[3];
            Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);
            var opacity = second.style.opacity.value;
            Assert.Less(opacity, 1);
            view.RemoveFromHierarchy();
            Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value, "Wrote display during detach");
            Assert.AreEqual(opacity, second.style.opacity.value);
            digits.Show("11");
            icons.Show(false, animate: false);
            Assert.AreEqual(opacity, second.style.opacity.value);
            Assert.AreEqual("11", label.text);
            Assert.AreEqual("9", previous.text);
            Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);

            panel.Root.Add(view);
            Assert.AreEqual(DisplayStyle.None, previous.style.display.value);
            Assert.AreEqual(1, first.style.opacity.value);
            Assert.AreEqual(0, second.style.opacity.value, 0.001f);
            yield return null;
            digits.Show("12");
            Assert.AreEqual("11", previous.text);
            Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);
            label.RemoveFromHierarchy();
            Assert.IsNull(previous.parent, "The old digits must not stay on screen without the label");
            Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);
            view.Add(label);
            yield return null;
            digits.Show("13");
            Assert.AreEqual("12", previous.text);
            icons.Show(true);
            view.RemoveFromHierarchy();
            label.RemoveFromHierarchy();
            Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);
            panel.Root.Add(view);
            Assert.AreEqual(DisplayStyle.None, previous.style.display.value, "The label left while off panel");
            Assert.AreEqual(1, second.style.opacity.value);

            view.Add(label);
            yield return null;
            digits.Show("14");
            Assert.AreEqual("13", previous.text);
            view.Clear();
            Assert.IsNull(previous.parent);
            Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);
        }

        [UnityTest]
        public IEnumerator IconsReturnSettledWhenDisposedOffPanel()
        {
            yield return new EnterPlayMode();
            using var panel = new TestPanel();
            var host = new VisualElement();
            var first = new VisualElement();
            var second = new VisualElement();
            host.style.height = 32;
            host.Add(first);
            host.Add(second);
            panel.Root.Add(host);
            using (var icons = new IconDrum(host, first, second))
            {
                icons.Show(false);
                yield return null;
                yield return null;
                icons.Show(true);
                host.RemoveFromHierarchy();
                Assert.Less(second.style.opacity.value, 1, "The roll must still be unfinished");
            }

            panel.Root.Add(host);
            Assert.AreEqual(0, first.style.opacity.value, 0.001f);
            Assert.AreEqual(1, second.style.opacity.value);
            Assert.AreEqual(1, second.style.scale.value.value.y);
            Assert.AreEqual(0, second.style.translate.value.y.value);
        }

        [TestCase(int.MinValue, true, "-2,147,483,648")]
        [TestCase(int.MaxValue, false, "2147483647")]
        [TestCase(-1000, false, "-1000")]
        [TestCase(0, true, "0")]
        public void FormatKeepsPrefixAndSign(int value, bool separators, string expected)
        {
            var buffer = new char[32];
            buffer[0] = '$';
            var length = CounterFormat.Write(value, buffer, separators, 1);
            Assert.AreEqual("$" + expected, new string(buffer, 0, length + 1));
        }

        [Test]
        public void FacesMeetSymmetricallyAndFlattenAtTheRim()
        {
            var incoming = new DrumPose(0.5f);
            var outgoing = new DrumPose(-0.5f);
            Assert.AreEqual(-outgoing.Offset, incoming.Offset);
            Assert.AreEqual(outgoing.Height, incoming.Height);
            Assert.AreEqual(1, incoming.Offset * incoming.Offset + incoming.Height * incoming.Height, 0.0001f);
            Assert.Less(new DrumPose(1).Opacity, 0.001f);
            Assert.AreEqual(1, new DrumPose(0).Height);
        }

        [Test]
        public void DetachedLabelsSettleAndReleaseTheirOverlay()
        {
            var label = new Label();
            using (var drum = new NumberDrum(label))
            {
                drum.Show("9%");
                drum.Show("10%");
                drum.Show("0%", -1);
                Assert.AreEqual("0%", label.text);
            }
            Assert.AreEqual(0, label.childCount);
            Assert.IsNull(label.PostProcessTextVertices);
        }

        [Test]
        public void DetachedIconsSnapToLatestState()
        {
            var host = new VisualElement();
            var a = new VisualElement();
            var b = new VisualElement();
            host.Add(a);
            host.Add(b);
            using var drum = new IconDrum(host, a, b);
            drum.Show(false);
            drum.Show(true);
            Assert.AreEqual(0, a.style.opacity.value, 0.001f);
            Assert.AreEqual(1, b.style.opacity.value);
        }

        private sealed class TestPanel : System.IDisposable
        {
            private readonly PanelSettings _settings = ScriptableObject.CreateInstance<PanelSettings>();
            private readonly ThemeStyleSheet _theme = ScriptableObject.CreateInstance<ThemeStyleSheet>();
            private readonly GameObject _owner = new GameObject("Odometer");

            internal VisualElement Root { get; }

            internal TestPanel()
            {
                _settings.themeStyleSheet = _theme;
                var document = _owner.AddComponent<UIDocument>();
                document.panelSettings = _settings;
                Root = document.rootVisualElement;
            }

            public void Dispose()
            {
                Object.Destroy(_owner);
                Object.Destroy(_settings);
                Object.Destroy(_theme);
            }
        }
    }
}
