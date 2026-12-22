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
        private bool _failed;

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
                Invoke(_refresh[i]);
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

        internal void Invoke(Action action)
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
                Report(exception);
            }
        }

        private void MarkUsed()
        {
            if (!_disposed)
            {
                _used?.Invoke();
            }
        }

        private void Report(Exception exception)
        {
            if (!_failed)
            {
                _failed = true;
                _warn(exception.ToString());
            }
        }
    }
}
