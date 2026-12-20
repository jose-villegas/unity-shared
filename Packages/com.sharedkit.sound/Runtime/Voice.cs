using UnityEngine;

namespace Shared.Sound
{
    /// <summary>One AudioSource and the play it is giving.</summary>
    internal sealed class Voice
    {
        // Below any pitch a game would ask for, so that every one-shot ends.
        private const float LowestPitch = 0.01f;

        // How long a source may be silent before it counts as stopped: one just scheduled, or resuming with the app,
        // can be silent for a moment.
        private const float SilenceAllowed = 0.5f;

        private Ramp fade;
        private Ramp volume;
        private Ramp pitch;
        private double startAt;
        private float level;
        private float writtenVolume;
        private float writtenPitch;
        private float untilStart;
        private float elapsed;
        private float silent;
        private int position;
        private bool scheduled;
        private bool heard;

        /// <summary>Which play it is, 0 when free. A later play has a higher one.</summary>
        internal long Play { get; private set; }

        internal AudioSource Source { get; private set; }

        internal Sound Sound { get; private set; }

        internal AudioClip Clip { get; private set; }

        internal int Group { get; private set; }

        internal bool Loop { get; private set; }

        /// <summary>Its clip is still loading.</summary>
        internal bool Waiting { get; private set; }

        internal bool Stopping { get; private set; }

        internal bool Free => Play == 0;

        /// <summary>Its source or its clip was destroyed.</summary>
        internal bool Broken => Source == null || Clip == null;

        internal void Attach(AudioSource source)
        {
            Release();
            Source = source;
        }

        internal void Begin(long play, Sound sound, AudioClip clip, int group, float playVolume, float playPitch)
        {
            Play = play;
            Sound = sound;
            Clip = clip;
            Group = group;
            Loop = sound.Loop;
            Waiting = true;
            Stopping = scheduled = heard = false;
            elapsed = silent = 0f;
            position = 0;
            volume = new Ramp(playVolume);
            pitch = new Ramp(AtLeastLowest(playPitch));
            fade = new Ramp(0f);
            fade.To(1f, sound.FadeIn);
        }

        /// <summary>Readies the source, undoing what a game may have changed on it in an earlier play.</summary>
        internal void Prepare(float pan, double at, float groupLevel)
        {
            Source.clip = Clip;
            Source.loop = Loop;
            Source.panStereo = pan;
            Source.spatialBlend = 0f;
            Source.mute = false;
            Source.outputAudioMixerGroup = null;
            startAt = at;
            level = groupLevel;
            writtenVolume = writtenPitch = float.NaN;
            Apply();
        }

        internal void Start()
        {
            Waiting = false;
            Apply();
            untilStart = (float)(startAt - AudioSettings.dspTime);
            scheduled = untilStart > 0f;
            if (scheduled)
            {
                Source.PlayScheduled(startAt);
            }
            else
            {
                Source.Play();
            }
        }

        /// <returns>False when the play is over.</returns>
        internal bool Tick(float seconds)
        {
            if (scheduled)
            {
                // The seconds are counted here too, in case the audio clock has stopped.
                untilStart -= seconds;
                scheduled = AudioSettings.dspTime < startAt && untilStart > -SilenceAllowed;
                if (scheduled)
                {
                    Apply();
                    return true;
                }
            }

            if (!Sounding(seconds))
            {
                return false;
            }

            elapsed += seconds;
            if (Sound.MaxSeconds > 0f && elapsed >= Sound.MaxSeconds && !Stopping && !Stop(Sound.FadeOut))
            {
                return false;
            }

            fade.Tick(seconds);
            volume.Tick(seconds);
            pitch.Tick(seconds);
            Apply();
            return !Stopping || fade.Left > 0f;
        }

        /// <returns>False when there is nothing to fade, so the play is over.</returns>
        internal bool Stop(float seconds)
        {
            if (Waiting || scheduled || seconds <= 0f)
            {
                return false;
            }

            // Asked again while fading: only to be quicker, or it might never end.
            if (!Stopping || seconds < fade.Left)
            {
                fade.To(0f, seconds);
            }

            Stopping = true;
            return true;
        }

        /// <summary>A loop asked for again while it fades out: it comes back up from where it is, as a new play.</summary>
        internal void Revive(long play, float playVolume, float playPitch)
        {
            Play = play;
            Stopping = false;
            elapsed = 0f;
            fade.To(1f, Sound.FadeIn);
            volume.To(playVolume, Sound.FadeIn);
            pitch.To(AtLeastLowest(playPitch), Sound.FadeIn);
            Apply();
        }

        // These are written at once, as a scheduled sound may start before the next frame.
        internal void SetLevel(float value)
        {
            level = value;
            Apply();
        }

        internal void SetVolume(float value, float seconds)
        {
            volume.To(value, seconds);
            Apply();
        }

        internal void SetPitch(float value, float seconds)
        {
            pitch.To(AtLeastLowest(value), seconds);
            Apply();
        }

        internal void Release()
        {
            if (Free)
            {
                return;
            }

            if (Source != null)
            {
                Source.Stop();
                Source.clip = null;
            }

            Play = 0;
            Sound = null;
            Clip = null;
        }

        private static float AtLeastLowest(float value)
        {
            return Mathf.Max(LowestPitch, value);
        }

        private void Apply()
        {
            var newVolume = Sound.Volume * volume.Value * fade.Value * level;
            if (newVolume != writtenVolume)
            {
                Source.volume = writtenVolume = newVolume;
            }

            if (pitch.Value != writtenPitch)
            {
                Source.pitch = writtenPitch = pitch.Value;
            }
        }

        private bool Sounding(float seconds)
        {
            if (Source.isPlaying)
            {
                heard = true;
                silent = 0f;
                position = Loop ? Source.timeSamples : 0;
                return true;
            }

            if (Stopping || heard && !Loop)
            {
                return false;
            }

            silent += seconds;
            if (silent < SilenceAllowed)
            {
                return true;
            }

            if (!Loop)
            {
                return false;
            }

            // Something stopped it, such as the audio device changing: it goes on from where it was.
            silent = 0f;
            Source.Play();
            Source.timeSamples = position;
            return true;
        }
    }
}
