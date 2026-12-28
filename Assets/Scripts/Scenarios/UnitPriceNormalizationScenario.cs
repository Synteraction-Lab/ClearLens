using System.Collections;
using System.Collections.Generic;
using System.Linq;
using Oculus.Interaction;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Normalizes misleading unit pricing (e.g., per gram vs per kilogram) by showing a standard-unit price.
    /// Default standard unit is 100g; can use original or discounted price.
    /// Designed primarily for raycast-driven disclosure to avoid proximity ambiguity when items are close together.
    /// </summary>
    public class UnitPriceNormalizationScenario : StatefulScenarioBehaviour<UnitPriceNormalizationScenario.NormalizationState>
    {
        public enum NormalizationState
        {
            Off,
            RaycastNormalizedOnSelect,
            ProximityCompare
        }

        [Header("Targets")]
        [Tooltip("Bindings for the shelf tag/items to normalize.")]
        [SerializeField] private List<ScenarioStateBinding> targetBindings = new List<ScenarioStateBinding>();
        [Tooltip("Binding ids to resolve if direct references are not set.")]
        [SerializeField] private List<string> targetBindingIds = new List<string>();
        [Tooltip("Optional fallback category for items under this shelf/tag.")]
        [SerializeField] private ItemCategory fallbackCategory;
        [Tooltip("Optional explicit items to include alongside bindings.")]
        [SerializeField] private List<Item> additionalItems = new List<Item>();

        [Header("Explicit Compare Pair (optional)")]
        [Tooltip("If set, raycast/compare mode uses these exact items instead of resolving from bindings.")]
        [SerializeField] private Item compareItemA;
        [SerializeField, Range(1f, 10000f)] private float compareItemAWeightGrams = 500f;
        [SerializeField] private Item compareItemB;
        [SerializeField, Range(1f, 10000f)] private float compareItemBWeightGrams = 500f;
        [Tooltip("Fallback package weight (grams) if an item's weight isn't specified.")]
        [SerializeField, Range(1f, 10000f)] private float fallbackWeightGrams = 500f;
        [Tooltip("Standard unit size to normalize against (grams).")]
        [SerializeField, Range(1f, 10000f)] private float standardUnitGrams = 100f;

        [Header("Tooltip Copy")]
        [SerializeField] private string tooltipTitle = "Normalized price";
        [SerializeField] private string priceFormat = "{0}{1:0.00} per {2}g";
        [SerializeField] private string currencySymbol = "$";
        [Tooltip("If true, uses the item's discounted price when available; otherwise uses the original/sticker price.")]
        [SerializeField] private bool useDiscountedPrice = true;
        [Tooltip("Local auto-hide duration in seconds (used only when TooltipManager's global override is disabled).")]
        [SerializeField, Range(0f, 60f)] private float tooltipDurationSeconds = 0f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;

        [Header("Proximity (Comparison)")]
        [SerializeField, Range(0.5f, 6f)] private float proximityRadius = 2f;
        [SerializeField, Range(0f, 3f)] private float proximityShowDelay = 0.4f;
        [SerializeField, Range(0f, 3f)] private float proximityHideDelay = 0.25f;
        [SerializeField, Range(0.05f, 1f)] private float proximityPollInterval = 0.25f;
        [SerializeField] private bool ignoreHeight = true;
        [SerializeField] private Transform playerTransform;

        private readonly ScenarioUtils.ProximityTooltipState _proximityState = new ScenarioUtils.ProximityTooltipState();
        private ScenarioSequenceRunner.SequenceHandle _proximityHandle;
        private Coroutine _durationRoutine;
        private readonly List<Item> _resolvedItems = new List<Item>();
        private readonly List<Item> _compareItems = new List<Item>();
        private readonly List<PointerHook> _pointerHooks = new List<PointerHook>();
        private readonly Dictionary<Item, bool> _originalItemTooltipDisabled = new Dictionary<Item, bool>();
        private Item _hoveredItem;
        private ScenarioContext _activeContext;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            DetachPointerHandlers();
            StopProximityLoop();
            StopDurationRoutine();
            context?.TooltipManager?.HideTooltip();
            ClearHoverHighlight();
            RestoreItemTooltipDisabled();
            ResetProximityState();
            _activeContext = context;

            if (context == null)
            {
                Debug.LogWarning("UnitPriceNormalizationScenario: missing ScenarioContext.");
                return;
            }

            var bindings = ResolveBindings();
            var items = ResolveItems(context, bindings);
            _resolvedItems.Clear();
            _resolvedItems.AddRange(items);
            var anchor = ResolveAnchor(bindings, items);
            _compareItems.Clear();
            _compareItems.AddRange(ResolveCompareItems(items));

            if (state == NormalizationState.Off)
            {
                _activeContext = null;
                return;
            }

            if (state == NormalizationState.RaycastNormalizedOnSelect)
            {
                var selectableItems = ResolveSelectableItems(items);
                if (selectableItems.Count == 0)
                {
                    Debug.LogWarning("UnitPriceNormalizationScenario: RaycastNormalizedOnSelect requested but no items were found.");
                    return;
                }

                if (previewOnly)
                {
                    var first = selectableItems[0];
                    ShowItemTooltip(context, anchor ? anchor : first.transform, first, startDurationTimer: false);
                    return;
                }

                DisableDefaultItemTooltips(selectableItems);
                AttachPointerHandlers(selectableItems);
                return;
            }

            if (state == NormalizationState.ProximityCompare)
            {
                if (_compareItems.Count == 0)
                {
                    Debug.LogWarning("UnitPriceNormalizationScenario: ProximityCompare requested but no items were found.");
                    return;
                }

                if (previewOnly)
                {
                    ShowCompareTooltipAt(context, ResolveCompareAnchorPosition(), _compareItems, startDurationTimer: false);
                    return;
                }

                if (playerTransform) context.SetPlayerTransform(playerTransform);
                DisableDefaultItemTooltips(_compareItems);
                StartProximityLoop(context);
                return;
            }
        }

        #region Resolve

        private List<ScenarioStateBinding> ResolveBindings()
        {
            var results = new List<ScenarioStateBinding>();

            foreach (var binding in targetBindings)
            {
                if (binding && !results.Contains(binding)) results.Add(binding);
            }

            foreach (var id in targetBindingIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var resolved = ScenarioUtils.ResolveBinding(null, id);
                if (resolved && !results.Contains(resolved)) results.Add(resolved);
            }

            return results;
        }

        private List<Item> ResolveItems(ScenarioContext context, List<ScenarioStateBinding> bindings)
        {
            if (context?.Utils == null) return new List<Item>();

            var allItems = context.Utils.GetAllItems();
            return context.Utils.ResolveTargetItems(
                allItems,
                bindings,
                fallbackCategory,
                additionalItems);
        }

        private Transform ResolveAnchor(List<ScenarioStateBinding> bindings, List<Item> items)
        {
            foreach (var binding in bindings)
            {
                if (binding && binding.transform) return binding.transform;
            }

            foreach (var item in items)
            {
                if (item && item.transform) return item.transform;
            }

            return null;
        }

        #endregion

        #region Tooltip

        private void ShowItemTooltip(ScenarioContext context, Transform anchor, Item item, bool startDurationTimer)
        {
            if (context?.TooltipManager == null || anchor == null || item == null) return;

            float w = ResolveWeightForItem(item);
            float p = ResolveItemPrice(item);
            float normalized = CalculateNormalized(p, w);
            string localizedPriceFormat = LocalizeScenarioText(nameof(priceFormat), priceFormat);
            string body = string.Format(localizedPriceFormat, currencySymbol, normalized, Mathf.RoundToInt(standardUnitGrams));
            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);

            context.TooltipManager.ShowCriticalTooltip(title, body, anchor.position);

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (startDurationTimer && effectiveSeconds > 0f)
            {
                StopDurationRoutine();
                _durationRoutine = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
            }
        }

        private void ShowCompareTooltip(ScenarioContext context, Transform anchor, List<Item> compareItems, bool startDurationTimer)
        {
            if (context?.TooltipManager == null || anchor == null) return;

            var lines = new List<string>();
            foreach (var item in compareItems)
            {
                float w = ResolveWeightForItem(item);
                float p = ResolveItemPrice(item);
                float normalized = CalculateNormalized(p, w);
                string label = ResolveCompareItemLabel(item);
                string localizedPriceFormat = LocalizeScenarioText(nameof(priceFormat), priceFormat);
                lines.Add($"{label}: {string.Format(localizedPriceFormat, currencySymbol, normalized, Mathf.RoundToInt(standardUnitGrams))}");
            }

            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);
            context.TooltipManager.ShowCriticalTooltip(title, string.Join("\n", lines), anchor.position);

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (startDurationTimer && effectiveSeconds > 0f)
            {
                StopDurationRoutine();
                _durationRoutine = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
            }
        }

        private void ShowCompareTooltipAt(ScenarioContext context, Vector3 position, List<Item> compareItems, bool startDurationTimer)
        {
            if (context?.TooltipManager == null) return;

            var lines = new List<string>();
            foreach (var item in compareItems)
            {
                float w = ResolveWeightForItem(item);
                float p = ResolveItemPrice(item);
                float normalized = CalculateNormalized(p, w);
                string label = ResolveCompareItemLabel(item);
                string localizedPriceFormat = LocalizeScenarioText(nameof(priceFormat), priceFormat);
                lines.Add($"{label}: {string.Format(localizedPriceFormat, currencySymbol, normalized, Mathf.RoundToInt(standardUnitGrams))}");
            }

            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);
            context.TooltipManager.ShowCriticalTooltip(title, string.Join("\n", lines), position);

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (startDurationTimer && effectiveSeconds > 0f)
            {
                StopDurationRoutine();
                _durationRoutine = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
            }
        }

        private float ResolveItemPrice(Item item)
        {
            if (item == null) return 0f;
            return useDiscountedPrice && item.DiscountedPrice > 0f ? item.DiscountedPrice : item.OriginalPrice;
        }

        private float CalculateNormalized(float unitPrice, float packageWeightGrams)
        {
            if (packageWeightGrams <= 0f || standardUnitGrams <= 0f) return 0f;
            float units = packageWeightGrams / standardUnitGrams;
            if (units <= 0f) return 0f;
            return Mathf.Max(0f, unitPrice) / units;
        }

        private List<Item> ResolveSelectableItems(List<Item> resolvedItems)
        {
            var results = new List<Item>();
            if (compareItemA) results.Add(compareItemA);
            if (compareItemB && compareItemB != compareItemA) results.Add(compareItemB);
            if (results.Count > 0) return results;

            foreach (var item in resolvedItems)
            {
                if (item == null) continue;
                if (!results.Contains(item)) results.Add(item);
            }

            return results;
        }

        private List<Item> ResolveCompareItems(List<Item> resolvedItems)
        {
            var results = new List<Item>();
            if (compareItemA) results.Add(compareItemA);
            if (compareItemB && compareItemB != compareItemA) results.Add(compareItemB);

            if (results.Count > 0) return results;

            foreach (var item in resolvedItems)
            {
                if (item == null) continue;
                if (!results.Contains(item)) results.Add(item);
                if (results.Count >= 2) break;
            }

            return results;
        }

        private float ResolveWeightForItem(Item item)
        {
            if (item == null) return fallbackWeightGrams;
            if (compareItemA && item == compareItemA) return compareItemAWeightGrams;
            if (compareItemB && item == compareItemB) return compareItemBWeightGrams;
            if (item.HasWeightGrams) return item.WeightGrams;
            return fallbackWeightGrams;
        }

        private Vector3 ResolveCompareAnchorPosition()
        {
            if (_compareItems.Count == 0) return Vector3.zero;

            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (var item in _compareItems)
            {
                if (!item) continue;
                sum += item.transform.position;
                count++;
            }

            if (count == 0) return Vector3.zero;
            return sum / count;
        }

        private IEnumerator HideTooltipAfterDelay(ScenarioContext context, float seconds)
        {
            yield return ScenarioPlaybackClock.WaitForSeconds(seconds);
            context?.TooltipManager?.HideTooltip();
            _durationRoutine = null;
        }

        private void StopDurationRoutine()
        {
            if (_durationRoutine != null)
            {
                StopCoroutine(_durationRoutine);
                _durationRoutine = null;
            }
        }

        #endregion

        #region Proximity (Comparison)

        private void StartProximityLoop(ScenarioContext context)
        {
            if (context == null) return;

            PrimeProximityStateForActiveZone(context);

            var sequence = new ScenarioSequence()
                .Then(0f, ProximityCompareTick)
                .Then(proximityPollInterval, ProximityCompareTick);

            _proximityHandle = ScenarioSequenceRunner.Run(sequence, context, loop: true);
        }

        private void ProximityCompareTick(ScenarioContext context)
        {
            if (context == null || _compareItems.Count == 0) return;

            float effectiveSeconds = context?.TooltipManager != null
                ? context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide)
                : Mathf.Max(0f, tooltipDurationSeconds);

            var origin = playerTransform ? playerTransform : context.PlayerTransform;
            if (!origin)
            {
                if (!_proximityState.WarnedMissingPlayer)
                {
                    Debug.LogWarning("UnitPriceNormalizationScenario: PlayerTransform is not set; proximity check skipped.");
                    _proximityState.WarnedMissingPlayer = true;
                }
                return;
            }

            Vector3 targetPos = ResolveCompareAnchorPosition();
            if (targetPos == Vector3.zero) return;

            double now = ScenarioPlaybackClock.Now;
            bool inside = IsWithinRadius(origin.position, targetPos, proximityRadius, ignoreHeight);

            if (inside)
            {
                if (_proximityState.SuppressedUntilExit) return;

                _proximityState.ExitedAt = 0;
                if (_proximityState.EnteredAt == 0) _proximityState.EnteredAt = now;

                if (!_proximityState.TooltipActive && now - _proximityState.EnteredAt >= proximityShowDelay)
                {
                    ShowCompareTooltipAt(context, targetPos, _compareItems, startDurationTimer: false);
                    _proximityState.TooltipActive = true;
                    _proximityState.ShownAt = now;
                }

                if (_proximityState.TooltipActive && effectiveSeconds > 0f)
                {
                    if (now - _proximityState.ShownAt >= effectiveSeconds)
                    {
                        context?.TooltipManager?.HideTooltip();
                        _proximityState.TooltipActive = false;
                        _proximityState.ShownAt = 0;
                        _proximityState.SuppressedUntilExit = true;
                    }
                }
            }
            else
            {
                _proximityState.EnteredAt = 0;
                _proximityState.SuppressedUntilExit = false;
                if (_proximityState.ExitedAt == 0) _proximityState.ExitedAt = now;

                if (_proximityState.TooltipActive && now - _proximityState.ExitedAt >= proximityHideDelay)
                {
                    context?.TooltipManager?.HideTooltip();
                    _proximityState.TooltipActive = false;
                    _proximityState.ExitedAt = 0;
                    _proximityState.ShownAt = 0;
                }
            }
        }

        private void StopProximityLoop()
        {
            if (_proximityHandle != null)
            {
                _proximityHandle.Stop();
                _proximityHandle = null;
            }
        }

        private string ResolveCompareItemLabel(Item item)
        {
            if (!item)
            {
                return "Item";
            }

            string label = item.GetTooltipDisplayName(preferCustomTitle: false);
            return string.IsNullOrWhiteSpace(label) ? "Item" : label.Trim();
        }

        private void ResetProximityState()
        {
            _proximityState.ActiveBinding = null;
            _proximityState.ActiveTarget = null;
            _proximityState.TooltipActive = false;
            _proximityState.WarnedMissingPlayer = false;
            _proximityState.EnteredAt = 0d;
            _proximityState.ExitedAt = 0d;
            _proximityState.ShownAt = 0d;
            _proximityState.SuppressedUntilExit = false;
        }

        private void PrimeProximityStateForActiveZone(ScenarioContext context)
        {
            var origin = playerTransform ? playerTransform : context?.PlayerTransform;
            if (!origin)
            {
                return;
            }

            Vector3 targetPos = ResolveCompareAnchorPosition();
            if (targetPos == Vector3.zero)
            {
                return;
            }

            if (IsWithinRadius(origin.position, targetPos, proximityRadius, ignoreHeight))
            {
                _proximityState.EnteredAt = ScenarioPlaybackClock.Now - proximityShowDelay;
            }
        }

        private static bool IsWithinRadius(Vector3 a, Vector3 b, float radius, bool ignoreHeight)
        {
            if (radius <= 0f) return false;
            if (ignoreHeight)
            {
                a.y = 0f;
                b.y = 0f;
            }
            return Vector3.Distance(a, b) <= radius;
        }

        #endregion

        #region Raycast Compare

        private void AttachPointerHandlers(List<Item> items)
        {
            DetachPointerHandlers();

            foreach (var item in items)
            {
                if (!item) continue;

                var interactable = item.GetComponent<RayInteractable>();
                if (!interactable) continue;

                System.Action<PointerEvent> handler = evt => HandlePointerEvent(evt, item);
                interactable.WhenPointerEventRaised += handler;
                _pointerHooks.Add(new PointerHook { Interactable = interactable, Handler = handler });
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

        private void HandlePointerEvent(PointerEvent evt, Item item)
        {
            if (evt.Type == PointerEventType.Hover)
            {
                SetHoverHighlight(item);
                return;
            }

            if (evt.Type == PointerEventType.Unhover || evt.Type == PointerEventType.Cancel)
            {
                if (_hoveredItem == item) ClearHoverHighlight();
                return;
            }

            if (evt.Type == PointerEventType.Select)
            {
                var context = _activeContext;
                if (context == null) return;

                var anchor = _hoveredItem ? _hoveredItem.transform : (item ? item.transform : null);
                if (state == NormalizationState.RaycastNormalizedOnSelect)
                {
                    ShowItemTooltip(context, anchor, item, startDurationTimer: true);
                }
            }
        }

        private void SetHoverHighlight(Item item)
        {
            ClearHoverHighlight();
            _hoveredItem = item;
            if (_hoveredItem && _hoveredItem.Outlinable != null)
            {
                _hoveredItem.Outlinable.enabled = true;
            }
        }

        private void ClearHoverHighlight()
        {
            if (_hoveredItem && _hoveredItem.Outlinable != null)
            {
                _hoveredItem.Outlinable.enabled = false;
            }
            _hoveredItem = null;
        }

        private void DisableDefaultItemTooltips(List<Item> items)
        {
            foreach (var item in items)
            {
                if (!item) continue;
                if (_originalItemTooltipDisabled.ContainsKey(item)) continue;
                _originalItemTooltipDisabled[item] = item.disableTooltip;
                item.disableTooltip = true;
            }
        }

        private void RestoreItemTooltipDisabled()
        {
            foreach (var kvp in _originalItemTooltipDisabled)
            {
                if (kvp.Key) kvp.Key.disableTooltip = kvp.Value;
            }
            _originalItemTooltipDisabled.Clear();
        }

        private class PointerHook
        {
            public RayInteractable Interactable;
            public System.Action<PointerEvent> Handler;
        }

        #endregion
    }
}
