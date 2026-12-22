using System;
using System.Collections.Generic;
using System.Linq;

namespace Shared.Cheats
{
    internal sealed class MenuEntries : IDisposable
    {
        private readonly List<MenuEntry> _items = new();
        private readonly HashSet<string> _stars = new(StringComparer.Ordinal);
        private readonly HashSet<Registration> _owners = new();
        private bool _disposed;

        internal event Action Changed;
        internal IReadOnlyList<MenuEntry> Items => _items;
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
            _items.Clear();
            _stars.Clear();
        }

        internal IDisposable Register(IEnumerable<MenuEntry> source)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(CheatMenu));
            }
            var batch = source.ToArray();
            var ids = new HashSet<string>(_items.Select(item => item.Id), StringComparer.Ordinal);
            foreach (var item in batch)
            {
                if (item == null || !ids.Add(item.Id) || item is CheatRow row && row.Controls.Count == 0)
                {
                    throw new ArgumentException("Entries need unique IDs and controls: " + item?.Id, nameof(source));
                }
            }
            var owner = new Registration(this, batch);
            _owners.Add(owner);
            _items.AddRange(batch);
            Changed?.Invoke();
            return owner;
        }

        internal bool Contains(MenuEntry item) => _items.Contains(item);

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

        private sealed class Registration : IDisposable
        {
            private MenuEntries _registry;
            private MenuEntry[] _batch;

            internal Registration(MenuEntries registry, MenuEntry[] batch)
            {
                _registry = registry;
                _batch = batch;
            }

            public void Dispose()
            {
                var registry = _registry;
                if (registry == null)
                {
                    return;
                }
                registry._owners.Remove(this);
                foreach (var item in _batch)
                {
                    registry._items.Remove(item);
                }
                Detach();
                registry.Changed?.Invoke();
            }

            internal void Detach()
            {
                _registry = null;
                _batch = null;
            }
        }
    }
}
