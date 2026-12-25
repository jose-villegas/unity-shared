using System;
using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Shared.Logging;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.TestTools.Constraints;
using Is = UnityEngine.TestTools.Constraints.Is;

namespace Shared.Sound.Tests
{
    public class SoundPlayerTests : PlayModeTest
    {
        private const string Scene = "Packages/com.sharedkit.sound/Tests/Editor/Empty.unity";
        private const int Voices = 4;

        private readonly List<string> warnings = new();
        private Action<string, LogType, string> write;
        private Store store;
        private SoundPlayer player;

        protected override void SetUp()
        {
            warnings.Clear();
            write = PackageLog.Write;
            PackageLog.Write = (_, _, message) => warnings.Add(message);
            store = new Store();
            player = new SoundPlayer(Voices, store, "Effects", "Ambience");
        }

        protected override void TearDown()
        {
            player.Dispose();
            PackageLog.Write = write;
        }

        [Test]
        public void APlay_SoundsAtItsVolumePitchAndPan()
        {
            store.Saved["Ambience"] = 0.5f;
            player.Dispose();
            player = new SoundPlayer(Voices, store, "Effects", "Ambience");

            var source = SourceOf(player.Play(new Sound { Clip = Clip(), Group = "Ambience", Volume = 0.8f }, 0.5f, 2f, -0.25f));

            Assert.IsTrue(source.isPlaying);
            Assert.AreEqual(0.2f, source.volume, 0.0001f);
            Assert.AreEqual(2f, source.pitch, 0.0001f);
            Assert.AreEqual(-0.25f, source.panStereo, 0.0001f);
            Assert.AreEqual(0f, source.spatialBlend);
        }

        [Test]
        public void PitchVariation_StaysInItsRange_AndLeavesTheGamesRandomAlone()
        {
            var sound = new Sound { Clip = Clip(), PitchVariation = 0.1f };
            var state = UnityEngine.Random.state;
            var lowest = float.MaxValue;
            var highest = 0f;
            for (var i = 0; i < 100; i++)
            {
                var pitch = SourceOf(player.Play(sound, pitch: 2f)).pitch;
                lowest = Mathf.Min(lowest, pitch);
                highest = Mathf.Max(highest, pitch);
            }

            Assert.That(lowest, Is.InRange(1.8f, 1.95f));
            Assert.That(highest, Is.InRange(2.05f, 2.2f));
            Assert.AreEqual(state, UnityEngine.Random.state);
        }

        [UnityTest]
        public IEnumerator Spacing_DropsPlaysAskedForTooSoon_WhateverTheTimeScale()
        {
            var sound = new Sound { Clip = Clip(), Spacing = 0.2f };
            var other = new Sound { Clip = sound.Clip, Spacing = 0.2f };
            foreach (var scale in new[] { 0f, 50f })
            {
                Time.timeScale = scale;
                var until = Time.unscaledTimeAsDouble + 0.2;
                Assert.IsTrue(player.Play(sound).IsValid);
                Assert.IsTrue(player.Play(other).IsValid, "each sound has its own");
                yield return null;
                yield return null;
                if (Time.unscaledTimeAsDouble < until)
                {
                    Assert.IsFalse(player.Play(sound).IsValid, "too soon at scale " + scale);
                }

                for (var soon = Soon(); Still(Time.unscaledTimeAsDouble < until, soon);)
                {
                    yield return null;
                }
            }

            Assert.IsTrue(player.Play(sound).IsValid);
        }

        [Test]
        public void ASoundAtItsLimit_ReplacesItsOldest()
        {
            var sound = new Sound { Clip = Clip(), Voices = 2 };
            var first = player.Play(sound);
            var second = player.Play(sound);

            var third = player.Play(sound);

            Assert.IsFalse(player.IsPlaying(first));
            Assert.IsTrue(player.IsPlaying(second));
            Assert.IsTrue(player.IsPlaying(third));
            Assert.AreEqual(2, Sounding());
        }

        [Test]
        public void WithEveryVoiceTaken_TheLeastImportantIsReplaced_ThenTheOldest()
        {
            var high = player.Play(new Sound { Clip = Clip(), Priority = 10 });
            var older = player.Play(new Sound { Clip = Clip(), Priority = 5 });
            var newer = player.Play(new Sound { Clip = Clip(), Priority = 5 });
            var highToo = player.Play(new Sound { Clip = Clip(), Priority = 10 });

            Assert.IsTrue(player.Play(new Sound { Clip = Clip(), Priority = 5 }).IsValid);

            Assert.IsFalse(player.IsPlaying(older));
            Assert.IsTrue(player.IsPlaying(newer));
            Assert.IsTrue(player.IsPlaying(high));
            Assert.IsTrue(player.IsPlaying(highToo));
        }

        [Test]
        public void AFrequentSound_NeverCutsOffAnImportantOne()
        {
            var important = new SoundHandle[Voices];
            for (var i = 0; i < Voices; i++)
            {
                important[i] = player.Play(new Sound { Clip = Clip(), Priority = 1 });
            }

            var frequent = new Sound { Clip = Clip(), Voices = 0 };
            for (var i = 0; i < 100; i++)
            {
                Assert.IsFalse(player.Play(frequent).IsValid);
            }

            Assert.That(important, Is.All.Matches<SoundHandle>(player.IsPlaying));
        }

        [Test]
        public void ALoop_KeepsItsVoice_HoweverImportantTheOthers()
        {
            var loop = player.Play(Loop(Clip()));

            for (var i = 0; i < Voices * 3; i++)
            {
                Assert.IsTrue(player.Play(new Sound { Clip = Clip(), Priority = 100 }).IsValid);
            }

            Assert.IsTrue(player.IsPlaying(loop));
        }

