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
        private static readonly HapticPattern Press = new(new HapticPulse(HapticPrimitive.LowTick, 1f, 14),
            new HapticPulse(HapticPrimitive.Click, 0.4f, 20));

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
        public void AnUrgentPulse_ReplacesAStrongerOne_AndIsNotCutShort()
        {
            var refusal = new HapticPulse(HapticPrimitive.Thud, 0.8f, 60);
            haptics.Play(Press);

            Assert.That(haptics.Play(refusal), Is.False, "Weaker than the press");
            Assert.That(haptics.Play(refusal, urgent: true), Is.True);
            Assert.That(haptics.Play(Press), Is.False, "Stronger, but not urgent");
            Assert.That(haptics.Play(refusal, urgent: true), Is.True, "Refused again");

            now += 0.061;
            Assert.That(haptics.Play(Press), Is.True, "Once it ends");
        }

        [Test]
        public void ARefusal_IsNotCutShort_ForAsLongAsTheMotorReallyTakes()
        {
            var refusal = new HapticPulse(HapticPrimitive.Thud, 0.8f, 60);
            output.Real = 300;
            haptics.Play(refusal, urgent: true);

            now += 0.061;
            Assert.That(haptics.Play(Press), Is.False);

            now += 0.24;
            Assert.That(haptics.Play(Press), Is.True);

            now += 1;
            output.Real = 20;
            haptics.Play(refusal, urgent: true);
            now += 0.05;
            Assert.That(haptics.Play(Press), Is.False, "Not shorter than it asks");
        }

        [Test]
        public void APattern_RunsAsLongAsTheMotorReallyTakes()
        {
            output.Real = 70;
            haptics.Play(Press);

            now += 0.069;
            Assert.That(haptics.Play(Tick), Is.False);

            now += 0.002;
            Assert.That(haptics.Play(Tick), Is.True);
        }

        [TestCase(HapticPrimitive.Click, 30)]
        [TestCase(HapticPrimitive.Thud, 31)]
        [TestCase(HapticPrimitive.Spin, 31)]
        [TestCase(HapticPrimitive.QuickRise, 30)]
        [TestCase(HapticPrimitive.SlowRise, 30)]
        [TestCase(HapticPrimitive.QuickFall, 30)]
        [TestCase(HapticPrimitive.Tick, 30)]
        [TestCase(HapticPrimitive.LowTick, 31)]
        public void Android_KnowsAPrimitive_FromItsOwnVersionOn(HapticPrimitive primitive, int first)
        {
            Assert.That(AndroidPrimitives.Knows(first - 1, primitive), Is.False);
            Assert.That(AndroidPrimitives.Knows(first, primitive), Is.True);
        }

        [Test]
        public void Android_KnowsNoBlastOrSwell()
        {
            Assert.That(AndroidPrimitives.Knows(99, HapticPrimitive.Blast), Is.False);
            Assert.That(AndroidPrimitives.Knows(99, HapticPrimitive.Swell), Is.False);
        }

        [Test]
        public void AnUrgentPulse_StaysSilentAtIntensityZero()
        {
            haptics.Intensity = 0f;

            Assert.That(haptics.Play(Knock, urgent: true), Is.False);
            Assert.That(output.Played, Is.Empty);
        }

        [Test]
        public void APattern_PlaysItsPulsesInOrder_TimesTheIntensity()
        {
            haptics.Intensity = 0.5f;

            Assert.That(haptics.Play(Press), Is.True);

            Assert.That(output.Patterns, Is.EqualTo(new[] { (Press, 0.5f) }), "In one call");
            ((IHapticsOutput)new PlainOutput(output)).Play(Press, 0.5f);
            Assert.That(output.Played, Is.EqualTo(new[] { (HapticPrimitive.LowTick, 0.5f, 34) }), "The strongest, for all of it");
            Assert.That(((IHapticsOutput)new PlainOutput(output)).MillisecondsOf(Press), Is.EqualTo(34));
        }

        [Test]
        public void APattern_RunsAsLongAsItsPulsesTogether_AsStrongAsItsStrongest()
        {
            haptics.Play(Press);

            now += 0.03;
            Assert.That(haptics.Play(new HapticPulse(HapticPrimitive.Thud, 0.9f, 50)), Is.False);

            now += 0.005;
            Assert.That(haptics.Play(new HapticPulse(HapticPrimitive.Thud, 0.9f, 50)), Is.True);
        }

        [Test]
        public void APatternWithNothingToPlay_PlaysNothing()
        {
            Assert.That(haptics.Play(new HapticPattern()), Is.False);
            Assert.That(haptics.Play(new HapticPattern(new HapticPulse(HapticPrimitive.Click, 0f, 20),
                new HapticPulse(HapticPrimitive.Click, 1f, 0))), Is.False);
            Assert.That(output.Patterns, Is.Empty);
        }

        [Test]
        public void APatternAsAWaveform_KeepsEachPulsesLengthAndStrength()
        {
            var pattern = new HapticPattern(new HapticPulse(HapticPrimitive.LowTick, 1f, 14), new HapticPulse(HapticPrimitive.Click, 0f, 20),
                new HapticPulse(HapticPrimitive.Click, 0.4f, 20), new HapticPulse(HapticPrimitive.Swell, 1f, 50));

            PatternWaveform.Build(pattern, 0.5f, out var timings, out var amplitudes);

            Assert.That(timings, Is.EqualTo(new long[] { 14, 20, 25, 25 }));
            Assert.That(amplitudes, Is.EqualTo(new[] { 128, 51, 64, 128 }));
        }

        [Test]
        public void APatternOnAMotorWithOneStrength_IsShorterWhereItIsWeaker()
        {
            Assert.That(Press.ShortenedMilliseconds(1f), Is.EqualTo(22));
            Assert.That(Press.ShortenedMilliseconds(0.5f), Is.EqualTo(11));
            Assert.That(Press.ShortenedMilliseconds(0.001f), Is.EqualTo(1));
        }

        [Test]
        public void Playing_AllocatesNothing()
        {
            var silent = new Haptics(new SilentHapticsOutput(true), () => 0.0);

            Assert.That(() =>
            {
                silent.Play(Press);
                silent.Play(Knock, urgent: true);
            }, UnityEngine.TestTools.Constraints.ConstraintExtensions.AllocatingGCMemory(Is.Not));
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

            public readonly List<(HapticPattern Pattern, float Scale)> Patterns = new();

            public bool Supported { get; set; }

            // How long the motor takes for anything; 0 as long as it is asked to.
            public int Real { get; set; }

            public void Play(HapticPrimitive primitive, float scale, int milliseconds)
            {
                Played.Add((primitive, scale, milliseconds));
            }

            public int MillisecondsOf(in HapticPulse pulse) => Real > 0 ? Real : pulse.Milliseconds;

            public int MillisecondsOf(HapticPattern pattern) => Real > 0 ? Real : pattern.Milliseconds;

            public void Play(HapticPattern pattern, float scale)
            {
                Patterns.Add((pattern, scale));
            }
        }

        // One that says nothing about patterns.
        private sealed class PlainOutput : IHapticsOutput
        {
            private readonly FakeOutput into;

            public PlainOutput(FakeOutput into)
            {
                this.into = into;
            }

            public bool Supported => true;

            public void Play(HapticPrimitive primitive, float scale, int milliseconds)
            {
                into.Play(primitive, scale, milliseconds);
            }
        }
    }
}
