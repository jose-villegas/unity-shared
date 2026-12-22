using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    [CreateAssetMenu(menuName = "Cheats/Skin")]
    public sealed class CheatSkin : ScriptableObject
    {
        [Serializable]
        public struct Slot
        {
            public Template Kind;
            public VisualTreeAsset Tree;
        }

        public CheatSkin Defaults;
        public PanelSettings Panel;
        public StyleSheet Style;
        public Slot[] Overrides = Array.Empty<Slot>();

        internal PanelSettings Resolve(Templates templates, List<StyleSheet> styles)
        {
            var chain = new List<CheatSkin>();
            for (var skin = this; skin != null; skin = skin.Defaults)
            {
                if (chain.Contains(skin))
                {
                    throw new InvalidOperationException("Cycle in cheat skin defaults.");
                }
                chain.Add(skin);
            }
            PanelSettings panel = null;
            for (var i = chain.Count - 1; i >= 0; i--)
            {
                var layer = chain[i];
                if (layer.Style != null)
                {
                    styles.Add(layer.Style);
                }
                if (layer.Panel != null)
                {
                    panel = layer.Panel;
                }
                foreach (var slot in layer.Overrides)
                {
                    templates.Set(slot.Kind, slot.Tree);
                }
            }
            if (panel == null || panel.themeStyleSheet == null)
            {
                throw new InvalidOperationException("Supply panel settings with a runtime theme in the cheat skin.");
            }
            templates.CheckComplete();
            return panel;
        }
    }
}
