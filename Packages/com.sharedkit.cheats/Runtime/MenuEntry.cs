using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    public interface ICheatBinding : IDisposable
    {
        void Refresh();
    }

    public abstract class MenuEntry
    {
        internal MenuEntry(string id, string section, string name)
        {
            if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(section) || string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException("Supply an ID, section and name.");
            }
            Id = id;
            Section = section;
            Name = name;
        }

        public string Id { get; }
        public string Section { get; }
        public string Name { get; }
    }

    public readonly struct SliderBand
    {
        public readonly float Start;
        public readonly float End;
        public readonly Color Tint;

        /// <summary>A range in slider units. A start above the end wraps across the ends of the track.</summary>
        public SliderBand(float start, float end, Color tint)
        {
            Start = start;
            End = end;
            Tint = tint;
        }
    }

    public sealed class CheatRow : MenuEntry
    {
        internal readonly List<Action<RowView>> Controls = new();
        internal readonly string[] Tags;

        public CheatRow(string id, string section, string name, params string[] tags) : base(id, section, name)
        {
            Tags = (string[])tags.Clone();
            if (Array.Exists(Tags, string.IsNullOrWhiteSpace))
            {
                throw new ArgumentException("Tags need a name.", nameof(tags));
            }
        }

        public CheatRow Button(Action run) => Button(Name, run);

        public CheatRow Button(string caption, Action run) => Button(() => caption, run);

        public CheatRow Button(Func<string> caption, Action run) => Add(view => view.Button(caption, run));

        public CheatRow Switch(Func<bool> read, Action<bool> write) => Switch(() => Name, read, write);

        public CheatRow Switch(string caption, Func<bool> read, Action<bool> write) => Switch(() => caption, read, write);

        public CheatRow Switch(Func<string> caption, Func<bool> read, Action<bool> write) =>
            Add(view => view.Switch(caption, read, write));

        public CheatRow Label(Func<string> read) => Add(view => view.Label(read));

        public CheatRow Buttons(IReadOnlyList<string> labels, Action<int> run) =>
            Add(view => view.Choices(null, labels, null, run, false));

        public CheatRow Choice(string caption, IReadOnlyList<string> labels, Func<int> read, Action<int> write) =>
            Add(view => view.Choices(caption, labels, read, write, false));

        public CheatRow Dropdown(string caption, IReadOnlyList<string> labels, Func<int> read, Action<int> write) =>
            Add(view => view.Choices(caption, labels, read, write, true));

        public CheatRow Stepper(string caption, Func<int> read, Action<int> write, int min = int.MinValue, int max = int.MaxValue)
        {
            if (max < min)
            {
                throw new ArgumentOutOfRangeException(nameof(max));
            }
            return Add(view => view.Stepper(caption, read, write, min, max));
        }

        public CheatRow Slider(string caption, float min, float max, Func<float> read, Action<float> write,
            params SliderBand[] bands)
        {
            if (!(max > min))
            {
                throw new ArgumentOutOfRangeException(nameof(max));
            }
            return Add(view => view.Slider(caption, min, max, read, write, bands));
        }

        public CheatRow Inline(Action<CheatRow> describe)
        {
            var group = new CheatRow(Id, Section, Name);
            describe(group);
            return Add(view => view.Inline(group.Controls));
        }

        /// <summary>Call the second argument of bind when the control performs a cheat.</summary>
        public CheatRow Custom(VisualTreeAsset tree, Func<VisualElement, Action, ICheatBinding> bind) =>
            Add(view => view.Custom(tree, bind));

        private CheatRow Add(Action<RowView> control)
        {
            Controls.Add(control);
            return this;
        }
    }

    public static class Diagnostic
    {
        public static MenuEntry Reading(string id, string section, string name, Func<string> read) =>
            Reading(id, section, name, text => text.Append(read()));

        public static MenuEntry Reading(string id, string section, string name, Action<StringBuilder> write) =>
            new ReadingEntry(id, section, name, write);

        /// <summary>The first mode is Off. The game owns the current mode, even after the sheet closes.</summary>
        public static MenuEntry Overlay(string id, string section, string name, IReadOnlyList<string> modes,
            Func<int> read, Action<int> select)
        {
            if (modes.Count < 2)
            {
                throw new ArgumentException("Supply Off and one or more modes.", nameof(modes));
            }
            return new PanelEntry(id, section, name, view => view.Choices(name, modes, read, select, false));
        }

        public static MenuEntry Panel(string id, string section, VisualTreeAsset tree, Func<VisualElement, ICheatBinding> bind) =>
            new PanelEntry(id, section, section, view => view.Custom(tree, (root, _) => bind(root)));
    }

    internal sealed class ReadingEntry : MenuEntry
    {
        internal readonly Action<StringBuilder> Write;

        internal ReadingEntry(string id, string section, string name, Action<StringBuilder> write) : base(id, section, name)
        {
            Write = write ?? throw new ArgumentNullException(nameof(write));
        }
    }

    internal sealed class PanelEntry : MenuEntry
    {
        internal readonly Action<RowView> Bind;

        internal PanelEntry(string id, string section, string name, Action<RowView> bind) : base(id, section, name)
        {
            Bind = bind;
        }
    }
}