        [UnityTest]
        public IEnumerator AFinishedSound_GivesItsVoiceBack()
        {
            var sound = new Sound { Clip = Clip(0.05f), Voices = 0, Priority = -1 };
            var handles = new List<SoundHandle>();
            for (var i = 0; i < Voices; i++)
            {
                handles.Add(player.Play(sound, i == 0 ? 0f : 1f));
            }

            Assert.AreEqual(Voices, Sounding());
            for (var soon = Soon(); Still(Sounding() > 0, soon);)
            {
                yield return null;
            }

            Assert.That(handles, Has.None.Matches<SoundHandle>(player.IsPlaying));
            Assert.AreEqual(0, Sounding(), "silent ones too");
        }

        [Test]
        public void AStaleHandle_NeverTouchesTheSoundThatHasItsVoice()
        {
            var sound = new Sound { Clip = Clip(), Voices = 1 };
            var stale = player.Play(sound);
            var current = player.Play(sound);
            Assert.AreEqual(stale.Voice, current.Voice, "the voice is reused");

            player.Stop(stale);
            player.Stop(stale, 1f);
            player.SetVolume(stale, 0f);
            player.SetPitch(stale, 3f);
            player.Tick(0.01f);

            Assert.AreNotEqual(stale, current);
            Assert.IsFalse(player.IsPlaying(stale));
            Assert.IsFalse(player.TryGetSource(stale, out _));
            var source = SourceOf(current);
            Assert.IsTrue(source.isPlaying);
            Assert.AreEqual(1f, source.volume);
            Assert.AreEqual(1f, source.pitch);
            player.Stop(current);
            Assert.AreEqual(0, Sounding(), "the current one still stops");
        }

        [Test]
        public void NoHandle_IsSafeEverywhere()
        {
            Assert.IsFalse(SoundHandle.None.IsValid);
            Assert.AreEqual(default(SoundHandle), SoundHandle.None);
            foreach (var handle in new[] { SoundHandle.None, new SoundHandle(99, 1) })
            {
                player.Stop(handle);
                player.SetVolume(handle, 1f);
                player.SetPitch(handle, 1f);
                Assert.IsFalse(player.IsPlaying(handle));
                Assert.IsFalse(player.TryGetSource(handle, out _));
            }
        }

        [Test]
        public void ALoopAskedForAgain_IsTheSameOne_EvenFromSettingsOfItsOwn()
        {
            var clip = Clip();
            var first = player.Play(Loop(clip));

            var second = player.Play(Loop(clip));

            Assert.AreEqual(first, second);
            Assert.AreEqual(1, Sounding());
            Assert.AreNotEqual(first, player.Play(Loop(Clip())), "another clip is another loop");
        }

        [UnityTest]
        public IEnumerator ALoopAskedForWhileFadingOut_ComesBackWithoutRestarting()
        {
            var clip = Clip();
            var left = player.Play(Loop(clip, 1f));
            player.Tick(1f);
            var source = SourceOf(left);
            for (var soon = Soon(); Still(source.timeSamples == 0, soon);)
            {
                yield return null;
            }

            player.Stop(left);
            player.Tick(0.5f);
            var volume = source.volume;
            var position = source.timeSamples;
            Assert.That(volume, Is.InRange(0.3f, 0.6f));

            var entered = player.Play(Loop(clip, 1f));

            player.Stop(left);
            Assert.IsFalse(player.IsPlaying(left), "the scene that left can't stop the one that entered");
            Assert.AreSame(source, SourceOf(entered));
            Assert.GreaterOrEqual(source.timeSamples, position);
            Assert.AreEqual(volume, source.volume, 0.0001f, "no jump");
            player.Tick(1f);
            Assert.AreEqual(1f, source.volume, 0.0001f);
            Assert.AreEqual(1, Sounding());
        }

        [UnityTest]
        public IEnumerator ALoop_CarriesOnAcrossScenes()
        {
            var clip = Clip(30f);
            var handle = player.Play(Loop(clip));
            var source = SourceOf(handle);
            for (var soon = Soon(); Still(source.timeSamples == 0, soon);)
            {
                yield return null;
            }

            foreach (var mode in new[] { LoadSceneMode.Additive, LoadSceneMode.Single })
            {
                var position = source.timeSamples;
                var load = EditorSceneManager.LoadSceneAsyncInPlayMode(Scene, new LoadSceneParameters(mode));
                for (var soon = Soon(); Still(!load.isDone, soon);)
                {
                    yield return null;
                }

                Assert.AreEqual(handle, player.Play(Loop(clip)), "the scene asks for it too");
                yield return null;
                Assert.IsTrue(source.isPlaying);
                Assert.That(source.timeSamples, Is.InRange(position, position + 20 * Rate), "no restart");
                Assert.AreEqual(1, Sounding());
                if (mode == LoadSceneMode.Additive)
                {
                    var unload = SceneManager.UnloadSceneAsync(SceneManager.GetSceneAt(SceneManager.sceneCount - 1));
                    for (var soon = Soon(); Still(!unload.isDone, soon);)
                    {
                        yield return null;
                    }

                    Assert.IsTrue(source.isPlaying, "after the scene is gone");
                }
            }
        }

        [UnityTest]
        public IEnumerator Fades_RunInRealTime_WhileTheGameIsPaused()
        {
            Time.timeScale = 0f;
            var handle = player.Play(Loop(Clip(), 0.2f));
            var source = SourceOf(handle);
            Assert.AreEqual(0f, source.volume);
            for (var soon = Soon(); Still(source.volume < 1f, soon);)
            {
                yield return null;
            }

            Assert.AreEqual(1f, source.volume);
            player.Stop(handle);
            Assert.IsTrue(player.IsPlaying(handle), "fading out");
            for (var soon = Soon(); Still(player.IsPlaying(handle), soon);)
            {
                yield return null;
            }

            Assert.IsFalse(player.IsPlaying(handle));
            Assert.AreEqual(0, Sounding());
        }

