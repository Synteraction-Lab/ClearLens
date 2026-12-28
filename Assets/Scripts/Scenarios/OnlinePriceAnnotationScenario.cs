using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using DarkPattern.UI;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Shows a configurable online price annotation when the user points at an item.
    /// Hover arms the current item; pressing while pointing shows the online price comparison tooltip.
    /// Hovering out hides it.
    /// </summary>
    public class OnlinePriceAnnotationScenario : StatefulScenarioBehaviour<OnlinePriceAnnotationScenario.ActiveScenarioState>, ISerializationCallbackReceiver
    {
        private const float PriceComparisonTolerance = 0.005f;
        private const string LegacyActiveStateName = "OnlinePriceWithDiscountOnPress";

        [Serializable]
        private class ItemOnlinePriceEntry
        {
            public Item item;
            [Min(0f)] public float onlinePrice = 0f;
            [HideInInspector, Range(0f, 100f)] public float onlineDiscountPercent = 0f;
        }

        public enum ActiveScenarioState
        {
            Off,
            OnlinePriceComparisonOnPress
        }

        private struct OnlinePriceValues
        {
            public float PriceValue;
            public float CurrentStorePrice;
        }

        [Header("Targets")]
        [Tooltip("Bindings that point at the items/categories to annotate (preferred).")]
        [SerializeField] private List<ScenarioStateBinding> targetBindings = new List<ScenarioStateBinding>();
        [Tooltip("Binding ids to resolve at runtime if direct references are not set.")]
        [SerializeField] private List<string> targetBindingIds = new List<string>();
        [Tooltip("Explicit items to include when no binding is available.")]
        [SerializeField] private List<Item> explicitItems = new List<Item>();
        [Tooltip("Optional category fallback; all items in the category will be eligible.")]
        [SerializeField] private ItemCategory fallbackCategory;

        [Header("Tooltip Text")]
        [Tooltip("Label to use for the online source, e.g., 'Taobao'.")]
        [SerializeField] private string onlineSourceLabel = "Taobao";
        [Tooltip("Format for the price line. {0}=source label, {1}=price value.")]
        [SerializeField] private string priceLineFormat = "{0} online price: ${1:0.00}";
#pragma warning disable 0414
        [HideInInspector]
        [SerializeField] private string discountLineFormat = "Discount: {0:0}%";
#pragma warning restore 0414
        [Tooltip("Shown when the current in-store price matches the online price. {0}=source label, {1}=current in-store price, {2}=online price.")]
        [SerializeField] private string samePriceLineFormat = "Same as in-store price.";
        [Tooltip("Shown when the current in-store price is higher than the online price. {0}=source label, {1}=current in-store price, {2}=online price.")]
        [SerializeField] private string storeHigherLineFormat = "In-store price is higher than {0} online price.";
        [Tooltip("Shown when the current in-store price is lower than the online price. {0}=source label, {1}=current in-store price, {2}=online price.")]
        [SerializeField] private string storeLowerLineFormat = "In-store price is lower than {0} online price.";
        [Tooltip("Override tooltip title; leave empty to use the item name.")]
        [SerializeField] private string fallbackTitle = "";
        [Tooltip("Use the discounted price instead of the original/sticker price.")]
        [SerializeField] private bool useDiscountedPrice = true;
        [Tooltip("Additional online discount/markup percentage (-100 to 100). Positive=discount, Negative=markup. 0=use in-store price.")]
        [SerializeField, Range(-100f, 100f)] private float onlineDiscountPercentage = 0f;

        [Header("Per-Item Online Pricing")]
        [Tooltip("Optional explicit online pricing for specific items. When omitted, the fallback formula is used.")]
        [SerializeField] private List<ItemOnlinePriceEntry> itemOnlinePrices = new List<ItemOnlinePriceEntry>();

        private readonly List<PointerHook> _pointerHooks = new List<PointerHook>();
        private readonly List<Item> _suppressedSelectionHideItems = new List<Item>();
        private readonly Dictionary<Item, Transform> _anchorByItem = new Dictionary<Item, Transform>();
        private ScenarioContext _activeContext;
        private Item _currentHoverItem;
        private Transform _currentHoverAnchor;
        private Item _currentOutlinedItem;
        private bool _tooltipVisibleForCurrentHover;
        private Item _tooltipVisibleItem;
        private readonly Dictionary<Item, ItemOnlinePriceEntry> _pricingEntryByItem = new Dictionary<Item, ItemOnlinePriceEntry>();
        private readonly HashSet<Item> _warnedFallbackItems = new HashSet<Item>();

        public void OnBeforeSerialize()
        {
            NormalizeSerializedState();
        }

        public void OnAfterDeserialize()
        {
            NormalizeSerializedState();
        }

        public override void SetState(string stateName)
        {
            if (string.Equals(stateName, LegacyActiveStateName, StringComparison.OrdinalIgnoreCase))
            {
                state = ActiveScenarioState.OnlinePriceComparisonOnPress;
                return;
            }

            base.SetState(stateName);
            NormalizeSerializedState();
        }

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            Cleanup(context);
            _activeContext = context;

            if (context == null)
            {
                Debug.LogWarning("OnlinePriceAnnotationScenario: missing ScenarioContext.");
                return;
            }

            var items = ResolveItems(context);
            if (items.Count == 0)
            {
                Debug.LogWarning("OnlinePriceAnnotationScenario: no target items found.");
                return;
            }

            if (state == ActiveScenarioState.Off)
            {
                return;
            }

            var bindings = ResolveBindings(context, items);
            if (bindings.Count == 0)
            {
                Debug.LogWarning("OnlinePriceAnnotationScenario: no bindings available for tooltip placement.");
                return;
            }

            RebuildPricingLookup();
            ApplyItemSelectionHideSuppression(items, suppress: true);

            if (previewOnly)
            {
                var firstBinding = bindings[0];
                var anchor = firstBinding ? firstBinding.transform : items[0].transform;
                var item = FindItemForBinding(context, firstBinding, items) ?? items[0];
                ShowTooltip(context, item, anchor, includeComparison: true);
                return;
            }

            BuildAnchorLookup(items, bindings);
            AttachPointerHandlers(items);
        }

        private void Cleanup(ScenarioContext context)
        {
            ApplyItemSelectionHideSuppression(_suppressedSelectionHideItems, suppress: false);
            DetachPointerHandlers();

            // Disable any remaining outline
            if (_currentOutlinedItem != null && _currentOutlinedItem.Outlinable != null)
            {
                _currentOutlinedItem.Outlinable.enabled = false;
                _currentOutlinedItem = null;
            }

            _anchorByItem.Clear();
            _currentHoverItem = null;
            _currentHoverAnchor = null;
            _tooltipVisibleForCurrentHover = false;
            _tooltipVisibleItem = null;
            _activeContext = null;
            _pricingEntryByItem.Clear();
            _warnedFallbackItems.Clear();
            context?.TooltipManager?.HideTooltip();
        }

        private List<Item> ResolveItems(ScenarioContext context)
        {
            var items = new List<Item>();
            if (context?.Utils == null) return items;

            var allItems = context.Utils.GetAllItems();
            ScenarioBindingRegistry.Refresh();

            foreach (var binding in targetBindings)
            {
                foreach (var item in context.Utils.ItemsForBinding(binding, allItems))
                {
                    ScenarioUtils.AddUnique(items, item);
                }
            }

            foreach (var id in targetBindingIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var binding = ScenarioBindingRegistry.Get(id);
                foreach (var item in context.Utils.ItemsForBinding(binding, allItems))
                {
                    ScenarioUtils.AddUnique(items, item);
                }
            }

            foreach (var item in explicitItems)
            {
                ScenarioUtils.AddUnique(items, item);
            }

            if (fallbackCategory)
            {
                foreach (var item in context.Utils.ItemsInCategory(fallbackCategory.categoryId))
                {
                    ScenarioUtils.AddUnique(items, item);
                }
            }

            return items.Where(i => i).ToList();
        }

        private List<ScenarioStateBinding> ResolveBindings(ScenarioContext context, List<Item> items)
        {
            var bindings = new List<ScenarioStateBinding>();
            if (context == null) return bindings;

            ScenarioBindingRegistry.Refresh();

            foreach (var binding in targetBindings)
            {
                ScenarioUtils.AddUnique(bindings, binding);
            }

            foreach (var id in targetBindingIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var binding = ScenarioBindingRegistry.Get(id);
                ScenarioUtils.AddUnique(bindings, binding);
            }

            foreach (var item in items)
            {
                if (!item) continue;
                var binding = ScenarioBindingRegistry.GetOrCreateBinding(item.gameObject, createIfMissing: true);
                ScenarioUtils.AddUnique(bindings, binding);
            }

            if (fallbackCategory)
            {
                var binding = ScenarioBindingRegistry.GetOrCreateBinding(fallbackCategory.gameObject, createIfMissing: true);
                ScenarioUtils.AddUnique(bindings, binding);
            }

            return bindings.Where(b => b).ToList();
        }

        private void ShowTooltip(ScenarioContext context, Item item, Transform target, bool includeComparison)
        {
            if (context?.TooltipManager == null || !item || !target) return;

            string title = string.IsNullOrEmpty(fallbackTitle)
                ? item.GetTooltipDisplayName(preferCustomTitle: false)
                : LocalizeScenarioText(nameof(fallbackTitle), fallbackTitle);
            string body = BuildTooltipBody(item, includeComparison);
            context.TooltipManager.ShowCriticalTooltip(title, body, target.position);
        }

        private string BuildTooltipBody(Item item, bool includeComparison)
        {
            OnlinePriceValues values = ResolveOnlinePriceValues(item);

            string localizedPriceLineFormat = LocalizeScenarioText(nameof(priceLineFormat), priceLineFormat);
            string localizedSourceLabel = LocalizeScenarioText(nameof(onlineSourceLabel), onlineSourceLabel);
            string priceLine = string.Format(localizedPriceLineFormat, localizedSourceLabel, values.PriceValue);

            if (includeComparison)
            {
                return $"{priceLine}\n{BuildComparisonLine(values, localizedSourceLabel)}";
            }

            return priceLine;
        }

        private string BuildComparisonLine(OnlinePriceValues values, string localizedSourceLabel)
        {
            float roundedStorePrice = RoundCurrency(values.CurrentStorePrice);
            float roundedOnlinePrice = RoundCurrency(values.PriceValue);

            if (Mathf.Abs(roundedStorePrice - roundedOnlinePrice) <= PriceComparisonTolerance)
            {
                return FormatComparisonLine(nameof(samePriceLineFormat), samePriceLineFormat, localizedSourceLabel, values);
            }

            if (roundedStorePrice > roundedOnlinePrice)
            {
                return FormatComparisonLine(nameof(storeHigherLineFormat), storeHigherLineFormat, localizedSourceLabel, values);
            }

            return FormatComparisonLine(nameof(storeLowerLineFormat), storeLowerLineFormat, localizedSourceLabel, values);
        }

        private string FormatComparisonLine(string fieldName, string fallback, string localizedSourceLabel, OnlinePriceValues values)
        {
            string localizedFormat = LocalizeScenarioText(fieldName, fallback);
            return string.Format(localizedFormat, localizedSourceLabel, values.CurrentStorePrice, values.PriceValue);
        }

        private OnlinePriceValues ResolveOnlinePriceValues(Item item)
        {
            if (item && _pricingEntryByItem.TryGetValue(item, out var entry) && entry != null)
            {
                return new OnlinePriceValues
                {
                    PriceValue = Mathf.Max(0f, entry.onlinePrice),
                    CurrentStorePrice = ResolveCurrentStorePrice(item)
                };
            }

            WarnFallbackPricing(item);
            return ResolveFallbackOnlinePriceValues(item);
        }

        private OnlinePriceValues ResolveFallbackOnlinePriceValues(Item item)
        {
            float inStorePrice = ResolveCurrentStorePrice(item);

            if (Mathf.Abs(onlineDiscountPercentage) > 0.01f)
            {
                float priceValue = Mathf.Max(0f, inStorePrice * (1f - onlineDiscountPercentage / 100f));

                return new OnlinePriceValues
                {
                    PriceValue = priceValue,
                    CurrentStorePrice = inStorePrice
                };
            }

            return new OnlinePriceValues
            {
                PriceValue = Mathf.Max(0f, inStorePrice),
                CurrentStorePrice = inStorePrice
            };
        }

        private float ResolveCurrentStorePrice(Item item)
        {
            if (!item) return 0f;
            float currentPrice = useDiscountedPrice ? item.DiscountedPrice : item.OriginalPrice;
            return Mathf.Max(0f, currentPrice);
        }

        private static float RoundCurrency(float value)
        {
            return Mathf.Round(Mathf.Max(0f, value) * 100f) / 100f;
        }

        private void RebuildPricingLookup()
        {
            _pricingEntryByItem.Clear();

            foreach (var entry in itemOnlinePrices)
            {
                if (entry == null || !entry.item) continue;

                if (_pricingEntryByItem.ContainsKey(entry.item))
                {
                    Debug.LogWarning($"OnlinePriceAnnotationScenario: duplicate online price entry for item '{entry.item.name}'. Using the last entry.");
                }

                _pricingEntryByItem[entry.item] = entry;
            }
        }

        private void WarnFallbackPricing(Item item)
        {
            if (!item || !_warnedFallbackItems.Add(item)) return;
            Debug.LogWarning($"OnlinePriceAnnotationScenario: using fallback online pricing for item '{item.name}'.");
        }

        private void ApplyItemSelectionHideSuppression(IEnumerable<Item> items, bool suppress)
        {
            TooltipManager tooltipManager = _activeContext?.TooltipManager ?? TooltipManager.Instance;
            if (tooltipManager == null || items == null) return;

            if (!suppress)
            {
                foreach (var item in _suppressedSelectionHideItems)
                {
                    if (!item) continue;
                    tooltipManager.SetItemSelectionHideSuppressed(item, false);
                }

                _suppressedSelectionHideItems.Clear();
                return;
            }

            _suppressedSelectionHideItems.Clear();
            foreach (var item in items.Where(i => i != null))
            {
                tooltipManager.SetItemSelectionHideSuppressed(item, true);
                _suppressedSelectionHideItems.Add(item);
            }
        }

        private void EnsureItemSelectionHideSuppressed(Item item)
        {
            if (item == null) return;

            TooltipManager tooltipManager = _activeContext?.TooltipManager ?? TooltipManager.Instance;
            if (tooltipManager == null) return;

            tooltipManager.SetItemSelectionHideSuppressed(item, true);
            if (!_suppressedSelectionHideItems.Contains(item))
            {
                _suppressedSelectionHideItems.Add(item);
            }
        }

        private Item FindItemForBinding(ScenarioContext context, ScenarioStateBinding binding, List<Item> fallbackItems)
        {
            if (!binding || context?.Utils == null) return null;

            var candidates = context.Utils.ItemsForBinding(binding, fallbackItems ?? context.Utils.GetAllItems());
            return candidates.FirstOrDefault();
        }

        private void BuildAnchorLookup(IEnumerable<Item> items, List<ScenarioStateBinding> bindings)
        {
            _anchorByItem.Clear();
            foreach (var item in items)
            {
                if (!item) continue;
                _anchorByItem[item] = ResolveAnchor(item, bindings);
            }
        }

        private Transform ResolveAnchor(Item item, List<ScenarioStateBinding> bindings)
        {
            var cat = item ? item.GetComponentInParent<ItemCategory>() : null;

            foreach (var binding in bindings)
            {
                if (!binding) continue;
                var boundItem = binding.GetComponent<Item>();
                if (boundItem && boundItem == item) return binding.transform;

                var boundCategory = binding.GetComponent<ItemCategory>();
                if (boundCategory && cat && boundCategory.categoryId == cat.categoryId) return binding.transform;
            }

            return item ? item.transform : null;
        }

        private void AttachPointerHandlers(IEnumerable<Item> items)
        {
            DetachPointerHandlers();

            foreach (var item in items)
            {
                if (!item) continue;
                var interactables = EnsureRayInteractables(item);
                if (interactables.Count == 0)
                {
                    Debug.LogWarning($"OnlinePriceAnnotationScenario: No RayInteractable could be configured for item '{item.name}'.");
                    continue;
                }

                foreach (var interactable in interactables)
                {
                    Action<PointerEvent> handler = evt => HandlePointerEvent(evt, item);
                    interactable.WhenPointerEventRaised += handler;
                    _pointerHooks.Add(new PointerHook { Interactable = interactable, Handler = handler });
                }
            }
        }

        private void DetachPointerHandlers()
        {
            foreach (var hook in _pointerHooks)
            {
                if (hook.Interactable != null && hook.Handler != null)
                {
                    hook.Interactable.WhenPointerEventRaised -= hook.Handler;
                }
            }
            _pointerHooks.Clear();
        }

        private List<RayInteractable> EnsureRayInteractables(Item item)
        {
            var interactables = new List<RayInteractable>();
            if (!item) return interactables;

            var interactable = item.GetComponent<RayInteractable>();
            if (interactable)
            {
                var collider = item.GetComponent<Collider>();
                if (collider)
                {
                    ConfigureRayInteractable(interactable, collider);
                }

                interactables.Add(interactable);
                return interactables;
            }

            foreach (var collider in item.GetComponentsInChildren<Collider>())
            {
                if (!collider) continue;

                interactable = collider.GetComponent<RayInteractable>();
                if (!interactable)
                {
                    interactable = collider.gameObject.AddComponent<RayInteractable>();
                }

                ConfigureRayInteractable(interactable, collider);
                interactables.Add(interactable);
            }

            return interactables;
        }

        private static void ConfigureRayInteractable(RayInteractable interactable, Collider collider)
        {
            if (!interactable || !collider) return;

            var surface = collider.GetComponent<ColliderSurface>();
            if (!surface)
            {
                surface = collider.gameObject.AddComponent<ColliderSurface>();
            }

            surface.InjectCollider(collider);
            interactable.InjectAllRayInteractable(surface);
            interactable.InjectOptionalSelectSurface(surface);
        }

        private void HandlePointerEvent(PointerEvent evt, Item item)
        {
            if (_activeContext == null) return;

            switch (evt.Type)
            {
                case PointerEventType.Hover:
                    OnPointerHover(item);
                    break;
                case PointerEventType.Unhover:
                case PointerEventType.Cancel:
                    OnPointerExit();
                    break;
                case PointerEventType.Select:  // NEW - handles VR button press via Meta SDK
                    OnSelectPressed(item);
                    break;
            }
        }

        private void OnPointerHover(Item item)
        {
            if (_activeContext == null || item == null) return;

            _anchorByItem.TryGetValue(item, out var anchor);
            if (!anchor) anchor = item.transform;

            bool isSameHoverItem = _currentHoverItem == item && _currentHoverAnchor == anchor;

            if (_currentOutlinedItem != null && _currentOutlinedItem != item && _currentOutlinedItem.Outlinable != null)
            {
                _currentOutlinedItem.Outlinable.enabled = false;
            }

            _currentHoverItem = item;
            _currentHoverAnchor = anchor;
            EnsureItemSelectionHideSuppressed(item);

            if (isSameHoverItem)
            {
                return;
            }

            _tooltipVisibleForCurrentHover = false;
            _tooltipVisibleItem = null;
            _activeContext?.TooltipManager?.HideTooltip();

            if (item.Outlinable != null)
            {
                item.Outlinable.enabled = true;
                _currentOutlinedItem = item;
            }
        }

        private void OnPointerExit()
        {
            _tooltipVisibleForCurrentHover = false;
            _tooltipVisibleItem = null;

            if (_currentOutlinedItem != null && _currentOutlinedItem.Outlinable != null)
            {
                _currentOutlinedItem.Outlinable.enabled = false;
                _currentOutlinedItem = null;
            }

            _currentHoverItem = null;
            _currentHoverAnchor = null;
            _activeContext?.TooltipManager?.HideTooltip();
        }

        private void OnSelectPressed(Item item)
        {
            if (_activeContext == null || item == null) return;
            EnsureItemSelectionHideSuppressed(item);
            ShowTooltipForSelection(_activeContext, item);
        }

        private void ShowTooltipForSelection(ScenarioContext context, Item item)
        {
            if (context == null || item == null) return;
            if (_tooltipVisibleForCurrentHover && _tooltipVisibleItem == item)
            {
                return;
            }

            _anchorByItem.TryGetValue(item, out var anchor);
            if (!anchor) anchor = item.transform;
            ShowTooltip(context, item, anchor, includeComparison: true);
            _tooltipVisibleForCurrentHover = true;
            _tooltipVisibleItem = item;
        }

        private void NormalizeSerializedState()
        {
            state = Convert.ToInt32(state) <= 0
                ? ActiveScenarioState.Off
                : ActiveScenarioState.OnlinePriceComparisonOnPress;
        }

        private class PointerHook
        {
            public RayInteractable Interactable;
            public Action<PointerEvent> Handler;
        }
    }
}
