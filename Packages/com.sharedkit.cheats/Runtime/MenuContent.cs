using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    internal sealed class MenuContent : IDisposable
    {
        private readonly Templates _templates;
        private readonly MenuEntries _entries;
        private readonly FrameHistory _history;
        private readonly MenuLog _log;
        private readonly Action<string> _warn;
        private readonly Action _used;
        private readonly List<Bindings> _bindings = new();
        private readonly HashSet<(MenuTab, string)> _folded = new();
        private readonly Dictionary<(MenuTab, string), Vector2> _offsets = new();
        // The tag chosen on each screen. Without a screen the name is empty.
        private readonly Dictionary<string, string> _tags = new();
        private readonly Dictionary<int, VisualElement> _messages = new();
        private SheetWindow _window;
        private VisualElement _list;
        private MenuTab _tab;
        // The screen the list was made for.
        private string _context;
        // Where the list should be scrolled to, and how far it got. A shorter list in between must not forget the place.
        private Vector2 _goal;
        private Vector2? _reached;
        private string _search = "";
        private bool _tagsExpanded;
        private bool _finding;
        private (Template Kind, string Id)? _focus;
        private int _logRevision;
        private int _version;
        private bool _dirty;
        private bool _disposed;

        internal MenuContent(Templates templates, MenuEntries entries, FrameHistory history, MenuLog log,
            Action<string> warn, Action used)
        {
            _templates = templates;
            _entries = entries;
            _history = history;
            _log = log;
            _warn = warn;
            _used = used;
        }

        internal bool Sampling { get; private set; }
        // The log is the same on every screen.
        private (MenuTab, string) Place => (_tab, _tab == MenuTab.Log ? null : _context);

        public void Dispose()
        {
            _disposed = true;
            Detach();
        }

        internal void Detach()
        {
            _version++;
            KeepPlace();
            Unbind();
            _messages.Clear();
            _focus = null;
            _window = null;
            _list = null;
        }

        internal void Show(SheetWindow window, MenuTab tab)
        {
            Detach();
            _tab = tab;
            _window = window;
            window.Activate(tab, _finding);
            var scroll = window.Scroll;
            scroll.Clear();
            if (tab == MenuTab.Cheats && _finding)
            {
                Search(scroll);
            }
            AddList();
            Rebuild();
        }

        internal void ToggleSearch(Action<MenuTab> select)
        {
            _finding = _tab != MenuTab.Cheats || !_finding;
            if (!_finding)
            {
                _search = "";
                _tags.Clear();
            }
            select(MenuTab.Cheats);
            _goal = Vector2.zero;
            if (_finding)
            {
                _window.Scroll.Q<TextField>("search").Focus();
            }
        }

        internal void Chips(VisualElement parent)
        {
            Detach();
            _list = parent;
            Rebuild();
        }

        internal void Invalidate()
        {
            _version++;
            _dirty = true;
            Unbind();
        }

        internal void Tick(bool refresh)
        {
            if (_list == null)
            {
                return;
            }
            if (_dirty)
            {
                Rebuild();
                return;
            }
            if (refresh)
            {
                if (_tab == MenuTab.Log && _window != null && _logRevision != _log.Revision)
                {
                    Messages();
                }
                for (var i = 0; i < _bindings.Count; i++)
                {
                    _bindings[i].Refresh();
                }
            }
        }

        private void Unbind()
        {
            Sampling = false;
            while (_bindings.Count > 0)
            {
                var binding = _bindings[^1];
                _bindings.RemoveAt(_bindings.Count - 1);
                binding.Dispose();
            }
        }

        private void Rebuild()
        {
            var version = ++_version;
            _dirty = false;
            Unbind();
            if (version != _version)
            {
                return;
            }
            if (_window != null && _context != _entries.Context)
            {
                ChangeContext();
            }
            _list.Clear();
            if (_window == null)
            {
                Mount(_entries.Items.OfType<ReadingEntry>().Where(_entries.Starred), version);
                return;
            }
            switch (_tab)
            {
                case MenuTab.Cheats:
                    Cheats(version);
                    break;
                case MenuTab.Diagnostics:
                    Places(_entries.Items.Where(item => item is not CheatRow).OrderBy(item => item.Section == "System" ? 1 : 0), version);
                    break;
                case MenuTab.Log:
                    _messages.Clear();
                    Messages();
                    break;
            }
            if (version == _version && _focus.HasValue)
            {
                _window.Activate(_tab, _finding);
                _focus = null;
            }
        }

        private void AddList()
        {
            _context = _entries.Context;
            _reached = null;
            _goal = _offsets.TryGetValue(Place, out var kept) ? kept : Vector2.zero;
            var list = _list = new VisualElement();
            list.AddToClassList("cheats-rows");
            list.RegisterCallback<GeometryChangedEvent>(Restore);
            _window.Scroll.Add(list);

            void Restore(GeometryChangedEvent evt)
            {
                list.UnregisterCallback<GeometryChangedEvent>(Restore);
                // The old list's scroller limits can still apply before this layout pass.
                list.schedule.Execute(() =>
                {
                    if (_list == list)
                    {
                        _window.Scroll.scrollOffset = _goal;
                        _reached = _window.Scroll.scrollOffset;
                    }
                });
            }
        }

        private void KeepPlace()
        {
            if (_window == null)
            {
                return;
            }
            var offset = _window.Scroll.scrollOffset;
            if (_reached.HasValue && _reached != offset)
            {
                _goal = offset;
            }
            _offsets[Place] = _goal;
        }

        // The search field and the sheet stay as they are.
        private void ChangeContext()
        {
            KeepPlace();
            var focused = _list.focusController?.focusedElement as VisualElement;
            var lost = focused != null && _list.Contains(focused);
            _messages.Clear();
            _list.RemoveFromHierarchy();
            AddList();
            if (lost)
            {
                _window.Activate(_tab, _finding);
            }
        }

        private void KeepFocus(Button button, Template kind, string id)
        {
            var key = (kind, id);
            button.clicked += () => _focus = key;
            if (_focus == key)
            {
                _focus = null;
                button.Focus();
            }
        }

        private void Search(ScrollView scroll)
        {
            var root = _templates.Add(Template.Search, scroll);
            var field = root.Q<TextField>("search");
            field.SetValueWithoutNotify(_search);
            field.RegisterValueChangedCallback(evt =>
            {
                _search = evt.newValue ?? "";
                _dirty = true;
            });
            root.Q<Button>("clear").clicked += () =>
            {
                field.value = "";
                field.Focus();
            };
        }

        private void Cheats(int version)
        {
            // The rows with the chosen tag may be gone. It applies again when they return.
            _tags.TryGetValue(_context ?? "", out var tag);
            if (!_entries.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            {
                tag = null;
            }
            if (_finding)
            {
                Tags(tag);
            }
            var matches = _entries.Filter(_search, tag).ToList();
            if (matches.Count == 0)
            {
                Notice("No matching cheats");
                return;
            }
            var favourites = matches.Where(_entries.Starred).ToList();
            if (Mount(favourites, version))
            {
                Places(matches.Except(favourites), version);
            }
        }

        private void Tags(string selected)
        {
            var tags = _entries.Tags.ToList();
            if (tags.Count == 0)
            {
                return;
            }
            var strip = new VisualElement();
            strip.AddToClassList("cheats-tags");
            _list.Add(strip);
            void Tag(string tag)
            {
                var button = _templates.Add(Template.Tag, strip).Q<Button>("action");
                var active = string.Equals(tag, selected, StringComparison.OrdinalIgnoreCase);
                button.text = tag ?? "All";
                button.EnableInClassList("is-selected", active);
                KeepFocus(button, Template.Tag, tag);
                button.clicked += () =>
                {
                    _tags[_context ?? ""] = active ? null : tag;
                    _dirty = true;
                };
            }
            Tag(null);
            if (tags.Count <= 5 || _tagsExpanded)
            {
                tags.ForEach(Tag);
            }
            else if (selected != null)
            {
                Tag(selected);
            }
            if (tags.Count > 5)
            {
                var more = _templates.Add(Template.Tag, strip).Q<Button>("action");
                KeepFocus(more, Template.Tag, "");
                more.text = _tagsExpanded ? "Fewer" : $"Tags ({tags.Count})";
                more.clicked += () =>
                {
                    _tagsExpanded = !_tagsExpanded;
                    _dirty = true;
                };
            }
        }

        private bool Group(string id, string name, int count)
        {
            var key = (_tab, id);
            var root = _templates.Add(Template.Group, _list);
            root.Q<Label>("caption").text = name;
            root.Q<Label>("count").SetText(count);
            root.Q("arrow").generateVisualContent += SheetGraphics.Arrow;
            root.EnableInClassList("is-folded", _folded.Contains(key));
            var fold = root.Q<Button>("fold");
            KeepFocus(fold, Template.Group, id);
            fold.clicked += () =>
            {
                if (!_folded.Add(key))
                {
                    _folded.Remove(key);
                }
                _dirty = true;
            };
            return !_folded.Contains(key);
        }

        private void Cheat(CheatRow row)
        {
            var root = _templates.Add(Template.Row, _list);
            root.userData = row.Id;
            root.Q<Label>("caption").text = row.Name;
            Star(root, row);
            var controls = root.Q("controls");
            var binding = Bind(_used);
            var view = new RowView(_templates, controls, binding);
            foreach (var control in row.Controls)
            {
                binding.Invoke(() => control(view));
            }
            binding.Refresh();
            // A control already carrying its own title needs no second copy of the name.
            if (controls.childCount == 1)
            {
                var only = controls[0];
                var single = only is Toggle || only is Button action && RowView.Face(action).text == row.Name ||
                    only.Q<Label>("caption")?.text == row.Name;
                root.EnableInClassList("is-single", single);
                root.EnableInClassList("is-presets", only.ClassListContains("cheats-presets"));
            }
        }

        private void Star(VisualElement parent, MenuEntry entry)
        {
            var root = _templates.Add(Template.Star, parent.Q("star-slot"));
            var star = root.Q<Button>("star");
            KeepFocus(star, Template.Star, entry.Id);
            var selected = _entries.Starred(entry);
            star.EnableInClassList("is-starred", selected);
            star.tooltip = selected ? "Unstar" : "Star";
            root.Q("icon").generateVisualContent += context => SheetGraphics.Star(context, selected);
            star.clicked += () =>
            {
                if (!_disposed && _entries.Contains(entry))
                {
                    _entries.ToggleStar(entry);
                }
            };
        }

        // The current screen's sections under its name, then those for every screen. Without a screen there are no headings.
        private void Places(IEnumerable<MenuEntry> entries, int version)
        {
            foreach (var part in entries.ToLookup(_entries.IsLocal).OrderByDescending(part => part.Key))
            {
                var name = part.Key ? _context : "Everywhere";
                if (_context != null)
                {
                    var heading = _templates.Add(Template.Label, _list).Q<Label>("text");
                    heading.text = name;
                    heading.AddToClassList("cheats-context");
                }
                if (!Groups(part.GroupBy(entry => entry.Section), part.Key ? name : "", version))
                {
                    return;
                }
            }
        }

        private bool Groups(IEnumerable<IGrouping<string, MenuEntry>> groups, string place, int version)
        {
            foreach (var group in groups)
            {
                if (Group(place + "/" + group.Key, group.Key, group.Count()) && !Mount(group, version))
                {
                    return false;
                }
            }
            return true;
        }

        private bool Mount(IEnumerable<MenuEntry> entries, int version)
        {
            foreach (var item in entries)
            {
                switch (item)
                {
                    case CheatRow row:
                        Cheat(row);
                        break;
                    case ReadingEntry reading:
                        Reading(reading, _window == null);
                        break;
                    case PanelEntry panel:
                        var binding = Bind(null);
                        var host = new VisualElement();
                        host.AddToClassList("cheats-panel");
                        _list.Add(host);
                        binding.Invoke(() => panel.Bind(new RowView(_templates, host, binding)));
                        binding.Refresh();
                        break;
                }
                // A binder or initial getter can remove the very collection being enumerated.
                if (version != _version)
                {
                    return false;
                }
            }
            return true;
        }

        private void Reading(ReadingEntry entry, bool chip)
        {
            var root = _templates.Add(chip ? Template.Chip : Template.Reading, _list);
            root.userData = entry.Id;
            if (chip)
            {
                Ignore(root);
            }
            else
            {
                Star(root, entry);
            }
            var value = root.Q<Label>("amount");
            root.Q<Label>("caption").text = entry.Name;
            var binding = Bind(null);
            var text = new StringBuilder(64);
            var version = _version;
            binding.Watch(() =>
            {
                text.Clear();
                entry.Write(text);
                if (version == _version)
                {
                    value.SetText(text);
                }
            });
            if (entry.Id == FrameHistory.Id)
            {
                Sampling = true;
                if (!chip)
                {
                    var graph = _templates.Add(Template.Graph, _list).Q("graph");
                    graph.generateVisualContent += _history.Draw;
                    var revision = _history.Revision;
                    binding.Watch(() =>
                    {
                        if (revision != _history.Revision)
                        {
                            revision = _history.Revision;
                            graph.MarkDirtyRepaint();
                        }
                    });
                }
            }
            binding.Refresh();
        }

        private Bindings Bind(Action used)
        {
            var binding = new Bindings(_warn, used);
            _bindings.Add(binding);
            return binding;
        }

        private static void Ignore(VisualElement element)
        {
            element.pickingMode = PickingMode.Ignore;
            element.focusable = false;
            for (var i = 0; i < element.hierarchy.childCount; i++)
            {
                Ignore(element.hierarchy[i]);
            }
        }

        private void Messages()
        {
            _logRevision = _log.Revision;
            if (_messages.Count == 0)
            {
                _list.Clear();
            }
            for (var i = _list.childCount - 1; i >= 0; i--)
            {
                var id = (int)_list[i].userData;
                if (id < _log.OldestId)
                {
                    _messages.Remove(id);
                    _list.RemoveAt(i);
                }
            }
            var index = 0;
            foreach (var message in _log.Recent())
            {
                if (!_messages.TryGetValue(message.Id, out var item))
                {
                    item = Message(message);
                    _messages.Add(message.Id, item);
                }
                if (_list[index] != item)
                {
                    _list.Insert(index, item);
                }
                index++;
            }
            if (_list.childCount == 0)
            {
                Notice("No messages yet");
            }
        }

        private VisualElement Message(MenuLog.Message message)
        {
            var root = _templates.Add(Template.Message, _list);
            root.userData = message.Id;
            root.EnableInClassList("is-error", message.Error);
            var button = root.Q<Button>("fold");
            var trace = root.Q<Label>("trace");
            button.enableRichText = trace.enableRichText = false;
            var line = message.Text ?? "";
            button.text = line.Length > 160 ? line.Substring(0, 160) + "…" : line;
            trace.style.display = DisplayStyle.None;
            button.clicked += () =>
            {
                trace.text = message.Details;
                trace.style.display = trace.style.display.value == DisplayStyle.None ? DisplayStyle.Flex : DisplayStyle.None;
            };
            root.Q<Button>("copy").clicked += () => _log.Copy(message.Details);
            return root;
        }

        private void Notice(string text)
        {
            _templates.Add(Template.Label, _list).Q<Label>("text").text = text;
        }
    }
}
