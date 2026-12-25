using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shared.Sound
{
    /// <summary>
    /// Plays a game's sounds. Its voices outlive scene loads, so a game keeps one player for as long as it runs.
    /// Everything is timed in unscaled time. A sound that can't play returns <see cref="SoundHandle.None"/>, which
    /// is safe to use, and nothing here throws for a missing clip or a play that is over. Dispose a player that is no
    /// longer needed.
    /// </summary>
    public sealed class SoundPlayer : IDisposable
    {
        // Room for the sounds within their spacing at one time; more than this make the list grow.
        private const int SpacedAtOnce = 64;

        // Shared, so that no two players give the same handle.
        private static long plays;

        private readonly Voice[] voices;
        private readonly string[] groups;
        private readonly float[] levels;
        private readonly IVolumeStore store;
        private readonly List<Spaced> spaced = new(SpacedAtOnce);
        private readonly HashSet<EntityId> failed = new();
        private readonly HashSet<string> unknown = new();
        private readonly System.Random random = new();
        private readonly Action<float> tick;
        private readonly Action lost;
        private SoundHost host;
        private int session;
        private bool disposed;

        /// <param name="voices">How many sounds play at once, loops included.</param>
        /// <param name="store">Where the volumes are kept, or null to keep none. Read once, here.</param>
        /// <param name="groups">
        /// The groups of sounds that have a volume each. The first is the default; null or empty names are left out.
        /// </param>
        public SoundPlayer(int voices, IVolumeStore store, params string[] groups)
        {
            this.voices = new Voice[Mathf.Max(1, voices)];
            for (var i = 0; i < this.voices.Length; i++)
            {
                this.voices[i] = new Voice();
            }

            this.store = store;
            this.groups = Array.FindAll(groups ?? Array.Empty<string>(), group => !string.IsNullOrEmpty(group));
            levels = new float[this.groups.Length];
            for (var i = 0; i < levels.Length; i++)
            {
                levels[i] = Level(store?.Load(this.groups[i], 1f) ?? 1f);
            }

            tick = Tick;
            lost = Lose;
        }

        /// <summary>Stands in for <see cref="AudioClip.loadState"/> in tests.</summary>
        internal Func<AudioClip, AudioDataLoadState> LoadState { get; set; } = clip => clip.loadState;

        public void Dispose()
        {
            StopAll();
            spaced.Clear();
            failed.Clear();
            unknown.Clear();
            disposed = true;
            if (host != null)
            {
                UnityEngine.Object.Destroy(host.gameObject);
            }
        }

        /// <summary>
        /// Plays a sound. A loop already playing this clip is left as it is and its handle returned, so every scene
        /// can ask for the same one. One fading out comes back up as a new play, at this volume and pitch. Either way
        /// the sound that started the loop decides the rest until it ends: its group, pan, fades and own volume.
        /// <para>A clip not loaded yet is loaded, which can stall the game: <see cref="Load(IReadOnlyList{Sound})"/>
        /// does it ahead. One set to load in the background is not waited for: a loop starts once it has loaded, a
        /// one-shot is dropped.</para>
        /// </summary>
        /// <param name="volume">Times the sound's own.</param>
        /// <param name="pitch">Times the sound's variation; 2 is an octave up and twice as fast.</param>
        /// <param name="pan">-1 (left) to 1 (right).</param>
        /// <param name="startAt">When to start, on the clock of <see cref="AudioSettings.dspTime"/>; 0 is now.</param>
        /// <param name="clip">Played instead of the sound's own.</param>
        public SoundHandle Play(Sound sound, float volume = 1f, float pitch = 1f, float pan = 0f, double startAt = 0,
            AudioClip clip = null)
        {
            if (sound == null || disposed || SoundHost.Quitting || !Application.isPlaying)
            {
                return SoundHandle.None;
            }

            clip = clip != null ? clip : sound.Clip;
            if (clip == null)
            {
                return SoundHandle.None;
            }

            // May warn, and the game may then use this player: what follows goes by how things are after that.
            var group = GroupOf(sound.Group);
            if (disposed)
            {
                return SoundHandle.None;
            }

            if (sound.Loop && TryJoin(clip, volume, pitch, out var playing))
            {
                return playing;
            }

            var now = Time.unscaledTimeAsDouble;
            if (TooSoon(sound, now) || !TryFindVoice(sound, out var index))
            {
                return SoundHandle.None;
            }

            // Only now, as it can stall. Nothing has been cut for a clip that turns out not to play.
            var state = Load(clip);
            if (state != AudioDataLoadState.Loaded && (state == AudioDataLoadState.Failed || !sound.Loop))
            {
                return SoundHandle.None;
            }

            if (sound.Spacing > 0f)
            {
                spaced.Add(new Spaced { Sound = sound, Until = now + sound.Spacing });
            }

            EnsureHost();
            var voice = voices[index];
            if (voice.Source == null)
            {
                AddSource(voice);
            }

            voice.Release();
            voice.Begin(++plays, sound, clip, group, volume, pitch * Variation(sound));
            voice.Prepare(pan, startAt, LevelOf(group));
            if (state == AudioDataLoadState.Loaded)
            {
                voice.Start();
            }

            return new SoundHandle(index, plays);
        }

        /// <summary>Whether the play still has its voice: waiting to start, sounding or fading out.</summary>
        public bool IsPlaying(SoundHandle handle)
        {
            return Find(handle) != null;
        }

        /// <param name="fade">Seconds to fade out for; the sound's own <see cref="Sound.FadeOut"/> if not given.</param>
        public void Stop(SoundHandle handle, float? fade = null)
        {
            var voice = Find(handle);
            if (voice != null && !voice.Stop(fade ?? voice.Sound.FadeOut))
            {
                voice.Release();
            }
        }

        /// <summary>Cuts every sound, or every sound of one group, without a fade.</summary>
        public void StopAll(string group = null)
        {
            var only = group == null ? -1 : GroupOf(group);
            foreach (var voice in voices)
            {
                if (!voice.Free && (group == null || voice.Group == only))
                {
                    voice.Release();
                }
            }
        }

        /// <summary>
        /// Changes the volume the sound was played at, over some seconds, which count from its start if it hasn't
        /// started.
        /// </summary>
        public void SetVolume(SoundHandle handle, float volume, float seconds = 0f)
        {
            Find(handle)?.SetVolume(volume, seconds);
        }

        /// <summary>Changes the pitch the sound was played at, over some seconds, as its volume is.</summary>
        public void SetPitch(SoundHandle handle, float pitch, float seconds = 0f)
        {
            Find(handle)?.SetPitch(pitch, seconds);
        }

        /// <summary>
        /// The source a sound plays on, to read its position or route it to a mixer group. It is the sound's only
        /// until the play ends, and its volume and pitch are this player's to write: change those with
        /// <see cref="SetVolume(SoundHandle, float, float)"/> and <see cref="SetPitch"/>.
        /// </summary>
        public bool TryGetSource(SoundHandle handle, out AudioSource source)
        {
            source = Find(handle)?.Source;
            return source != null;
        }

        /// <summary>The player's volume for a group, 0 to 1.</summary>
        public float GetVolume(string group)
        {
            return LevelOf(GroupOf(group));
        }

        /// <summary>Changes and saves the player's volume for a group, heard in what is already playing too.</summary>
        public void SetVolume(string group, float volume)
        {
            var index = GroupOf(group);
            volume = Level(volume);
            if (index < 0 || levels[index] == volume)
            {
                return;
            }

            levels[index] = volume;
            foreach (var voice in voices)
            {
                if (!voice.Free && !voice.Broken && voice.Group == index)
                {
                    voice.SetLevel(volume);
                }
            }

            store?.Save(groups[index], volume);
        }

        /// <summary>
        /// Loads the clips that aren't loaded and returns how many are done, 0 to 1. Call it where a stall doesn't
        /// matter, as on a loading screen. A browser decodes clips after the game starts, and a clip may be set to load
        /// in the background: a game waits for 1 before it needs them. A clip that failed counts as done and stays
        /// silent.
        /// </summary>
        public float Load(IReadOnlyList<Sound> sounds)
        {
            var total = 0;
            var done = 0;
            for (var i = 0; i < (sounds?.Count ?? 0); i++)
            {
                if (sounds[i] == null || sounds[i].Clip == null)
                {
                    continue;
                }

                total++;
                if (Load(sounds[i].Clip) is AudioDataLoadState.Loaded or AudioDataLoadState.Failed)
                {
                    done++;
                }
            }

            return total == 0 ? 1f : (float)done / total;
        }

        internal void Tick(float seconds)
        {
            Expire(Time.unscaledTimeAsDouble);
            if (AudioListener.pause)
            {
                return;
            }

            foreach (var voice in voices)
            {
                if (!voice.Free)
                {
                    Advance(voice, seconds);
                }
            }
        }

        private static float Level(float volume)
        {
            return float.IsNaN(volume) ? 1f : Mathf.Clamp01(volume);
        }

        private static bool LessImportant(Voice voice, Voice than)
        {
            var difference = voice.Sound.Priority.CompareTo(than.Sound.Priority);
            return difference < 0 || difference == 0 && voice.Play < than.Play;
        }

        private float Variation(Sound sound)
        {
            return 1f + sound.PitchVariation * (2f * (float)random.NextDouble() - 1f);
        }

        private void Advance(Voice voice, float seconds)
        {
            if (voice.Broken || !voice.Waiting && !voice.Tick(seconds))
            {
                voice.Release();
                return;
            }

            if (!voice.Waiting)
            {
                return;
            }

            var clip = voice.Clip;
            var state = LoadQuietly(clip);
            if (state == AudioDataLoadState.Loaded)
            {
                voice.Start();
            }
            else if (state == AudioDataLoadState.Failed)
            {
                // Freed before the warning, as the game may play something else on it then.
                voice.Release();
                WarnOfFailed(clip);
            }
        }

        /// <summary>Warns of a clip that failed, so the game may use this player before it returns.</summary>
        private AudioDataLoadState Load(AudioClip clip)
        {
            var state = LoadQuietly(clip);
            if (state == AudioDataLoadState.Failed)
            {
                WarnOfFailed(clip);
            }

            return state;
        }

        private AudioDataLoadState LoadQuietly(AudioClip clip)
        {
            // A streamed clip loads as it plays.
            if (clip.loadType == AudioClipLoadType.Streaming)
            {
                return AudioDataLoadState.Loaded;
            }

            var state = LoadState(clip);
            if (state == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
                state = LoadState(clip);
            }

            return state;
        }

        private void WarnOfFailed(AudioClip clip)
        {
            if (failed.Add(clip.GetEntityId()))
            {
                SoundLog.Log.Warn("The clip " + clip.name + " couldn't be loaded, so it is silent.");
            }
        }

        // Made on the first play, and again where the last one is gone: the Editor left Play Mode without reloading
        // the domain, or the game destroyed it.
        private void EnsureHost()
        {
            if (host != null)
            {
                return;
            }

            host = SoundHost.Create(tick, lost);
            foreach (var voice in voices)
            {
                AddSource(voice);
            }
        }

        private void AddSource(Voice voice)
        {
            var source = host.gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            voice.Attach(source);
        }

        // The host is gone, and every play with it. What was played lately still was, unless the app is closing.
        private void Lose()
        {
            StopAll();
            if (SoundHost.Quitting)
            {
                spaced.Clear();
            }
        }

        // By clip, not by sound: two scenes may each hold settings of their own for the same loop.
        private bool TryJoin(AudioClip clip, float volume, float pitch, out SoundHandle handle)
        {
            for (var i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice.Free || voice.Broken || !voice.Loop || voice.Clip != clip)
                {
                    continue;
                }

                if (voice.Stopping)
                {
                    voice.Revive(++plays, volume, pitch * Variation(voice.Sound));
                }

                handle = new SoundHandle(i, voice.Play);
                return true;
            }

            handle = SoundHandle.None;
            return false;
        }

        private void Expire(double now)
        {
            if (session != SoundHost.Session)
            {
                session = SoundHost.Session;
                spaced.Clear();
            }

            for (var i = spaced.Count - 1; i >= 0; i--)
            {
                if (now >= spaced[i].Until)
                {
                    spaced.RemoveAt(i);
                }
            }
        }

        private bool TooSoon(Sound sound, double now)
        {
            Expire(now);
            foreach (var recent in spaced)
            {
                if (recent.Sound == sound)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>The voice a sound may have. What it is playing goes on until the sound takes it.</summary>
        private bool TryFindVoice(Sound sound, out int index)
        {
            var own = 0;
            var oldest = -1;
            var free = -1;
            var least = -1;
            for (var i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice.Free || voice.Broken)
                {
                    free = i;
                    continue;
                }

                if (voice.Loop)
                {
                    continue;
                }

                if (voice.Sound == sound)
                {
                    own++;
                    oldest = oldest < 0 || voice.Play < voices[oldest].Play ? i : oldest;
                }

                least = least < 0 || LessImportant(voice, voices[least]) ? i : least;
            }

            if (sound.Voices > 0 && own >= sound.Voices)
            {
                index = oldest;
            }
            else if (free >= 0)
            {
                index = free;
            }
            else
            {
                index = least >= 0 && voices[least].Sound.Priority <= sound.Priority ? least : -1;
            }

            return index >= 0;
        }

        private Voice Find(SoundHandle handle)
        {
            if (!handle.IsValid || handle.Voice >= voices.Length)
            {
                return null;
            }

            var voice = voices[handle.Voice];
            return voice.Play == handle.Play && !voice.Broken ? voice : null;
        }

        private float LevelOf(int group)
        {
            return group < 0 ? 1f : levels[group];
        }

        private int GroupOf(string group)
        {
            var index = Array.IndexOf(groups, group);
            if (index >= 0 || groups.Length == 0)
            {
                return index;
            }

            if (!string.IsNullOrEmpty(group) && unknown.Add(group))
            {
                SoundLog.Log.Warn("There is no group " + group + ": " + groups[0] + " is used instead.");
            }

            return 0;
        }

        private struct Spaced
        {
            public Sound Sound;
            public double Until;
        }
    }
}
