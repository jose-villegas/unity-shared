using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;
using PointerType = UnityEngine.UIElements.PointerType;
using Screen = UnityEngine.Device.Screen;

namespace Shared.Cheats
{
    public sealed class CheatMenu : IDisposable
    {
        private readonly MenuEntries _entries = new();
        private readonly MenuInput _input = new();
        private readonly FrameHistory _history = new();
        private readonly CheatOptions _options;
        private readonly CheatHost _host;
        private readonly Templates _templates;
        private readonly MenuContent _content;
        private readonly StyleSheet[] _styles;
        private SheetWindow _window;
        private VisualElement _chips;
        private VisualElement _previous;
        private MenuTab _tab;
        private MenuLayout _layout;
        private Rect _chipArea;
        private float _height = 0.53f;
        private double _nextRead;
        private bool _disposed;
        private bool _changed;
        private bool _warnedArea;
        private int _uiPercent;

        public bool IsOpen => _input.IsOpen;
        public bool AnyCheatUsed { get; private set; }
        public PanelSettings Panel { get; }
        internal UIDocument Document { get; }
        internal MenuInput Input => _input;
        internal MenuLog Log { get; } = new();

        public int UiPercent
        {
            get => _uiPercent;
            set
            {
                _uiPercent = Mathf.Clamp(value, 100, 130);
                _nextRead = 0;
            }
        }

        private CheatMenu(CheatOptions options, PanelSettings panel, StyleSheet[] styles, Templates templates)
        {
            _options = options;
            _styles = styles;
            _templates = templates;
            _uiPercent = Mathf.Clamp(options.UiPercent, 100, 130);
            _entries.Register(_history.Readings());
            _content = new MenuContent(_templates, _entries, _history, Log, options.Log, () => AnyCheatUsed = true);
            _entries.Changed += Changed;
            Panel = Object.Instantiate(panel);
            Panel.scaleMode = PanelScaleMode.ConstantPixelSize;
            Panel.sortingOrder = options.SortingOrder;
            var go = new GameObject("Cheat menu");
            go.SetActive(false);
            Object.DontDestroyOnLoad(go);
            Document = go.AddComponent<UIDocument>();
            Document.enabled = false;
            _host = go.AddComponent<CheatHost>();
            _host.Owner = this;
            _input.Connect();
            go.SetActive(true);
            Application.logMessageReceived += Log.Receive;
        }

        public event Action Opened
        {
            add => _input.Opened += value;
            remove => _input.Opened -= value;
        }

        /// <summary>Ends the hold two frames after closing and lifting the chord, immediately if interrupted while closing or disposed.</summary>
        public event Action Closed
        {
            add => _input.Closed += value;
            remove => _input.Closed -= value;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;
            Application.logMessageReceived -= Log.Receive;
            if (_host != null)
            {
                _host.Owner = null;
                Object.Destroy(_host.gameObject);
            }
            _content.Dispose();
            if (Document != null)
            {
                DetachPanel();
            }
            _window = null;
            _chips = null;
            _previous = null;
            Object.Destroy(Panel);
            try
            {
                // Closed handlers can still export the final set of stars.
                _input.Release();
            }
            finally
            {
                _entries.Dispose();
            }
        }

        /// <summary>Use when applying game settings to all documents except this self-scaling panel.</summary>
        public static bool Owns(UIDocument document) => document != null && document.TryGetComponent<CheatHost>(out _);

        public static CheatMenu Create(CheatSkin skin, CheatOptions options = null)
        {
            if (skin == null)
            {
                throw new ArgumentNullException(nameof(skin));
            }
            options ??= new CheatOptions();
            options.Log ??= Debug.LogWarning;
            var templates = new Templates(options.Log);
            var styles = new List<StyleSheet>();
            var panel = skin.Resolve(templates, styles);
            return new CheatMenu(options, panel, styles.ToArray(), templates);
        }

        public IDisposable Register(params MenuEntry[] entries) => _entries.Register(entries);