        [Test]
        public void StoppingEveryFrame_StillEnds()
        {
            var handle = player.Play(Loop(Clip(), 1f));
            player.Tick(1f);
            for (var i = 0; i < 11; i++)
            {
                player.Stop(handle);
                player.Tick(0.1f);
            }

            Assert.IsFalse(player.IsPlaying(handle));
        }

        [Test]
        public void VolumeAndPitch_GlideToWhatIsAsked()
        {
            var handle = player.Play(new Sound { Clip = Clip(), Volume = 0.5f });
            var source = SourceOf(handle);

            player.SetVolume(handle, 0f, 1f);
            player.SetPitch(handle, 2f, 1f);
            player.Tick(0.5f);
            Assert.AreEqual(0.25f, source.volume, 0.0001f);
            Assert.AreEqual(1.5f, source.pitch, 0.0001f);

            player.Tick(0.6f);
            Assert.AreEqual(0f, source.volume);
            Assert.AreEqual(2f, source.pitch);
            player.SetPitch(handle, -1f);
            player.Tick(0.01f);
            Assert.Greater(source.pitch, 0f, "so that it ends");
        }

        [Test]
        public void MaxSeconds_FadesASoundOutByItself()
        {
            var handle = player.Play(new Sound { Clip = Clip(), MaxSeconds = 1f, FadeOut = 1f });
            player.Tick(0.9f);
            Assert.AreEqual(1f, SourceOf(handle).volume);
            player.Tick(0.5f);
            Assert.AreEqual(0.5f, SourceOf(handle).volume, 0.0001f);
            player.Tick(0.6f);
            Assert.IsFalse(player.IsPlaying(handle));
        }

        [UnityTest]
        public IEnumerator AScheduledSound_WaitsForItsTime_AndCanBeStoppedBefore()
        {
            var sound = new Sound { Clip = Clip(1f) };
            var start = AudioSettings.dspTime + 0.6;
            var handle = player.Play(sound, startAt: start);
            var cancelled = player.Play(sound, startAt: start);
            player.Stop(cancelled, 1f);
            Assert.IsFalse(player.IsPlaying(cancelled));

            var source = SourceOf(handle);
            for (var soon = Soon(); Still(AudioSettings.dspTime < start - 0.05, soon);)
            {
                Assert.IsTrue(player.IsPlaying(handle), "waiting");
                Assert.AreEqual(0, source.timeSamples);
                yield return null;
            }

            var furthest = 0;
            for (var soon = Soon(); Still(player.IsPlaying(handle), soon);)
            {
                var position = source.timeSamples;
                Assert.LessOrEqual(position, (AudioSettings.dspTime - start + 0.1) * Rate, "not ahead of its start");
                furthest = Mathf.Max(furthest, position);
                yield return null;
            }

            Assert.Greater(furthest, Rate / 2, "it was heard advancing");
        }

        [Test]
        public void AScheduledSound_EndsEvenIfTheAudioClockStops()
        {
            var handle = player.Play(new Sound { Clip = Clip(0.1f) }, startAt: AudioSettings.dspTime + 1000);
            player.Tick(999f);
            Assert.IsTrue(player.IsPlaying(handle));
            SourceOf(handle).Stop();
            player.Tick(2f);
            player.Tick(1f);
            Assert.IsFalse(player.IsPlaying(handle));
        }

        [Test]
        public void MissingOrFailedClips_AreSilent_AndWarnOnce()
        {
            Assert.AreEqual(SoundHandle.None, player.Play(null));
            Assert.AreEqual(SoundHandle.None, player.Play(new Sound()));
            Assert.AreEqual(SoundHandle.None, player.Play(new Sound { Loop = true }));
            Assert.IsEmpty(warnings, "a sound without a clip yet is not a fault");

            player.LoadState = _ => AudioDataLoadState.Failed;
            var sound = new Sound { Clip = Clip() };
            Assert.AreEqual(SoundHandle.None, player.Play(sound));
            Assert.AreEqual(SoundHandle.None, player.Play(sound));
            Assert.AreEqual(1f, player.Load(new[] { sound }));

            Assert.AreEqual(1, warnings.Count);
            Assert.AreEqual(0, Sounding());
        }

        [Test]
        public void WhileAClipLoads_AOneShotIsDropped_AndALoopWaits()
        {
            var state = AudioDataLoadState.Loading;
            player.LoadState = _ => state;
            var clip = Clip();
            Assert.IsFalse(player.Play(new Sound { Clip = clip }).IsValid);
            var loop = player.Play(Loop(clip, 1f));
            Assert.AreEqual(loop, player.Play(Loop(clip, 1f)), "one, though asked for again");
            player.Tick(5f);
            Assert.IsTrue(player.IsPlaying(loop));
            Assert.IsFalse(SourceOf(loop).isPlaying);

            state = AudioDataLoadState.Loaded;
            player.Tick(0.1f);

            Assert.IsTrue(SourceOf(loop).isPlaying);
            Assert.AreEqual(0f, SourceOf(loop).volume, "its fade starts with it");
        }

        [Test]
        public void ALoopWhoseClipFailsOrIsNoLongerWanted_LeavesNothingWaiting()
        {
            var state = AudioDataLoadState.Loading;
            player.LoadState = _ => state;
            var stopped = player.Play(Loop(Clip(), 1f));
            var failed = player.Play(Loop(Clip(), 1f));

            player.Stop(stopped);
            Assert.IsFalse(player.IsPlaying(stopped));
            state = AudioDataLoadState.Failed;
            player.Tick(0.1f);
            Assert.IsFalse(player.IsPlaying(failed));

            state = AudioDataLoadState.Loaded;
            player.Tick(0.1f);
            Assert.AreEqual(0, Sounding());
        }

