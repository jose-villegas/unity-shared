using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;

namespace Shared.Haptics.Tests
{
    public class HapticsTests
    {
        private static readonly HapticPulse Knock = new(HapticPrimitive.Thud, 1f, 100);
        private static readonly HapticPulse Tick = new(HapticPrimitive.Tick, 0.4f, 10);

        private FakeOutput output;
        private double now;
        private Haptics haptics;

        [SetUp]
        public void SetUp()
        {
            output = new FakeOutput { Supported = true };
            now = 10.0;
            haptics = new Haptics(output, () => now);
        }

        [Test]
        public void APulse_PlaysAtItsStrengthTimesTheIntensity()
        {
            haptics.Intensity = 0.5f;

            Assert.That(haptics.Play(Knock), Is.True);

            Assert.That(output.Played, Has.Count.EqualTo(1));
            Assert.That(output.Played[0].Primitive, Is.EqualTo(HapticPrimitive.Thud));
            Assert.That(output.Played[0].Scale, Is.EqualTo(0.5f));
            Assert.That(output.Played[0].Milliseconds, Is.EqualTo(100));
        }

        [Test]
        public void IntensityZero_PlaysNothing()
        {
            haptics.Intensity = 0f;

            Assert.That(haptics.Play(Knock), Is.False);
            Assert.That(output.Played, Is.Empty);
        }

        [Test]
        public void ThePulseWithNoStrengthOrLength_PlaysNothing()
        {
            Assert.That(haptics.Play(new HapticPulse(HapticPrimitive.Click, 0f, 20)), Is.False);
            Assert.That(haptics.Play(new HapticPulse(HapticPrimitive.Click, 1f, 0)), Is.False);
            Assert.That(output.Played, Is.Empty);
        }

        [Test]
        public void ADeviceWithoutVibration_PlaysNothing()
        {
            output.Supported = false;

            Assert.That(haptics.Supported, Is.False);
            Assert.That(haptics.Play(Knock), Is.False);
            Assert.That(output.Played, Is.Empty);
        }

        [Test]
        public void TheIntensity_StaysFromZeroToOne()
        {
            haptics.Intensity = 3f;
            Assert.That(haptics.Intensity, Is.EqualTo(1f));

            haptics.Intensity = -1f;
            Assert.That(haptics.Intensity, Is.EqualTo(0f));
        }

        [Test]
        public void AWeakerPulse_IsDroppedWhileAStrongerOneRuns_AndPlaysOnceItEnds()
        {
            haptics.Play(Knock);

            now += 0.05;
            Assert.That(haptics.Play(Tick), Is.False);

            now += 0.06;
            Assert.That(haptics.Play(Tick), Is.True);
            Assert.That(output.Played, Has.Count.EqualTo(2));
        }

        [Test]
        public void AStrongerPulse_CutsAWeakerOneShort()
        {
            haptics.Play(new HapticPulse(HapticPrimitive.Spin, 0.3f, 500));

            now += 0.01;

            Assert.That(haptics.Play(Knock), Is.True);
            Assert.That(output.Played, Has.Count.EqualTo(2));
        }

        [Test]
        public void AnEqualPulse_PlaysAgain()
        {
            haptics.Play(Tick);

            Assert.That(haptics.Play(Tick), Is.True);
        }

        [Test]
        public void ABlast_LastsItsWholeLength_StrongAtFirst_ThenFades()
        {
            ShapedWaveform.Build(HapticPrimitive.Blast, 0.8f, 500, out var timings, out var amplitudes);

            Assert.That(timings.Sum(), Is.EqualTo(500));
            Assert.That(amplitudes, Has.Length.EqualTo(timings.Length));
            Assert.That(amplitudes[0], Is.EqualTo(204));
            Assert.That(amplitudes, Is.Ordered.Descending);
            Assert.That(amplitudes[^1], Is.InRange(1, 20));
        }

        [Test]
        public void ASwell_LastsItsWholeLength_AndRisesToItsStrengthAtItsEnd()
        {
            ShapedWaveform.Build(HapticPrimitive.Swell, 0.8f, 200, out var timings, out var amplitudes);

            Assert.That(timings.Sum(), Is.EqualTo(200));
            Assert.That(amplitudes, Is.Ordered.Ascending);
            Assert.That(amplitudes[0], Is.InRange(1, 40));
            Assert.That(amplitudes[^1], Is.EqualTo(204));
        }

        [TestCase(1, 25)]
        [TestCase(160, 150)]
        [TestCase(165, 175)]
        [TestCase(500, 500)]
        public void AShapedPulse_LastsTheNearestWholeSteps_AtLeastOne(int asked, int played)
        {
            Assert.That(ShapedWaveform.WholeSteps(asked), Is.EqualTo(played));
        }

        [Test]
        public void InTheEditor_ThePlatformsHapticsAreSupportedAndSilent()
        {
            Assert.That(HapticsOutputs.ForThisPlatform, Is.InstanceOf<SilentHapticsOutput>());
            Assert.That(new Haptics().Supported, Is.True);
        }

        [Test]
        public void TheAndroidLibrary_AsksForTheVibratePermission()
        {
            var package = UnityEditor.PackageManager.PackageInfo.FindForAssembly(typeof(Haptics).Assembly);
            var manifest = File.ReadAllText(Path.Combine(package.resolvedPath,
                "Runtime/Plugins/Android/SharedKitHaptics.androidlib/AndroidManifest.xml"));

            Assert.That(manifest, Does.Contain("android.permission.VIBRATE"));
        }

        private sealed class FakeOutput : IHapticsOutput
        {
            public readonly List<(HapticPrimitive Primitive, float Scale, int Milliseconds)> Played = new();

            public bool Supported { get; set; }

            public void Play(HapticPrimitive primitive, float scale, int milliseconds)
            {
                Played.Add((primitive, scale, milliseconds));
            }
        }
    }
}
