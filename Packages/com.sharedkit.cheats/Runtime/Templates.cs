using System;
using System.Collections.Generic;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    public enum Template
    {
        Sheet = 0,
        Tab = 1,
        Search = 2,
        Group = 3,
        Tag = 4,
        Row = 5,
        Star = 6,
        Inline = 7,
        Button = 8,
        Switch = 9,
        Choice = 10,
        Option = 11,
        Dropdown = 12,
        Stepper = 13,
        Slider = 14,
        Band = 15,
        Label = 16,
        Reading = 17,
        Chip = 18,
        Graph = 19,
        Message = 20
    }

    internal sealed class Templates
    {
        private readonly Dictionary<Template, VisualTreeAsset> _trees = new();
        private readonly Action<string> _warn;

        internal Templates(Action<string> warn)
        {
            _warn = warn;
        }

        internal void Set(Template kind, VisualTreeAsset tree)
        {
            if (tree == null || !Valid(kind, tree.CloneTree()))
            {
                _warn($"Invalid {kind} template. Check its root and named parts.");
                return;
            }
            _trees[kind] = tree;
        }

        internal void CheckComplete()
        {
            foreach (Template kind in Enum.GetValues(typeof(Template)))
            {
                if (!_trees.ContainsKey(kind))
                {
                    throw new InvalidOperationException($"Missing {kind} template.");
                }
            }
        }

        internal VisualElement Add(Template kind, VisualElement parent)
        {
            var root = _trees[kind].CloneTree()[0];
            parent.Add(root);
            return root;
        }

        private static bool Valid(Template kind, TemplateContainer tree)
        {
            if (tree.childCount != 1)
            {
                return false;
            }
            return kind switch
            {
                Template.Sheet => tree.Q("tabs") != null && tree.Q("handle") != null && tree.Q("scroll") is ScrollView
                    && tree.Q("Find") is Button && tree.Q("Close") is Button,
                Template.Search => tree.Q("search") is TextField && tree.Q("clear") is Button,
                Template.Star => tree.Q("star") is Button && tree.Q("icon") != null,
                Template.Tab or Template.Button or Template.Option or Template.Tag => tree.Q("action") is Button,
                Template.Switch => tree.Q("value") is Toggle,
                Template.Label => tree.Q("text") is Label,
                Template.Graph => tree.Q("graph") != null,
                Template.Message => tree.Q("fold") is Button && tree.Q("copy") is Button && tree.Q("trace") is Label,
                Template.Inline or Template.Band => true,
                _ => tree.Q("caption") is Label && ValidCaptioned(kind, tree)
            };
        }

        private static bool ValidCaptioned(Template kind, VisualElement tree)
        {
            return kind switch
            {
                Template.Group => tree.Q("fold") is Button && tree.Q("arrow") != null && tree.Q("count") is Label,
                Template.Row => tree.Q("controls") != null && tree.Q("star-slot") != null,
                Template.Choice => tree.Q("options") != null,
                Template.Dropdown => tree.Q("options") != null && tree.Q("fold") is Button,
                Template.Stepper => tree.Q("less") is Button && tree.Q("more") is Button && tree.Q("value") is IntegerField,
                Template.Slider => tree.Q("value") is Slider && tree.Q("bands") != null && tree.Q("amount") is Label,
                Template.Reading => tree.Q("amount") is Label && tree.Q("star-slot") != null,
                Template.Chip => tree.Q("amount") is Label,
                _ => false
            };
        }
    }
}
