using System;
using System.Collections.Generic;
using UnityEngine;

namespace Shared.Sound
{
    /// <summary>
    /// Plays a game's sounds. Its voices outlive scene loads, so a game keeps one player for as long as it runs.
    /// Everything is timed in unscaled time. A sound that can't play returns <see cref="SoundHandle.None"/>, which
    /// is safe to use, and nothing here throws for a missing clip or a play that is over.
    /// </summary>
    public sealed class SoundPlayer : IDisposable
    {
        private readonly Voice[] voices;
        private readonly string[] groups;
        private readonly float[] levels;
        private readonly IVolumeStore store;
        private readonly List<Spaced> spaced = new();
        private readonly HashSet<object> warned = new();
        private readonly System.Random random = new();
        private readonly Action<float> tick;
        private SoundHost host;
        private long plays;
        private bool disposed;

        /// <param name="voices">How many sounds play at once, loops included.</param>
        /// <param name="store">Where the volumes are kept, or null to keep none. Read once, here.</param>
        /// <param name="groups">The groups of sounds that have a volume each. The first is the default.</param>
        public SoundPlayer(int voices, IVolumeStore store, params string[] groups)
        {
            this.voices = new Voice[Mathf.Max(1, voices)];
            for (var i = 0; i < this.voices.Length; i++)
            {
                this.voices[i] = new Voice();
            }

            this.store = store;
            this.groups = groups;
            levels = new float[groups.Length];
            for (var i = 0; i < groups.Length; i++)
            {
                levels[i] = Level(store?.Load(groups[i], 1f) ?? 1f);
            }

            tick = Tick;
        }

        /// <summary>Stands in for <see cref="AudioClip.loadState"/> in tests.</summary>
        internal Func<AudioClip, AudioDataLoadState> LoadState { get; set; } = clip => clip.loadState;

        public void Dispose()
        {
            StopAll();
            disposed = true;
            if (host != null)
            {
                UnityEngine.Object.Destroy(host.gameObject);
            }
        }

        /// <summary>
        /// Plays a sound. A loop already playing this clip is left as it is and its handle returned, so every scene
        /// can ask for the same one; one fading out comes back up. A clip not loaded yet starts loading: a loop
        /// starts once it has, a one-shot is dropped.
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

            var state = Load(clip);
            if (state != AudioDataLoadState.Loaded && (state == AudioDataLoadState.Failed || !sound.Loop))
            {
                return SoundHandle.None;
            }

            EnsureHost();
            pitch *= 1f + sound.PitchVariation * (2f * (float)random.NextDouble() - 1f);
            if (sound.Loop && TryJoin(sound, clip, volume, pitch, out var playing))
            {
                return playing;
            }

            var now = Time.unscaledTimeAsDouble;
            if (TooSoon(sound, now) || !TryClaim(sound, out var index))
            {
                return SoundHandle.None;
            }

            if (sound.Spacing > 0f)
            {
                spaced.Add(new Spaced { Sound = sound, Until = now + sound.Spacing });
            }

            var voice = voices[index];
            voice.Begin(++plays, sound, clip, GroupOf(sound.Group), volume, pitch);
            voice.Prepare(pan, startAt, LevelOf(voice.Group));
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

        /// <summary>Changes the volume the sound was played at, over some seconds.</summary>
        public void SetVolume(SoundHandle handle, float volume, float seconds = 0f)
        {
            Find(handle)?.SetVolume(volume, seconds);
        }

        /// <summary>Changes the pitch the sound was played at, over some seconds.</summary>
        public void SetPitch(SoundHandle handle, float pitch, float seconds = 0f)
        {
            Find(handle)?.SetPitch(pitch, seconds);
        }

        /// <summary>
        /// The source a sound plays on, to read its position or route it to a mixer group. It is the sound's only
        /// until the play ends, and its volume and pitch are set every frame: change those with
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

        /// <summary>Sets and saves the player's volume for a group, heard in what is already playing too.</summary>
        public void SetVolume(string group, float volume)
        {
            var index = GroupOf(group);
            if (index < 0)
            {
                return;
            }

            levels[index] = Level(volume);
            store?.Save(groups[index], levels[index]);
        }

        /// <summary>
        /// Starts loading the clips that aren't loaded and returns how many are done, 0 to 1. A browser decodes clips
        /// after the game starts, and a clip may be set to load in the background: a game waits for 1 before it needs
        /// them. A clip that failed counts as done and stays silent.
        /// </summary>
        public float Load(IReadOnlyList<Sound> sounds)
        {
            var total = 0;
            var done = 0;
            for (var i = 0; i < sounds.Count; i++)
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
            if (AudioListener.pause)
            {
                return;
            }

            foreach (var voice in voices)
            {
                if (!voice.Free && !Advance(voice, seconds))
                {
                    voice.Release();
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

        private bool Advance(Voice voice, float seconds)
        {
            if (voice.Broken)
            {
                return false;
            }

            if (!voice.Waiting)
            {
                return voice.Tick(seconds, LevelOf(voice.Group));
            }

            var state = Load(voice.Clip);
            if (state == AudioDataLoadState.Loaded)
            {
                voice.Start();
            }

            return state != AudioDataLoadState.Failed;
        }

        private AudioDataLoadState Load(AudioClip clip)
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

            if (state == AudioDataLoadState.Failed && warned.Add(clip))
            {
                SoundLog.LogWarn("The clip " + clip.name + " couldn't be loaded, so it is silent.");
            }

            return state;
        }

        // Made on the first play, and again where the last one is gone: the Editor left Play Mode without reloading
        // the domain, or the game destroyed it.
        private void EnsureHost()
        {
            if (host != null)
            {
                return;
            }

            spaced.Clear();
            host = SoundHost.Create(tick);
            foreach (var voice in voices)
            {
                var source = host.gameObject.AddComponent<AudioSource>();
                source.playOnAwake = false;
                voice.Attach(source);
            }
        }

        // By clip, not by sound: two scenes may each hold settings of their own for the same loop.
        private bool TryJoin(Sound sound, AudioClip clip, float volume, float pitch, out SoundHandle handle)
        {
            for (var i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice.Free || !voice.Loop || voice.Clip != clip)
                {
                    continue;
                }

                if (voice.Stopping)
                {
                    voice.Revive(++plays, volume, pitch, sound.FadeIn);
                }

                handle = new SoundHandle(i, voice.Play);
                return true;
            }

            handle = SoundHandle.None;
            return false;
        }

        private bool TooSoon(Sound sound, double now)
        {
            for (var i = spaced.Count - 1; i >= 0; i--)
            {
                if (now >= spaced[i].Until)
                {
                    spaced.RemoveAt(i);
                }
                else if (spaced[i].Sound == sound)
                {
                    return true;
                }
            }

            return false;
        }

        private bool TryClaim(Sound sound, out int index)
        {
            var own = 0;
            var oldest = -1;
            var free = -1;
            var least = -1;
            for (var i = 0; i < voices.Length; i++)
            {
                var voice = voices[i];
                if (voice.Free)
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

            if (index >= 0)
            {
                voices[index].Release();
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

            if (!string.IsNullOrEmpty(group) && warned.Add(group))
            {
                SoundLog.LogWarn("There is no group " + group + ": " + groups[0] + " is used instead.");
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