        [Test]
        public void Load_ReturnsHowManyClipsAreDone()
        {
            var ready = Clip();
            player.LoadState = clip => clip == ready ? AudioDataLoadState.Loaded : AudioDataLoadState.Loading;

            Assert.AreEqual(0.5f, player.Load(new[] { new Sound { Clip = ready }, new Sound { Clip = Clip() }, new Sound(), null }));
            Assert.AreEqual(1f, player.Load(Array.Empty<Sound>()));
        }

        [Test]
        public void AnUnloadedClip_IsLoadedByThePlay()
        {
            var clip = Clip();
            var asked = 0;
            player.LoadState = _ => asked++ == 0 ? AudioDataLoadState.Unloaded : AudioDataLoadState.Loaded;

            Assert.IsTrue(player.Play(new Sound { Clip = clip }).IsValid);
        }

        [Test]
        public void ADestroyedClip_FreesItsVoice()
        {
            var clip = Clip();
            var loop = player.Play(Loop(clip, 1f));
            UnityEngine.Object.DestroyImmediate(clip);

            Assert.IsFalse(player.IsPlaying(loop));
            player.Stop(loop);
            player.Tick(0.1f);

            for (var i = 0; i < Voices; i++)
            {
                player.Play(new Sound { Clip = Clip() });
            }

            Assert.AreEqual(Voices, Sounding());
        }

