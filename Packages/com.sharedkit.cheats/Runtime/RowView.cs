using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    internal sealed class RowView
    {
        private readonly Templates _templates;
        private readonly VisualElement _parent;
        private readonly Bindings _bindings;

        internal RowView(Templates templates, VisualElement parent, Bindings bindings)
        {
            _templates = templates;
            _parent = parent;
            _bindings = bindings;
        }

        internal void Inline(List<Action<RowView>> controls)
        {
            var line = _templates.Add(Template.Inline, _parent);
            var view = new RowView(_templates, line, _bindings);
            foreach (var control in controls)
            {
                if (_bindings.Disposed)
                {
                    return;
                }
                control(view);
            }
        }

        internal void Custom(VisualTreeAsset tree, Func<VisualElement, Action, ICheatBinding> bind)
        {
            var root = tree.CloneTree();
            _parent.Add(root);
            _bindings.Custom(root, bind);
        }

        internal static TextElement Face(Button button) => button.Q<TextElement>("face") ?? button;

        internal void Button(Func<string> caption, Action run)
        {
            var button = _templates.Add(Template.Button, _parent).Q<Button>("action");
            var face = Face(button);
            button.clicked += () => _bindings.Run(run);
            _bindings.Watch(() => Text(face, caption()));
        }

        internal void Switch(Func<string> caption, Func<bool> read, Action<bool> write)
        {
            var toggle = _templates.Add(Template.Switch, _parent).Q<Toggle>("value");
            toggle.RegisterValueChangedCallback(evt => _bindings.Change(read, write, evt.newValue));
            _bindings.Watch(() =>
            {
                var name = caption();
                if (toggle.label != name)
                {
                    toggle.label = name;
                }
                if (!_bindings.Disposed)
                {
                    Sync(toggle, read());
                }
            });
        }

        internal void Label(Func<string> read)
        {
            var label = _templates.Add(Template.Label, _parent).Q<Label>("text");
            _bindings.Watch(() => Text(label, read()));
        }

        internal void Choices(string caption, IReadOnlyList<string> labels, Func<int> read, Action<int> select, bool dropdown)
        {
            var root = _templates.Add(dropdown ? Template.Dropdown : Template.Choice, _parent);
            var grid = root.Q("options");
            Caption(root, caption);
            if (read == null && labels.Count is 2 or 3)
            {
                var shortLabels = true;
                foreach (var label in labels)
                {
                    shortLabels &= label.Length <= 5;
                }
                root.EnableInClassList("cheats-presets", shortLabels);
            }
            var fold = dropdown ? root.Q<Button>("fold") : null;
            if (dropdown)
            {
                SetExpanded(grid, false);
                fold.clicked += () => SetExpanded(grid, grid.style.display.value == DisplayStyle.None);
                root.RegisterCallback<NavigationCancelEvent>(evt =>
                {
                    if (grid.style.display.value != DisplayStyle.None)
                    {
                        SetExpanded(grid, false);
                        fold.Focus();
                        evt.StopPropagation();
                    }
                });
            }
            for (var index = 0; index < labels.Count; index++)
            {
                var button = _templates.Add(Template.Option, grid).Q<Button>("action");
                var pick = index;
                Face(button).text = labels[pick];
                button.clicked += () =>
                {
                    if (dropdown)
                    {
                        SetExpanded(grid, false);
                        fold.Focus();
                    }
                    if (read == null)
                    {
                        _bindings.Run(() => select(pick));
                    }
                    else
                    {
                        _bindings.Change(read, select, pick);
                    }
                };
            }
            if (read != null)
            {
                var face = dropdown ? Face(fold) : null;
                _bindings.Watch(() => Select(grid, face, labels, read()));
            }
        }

        internal void Stepper(string caption, Func<int> read, Action<int> write, int min, int max)
        {
            var root = _templates.Add(Template.Stepper, _parent);
            Caption(root, caption);
            var field = root.Q<IntegerField>("value");
            field.isDelayed = true;
            field.RegisterValueChangedCallback(evt =>
            {
                var value = Mathf.Clamp(evt.newValue, min, max);
                Sync(field, value);
                _bindings.Change(read, write, value);
            });
            Step(root.Q<Button>("less"), -1);
            Step(root.Q<Button>("more"), 1);
            _bindings.Watch(() =>
            {
                var focus = field.panel?.focusController.focusedElement as VisualElement;
                if (focus == null || focus != field && !field.Contains(focus))
                {
                    Sync(field, read());
                }
            });

            void Step(Button button, int amount)
            {
                RowGestures.Step(button, () => _bindings.Invoke(Apply));
                void Apply()
                {
                    var value = Math.Max(min, Math.Min(max, (long)read() + amount));
                    _bindings.Change(read, write, (int)value);
                }
            }
        }

        internal void Slider(string caption, float min, float max, Func<float> read, Action<float> write, SliderBand[] bands)
        {
            var root = _templates.Add(Template.Slider, _parent);
            Caption(root, caption);
            var slider = root.Q<Slider>("value");
            var value = root.Q<Label>("amount");
            slider.lowValue = min;
            slider.highValue = max;
            RowGestures.Slide(slider);
            var held = false;
            var shown = float.NaN;
            slider.RegisterCallback<PointerCaptureEvent>(_ => held = true, TrickleDown.TrickleDown);
            slider.RegisterCallback<PointerCaptureOutEvent>(_ => held = false, TrickleDown.TrickleDown);
            slider.RegisterValueChangedCallback(evt =>
            {
                Display(evt.newValue);
                _bindings.Change(read, write, evt.newValue);
            });
            _bindings.Watch(() =>
            {
                if (!held)
                {
                    Sync(slider, read());
                    Display(slider.value);
                }
            });
            var track = root.Q("bands");
            foreach (var band in bands)
            {
                if (band.Start > band.End)
                {
                    Paint(min, band.End, band.Tint);
                    Paint(band.Start, max, band.Tint);
                }
                else
                {
                    Paint(band.Start, band.End, band.Tint);
                }
            }

            void Display(float number)
            {
                if (!shown.Equals(number))
                {
                    shown = number;
                    value.SetText(number, "0.##");
                }
            }

            void Paint(float first, float last, Color tint)
            {
                var range = _templates.Add(Template.Band, track);
                range.style.left = Length.Percent(100 * Mathf.InverseLerp(min, max, first));
                range.style.right = Length.Percent(100 * (1 - Mathf.InverseLerp(min, max, last)));
                range.style.backgroundColor = tint;
            }
        }

        private static void Sync<T>(BaseField<T> field, T value)
        {
            if (!EqualityComparer<T>.Default.Equals(field.value, value))
            {
                field.SetValueWithoutNotify(value);
            }
        }

        private static void Text(TextElement element, string value)
        {
            if (element.text != value)
            {
                element.text = value;
            }
        }

        private static void Caption(VisualElement root, string caption)
        {
            var label = root.Q<Label>("caption");
            label.text = caption;
            SetExpanded(label, !string.IsNullOrEmpty(caption));
        }

        private static void SetExpanded(VisualElement element, bool shown)
        {
            element.style.display = shown ? DisplayStyle.Flex : DisplayStyle.None;
        }

        private static void Select(VisualElement grid, TextElement fold, IReadOnlyList<string> labels, int selected)
        {
            if (fold != null)
            {
                Text(fold, selected >= 0 && selected < labels.Count ? labels[selected] : "Choose");
            }
            for (var i = 0; i < grid.childCount; i++)
            {
                if (grid[i].ClassListContains("is-selected") != (i == selected))
                {
                    grid[i].EnableInClassList("is-selected", i == selected);
                }
            }
        }
    }
}
