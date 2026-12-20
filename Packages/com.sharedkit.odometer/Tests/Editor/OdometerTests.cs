using System.Collections;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace Shared.Odometer.Tests
{
    public class OdometerTests
    {
        [UnityTest]
        public IEnumerator LivePanelReversesIconsAndSettlesRapidUpdates()
        {
            yield return new EnterPlayMode();
            var settings = ScriptableObject.CreateInstance<PanelSettings>();
            var gameObject = new GameObject("Odometer");
            try
            {
                var document = gameObject.AddComponent<UIDocument>();
                document.panelSettings = settings;
                var host = new VisualElement();
                var first = new VisualElement();
                var second = new VisualElement();
                var label = new Label();
                host.style.height = label.style.height = 32;
                document.rootVisualElement.Add(host);
                host.Add(first);
                host.Add(second);
                document.rootVisualElement.Add(label);
                using var icons = new IconDrum(host, first, second, 0.6f);
                using var digits = new NumberDrum(label, 0.6f);
                icons.Show(false);
                digits.Show("9%");
                yield return null;
                yield return null;
                icons.Show(true);
                digits.Show("10%");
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
                var previous = (Label)label[0];
                Assert.AreEqual("9%", previous.text);
                Assert.AreEqual(DisplayStyle.Flex, previous.style.display.value);
                while (previous.style.display.value == DisplayStyle.Flex && Time.realtimeSinceStartup < deadline)
                {
                    yield return null;
                }
                Assert.AreEqual(DisplayStyle.None, previous.style.display.value);
                Assert.AreEqual(1, first.style.opacity.value, 0.001f);
            }
            finally
            {
                Object.Destroy(gameObject);
                Object.Destroy(settings);
            }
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
    }
}
