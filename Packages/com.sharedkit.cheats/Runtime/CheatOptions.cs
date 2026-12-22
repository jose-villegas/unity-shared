using System;
using UnityEngine.UIElements;

namespace Shared.Cheats
{
    public sealed class CheatOptions
    {
        public int UiPercent = 100;
        public float SortingOrder = 32767;
        public Action<string> Log;
        public Func<VisualElement> FocusedElement;
        /// <summary>Optional chip bounds in normalized screen coordinates, measured from the top left.</summary>
        public Func<UnityEngine.Rect> ChipArea;
        public float? Dpi;
    }
}
