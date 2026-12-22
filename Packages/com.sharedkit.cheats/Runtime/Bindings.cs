using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    internal sealed class Bindings : IDisposable
    {
        private readonly List<Action> _refresh = new();
        private readonly List<ICheatBinding> _custom = new();
        private readonly Action<string> _warn;
        private readonly Action _used;
        private bool _disposed;
        private HashSet<Action> _failedReads;

        internal bool Disposed => _disposed;

        internal Bindings(Action<string> warn, Action used)
        {
            _warn = warn;
            _used = used;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            _refresh.Clear();
            _failedReads = null;
            foreach (var binding in _custom)
            {
                try
                {
                    binding.Dispose();
                }
                catch (Exception exception)
                {
                    Report(exception);
                }
            }
            _custom.Clear();
        }

        internal void Custom(VisualElement root, Func<VisualElement, Action, ICheatBinding> bind)
        {
            // An action may close or rebuild the sheet before it reports success.
            var binding = bind(root, MarkUsed);
            if (_disposed)
            {
                binding?.Dispose();
            }
            else if (binding != null)
            {
                _custom.Add(binding);
                Watch(binding.Refresh);
            }
        }

        internal void Watch(Action read)
        {
            _refresh.Add(read);
        }

        internal void Refresh()
        {
            for (var i = 0; i < _refresh.Count; i++)
            {
                Invoke(_refresh[i], true);
            }
        }

        internal void Run(Action run)
        {
            if (!_disposed)
            {
                MarkUsed();
                Invoke(run);
                Refresh();
            }
        }

        internal void Change<T>(Func<T> read, Action<T> write, T value)
        {
            if (_disposed)
            {
                return;
            }
            try
            {
                if (!EqualityComparer<T>.Default.Equals(read(), value) && !_disposed)
                {
                    MarkUsed();
                    write(value);
                    Refresh();
                }
            }
            catch (Exception exception)
            {
                Report(exception);
            }
        }

        internal void Invoke(Action action, bool refreshing = false)
        {
            if (_disposed)
            {
                return;
            }
            try
            {
                action();
            }
            catch (Exception exception)
            {
                if (!refreshing || (_failedReads ??= new HashSet<Action>()).Add(action))
                {
                    Report(exception);
                }
            }
        }

        private void MarkUsed() => _used?.Invoke();

        private void Report(Exception exception) => _warn(exception.ToString());
    }
}
