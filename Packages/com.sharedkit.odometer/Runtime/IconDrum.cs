using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Odometer
{
    // The host clips two overlapping, equally sized faces. Their artwork and tint come from USS.
    public sealed class IconDrum : IDisposable
    {
        private readonly VisualElement _first;
        private readonly VisualElement _second;
        private readonly Drum _drum;
        private bool? _state;

        public IconDrum(VisualElement host, VisualElement first, VisualElement second, float seconds = 0.32f)
        {
            _first = first;
            _second = second;
            _drum = new Drum(host, seconds, Render);
        }

        public void Dispose()
        {
            // The caller keeps both faces, and disposal removes the callback that would settle them.
            if (_state.HasValue && (_drum.Progress < 1 || _drum.FullyDetached))
            {
                Render(1);
            }
            _state = null;
            _drum.Dispose();
        }

        public void Show(bool second, bool animate = true)
        {
            var previous = _state;
            _state = second;
            if (!previous.HasValue || !animate)
            {
                _drum.Finish();
            }
            else if (previous != second)
            {
                // Reverse from the currently visible angle if the state flips mid-turn.
                _drum.Start(1 - _drum.Progress);
            }
        }

        private void Render(float progress)
        {
            var angle = _state == true ? progress : 1 - progress;
            Apply(_first, new DrumPose(-angle));
            Apply(_second, new DrumPose(1 - angle));
        }

        private static void Apply(VisualElement face, DrumPose pose)
        {
            face.style.opacity = pose.Opacity;
            face.style.translate = new Translate(0, Length.Percent(55 * pose.Offset));
            face.style.scale = new Scale(new Vector3(1, Mathf.Max(0.001f, pose.Height), 1));
        }
    }
}