        public IDisposable Register(IEnumerable<MenuEntry> entries) => _entries.Register(entries);

        /// <summary>
        /// Shows a screen's entries first, under its name, until the returned handle is disposed. The screen entered last
        /// covers the ones before it, and leaving it brings them back. Entries entered under one name are shown together.
        /// </summary>
        public IDisposable Enter(string context, params MenuEntry[] entries) => Enter(context, (IEnumerable<MenuEntry>)entries);

        /// <inheritdoc cref="Enter(string, MenuEntry[])"/>
        public IDisposable Enter(string context, IEnumerable<MenuEntry> entries)
        {
            if (string.IsNullOrWhiteSpace(context))
            {
                throw new ArgumentException("A context needs a name.", nameof(context));
            }
            return _entries.Register(entries, context);
        }

        public string[] ExportStars() => _entries.ExportStars();

        public void RestoreStars(IEnumerable<string> ids) => _entries.RestoreStars(ids);

        public void Toggle()
        {
            if (IsOpen)
            {
                Close();
            }
            else
            {
                Open();
            }
        }

        public void Open() => Open(_tab);

        public void Open(MenuTab tab)
        {
            if (_disposed)
            {
                throw new ObjectDisposedException(nameof(CheatMenu));
            }
            if (tab is < MenuTab.Cheats or > MenuTab.Log)
            {
                throw new ArgumentOutOfRangeException(nameof(tab));
            }
            if (IsOpen)
            {
                Select(tab);
                return;
            }
            if (!_input.Held)
            {
                _previous = _options.FocusedElement?.Invoke();
            }
            _input.Open();
            if (!_disposed && IsOpen)
            {
                _tab = tab;
                Present();
            }
        }

        public void Close()
        {
            if (!IsOpen)
            {
                return;
            }
            _input.Close(Time.frameCount);
            Present();
        }

        /// <summary>Accepts a bottom-left-origin screen pixel position, as reported by a touch or mouse.</summary>
        public bool ContainsScreenPoint(Vector2 point)
        {
            if (!IsOpen || _window == null)
            {
                return false;
            }
            point.y = Pixels().y - point.y;
            var panel = _window.Sheet.panel;
            return panel != null && panel.Pick(RuntimePanelUtils.ScreenToPanel(panel, point)) != null;
        }

        internal void Interrupt()
        {
            // Opening Android's keyboard can cause focus loss during an edit.
            if (_window != null)
            {
                RowGestures.Cancel(_window.Scroll.contentContainer);
            }
            if (!IsOpen)
            {
                _previous = null;
            }
            _input.Interrupt();
        }

        internal void Tick()
        {
            CheckInput();
            if (_disposed)
            {
                return;
            }
            if (_changed)
            {
                _changed = false;
                if (!IsOpen && _entries.HasChips != (_chips != null))
                {
                    Present();
                }
            }
            if (_window != null || _chips != null)
            {
                RefreshDisplay();
            }
        }

        private void CheckInput()
        {
            var (toggles, escape) = _input.Consume();
            for (var i = 0; i < toggles && !_disposed; i++)
            {
                Toggle();
            }
            if (escape && IsOpen && _window?.Sheet.focusController?.focusedElement == null)
            {
                Close();
            }
            if (!_input.Held)
            {
                return;
            }
            _input.Advance(Time.frameCount);
            if (!_input.Held)
            {
                if (_previous?.panel != null && _previous.enabledInHierarchy)
                {
                    _previous.Focus();
                }
                _previous = null;
            }
        }

        private void RefreshDisplay()
        {
            if (_content.Sampling)
            {
                _history.Sample(Time.unscaledDeltaTime);
            }
            var now = Time.unscaledTimeAsDouble;
            var refresh = now >= _nextRead;
            if (refresh)
            {
                _nextRead = now + 0.25;
                Fit();
            }
            _content.Tick(refresh);
        }

        private void Changed()
        {
            _changed = true;
            _content.Invalidate();
        }

