using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Shared.Sound
{
    /// <summary>
    /// Calls a game's tap for every activation of a <see cref="Button"/> under a root, once, by touch, mouse or
    /// keyboard. Buttons added later are included. It listens to the buttons' own clicks, so a press that doesn't
    /// activate one (a disabled button, a finger sliding off) makes none.
    /// </summary>
    public sealed class ButtonTaps : IDisposable
    {
        // Each button's manipulator as it was listened to: a game may replace it.
        private readonly Dictionary<Button, Clickable> buttons = new();
        private readonly VisualElement root;
        private readonly Action tap;

        public ButtonTaps(VisualElement root, Action tap)
        {
            this.root = root;
            this.tap = tap;

            // Every activation starts with one of these, and a trickling callback on the root comes before the
            // button's own, in time to listen to its click.
            root.RegisterCallback<PointerDownEvent>(Listen, TrickleDown.TrickleDown);
            root.RegisterCallback<NavigationSubmitEvent>(Listen, TrickleDown.TrickleDown);
        }

        public void Dispose()
        {
            root.UnregisterCallback<PointerDownEvent>(Listen, TrickleDown.TrickleDown);
            root.UnregisterCallback<NavigationSubmitEvent>(Listen, TrickleDown.TrickleDown);
            foreach (var pair in buttons)
            {
                Forget(pair.Key, pair.Value);
            }

            buttons.Clear();
        }

        private void Listen(EventBase evt)
        {
            var element = evt.target as VisualElement;
            var button = element as Button ?? element?.GetFirstAncestorOfType<Button>();
            if (button == null)
            {
                return;
            }

            var clickable = button.clickable;
            if (buttons.TryGetValue(button, out var known))
            {
                if (known == clickable)
                {
                    return;
                }

                Forget(button, known);
                buttons.Remove(button);
            }

            // Through the manipulator: the button's own event would make one where there is none.
            if (clickable != null)
            {
                buttons.Add(button, clickable);
                clickable.clicked += tap;
                button.RegisterCallback<DetachFromPanelEvent>(Leave);
            }
        }

        private void Leave(DetachFromPanelEvent evt)
        {
            var button = (Button)evt.currentTarget;
            if (buttons.Remove(button, out var clickable))
            {
                Forget(button, clickable);
            }
        }

        private void Forget(Button button, Clickable clickable)
        {
            clickable.clicked -= tap;
            button.UnregisterCallback<DetachFromPanelEvent>(Leave);
        }
    }
}
