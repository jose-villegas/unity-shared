using System;
using System.Collections.Generic;
using System.Linq;

namespace Shared.Cheats
{
    internal sealed class MenuEntries : IDisposable
    {
        private readonly HashSet<string> _stars = new(StringComparer.Ordinal);
        // In the order they came. The last one with a context names the current one.
        private readonly List<Registration> _owners = new();
        private MenuEntry[] _items = Array.Empty<MenuEntry>();
        private bool _disposed;

        internal event Action Changed;
        /// <summary>The screen that is shown, or null.</summary>
        internal string Context { get; private set; }
        /// <summary>What can be shown now: the current context's entries, then those for every screen.</summary>
        internal IReadOnlyList<MenuEntry> Items => _items;
        /// <summary>How many of the items belong to the current context.</summary>
        internal int Local { get; private set; }
        internal IEnumerable<string> Tags => _items.OfType<CheatRow>().SelectMany(row => row.Tags)
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(tag => tag, StringComparer.OrdinalIgnoreCase);
        internal bool HasChips => _items.Any(item => item is ReadingEntry && Starred(item));

        public void Dispose()
        {
            _disposed = true;
            Changed = null;
            foreach (var owner in _owners)
            {
                owner.Detach();
            }
            _owners.Clear();
            _items = Array.Empty<MenuEntry>();
            Local = 0;
            Context = null;
            _stars.Clear();
        }

        internal IDisposable Register(IEnumerable<MenuEntry> source, string context = null)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(CheatMenu));
            }
            var batch = source.ToArray();
            // A screen that is covered keeps its IDs, as it can come back.
            var ids = new HashSet<string>(_owners.SelectMany(owner => owner.Batch).Select(item => item.Id), StringComparer.Ordinal);
            foreach (var item in batch)
            {
                if (item == null || !ids.Add(item.Id) || item is CheatRow row && row.Controls.Count == 0)
                {
                    throw new ArgumentException("Entries need unique IDs and controls: " + item?.Id, nameof(source));
                }
            }
            var owner = new Registration(this, batch, context);
            _owners.Add(owner);
            Collect();
            return owner;
        }

        internal bool Contains(MenuEntry item) => Array.IndexOf(_items, item) >= 0;

        internal bool IsLocal(MenuEntry item)
        {
            var index = Array.IndexOf(_items, item);
            return index >= 0 && index < Local;
        }

        internal IEnumerable<CheatRow> Filter(string search, string tag)
        {
            return _items.OfType<CheatRow>().Where(row =>
                row.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0 &&
                (string.IsNullOrEmpty(tag) || row.Tags.Contains(tag, StringComparer.OrdinalIgnoreCase)));
        }

        internal bool Starred(MenuEntry item) => _stars.Contains(item.Id);

        internal string[] ExportStars() => _stars.OrderBy(id => id, StringComparer.Ordinal).ToArray();

        internal void RestoreStars(IEnumerable<string> ids)
        {
            var saved = ids.ToArray();
            _stars.Clear();
            _stars.UnionWith(saved);
            Changed?.Invoke();
        }

        internal void ToggleStar(MenuEntry item)
        {
            if (!_stars.Add(item.Id))
            {
                _stars.Remove(item.Id);
            }
            Changed?.Invoke();
        }

        private void Collect()
        {
            Context = _owners.FindLast(owner => owner.Context != null)?.Context;
            var local = _owners.Where(owner => owner.Context != null && owner.Context == Context)
                .SelectMany(owner => owner.Batch).ToArray();
            Local = local.Length;
            // A new array each time: a getter can remove its own entries while the old one is being walked.
            _items = local.Concat(_owners.Where(owner => owner.Context == null).SelectMany(owner => owner.Batch)).ToArray();
            Changed?.Invoke();
        }

        private sealed class Registration : IDisposable
        {
            private MenuEntries _registry;

            internal Registration(MenuEntries registry, MenuEntry[] batch, string context)
            {
                _registry = registry;
                Batch = batch;
                Context = context;
            }

            internal MenuEntry[] Batch { get; private set; }
            internal string Context { get; }

            public void Dispose()
            {
                var registry = _registry;
                if (registry == null)
                {
                    return;
                }
                registry._owners.Remove(this);
                Detach();
                // Leaving a covered screen changes nothing in sight.
                if (Context == null || Context == registry.Context)
                {
                    registry.Collect();
                }
            }

            internal void Detach()
            {
                _registry = null;
                Batch = null;
            }
        }
    }
}