        [UnityTest]
        public IEnumerator WithNoListener_SoundsStillEnd()
        {
            foreach (var listener in UnityEngine.Object.FindObjectsByType<AudioListener>())
            {
                UnityEngine.Object.DestroyImmediate(listener);
            }

            var handle = player.Play(new Sound { Clip = Clip(0.05f) });
            Assert.IsTrue(handle.IsValid);
            for (var soon = Soon(); Still(player.IsPlaying(handle), soon);)
            {
                Assert.IsEmpty(UnityEngine.Object.FindObjectsByType<AudioListener>());
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator WhileTheListenerIsPaused_NothingEndsOrFades()
        {
            var loop = player.Play(Loop(Clip(), 1f));
            var shot = player.Play(new Sound { Clip = Clip(0.3f) });
            AudioListener.pause = true;
            for (var end = Time.realtimeSinceStartup + 1f; Time.realtimeSinceStartup < end;)
            {
                yield return null;
            }

            Assert.IsTrue(player.IsPlaying(loop));
            Assert.IsTrue(player.IsPlaying(shot));
            AudioListener.pause = false;
            for (var soon = Soon(); Still(player.IsPlaying(shot), soon);)
            {
                yield return null;
            }

            Assert.IsFalse(player.IsPlaying(shot));
            Assert.IsTrue(SourceOf(loop).isPlaying);
        }

        [UnityTest]
        public IEnumerator ALoopSomethingElseStopped_GoesOnFromWhereItWas()
        {
            var handle = player.Play(Loop(Clip()));
            var source = SourceOf(handle);
            for (var soon = Soon(); Still(source.timeSamples < Rate / 4, soon);)
            {
                yield return null;
            }

            player.Tick(0f);
            var position = source.timeSamples;
            source.Stop();

            player.Tick(0.1f);
            Assert.IsFalse(source.isPlaying, "a moment of silence is allowed, as when the app resumes");
            player.Tick(0.5f);

            Assert.IsTrue(source.isPlaying);
            Assert.That(source.timeSamples, Is.InRange(position - Rate / 10, position + Rate));
            Assert.IsTrue(player.IsPlaying(handle));
        }

        [Test]
        public void WhatAGameChangedOnASource_IsUndoneForTheNextPlay()
        {
            var sound = new Sound { Clip = Clip(), Voices = 1 };
            var source = SourceOf(player.Play(sound, pan: 1f));
            source.spatialBlend = 1f;
            source.mute = true;

            Assert.AreSame(source, SourceOf(player.Play(sound)));

            Assert.AreEqual(0f, source.spatialBlend);
            Assert.AreEqual(0f, source.panStereo);
            Assert.IsFalse(source.mute);
        }

        [Test]
        public void AGroupsVolume_IsHeardAtOnceInItsSoundsAlone_AndSaved()
        {
            var effect = SourceOf(player.Play(new Sound { Clip = Clip(), Volume = 0.5f }));
            var ambience = SourceOf(player.Play(new Sound { Clip = Clip(), Group = "Ambience", Loop = true }));

            player.SetVolume("Effects", 0.5f);
            player.Tick(0.01f);

            Assert.AreEqual(0.25f, effect.volume, 0.0001f);
            Assert.AreEqual(1f, ambience.volume);
            Assert.AreEqual(0.5f, store.Saved["Effects"]);
            Assert.IsFalse(store.Saved.ContainsKey("Ambience"));

            player.SetVolume("Effects", 0f);
            player.Tick(0.01f);
            Assert.AreEqual(0f, effect.volume);
            Assert.IsTrue(effect.isPlaying, "silent, and back when turned up");
        }

        [Test]
        public void Volumes_AreFullUntilSet_AndReadBackAtTheNextLaunch()
        {
            Assert.AreEqual(1f, player.GetVolume("Effects"));
            player.SetVolume("Effects", 0.3f);
            player.SetVolume("Ambience", 0f);

            using var next = new SoundPlayer(Voices, store, "Effects", "Ambience");

            Assert.AreEqual(0.3f, next.GetVolume("Effects"));
            Assert.AreEqual(0f, next.GetVolume("Ambience"), "muted stays muted");
        }

        [Test]
        public void Volumes_StayBetweenSilentAndFull()
        {
            player.SetVolume("Effects", -1f);
            Assert.AreEqual(0f, player.GetVolume("Effects"));
            player.SetVolume("Effects", 3f);
            Assert.AreEqual(1f, player.GetVolume("Effects"));

            store.Saved["Effects"] = 4f;
            store.Saved["Ambience"] = float.NaN;
            using var next = new SoundPlayer(Voices, store, "Effects", "Ambience");
            Assert.AreEqual(1f, next.GetVolume("Effects"));
            Assert.AreEqual(1f, next.GetVolume("Ambience"));
        }

        [Test]
        public void AnUnknownGroup_IsTheFirst_AndWarnsOnce()
        {
            player.SetVolume("Effects", 0.5f);
            var sound = new Sound { Clip = Clip(), Group = "Efects" };

            Assert.AreEqual(0.5f, SourceOf(player.Play(sound)).volume, 0.0001f);
            player.Play(sound);

            Assert.AreEqual(1, warnings.Count);
        }

        [Test]
        public void APlayerWithoutGroupsOrStore_PlaysAtFullVolume()
        {
            using var bare = new SoundPlayer(1, null);
            Assert.IsTrue(bare.TryGetSource(bare.Play(new Sound { Clip = Clip() }), out var source));
            Assert.AreEqual(1f, source.volume);
            bare.SetVolume("Effects", 0f);
            Assert.AreEqual(1f, bare.GetVolume("Effects"));
        }

        [Test]
        public void StopAll_CutsAGroupOrEverything()
        {
            var effect = player.Play(new Sound { Clip = Clip(), FadeOut = 1f });
            var ambience = player.Play(new Sound { Clip = Clip(), Group = "Ambience", Loop = true, FadeOut = 1f });

            player.StopAll("Effects");
            Assert.IsFalse(player.IsPlaying(effect));
            Assert.IsTrue(player.IsPlaying(ambience));

            player.StopAll();
            Assert.AreEqual(0, Sounding());
        }

        [Test]
        public void ADestroyedHost_IsReplacedByTheNextPlay()
        {
            var lost = player.Play(Loop(Clip(), 1f));
            UnityEngine.Object.DestroyImmediate(SourceOf(lost).gameObject);

            Assert.IsFalse(player.IsPlaying(lost));
            player.Stop(lost);
            player.SetVolume(lost, 0f);
            player.StopAll();

            Assert.IsTrue(SourceOf(player.Play(Loop(Clip()))).isPlaying);
            Assert.AreEqual(1, Sounding());
        }

        [Test]
        public void ADisposedPlayer_IsSilent()
        {
            var handle = player.Play(Loop(Clip()));
            player.Dispose();

            Assert.IsFalse(player.IsPlaying(handle));
            Assert.AreEqual(SoundHandle.None, player.Play(Loop(Clip())));
            player.SetVolume("Effects", 0.5f);
            player.StopAll();
            player.Dispose();
        }

        [UnityTest]
        public IEnumerator APlayerKeptInAStatic_WorksInTheNextPlayMode()
        {
            var clip = Clip();
            var sound = new Sound { Clip = clip, Spacing = 1000f };
            var loop = Loop(clip, 1f);
            var old = player.Play(loop);
            Assert.IsTrue(player.Play(sound).IsValid);

            yield return new ExitPlayMode();
            Assert.IsFalse(player.IsPlaying(old));
            player.Stop(old);
            Assert.AreEqual(SoundHandle.None, player.Play(loop), "not in Edit Mode");
            yield return new EnterPlayMode(false);

            Assert.IsTrue(clip == null, "Unity destroyed the clip made in the last Play Mode, as it wouldn't an asset");
            sound.Clip = loop.Clip = Clip();
            var now = player.Play(loop);
            Assert.AreNotEqual(old, now);
            Assert.IsTrue(SourceOf(now).isPlaying);
            Assert.IsTrue(player.Play(sound).IsValid, "its spacing starts over");
            Assert.AreEqual(1, UnityEngine.Object.FindObjectsByType<SoundHost>().Length);
        }

        [UnityTest]
        public IEnumerator AskingForASoundAsPlayModeEnds_LeavesNothingBehind()
        {
            var sound = Loop(Clip(), 1f);
            var late = new GameObject("Late").AddComponent<Late>();
            var result = new SoundHandle(0, 1);
            late.Leaving = () => result = player.Play(sound);

            yield return new ExitPlayMode();

            Assert.AreEqual(SoundHandle.None, result);
            Assert.IsEmpty(Resources.FindObjectsOfTypeAll<SoundHost>());
            yield return new EnterPlayMode(false);
        }

        [Test]
        public void HandlesOfOnePlayer_DoNothingToAnother()
        {
            using var other = new SoundPlayer(Voices, null, "Effects");
            var mine = player.Play(new Sound { Clip = Clip() });
            var theirs = other.Play(new Sound { Clip = Clip() });

            other.Stop(mine);
            other.SetVolume(mine, 0f);
            other.Tick(0.01f);

            Assert.AreNotEqual(mine, theirs);
            Assert.IsFalse(other.IsPlaying(mine));
            Assert.IsTrue(other.TryGetSource(theirs, out var source));
            Assert.AreEqual(1f, source.volume);
        }

        [Test]
        public void HandlesOfADisposedPlayer_DoNothingToTheNext()
        {
            var old = player.Play(Loop(Clip()));
            player.Dispose();
            player = new SoundPlayer(Voices, store, "Effects", "Ambience");
            var now = player.Play(Loop(Clip()));

            player.Stop(old);

            Assert.IsFalse(player.IsPlaying(old));
            Assert.IsTrue(player.IsPlaying(now));
        }

        [Test]
        public void AScheduledSound_StartsAtTheVolumeAndPitchOfThatMoment()
        {
            var sound = new Sound { Clip = Clip(), FadeIn = 0f, MaxSeconds = 1f };
            var muted = player.Play(sound, startAt: AudioSettings.dspTime + 1000);
            var changed = player.Play(Loop(Clip()), startAt: AudioSettings.dspTime + 1000);
            player.SetVolume(changed, 0.5f);
            player.SetPitch(changed, 2f);
            Assert.AreEqual(0.5f, SourceOf(changed).volume, 0.0001f);
            Assert.AreEqual(2f, SourceOf(changed).pitch, 0.0001f);

            player.SetVolume("Effects", 0f);

            Assert.AreEqual(0f, SourceOf(muted).volume, "at once: it may start before the next frame");
            player.SetVolume("Effects", 1f);
            player.Tick(5f);
            Assert.AreEqual(1f, SourceOf(muted).volume, "neither fades nor its own length run before it starts");
            Assert.IsTrue(player.IsPlaying(muted));
        }

        [Test]
        public void ALoopThatWaitedForItsClip_StartsAtTheVolumeAndPitchOfThatMoment()
        {
            var state = AudioDataLoadState.Loading;
            player.LoadState = _ => state;
            var loop = Loop(Clip());
            loop.Group = "Ambience";
            var handle = player.Play(loop);
            player.SetVolume("Ambience", 0.5f);
            player.SetVolume(handle, 0.5f);
            player.SetPitch(handle, 2f);

            state = AudioDataLoadState.Loaded;
            player.Tick(0.1f);

            Assert.IsTrue(SourceOf(handle).isPlaying);
            Assert.AreEqual(0.25f, SourceOf(handle).volume, 0.0001f);
            Assert.AreEqual(2f, SourceOf(handle).pitch, 0.0001f);
        }

        [UnityTest]
        public IEnumerator ASoundNoLongerSpaced_IsNotKept()
        {
            PlayAndStop("spaced", 0.05f);
            for (var soon = Soon(); Still(IsKept("spaced"), soon);)
            {
                yield return Resources.UnloadUnusedAssets();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator AFailedClip_IsNotKept()
        {
            player.LoadState = _ => AudioDataLoadState.Failed;
            PlayAndStop("failed", 0f);
            Assert.AreEqual(1, warnings.Count);
            for (var soon = Soon(); Still(IsKept("failed"), soon);)
            {
                yield return Resources.UnloadUnusedAssets();
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator ADisposedPlayer_KeepsNoSounds()
        {
            PlayAndStop("disposed", 1000f);
            player.Dispose();
            for (var soon = Soon(); Still(IsKept("disposed"), soon);)
            {
                yield return Resources.UnloadUnusedAssets();
                yield return null;
            }
        }

        [Test]
        public void Spacing_OutlivesADestroyedHost()
        {
            var sound = new Sound { Clip = Clip(), Spacing = 1000f };
            var handle = player.Play(sound);
            UnityEngine.Object.DestroyImmediate(SourceOf(handle).gameObject);

            Assert.IsTrue(player.Play(new Sound { Clip = Clip() }).IsValid, "a new host");
            Assert.IsFalse(player.Play(sound).IsValid, "still too soon");
        }

        [Test]
        public void ALoopRevivedAfterMaxSeconds_GetsThemAgain()
        {
            var loop = Loop(Clip(), 1f);
            loop.MaxSeconds = 2f;
            var first = player.Play(loop);
            player.Tick(1.9f);
            player.Tick(0.1f);
            player.Tick(0.4f);
            Assert.AreEqual(0.5f, SourceOf(first).volume, 0.0001f, "fading out by itself");

            var revived = player.Play(loop);
            player.Tick(1f);
            player.Tick(0.5f);

            Assert.AreEqual(1f, SourceOf(revived).volume, 0.0001f, "back up, and not fading yet");
            player.Tick(0.6f);
            player.Tick(1f);
            Assert.IsFalse(player.IsPlaying(revived), "then it ends as before");
        }

        [Test]
        public void ALoopAskedForAgain_StaysAsTheSoundThatStartedItHasIt()
        {
            var clip = Clip();
            var owner = Loop(clip, 1f);
            owner.Volume = 0.8f;
            owner.Group = "Ambience";
            var asking = new Sound { Clip = clip, Loop = true, Volume = 0.1f, FadeIn = 0f, FadeOut = 0f, PitchVariation = 0.5f };
            player.SetVolume("Ambience", 0.5f);
            var handle = player.Play(owner, pan: -0.5f);
            player.Tick(1f);

            Assert.AreEqual(handle, player.Play(asking, 0.5f, 2f, 1f));
            player.Tick(1f);
            var source = SourceOf(handle);
            Assert.AreEqual(0.4f, source.volume, 0.0001f, "joined: nothing changes");
            Assert.AreEqual(1f, source.pitch);

            player.Stop(handle);
            player.Tick(0.5f);
            var revived = player.Play(asking, 0.5f, 2f, 1f);
            player.Tick(0.5f);
            Assert.That(source.volume, Is.InRange(0.15f, 0.39f), "it fades in as its owner does");
            player.Tick(0.6f);
            Assert.AreEqual(0.2f, source.volume, 0.0001f, "the owner's volume and group, at the new play's volume");
            Assert.AreEqual(2f, source.pitch, 0.0001f, "the new play's pitch, varied as the owner's is");
            Assert.AreEqual(-0.5f, source.panStereo, 0.0001f);

            player.StopAll("Effects");
            Assert.IsTrue(player.IsPlaying(revived), "it is not in the group of the one that asked");
            player.Stop(revived);
            Assert.IsTrue(player.IsPlaying(revived), "it fades out as its owner does");
            player.StopAll("Ambience");
            Assert.IsFalse(player.IsPlaying(revived));
        }

        [Test]
        public void WithEveryVoiceHeldByALoop_AOneShotIsDropped_AndNothingIsCut()
        {
            var state = AudioDataLoadState.Loaded;
            player.LoadState = _ => state;
            var playing = player.Play(Loop(Clip()));
            var fading = player.Play(Loop(Clip(), 5f));
            player.Tick(1f);
            player.Stop(fading);
            var scheduled = player.Play(Loop(Clip()), startAt: AudioSettings.dspTime + 1000);
            state = AudioDataLoadState.Loading;
            var waiting = player.Play(Loop(Clip()));
            state = AudioDataLoadState.Loaded;

            Assert.AreEqual(SoundHandle.None, player.Play(new Sound { Clip = Clip(), Priority = 1000 }));

            Assert.That(new[] { playing, fading, scheduled, waiting }, Is.All.Matches<SoundHandle>(player.IsPlaying));
        }

        [Test]
        public void APlayThatWouldBeDropped_DoesNotLoadItsClip_AndAFailedOneCutsNothing()
        {
            var spaced = new Sound { Clip = Clip(), Spacing = 1000f, Priority = 1 };
            var kept = new List<SoundHandle> { player.Play(spaced) };
            for (var i = 1; i < Voices; i++)
            {
                kept.Add(player.Play(new Sound { Clip = Clip(), Priority = 1 }));
            }

            var asked = 0;
            player.LoadState = _ =>
            {
                asked++;
                return AudioDataLoadState.Failed;
            };
            Assert.IsFalse(player.Play(spaced).IsValid);
            Assert.IsFalse(player.Play(new Sound { Clip = Clip() }).IsValid);
            Assert.AreEqual(0, asked, "too soon, and no voice for it");

            Assert.IsFalse(player.Play(new Sound { Clip = Clip(), Priority = 2 }).IsValid);
            Assert.AreEqual(1, asked);
            Assert.AreEqual(Voices, kept.Count);
            Assert.That(kept, Is.All.Matches<SoundHandle>(player.IsPlaying));
        }

        [Test]
        public void AFallbackPlayedWhileWarningOfAFailedLoop_KeepsTheVoice([Values] bool stops, [Values] bool loops)
        {
            player.Dispose();
            player = new SoundPlayer(1, store, "Effects");
            var state = AudioDataLoadState.Loading;
            var clip = Clip();
            player.LoadState = asked => asked == clip ? state : AudioDataLoadState.Loaded;
            var failed = player.Play(Loop(clip));
            var fallback = SoundHandle.None;
            PackageLog.Write = (_, _, _) =>
            {
                if (stops)
                {
                    player.Stop(failed);
                }

                fallback = player.Play(new Sound { Clip = Clip(), Loop = loops });
            };

            state = AudioDataLoadState.Failed;
            player.Tick(0.01f);
            player.Tick(0.01f);

            Assert.IsFalse(player.IsPlaying(failed));
            Assert.IsTrue(player.IsPlaying(fallback));
            Assert.IsTrue(SourceOf(fallback).isPlaying);
        }

        [Test]
        public void ALoopPlayedWhileWarningOfItsGroup_IsNotDoubled()
        {
            var loop = Loop(Clip());
            loop.Group = "Efects";
            var first = SoundHandle.None;
            PackageLog.Write = (_, _, _) => first = player.Play(loop);

            var second = player.Play(loop);

            Assert.IsTrue(first.IsValid);
            Assert.AreEqual(first, second);
            Assert.AreEqual(1, Sounding());
        }

        [Test]
        public void AWarning_GoesOutUnderThePackagesName()
        {
            var lines = new List<(string, LogType)>();
            PackageLog.Write = (package, type, _) => lines.Add((package, type));

            player.Play(new Sound { Clip = Clip(), Group = "Efects" });

            CollectionAssert.AreEqual(new[] { ("Sound", LogType.Warning) }, lines);
        }

        [Test]
        public void APlayerDisposedWhileWarning_PlaysNothing()
        {
            PackageLog.Write = (_, _, _) => player.Dispose();

            var handle = player.Play(new Sound { Clip = Clip(), Group = "Efects" });

            Assert.AreEqual(SoundHandle.None, handle);
            Assert.AreEqual(0, Sounding());
        }

        [Test]
        public void AStoreMayUseThePlayer_WhileItSaves()
        {
            var old = player.Play(Loop(Clip()));
            var next = SoundHandle.None;
            store.Saving = () =>
            {
                store.Saving = null;
                player.Stop(old);
                next = player.Play(new Sound { Clip = Clip() });
                player.SetVolume("Effects", 0.25f);
            };

            player.SetVolume("Effects", 0.5f);

            Assert.IsFalse(player.IsPlaying(old));
            Assert.AreEqual(0.25f, player.GetVolume("Effects"));
            Assert.AreEqual(0.25f, SourceOf(next).volume, 0.0001f);
            Assert.AreEqual(0.25f, store.Saved["Effects"], "the last one asked for");
        }

        [Test]
        public void ASteadySource_IsNotWrittenTo()
        {
            var handle = player.Play(Loop(Clip()));
            player.Tick(0.1f);
            var source = SourceOf(handle);
            source.volume = 0.123f;
            source.pitch = 1.23f;

            player.Tick(0.1f);

            Assert.AreEqual(0.123f, source.volume, "a write would have put it back");
            Assert.AreEqual(1.23f, source.pitch);
            player.SetVolume(handle, 0.5f);
            Assert.AreEqual(0.5f, source.volume);
            player.Stop(handle);
            Assert.AreEqual(1f, SourceOf(player.Play(Loop(Clip()))).volume);
        }

        [Test]
        public void AnUnchangedVolume_IsNotSavedAgain()
        {
            player.SetVolume("Effects", 0.5f);
            player.SetVolume("Effects", 0.5f);
            Assert.AreEqual(1, store.Saves);
        }

        [Test]
        public void NullGroupsAndSounds_AreLeftOut()
        {
            using var none = new SoundPlayer(1, store, null);
            Assert.AreEqual(1f, none.GetVolume("Effects"));
            Assert.IsTrue(none.Play(new Sound { Clip = Clip() }).IsValid);
            Assert.AreEqual(1f, none.Load(null));

            using var some = new SoundPlayer(1, store, null, "Ambience");
            some.SetVolume("Ambience", 0.5f);
            Assert.AreEqual(0.5f, some.GetVolume(null), "the first named one is the default");
        }

        [Test]
        public void NothingIsAllocated_PerFrame_OrPerPlayOnceWarm()
        {
            var fading = Loop(Clip(), 100f);
            var steady = new Sound { Clip = Clip(), Group = "Ambience", Loop = true };
            var shot = new Sound { Clip = Clip(), PitchVariation = 0.1f, Voices = 1 };
            var handle = player.Play(fading);
            player.Play(steady);
            var played = SoundHandle.None;
            TestDelegate frame = () => player.Tick(0.001f);
            TestDelegate play = () =>
            {
                played = player.Play(shot, 0.5f, 1.1f, 0.2f);
                player.SetVolume(played, 1f, 1f);
                player.SetPitch(played, 1f, 1f);
                player.IsPlaying(played);
                player.Play(steady);
                player.TryGetSource(handle, out _);
            };
            play();
            frame();
            var replaced = played;

            Assert.That(frame, Is.Not.AllocatingGCMemory());
            Assert.That(play, Is.Not.AllocatingGCMemory());
            Assert.IsTrue(player.IsPlaying(played), "the play measured was accepted");
            Assert.IsFalse(player.IsPlaying(replaced), "in the place of the one before");

            player.StopAll();
            Assert.That(frame, Is.Not.AllocatingGCMemory());
        }

        [UnityTest]
        public IEnumerator NothingIsAllocated_BySpacedPlaysOnceWarm()
        {
            player.Dispose();
            player = new SoundPlayer(20, store, "Effects");
            var sounds = new Sound[20];
            var handles = new SoundHandle[sounds.Length];
            TestDelegate play = () =>
            {
                for (var i = 0; i < sounds.Length; i++)
                {
                    handles[i] = player.Play(sounds[i]);
                }
            };
            for (var i = 0; i < sounds.Length; i++)
            {
                sounds[i] = new Sound { Clip = Clip(), Spacing = 0.2f, Voices = 1 };
                Assert.IsTrue(player.Play(sounds[i]).IsValid);
                for (var after = Time.unscaledTimeAsDouble + 0.21; i == 0 && Time.unscaledTimeAsDouble < after;)
                {
                    yield return null;
                }
            }

            for (var round = 0; round < 2; round++)
            {
                var after = Time.unscaledTimeAsDouble + 0.25;
                for (var soon = Soon(); Still(Time.unscaledTimeAsDouble < after, soon);)
                {
                    yield return null;
                }

                Assert.That(play, Is.Not.AllocatingGCMemory());
                Assert.That(handles, Is.All.Matches<SoundHandle>(player.IsPlaying), "all accepted, all spaced at once");
                Assert.That(play, Is.Not.AllocatingGCMemory(), "dropped ones too");
                Assert.That(handles, Is.All.EqualTo(SoundHandle.None));
            }
        }

        [Test]
        public void TheFirstTime64SoundsAreSpacedAtOnce_AllocatesNothing()
        {
            var clip = Clip();
            var sounds = new Sound[65];
            for (var i = 0; i < sounds.Length; i++)
            {
                sounds[i] = new Sound { Clip = clip, Spacing = i == 0 ? 0f : 1000f };
            }

            player.Play(sounds[0]);
            var accepted = 0;
            Assert.That(() =>
            {
                for (var i = 1; i < sounds.Length; i++)
                {
                    accepted += player.Play(sounds[i]).IsValid ? 1 : 0;
                }
            }, Is.Not.AllocatingGCMemory());
            Assert.AreEqual(64, accepted);
        }

        private static Sound Loop(AudioClip clip, float fade = 0f)
        {
            return new Sound { Clip = clip, Loop = true, FadeIn = fade, FadeOut = fade };
        }

        private AudioSource SourceOf(SoundHandle handle)
        {
            Assert.IsTrue(player.TryGetSource(handle, out var source), "it has a voice");
            return source;
        }

        // Apart, so that the test's own locals keep nothing.
        private void PlayAndStop(string name, float spacing)
        {
            var clip = AudioClip.Create(name, Rate, 1, Rate, false);
            clip.SetData(new float[Rate], 0);
            player.Play(new Sound { Clip = clip, Spacing = spacing });
            player.StopAll();
            Assert.IsTrue(IsKept(name));
        }

        private static bool IsKept(string name)
        {
            foreach (var clip in Resources.FindObjectsOfTypeAll<AudioClip>())
            {
                if (clip.name == name)
                {
                    return true;
                }
            }

            return false;
        }

        private static int Sounding()
        {
            var count = 0;
            foreach (var source in UnityEngine.Object.FindObjectsByType<AudioSource>())
            {
                count += source.clip != null ? 1 : 0;
            }

            return count;
        }

        private sealed class Store : IVolumeStore
        {
            public readonly Dictionary<string, float> Saved = new();

            public Action Saving;

            public int Saves { get; private set; }

            public float Load(string group, float fallback)
            {
                return Saved.TryGetValue(group, out var volume) ? volume : fallback;
            }

            public void Save(string group, float volume)
            {
                Saved[group] = volume;
                Saves++;
                Saving?.Invoke();
            }
        }

        private sealed class Late : MonoBehaviour
        {
            public Action Leaving;

            private void OnDestroy()
            {
                Leaving?.Invoke();
            }
        }
    }
}
