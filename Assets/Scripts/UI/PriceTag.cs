using System;
using System.Collections.Generic;
using System.Linq;
using DarkPattern.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DarkPattern.UI
{
    /// <summary>
    /// Lightweight binder that fills in price tag text from an Item.
    /// Tag placement/orientation is driven by the prefab and scene authoring (no billboarding here).
    /// </summary>
    public class PriceTag : MonoBehaviour
    {
        [Header("Bindings")]
        [SerializeField] private TextMeshProUGUI nameText;
        [SerializeField] private TextMeshProUGUI originalPriceText;
        [SerializeField] private TextMeshProUGUI discountedPriceText;
        [SerializeField] private GameObject discountedSection;
        [SerializeField] private Image backgroundPanel;

        [Header("Data")]
        [SerializeField] private Item item;
        [SerializeField] private bool useClassName = true;
        [SerializeField, HideInInspector] private string displayNameOverride = "";

        [Header("Pricing Overrides")]
        [Tooltip("If enabled, this tag shows a custom discounted price without changing the item's actual price or cart/export totals.")]
        [SerializeField] private bool overrideShownDiscountedPrice;
        [Tooltip("Discounted price shown on this tag when the override is enabled. Cosmetic only.")]
        [SerializeField] private float shownDiscountedPriceOverride;

        [Header("Readability")]
        [SerializeField] private bool applyReadabilityTreatment = true;
        [SerializeField] private Color backgroundColor = new Color32(255, 252, 240, 255);
        [SerializeField] private Color backgroundOutlineColor = new Color32(44, 52, 64, 48);

        private SpatialUIVisibilityController _visibilityController;

        public Item BoundItem => item;
        public bool UsesClassName => useClassName;

        private static bool _isRefreshingAll;
        private static bool _refreshQueued;
        private static bool _localeHooked;
        private static readonly int[] CollisionTokenLengths = { 4, 6, 8, 12, 32 };

        public sealed class ResolvedVisiblePriceTag
        {
            public ResolvedVisiblePriceTag(PriceTag priceTag, Item boundItem, string displayName)
            {
                PriceTag = priceTag;
                BoundItem = boundItem;
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Item" : displayName.Trim();
            }

            public PriceTag PriceTag { get; }
            public Item BoundItem { get; }
            public string DisplayName { get; }
        }

        private void Awake()
        {
            EnsureLocaleHooked();
            EnsureBindings();
            EnsureVisibilityClassification();
            EnsureReadabilityTreatment();
            Refresh();
        }

        private void OnEnable()
        {
            EnsureLocaleHooked();
            EnsureBindings();
            EnsureVisibilityClassification();
            EnsureReadabilityTreatment();
            Refresh();
        }

        private void OnDisable()
        {
            Refresh();
        }

        public void SetItem(Item target)
        {
            bool hadBoundItem = item != null;
            item = target;
            if (item == null)
            {
                if (hadBoundItem)
                {
                    RefreshAll();
                }

                return;
            }

            Refresh();
        }

        public void SetDisplayNameOverride(string overrideName)
        {
            displayNameOverride = string.IsNullOrWhiteSpace(overrideName) ? string.Empty : overrideName.Trim();
            Refresh();
        }

        public void SetShownDiscountedPriceOverride(bool isEnabled, float overriddenPrice)
        {
            overrideShownDiscountedPrice = isEnabled;
            shownDiscountedPriceOverride = Mathf.Max(0f, overriddenPrice);
            Refresh();
        }

        public string GetRequestedBaseDisplayName()
        {
            if (item != null)
            {
                return DarkPatternLocalizationService.GetItemDisplayName(item, item.GetCanonicalPriceTagBaseName());
            }

            if (!string.IsNullOrWhiteSpace(displayNameOverride))
            {
                return displayNameOverride.Trim();
            }

            if (nameText != null && !string.IsNullOrWhiteSpace(nameText.text))
            {
                return nameText.text.Trim();
            }

            return "Item";
        }

        public string GetVisibleDisplayName()
        {
            if (nameText != null && !string.IsNullOrWhiteSpace(nameText.text))
            {
                return nameText.text.Trim();
            }

            return GetRequestedBaseDisplayName();
        }

        public void Refresh()
        {
            if (item == null)
            {
                return;
            }

            RefreshAll();
        }

        public static void RefreshAllVisibleTags()
        {
            RefreshAll();
        }

        public static IReadOnlyList<ResolvedVisiblePriceTag> RefreshAllVisibleTagsAndGetResolvedBoundTags()
        {
            return RefreshAllAndCollectResolvedBoundTags(collectResolvedBoundTags: true);
        }

        public static bool TryGetResolvedVisibleDisplayName(Item targetItem, out string resolvedDisplayName)
        {
            resolvedDisplayName = string.Empty;
            if (targetItem == null)
            {
                return false;
            }

            foreach (ResolvedVisiblePriceTag resolvedTag in GetResolvedVisibleBoundTags())
            {
                if (resolvedTag.BoundItem == targetItem && !string.IsNullOrWhiteSpace(resolvedTag.DisplayName))
                {
                    resolvedDisplayName = resolvedTag.DisplayName;
                    return true;
                }
            }

            return false;
        }

        private void ApplyResolvedTexts(string resolvedDisplayName)
        {
            if (item == null)
            {
                SetTexts(resolvedDisplayName, string.Empty, string.Empty, false);
                return;
            }

            float original = Mathf.Max(0f, item.OriginalPrice);
            float actualDiscounted = Mathf.Max(0f, item.DiscountedPrice);
            float displayedDiscounted = GetDisplayedDiscountedPrice(actualDiscounted);
            bool hasDiscount = ShouldShowDiscount(original, actualDiscounted, displayedDiscounted);

            string originalText = $"${original:0.00}";
            string discountedText = hasDiscount ? $"${displayedDiscounted:0.00}" : string.Empty;

            SetTexts(resolvedDisplayName, originalText, discountedText, hasDiscount);
        }

        private float GetDisplayedDiscountedPrice(float actualDiscountedPrice)
        {
            if (overrideShownDiscountedPrice)
            {
                return Mathf.Max(0f, shownDiscountedPriceOverride);
            }

            return Mathf.Max(0f, actualDiscountedPrice);
        }

        private bool ShouldShowDiscount(float originalPrice, float actualDiscountedPrice, float displayedDiscountedPrice)
        {
            if (overrideShownDiscountedPrice)
            {
                return displayedDiscountedPrice < originalPrice;
            }

            return item.Discount > 0f && actualDiscountedPrice < originalPrice;
        }

        private void SetTexts(string displayName, string originalText, string discountedText, bool hasDiscount)
        {
            if (nameText) nameText.text = displayName;

            if (originalPriceText)
            {
                originalPriceText.text = originalText;
                originalPriceText.fontStyle = hasDiscount ? FontStyles.Strikethrough : FontStyles.Normal;
                originalPriceText.gameObject.SetActive(true);
            }

            if (discountedPriceText)
            {
                discountedPriceText.text = discountedText;
                discountedPriceText.gameObject.SetActive(hasDiscount);
            }

            if (discountedSection)
            {
                discountedSection.SetActive(hasDiscount);
            }
        }

        private void OnValidate()
        {
            // Refresh in editor when values change so authors can preview
            shownDiscountedPriceOverride = Mathf.Max(0f, shownDiscountedPriceOverride);
            EnsureBindings();
            EnsureVisibilityClassification(createIfMissing: false);
            EnsureReadabilityTreatment(createIfMissing: false);
            Refresh();
        }

        private void EnsureBindings()
        {
            if (backgroundPanel == null)
            {
                backgroundPanel = transform.Find("BackgroundPanel")?.GetComponent<Image>();
            }
        }

        private void EnsureVisibilityClassification(bool createIfMissing = true)
        {
            if (_visibilityController == null)
            {
                _visibilityController = GetComponent<SpatialUIVisibilityController>();
                if (_visibilityController == null && createIfMissing)
                {
                    _visibilityController = gameObject.AddComponent<SpatialUIVisibilityController>();
                }
            }

            if (_visibilityController == null)
            {
                return;
            }

            _visibilityController.Configure(SpatialUIVisibilityClass.WorldSignage, usePriorityRendering: false);
        }

        private void EnsureReadabilityTreatment(bool createIfMissing = true)
        {
            if (!applyReadabilityTreatment || backgroundPanel == null)
            {
                return;
            }

            backgroundPanel.color = backgroundColor;

            Outline outline = backgroundPanel.GetComponent<Outline>();
            if (outline == null && createIfMissing)
            {
                outline = backgroundPanel.gameObject.AddComponent<Outline>();
            }

            if (outline == null)
            {
                return;
            }

            outline.effectColor = backgroundOutlineColor;
            outline.effectDistance = new Vector2(1f, -1f);
            outline.useGraphicAlpha = true;
        }

        private static void RefreshAll()
        {
            RefreshAllAndCollectResolvedBoundTags(collectResolvedBoundTags: false);
        }

        private static IReadOnlyList<ResolvedVisiblePriceTag> RefreshAllAndCollectResolvedBoundTags(bool collectResolvedBoundTags)
        {
            if (_isRefreshingAll)
            {
                _refreshQueued = true;
                return Array.Empty<ResolvedVisiblePriceTag>();
            }

            IReadOnlyList<ResolvedVisiblePriceTag> resolvedBoundTags = Array.Empty<ResolvedVisiblePriceTag>();
            do
            {
                _refreshQueued = false;
                _isRefreshingAll = true;

                var visibleTags = GetVisibleSceneTags();
                var resolvedNamesByKey = BuildResolvedNamesByKey(visibleTags);
                resolvedBoundTags = ApplyResolvedVisibleBoundTags(visibleTags, resolvedNamesByKey, collectResolvedBoundTags);

                _isRefreshingAll = false;
            } while (_refreshQueued);

            return resolvedBoundTags;
        }

        private static IReadOnlyList<ResolvedVisiblePriceTag> GetResolvedVisibleBoundTags()
        {
            var visibleTags = GetVisibleSceneTags();
            var resolvedNamesByKey = BuildResolvedNamesByKey(visibleTags);
            return BuildResolvedVisibleBoundTags(visibleTags, resolvedNamesByKey);
        }

        private static void EnsureLocaleHooked()
        {
            if (_localeHooked)
            {
                return;
            }

            DarkPatternLocalizationService.LocaleChanged += RefreshAllVisibleTags;
            _localeHooked = true;
        }

        private static PriceTag[] GetVisibleSceneTags()
        {
            return FindObjectsOfType<PriceTag>(true)
                .Where(tag => tag != null &&
                              tag.gameObject.scene.IsValid() &&
                              tag.enabled &&
                              tag.gameObject.activeInHierarchy)
                .OrderBy(tag => GetHierarchyPath(tag.transform), StringComparer.OrdinalIgnoreCase)
                .ThenBy(tag => tag.GetInstanceID())
                .ToArray();
        }

        private static IReadOnlyList<ResolvedVisiblePriceTag> ApplyResolvedVisibleBoundTags(
            PriceTag[] visibleTags,
            IReadOnlyDictionary<string, string> resolvedNamesByKey,
            bool collectResolvedBoundTags)
        {
            List<ResolvedVisiblePriceTag> resolvedBoundTags = collectResolvedBoundTags
                ? new List<ResolvedVisiblePriceTag>()
                : null;

            foreach (PriceTag priceTag in visibleTags.Where(tag => tag != null && tag.item != null))
            {
                string resolvedName = ResolveVisibleDisplayName(priceTag, resolvedNamesByKey);
                priceTag.ApplyResolvedTexts(resolvedName);

                if (collectResolvedBoundTags)
                {
                    resolvedBoundTags.Add(new ResolvedVisiblePriceTag(priceTag, priceTag.item, resolvedName));
                }
            }

            return resolvedBoundTags ?? (IReadOnlyList<ResolvedVisiblePriceTag>)Array.Empty<ResolvedVisiblePriceTag>();
        }

        private static IReadOnlyList<ResolvedVisiblePriceTag> BuildResolvedVisibleBoundTags(
            PriceTag[] visibleTags,
            IReadOnlyDictionary<string, string> resolvedNamesByKey)
        {
            var resolvedBoundTags = new List<ResolvedVisiblePriceTag>();
            foreach (PriceTag priceTag in visibleTags.Where(tag => tag != null && tag.item != null))
            {
                resolvedBoundTags.Add(new ResolvedVisiblePriceTag(
                    priceTag,
                    priceTag.item,
                    ResolveVisibleDisplayName(priceTag, resolvedNamesByKey)));
            }

            return resolvedBoundTags;
        }

        private static string ResolveVisibleDisplayName(PriceTag priceTag, IReadOnlyDictionary<string, string> resolvedNamesByKey)
        {
            if (priceTag == null)
            {
                return "Item";
            }

            string requestedBaseName = priceTag.GetRequestedBaseDisplayName();
            string requestKey = BuildRequestKey(priceTag.item, requestedBaseName);
            return resolvedNamesByKey != null &&
                   resolvedNamesByKey.TryGetValue(requestKey, out string resolvedName) &&
                   !string.IsNullOrWhiteSpace(resolvedName)
                ? resolvedName.Trim()
                : NormalizeDisplayName(requestedBaseName);
        }

        private static Dictionary<string, string> BuildResolvedNamesByKey(IEnumerable<PriceTag> visibleTags)
        {
            var visibleTagArray = visibleTags?.ToArray() ?? Array.Empty<PriceTag>();
            var manualReservedLabels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var requestByKey = new Dictionary<string, BoundLabelRequest>(StringComparer.OrdinalIgnoreCase);
            var requestCountByBaseName = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            foreach (var visibleTag in visibleTagArray)
            {
                if (visibleTag.item != null)
                {
                    continue;
                }

                string reservedName = visibleTag.GetVisibleDisplayName();
                if (!string.IsNullOrWhiteSpace(reservedName))
                {
                    manualReservedLabels.Add(reservedName.Trim());
                }
            }

            foreach (var priceTag in visibleTagArray.Where(tag => tag.item != null))
            {
                GetOrCreateRequest(priceTag, requestByKey);
            }

            foreach (var request in requestByKey.Values)
            {
                if (!requestCountByBaseName.ContainsKey(request.BaseDisplayName))
                {
                    requestCountByBaseName[request.BaseDisplayName] = 0;
                }

                requestCountByBaseName[request.BaseDisplayName]++;
            }

            var resolvedNamesByKey = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var reservedBoundLabels = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var requests = requestByKey.Values
                .OrderByDescending(request =>
                    requestCountByBaseName.TryGetValue(request.BaseDisplayName, out int count) && count > 1)
                .ThenBy(request => request.SortPath, StringComparer.OrdinalIgnoreCase)
                .ThenBy(request => request.ItemKey, StringComparer.OrdinalIgnoreCase)
                .ThenBy(request => request.SortInstanceId)
                .ToArray();

            foreach (var request in requests)
            {
                int fallbackOrdinal = GetFallbackOrdinal(requests, request);
                bool requiresStableLabel =
                    (requestCountByBaseName.TryGetValue(request.BaseDisplayName, out int count) && count > 1) ||
                    manualReservedLabels.Contains(request.BaseDisplayName);

                string resolvedName = ResolveDisplayName(request, requiresStableLabel, fallbackOrdinal, manualReservedLabels, reservedBoundLabels);
                resolvedNamesByKey[request.Key] = resolvedName;
            }

            return resolvedNamesByKey;
        }

        private static BoundLabelRequest GetOrCreateRequest(PriceTag priceTag, IDictionary<string, BoundLabelRequest> requestByKey)
        {
            string itemKey = GetStableItemKey(priceTag.item);
            string baseDisplayName = NormalizeDisplayName(priceTag.GetRequestedBaseDisplayName());
            string requestKey = BuildRequestKey(itemKey, baseDisplayName);

            if (requestByKey.TryGetValue(requestKey, out var request))
            {
                return request;
            }

            request = new BoundLabelRequest(
                requestKey,
                itemKey,
                priceTag.item,
                baseDisplayName,
                GetHierarchyPath(priceTag.transform),
                priceTag.GetInstanceID());
            requestByKey[requestKey] = request;
            return request;
        }

        private static string BuildRequestKey(Item item, string baseDisplayName)
        {
            return BuildRequestKey(GetStableItemKey(item), NormalizeDisplayName(baseDisplayName));
        }

        private static string BuildRequestKey(string itemKey, string baseDisplayName)
        {
            return $"{itemKey}\n{baseDisplayName}";
        }

        private static string ResolveDisplayName(
            BoundLabelRequest request,
            bool requiresStableLabel,
            int fallbackOrdinal,
            ISet<string> manualReservedLabels,
            IDictionary<string, string> reservedBoundLabels)
        {
            string baseDisplayName = request.BaseDisplayName;
            if (!requiresStableLabel && CanUseResolvedLabel(baseDisplayName, request.ItemKey, manualReservedLabels, reservedBoundLabels))
            {
                reservedBoundLabels[baseDisplayName] = request.ItemKey;
                return baseDisplayName;
            }

            string stableDisplayName = request.Item.FormatStablePriceTagDisplayName(baseDisplayName);
            if (CanUseResolvedLabel(stableDisplayName, request.ItemKey, manualReservedLabels, reservedBoundLabels))
            {
                reservedBoundLabels[stableDisplayName] = request.ItemKey;
                return stableDisplayName;
            }

            if (requiresStableLabel && fallbackOrdinal > 0)
            {
                string ordinalDisplayName = $"{baseDisplayName} #{fallbackOrdinal}";
                if (CanUseResolvedLabel(ordinalDisplayName, request.ItemKey, manualReservedLabels, reservedBoundLabels))
                {
                    reservedBoundLabels[ordinalDisplayName] = request.ItemKey;
                    return ordinalDisplayName;
                }
            }

            foreach (int tokenLength in CollisionTokenLengths)
            {
                string collisionDisplayName = request.Item.FormatStablePriceTagCollisionDisplayName(baseDisplayName, tokenLength);
                if (CanUseResolvedLabel(collisionDisplayName, request.ItemKey, manualReservedLabels, reservedBoundLabels))
                {
                    reservedBoundLabels[collisionDisplayName] = request.ItemKey;
                    return collisionDisplayName;
                }
            }

            int overflowIndex = 2;
            while (true)
            {
                string collisionDisplayName = $"{request.Item.FormatStablePriceTagCollisionDisplayName(baseDisplayName, 32)}-{overflowIndex}";
                if (CanUseResolvedLabel(collisionDisplayName, request.ItemKey, manualReservedLabels, reservedBoundLabels))
                {
                    reservedBoundLabels[collisionDisplayName] = request.ItemKey;
                    return collisionDisplayName;
                }

                overflowIndex++;
            }
        }

        private static int GetFallbackOrdinal(IReadOnlyList<BoundLabelRequest> requests, BoundLabelRequest targetRequest)
        {
            if (requests == null || targetRequest == null)
            {
                return 0;
            }

            int ordinal = 0;
            foreach (BoundLabelRequest request in requests)
            {
                if (!string.Equals(request.BaseDisplayName, targetRequest.BaseDisplayName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                ordinal++;
                if (string.Equals(request.Key, targetRequest.Key, StringComparison.OrdinalIgnoreCase))
                {
                    return ordinal;
                }
            }

            return 0;
        }

        private static bool CanUseResolvedLabel(
            string candidateLabel,
            string itemKey,
            ISet<string> manualReservedLabels,
            IDictionary<string, string> reservedBoundLabels)
        {
            if (manualReservedLabels.Contains(candidateLabel))
            {
                return false;
            }

            if (!reservedBoundLabels.TryGetValue(candidateLabel, out string existingOwner))
            {
                return true;
            }

            return string.Equals(existingOwner, itemKey, StringComparison.OrdinalIgnoreCase);
        }

        private static string GetStableItemKey(Item targetItem)
        {
            if (targetItem == null)
            {
                return string.Empty;
            }

            if (!string.IsNullOrWhiteSpace(targetItem.StablePriceTagGuid))
            {
                return targetItem.StablePriceTagGuid;
            }

            return targetItem.GetInstanceID().ToString();
        }

        private static string NormalizeDisplayName(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
            {
                return "Item";
            }

            return displayName.Trim();
        }

        private static string GetHierarchyPath(Transform current)
        {
            var path = current.name;
            while (current.parent != null)
            {
                current = current.parent;
                path = $"{current.name}/{path}";
            }

            return $"{current.gameObject.scene.path}/{path}";
        }

        private sealed class BoundLabelRequest
        {
            public BoundLabelRequest(string key, string itemKey, Item item, string baseDisplayName, string sortPath, int sortInstanceId)
            {
                Key = key;
                ItemKey = itemKey;
                Item = item;
                BaseDisplayName = baseDisplayName;
                SortPath = sortPath;
                SortInstanceId = sortInstanceId;
            }

            public string Key { get; }
            public string ItemKey { get; }
            public Item Item { get; }
            public string BaseDisplayName { get; }
            public string SortPath { get; }
            public int SortInstanceId { get; }
        }
    }
}
