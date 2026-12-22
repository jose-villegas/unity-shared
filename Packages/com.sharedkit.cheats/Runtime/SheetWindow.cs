using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    public enum MenuTab { Cheats, Diagnostics, Log }

    internal sealed class SheetWindow
    {
        private readonly Button[] _tabs = new Button[3];
        private readonly Button _find;
        private readonly VisualElement _handle;
        private readonly Action<float> _resize;
        private int _drag = -1;
        private float _grab;
        private Rect _safe;

        internal SheetWindow(Templates templates, VisualElement root, Action<MenuTab> select, Action close,
            Action<float> resize, Action find)
        {
            _resize = resize;
            Sheet = templates.Add(Template.Sheet, root);
            _handle = Sheet.Q("handle");
            var tabs = Sheet.Q("tabs");
            for (var i = 0; i < _tabs.Length; i++)
            {
                var tab = (MenuTab)i;
                var button = templates.Add(Template.Tab, tabs).Q<Button>("action");
                button.text = button.name = tab.ToString();
                button.clicked += () => select(tab);
                _tabs[i] = button;
            }
            _find = Sheet.Q<Button>("Find");
            _find.clicked += find;
            var dismiss = Sheet.Q<Button>("Close");
            dismiss.tooltip = "Close";
            dismiss.clicked += close;
            Sheet.RegisterCallback<NavigationCancelEvent>(evt =>
            {
                evt.StopPropagation();
                close();
            });
            Scroll = Sheet.Q<ScrollView>("scroll");
            SheetGraphics.Watch(Scroll);
            ListenForResize();
        }

        internal ScrollView Scroll { get; }
        internal VisualElement Sheet { get; }

        internal static void Place(VisualElement element, Rect rect)
        {
            element.style.left = rect.x;
            element.style.top = rect.y;
            element.style.width = rect.width;
            element.style.height = rect.height;
        }

        internal void Fit(MenuLayout layout)
        {
            _safe = layout.Safe;
            Place(Sheet, layout.Sheet);
            Sheet.EnableInClassList("is-compact", layout.Sheet.width < 345);
            Sheet.EnableInClassList("is-short", layout.Sheet.height < 500);
            _tabs[1].text = layout.Sheet.width < 294 ? "Diag" : "Diagnostics";
            _handle.style.display = layout.Portrait ? DisplayStyle.Flex : DisplayStyle.None;
            if (!layout.Portrait && _drag >= 0)
            {
                _handle.ReleasePointer(_drag);
                _drag = -1;
            }
        }

        internal void Activate(MenuTab tab, bool finding)
        {
            _find.EnableInClassList("is-filtering", finding && tab == MenuTab.Cheats);
            for (var i = 0; i < _tabs.Length; i++)
            {
                _tabs[i].EnableInClassList("is-selected", (int)tab == i);
            }
            _tabs[(int)tab].Focus();
        }

        private void ListenForResize()
        {
            _handle.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (_drag < 0 && evt.button == 0)
                {
                    _drag = evt.pointerId;
                    _grab = evt.position.y - Sheet.worldBound.yMin;
                    _handle.CapturePointer(_drag);
                }
            });
            _handle.RegisterCallback<PointerMoveEvent>(evt =>
            {
                if (_drag == evt.pointerId && _safe.height > 0)
                {
                    _resize((_safe.yMax - evt.position.y + _grab) / _safe.height);
                }
            });
            _handle.RegisterCallback<PointerUpEvent>(evt => EndDrag(evt.pointerId));
            _handle.RegisterCallback<PointerCancelEvent>(evt => EndDrag(evt.pointerId));
            _handle.RegisterCallback<PointerCaptureOutEvent>(evt => EndDrag(evt.pointerId));
            _handle.RegisterCallback<NavigationMoveEvent>(evt =>
            {
                if (evt.direction is NavigationMoveEvent.Direction.Left or NavigationMoveEvent.Direction.Right)
                {
                    var step = evt.direction == NavigationMoveEvent.Direction.Left ? -0.1f : 0.1f;
                    _resize(Sheet.layout.height / _safe.height + step);
                    evt.StopPropagation();
                }
            });
        }

        private void EndDrag(int id)
        {
            if (_drag == id)
            {
                _drag = -1;
                _handle.ReleasePointer(id);
            }
        }
    }
}
