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

        private bool released;
        private bool settling;
        private float settleFrom;
        private float settleTo;
        private float settleElapsed;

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
            if (settling)
            {
                Settle();
                return;
            }

            if (!released || Mathf.Abs(scroll.velocity.y) > settleSpeed)
            {
                return;
            }

            released = false;
            var centres = RowCentres();
            var nearest = Nearest(centres, scroll.content.anchoredPosition.y, ViewportHeight);
            if (nearest < 0)
            {
                return;
            }

            scroll.StopMovement();
            settleFrom = scroll.content.anchoredPosition.y;
            settleTo = OffsetFor(centres[nearest], ViewportHeight, scroll.content.rect.height);
            settleElapsed = 0f;
            settling = true;
        }

        private void OnDisable()
        {
            released = false;
            settling = false;
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            released = false;
            settling = false;
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            released = true;
        }

        /// <summary>Puts the row at once across the middle, as the list opens with the chosen row there.</summary>
        public void Centre(int row)
        {
            settling = false;
            released = false;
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
            return Mathf.Clamp(-rowCentre - viewportHeight * 0.5f, 0f, Mathf.Max(0f, contentHeight - viewportHeight));
        }

        /// <summary>The row whose centre is nearest the viewport's middle at this scroll; -1 when there are none.</summary>
        public static int Nearest(IReadOnlyList<float> rowCentres, float offset, float viewportHeight)
        {
            var nearest = -1;
            var nearestDistance = float.MaxValue;
            for (var i = 0; i < rowCentres.Count; i++)
            {
                var distance = Mathf.Abs(rowCentres[i] + offset + viewportHeight * 0.5f);
                if (distance < nearestDistance)
                {
                    nearest = i;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        /// <summary>The share of the way a settle has eased at this share of its time: fast, then slowing (cubic out).</summary>
        public static float Ease(float progress)
        {
            var left = 1f - Mathf.Clamp01(progress);
            return 1f - left * left * left;
        }

        private void Settle()
        {
            settleElapsed += Time.unscaledDeltaTime;
            var progress = settleSeconds > 0f ? settleElapsed / settleSeconds : 1f;
            var position = scroll.content.anchoredPosition;
            position.y = Mathf.LerpUnclamped(settleFrom, settleTo, Ease(progress));
            scroll.content.anchoredPosition = position;
            if (progress >= 1f)
            {
                settling = false;
            }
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
