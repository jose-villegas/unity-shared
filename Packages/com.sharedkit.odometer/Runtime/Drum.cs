using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Odometer
{
    public readonly struct DrumPose
    {
        public readonly float Offset;
        public readonly float Height;
        public readonly float Opacity;

        // Signed quarter turns from the front of the drum. Positive offsets point down.
        public DrumPose(float turns)
        {
            var angle = Mathf.Clamp(turns, -1, 1) * (Mathf.PI * 0.5f);
            Offset = Mathf.Sin(angle);
            Height = Mathf.Max(0, Mathf.Cos(angle));
            Opacity = Mathf.Sqrt(Height);
        }
    }

    internal sealed class Drum : IDisposable
    {
        private readonly VisualElement _host;
        private readonly Action<float> _render;
        private readonly IVisualElementScheduledItem _timer;
        private readonly float _seconds;
        private double _started;

        internal float Progress { get; private set; } = 1;

        internal Drum(VisualElement host, float seconds, Action<float> render)
        {
            _host = host;
            _seconds = seconds;
            _render = render;
            _timer = host.schedule.Execute(Tick).Every(1);
            _timer.Pause();
            host.RegisterCallback<DetachFromPanelEvent>(OnDetach);
        }

        public void Dispose()
        {
            _host.UnregisterCallback<DetachFromPanelEvent>(OnDetach);
            Finish();
        }

        internal void Start(float elapsed = 0)
        {
            if (_host.panel == null || _seconds <= 0 || _host.resolvedStyle.height <= 0)
            {
                Finish();
                return;
            }
            _started = Time.unscaledTimeAsDouble - elapsed * _seconds;
            _timer.Resume();
            Tick();
        }

        internal void Finish()
        {
            _timer.Pause();
            Progress = 1;
            _render(1);
        }

        private void OnDetach(DetachFromPanelEvent evt)
        {
            Finish();
        }

        private void Tick()
        {
            Progress = Mathf.Clamp01((float)((Time.unscaledTimeAsDouble - _started) / _seconds));
            if (Progress >= 1)
            {
                Finish();
                return;
            }
            _render(Mathf.SmoothStep(0, 1, Progress));
        }
    }
}
