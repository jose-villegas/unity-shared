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
        private readonly HashSet<Button> buttons = new();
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
            foreach (var button in buttons)
            {
                Forget(button);
            }

            buttons.Clear();
        }

        private void Listen(EventBase evt)
        {
            var element = evt.target as VisualElement;
            var button = element as Button ?? element?.GetFirstAncestorOfType<Button>();
            if (button != null && buttons.Add(button))
            {
                button.clicked += tap;
                button.RegisterCallback<DetachFromPanelEvent>(Leave);
            }
        }

        private void Leave(DetachFromPanelEvent evt)
        {
            var button = (Button)evt.currentTarget;
            Forget(button);
            buttons.Remove(button);
        }

        private void Forget(Button button)
        {
            button.clicked -= tap;
            button.UnregisterCallback<DetachFromPanelEvent>(Leave);
        }
    }
}
