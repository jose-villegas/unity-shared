using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Serialization;
using UnityEngine.UI;

namespace Shared.Localization
{
    /// <summary>
    /// Settles a vertical <see cref="ScrollRect"/>'s list with a row across the middle of its viewport, as a carousel
    /// does: once a drag lets go and the list slows below <see cref="settleSpeed"/>, the nearest row eases to the
    /// middle, or a row near either end rests the list on that end. The rows are the content's active children; the
    /// content is anchored to the viewport's top with its pivot there. A language list is its first use: it opens
    /// with the current language across the middle (<see cref="Centre"/>).
    /// </summary>
    [RequireComponent(typeof(ScrollRect))]
    public sealed class CarouselSnap : MonoBehaviour, IBeginDragHandler, IEndDragHandler
    {
        [SerializeField, FormerlySerializedAs("_scroll")] private ScrollRect scroll;

        [Tooltip("Below this speed, in canvas units a second, a list let go of eases to its nearest row.")]
        [SerializeField, FormerlySerializedAs("_settleSpeed")] private float settleSpeed = 120f;

        [Tooltip("How long the nearest row takes to ease to the middle, in unscaled seconds.")]
        [SerializeField, FormerlySerializedAs("_settleSeconds")] private float settleSeconds = 0.2f;

        private readonly List<float> rowCentres = new();
        private readonly CarouselMotion motion = new();

        private float ViewportHeight => scroll.viewport.rect.height;

        private void Awake()
        {
            if (scroll == null)
            {
                scroll = GetComponent<ScrollRect>();
            }
        }

        private void LateUpdate()
        {
            if (motion.Settling)
            {
                var position = scroll.content.anchoredPosition;
                position.y = motion.Advance(Time.unscaledDeltaTime);
                scroll.content.anchoredPosition = position;
                return;
            }

            if (!motion.Slowed(scroll.velocity.y, settleSpeed))
            {
                return;
            }

            var centres = RowCentres();
            var nearest = Nearest(centres, scroll.content.anchoredPosition.y, ViewportHeight);
            if (nearest < 0)
            {
                return;
            }

            scroll.StopMovement();
            motion.Begin(scroll.content.anchoredPosition.y,
                OffsetFor(centres[nearest], ViewportHeight, scroll.content.rect.height), settleSeconds);
        }

        private void OnDisable()
        {
            motion.Stop();
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            motion.Stop();
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            motion.Release();
        }

        /// <summary>Puts the row at once across the middle, as the list opens with the chosen row there.</summary>
        public void Centre(int row)
        {
            motion.Stop();
            LayoutRebuilder.ForceRebuildLayoutImmediate(scroll.content);
            var centres = RowCentres();
            if (centres.Count == 0)
            {
                return;
            }

            var position = scroll.content.anchoredPosition;
            position.y = OffsetFor(centres[Mathf.Clamp(row, 0, centres.Count - 1)], ViewportHeight,
                scroll.content.rect.height);
            scroll.content.anchoredPosition = position;
            scroll.StopMovement();
        }

        /// <summary>
        /// How far the content is scrolled up to put a row's centre across the viewport's middle, within the
        /// scroll's ends. A row's centre is measured down from the content's top, so it is zero or less.
        /// </summary>
        public static float OffsetFor(float rowCentre, float viewportHeight, float contentHeight)
        {
            return CarouselMath.OffsetFor(-rowCentre, viewportHeight, contentHeight);
        }

        /// <summary>The row whose centre is nearest the viewport's middle at this scroll; -1 when there are none.</summary>
        public static int Nearest(IReadOnlyList<float> rowCentres, float offset, float viewportHeight)
        {
            // uGUI rows sit below the pivot, so their centres and the middle are negative.
            return CarouselMath.Nearest(rowCentres, -(offset + viewportHeight * 0.5f));
        }

        /// <summary>The share of the way a settle has eased at this share of its time: fast, then slowing (cubic out).</summary>
        public static float Ease(float progress)
        {
            return CarouselMath.Ease(progress);
        }

        // Each active row's centre, down from the content's top (its pivot).
        private List<float> RowCentres()
        {
            rowCentres.Clear();
            foreach (Transform child in scroll.content)
            {
                if (child.gameObject.activeSelf && child is RectTransform row)
                {
                    rowCentres.Add(row.localPosition.y + (0.5f - row.pivot.y) * row.rect.height);
                }
            }

            return rowCentres;
        }
    }
}