        private void DetachPanel()
        {
            Document.enabled = false;
            Document.panelSettings = null;
        }

        private void Present()
        {
            _content.Detach();
            _window = null;
            _chips = null;
            _changed = false;
            if (!IsOpen && !_entries.HasChips)
            {
                DetachPanel();
                return;
            }
            // Assigning panelSettings registers a runtime panel even on a disabled document.
            Document.panelSettings = Panel;
            Document.enabled = true;
            var root = Document.rootVisualElement;
            root.Clear();
            root.pickingMode = PickingMode.Ignore;
            root.AddToClassList("cheats");
            foreach (var style in _styles)
            {
                if (style != null && !root.styleSheets.Contains(style))
                {
                    root.styleSheets.Add(style);
                }
            }
            if (IsOpen)
            {
                _window = new SheetWindow(_templates, root, Select, Close, Resize, () => _content.ToggleSearch(Select));
                _window.Sheet.RegisterCallback<PointerDownEvent>(IgnoreToggle, TrickleDown.TrickleDown);
                Select(_tab);
            }
            else
            {
                _chips = new VisualElement { pickingMode = PickingMode.Ignore };
                _chips.AddToClassList("cheats-chips");
                root.Add(_chips);
                _content.Chips(_chips);
            }
            Fit(true);
            _nextRead = Time.unscaledTimeAsDouble + 0.25;
        }

        private void IgnoreToggle(PointerDownEvent evt)
        {
            if (_input.SuppressTouches && evt.pointerType == PointerType.touch)
            {
                evt.StopImmediatePropagation();
            }
        }

        private void Select(MenuTab tab)
        {
            _tab = tab;
            _content.Show(_window, tab);
        }

        private void Resize(float fraction)
        {
            _height = Mathf.Clamp(fraction, 0.2f, 0.85f);
            Fit();
        }

        private Vector2 Pixels()
        {
            var texture = Panel.targetTexture;
            return texture == null ? new Vector2(Screen.width, Screen.height) : new Vector2(texture.width, texture.height);
        }

        private void Fit(bool force = false)
        {
            var pixels = Pixels();
            if (pixels.x <= 0 || pixels.y <= 0)
            {
                return;
            }
            var safe = Panel.targetTexture == null ? Screen.safeArea : new Rect(Vector2.zero, pixels);
            var dpi = _options.Dpi ?? (UnityEngine.Device.Application.isMobilePlatform ? Screen.dpi : 0);
            var ios = UnityEngine.Device.Application.platform == RuntimePlatform.IPhonePlayer;
            var layout = new MenuLayout(pixels, safe, dpi, ios ? dpi >= 400 ? 3 : 2 : 0, UiPercent, _height);
            if (_chips != null)
            {
                FitChips(layout, pixels, force);
            }
            if (!force && _layout.Sheet == layout.Sheet && _layout.Safe == layout.Safe && Panel.scale == layout.Scale)
            {
                return;
            }
            _layout = layout;
            Panel.scale = layout.Scale;
            _window?.Fit(layout);
        }

        private void FitChips(MenuLayout layout, Vector2 pixels, bool force)
        {
            var area = layout.Safe;
            if (_options.ChipArea != null)
            {
                var room = ChipArea();
                var size = pixels / layout.Scale;
                var min = Vector2.Max(area.min, room.min * size);
                var max = Vector2.Min(area.max, room.max * size);
                area = new Rect(min, Vector2.Max(Vector2.zero, max - min));
            }
            if (force || area != _chipArea)
            {
                _chipArea = area;
                SheetWindow.Place(_chips, area);
            }
        }

        private Rect ChipArea()
        {
            try
            {
                return _options.ChipArea();
            }
            catch (Exception exception)
            {
                if (!_warnedArea)
                {
                    _warnedArea = true;
                    _options.Log("ChipArea: " + exception);
                }
                return new Rect(0, 0, 1, 1);
            }
        }
    }
}
