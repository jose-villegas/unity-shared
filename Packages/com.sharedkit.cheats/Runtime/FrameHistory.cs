using System;
using System.Text;
using UnityEngine;
using UnityEngine.Profiling;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    internal sealed class FrameHistory
    {
        internal const string Id = "system.frame";
        private readonly float[] _samples = new float[40];
        private int _head;
        private int _count;
        private int _same;

        internal int Revision { get; private set; }

        internal MenuEntry[] Readings()
        {
            var build = Application.version;
            var guid = Application.buildGUID;
            if (!string.IsNullOrEmpty(guid) && !Application.isEditor)
            {
                build += " / " + guid.Substring(0, Math.Min(7, guid.Length));
            }
            var device = SystemInfo.deviceModel;
            return new[]
            {
                Diagnostic.Reading(Id, "Performance", "Frame", Write),
                Diagnostic.Reading("system.memory", "Performance", "Unity memory", Memory),
                Diagnostic.Reading("system.build", "System", "Build", () => build),
                Diagnostic.Reading("system.device", "System", "Device", () => device)
            };
        }

        internal void Sample(float seconds)
        {
            if (!(seconds > 0))
            {
                return;
            }
            if (_samples[(_head + _samples.Length - 1) % _samples.Length] != seconds)
            {
                _same = 0;
            }
            if (_same == _samples.Length)
            {
                return;
            }
            _same++;
            _samples[_head] = seconds;
            _head = (_head + 1) % _samples.Length;
            _count = Math.Min(_count + 1, _samples.Length);
            Revision++;
        }

        internal void Draw(MeshGenerationContext context)
        {
            var element = context.visualElement;
            var size = element.contentRect.size;
            var step = size.x / _samples.Length;
            var pen = context.painter2D;
            pen.lineWidth = Mathf.Max(1, step - 2);
            pen.lineCap = LineCap.Butt;
            // 2.5 frames at 60 Hz puts the 30 and 60 Hz guides at 20% and 60% from the top.
            const float target = 1f / 60;
            var bottom = size.y;
            for (var column = _samples.Length - _count; column < _samples.Length; column++)
            {
                var seconds = _samples[(_head + column) % _samples.Length];
                var x = (column + 0.5f) * step;
                pen.strokeColor = seconds <= target ? element.resolvedStyle.color : element.resolvedStyle.borderTopColor;
                pen.BeginPath();
                pen.MoveTo(new Vector2(x, bottom));
                pen.LineTo(new Vector2(x, bottom - Mathf.Max(1, size.y * Mathf.Clamp01(seconds / (2.5f * target)))));
                pen.Stroke();
            }
        }

        private void Write(StringBuilder text)
        {
            var total = 0f;
            for (var i = 0; i < _count; i++)
            {
                total += _samples[i];
            }
            if (_count == 0)
            {
                text.Append("…");
                return;
            }
            var tenths = Mathf.RoundToInt(10000 * total / _count);
            text.Append(Mathf.RoundToInt(_count / total)).Append(" fps   ").Append(tenths / 10)
                .Append('.').Append(tenths % 10).Append(" ms");
        }

        private static void Memory(StringBuilder text)
        {
            var bytes = Profiler.GetTotalAllocatedMemoryLong();
            if (bytes > 0)
            {
                text.Append(bytes / (1024 * 1024)).Append(" MiB");
            }
            else
            {
                text.Append("N/A");
            }
        }
    }
}
