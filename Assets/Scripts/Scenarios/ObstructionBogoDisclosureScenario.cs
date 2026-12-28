using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DarkPattern.Cart;
using UnityEngine;
using UnityEngine.UI;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Discloses the real math for a "Buy one get one 50% off" tag by showing
    /// the total cost for the whole offer and the effective discount.
    /// The offer can be switched to "Buy two get one 50% off"; the sign, tooltip and cart rule follow it.
    /// Supports always-on or proximity-gated tooltips.
    /// </summary>
    public class ObstructionBogoDisclosureScenario : StatefulScenarioBehaviour<ObstructionBogoDisclosureScenario.BogoState>, ICartPromotionProvider
    {
        private const float DiscountRate = 0.5f;

        public enum OfferType
        {
            [InspectorName("Buy one get one 50% off")] BuyOneGetOne,
            [InspectorName("Buy two get one 50% off")] BuyTwoGetOne
        }

        public enum BogoState
        {
            Off,
            ShowCostAndDiscount,
            ProximityCostAndDiscount
        }

        [Header("Offer")]
        [Tooltip("The shelf offer. It sets the sign, the tooltip and the cart price together.")]
        [SerializeField] private OfferType offer = OfferType.BuyOneGetOne;
        [Tooltip("Image in the scene that shows the offer sign.")]
        [SerializeField] private RawImage offerSign;
        [SerializeField] private Texture buyOneGetOneSign;
        [SerializeField] private Texture buyTwoGetOneSign;

        [Header("Targets")]
        [Tooltip("Bindings for the shelf tag/items this offer applies to.")]
        [SerializeField] private List<ScenarioStateBinding> targetBindings = new List<ScenarioStateBinding>();
        [Tooltip("Binding ids to resolve if direct references are not set.")]
        [SerializeField] private List<string> targetBindingIds = new List<string>();
        [Tooltip("Optional fallback category for the promoted items.")]
        [SerializeField] private ItemCategory fallbackCategory;
        [Tooltip("Optional explicit items to include alongside bindings.")]
        [SerializeField] private List<Item> additionalItems = new List<Item>();

        [Header("Tooltip Copy")]
        [SerializeField] private string tooltipTitle = "Offer breakdown";
        [Tooltip("Used for \"Buy one get one\".")]
        [SerializeField] private string costLineFormat = "Total for 2: {0}{1:0.00}";
        [Tooltip("Used for \"Buy two get one\".")]
        [SerializeField] private string costLineFormatForThree = "Total for 3: {0}{1:0.00}";
        [SerializeField] private string discountLineFormat = "Effective discount: {0:0}%";
        [SerializeField] private string currencySymbol = "$";
        [Tooltip("Local auto-hide duration in seconds (used only when TooltipManager's global override is disabled).")]
        [SerializeField, Range(0f, 60f)] private float tooltipDurationSeconds = 0f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;

        [Header("Proximity")]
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
        private OfferType? _appliedOffer;

        public OfferType Offer => offer;
        private int OfferQuantity => offer == OfferType.BuyTwoGetOne ? 3 : 2;

        /// <summary>
        /// Switches the shelf offer. Run the scenario again to update a tooltip that is already showing.
        /// </summary>
        public void SetOffer(OfferType value)
        {
            offer = value;
            ApplyOffer();
        }

        private void ApplyOffer()
        {
            var sign = offer == OfferType.BuyTwoGetOne ? buyTwoGetOneSign : buyOneGetOneSign;
            if (offerSign && sign && offerSign.texture != sign)
            {
                offerSign.texture = sign;
#if UNITY_EDITOR
                if (!Application.isPlaying) UnityEditor.EditorUtility.SetDirty(offerSign);
#endif
            }

            bool changed = _appliedOffer.HasValue && _appliedOffer.Value != offer;
            _appliedOffer = offer;
            if (changed && Application.isPlaying && CartSessionService.Instance)
            {
                CartSessionService.Instance.RefreshCatalog();
            }
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            // Unity does not allow changing other components during OnValidate, so wait for the next editor update.
            UnityEditor.EditorApplication.delayCall += () =>
            {
                if (this && gameObject.scene.IsValid()) ApplyOffer();
            };
        }
#endif

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            StopProximityLoop();
            StopDurationRoutine();
            context?.TooltipManager?.HideTooltip();
            ApplyOffer();

            if (context == null)
            {
                Debug.LogWarning("ObstructionBogoDisclosureScenario: missing ScenarioContext.");
                return;
            }

            var bindings = ResolveBindings();
            var items = ResolveItems(context, bindings);
            _resolvedItems.Clear();
            _resolvedItems.AddRange(items);
            var anchor = ResolveAnchor(bindings, items);

            if (state == BogoState.Off)
            {
                return;
            }

            bool useProximity = state == BogoState.ProximityCostAndDiscount;

            if (useProximity)
            {
                if (previewOnly)
                {
                    ShowTooltip(context, anchor, startDurationTimer: false);
                    return;
                }

                if (playerTransform) context.SetPlayerTransform(playerTransform);
                StartProximityLoop(context, bindings);
                return;
            }

            ShowTooltip(context, anchor, startDurationTimer: true);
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

        public IEnumerable<CartPromotionRule> GetCartPromotionRules()
        {
            // The cart rule represents the authored shelf offer; the scenario state only controls disclosure UI.
            foreach (var item in ResolveCartPromotionItems())
            {
                if (item == null)
                {
                    continue;
                }

                yield return offer == OfferType.BuyTwoGetOne
                    ? CartPromotionRule.BuyTwoGetThirdPercentOff(
                        item,
                        BuildCartPromotionId(item, "buy-two-third-half-off"),
                        "Buy 2, get 3rd at 50% off",
                        DiscountRate)
                    : CartPromotionRule.BuyOneGetSecondPercentOff(
                        item,
                        BuildCartPromotionId(item, "bogo-second-half-off"),
                        "Buy 1, get 2nd at 50% off",
                        DiscountRate);
            }
        }

        private List<Item> ResolveCartPromotionItems()
        {
            var results = new List<Item>();
            var bindings = ResolveBindings();
            bool hasBindings = bindings.Any(binding => binding != null);

            if (hasBindings)
            {
                foreach (var binding in bindings)
                {
                    AddBindingItems(binding, results);
                }
            }
            else if (fallbackCategory != null)
            {
                AddCategoryItems(fallbackCategory, results);
            }

            foreach (var item in additionalItems)
            {
                ScenarioUtils.AddUnique(results, item);
            }

            return results;
        }

        private static void AddBindingItems(ScenarioStateBinding binding, List<Item> results)
        {
            if (binding == null)
            {
                return;
            }

            var boundItem = binding.GetComponent<Item>();
            if (boundItem != null)
            {
                ScenarioUtils.AddUnique(results, boundItem);
                return;
            }

            var category = binding.GetComponent<ItemCategory>();
            if (category != null)
            {
                AddCategoryItems(category, results);
            }
        }

        private static void AddCategoryItems(ItemCategory category, List<Item> results)
        {
            if (category == null)
            {
                return;
            }

            foreach (var item in Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (item == null)
                {
                    continue;
                }

                var itemCategory = item.GetComponentInParent<ItemCategory>();
                if (itemCategory != null && itemCategory.categoryId == category.categoryId)
                {
                    ScenarioUtils.AddUnique(results, item);
                }
            }
        }

        private string BuildCartPromotionId(Item item, string offerToken)
        {
            string itemToken = item != null && !string.IsNullOrWhiteSpace(item.ProductId)
                ? item.ProductId
                : item != null ? item.GetInstanceID().ToString() : "item";

            return $"{GetType().Name}:{itemToken}:{offerToken}";
        }

        #endregion

        #region Tooltip

        private void ShowTooltip(ScenarioContext context, Transform anchor, bool startDurationTimer)
        {
            if (context?.TooltipManager == null || anchor == null) return;

            BuildCostAndDiscount(out float totalCost, out float effectiveDiscountPercent);

            string localizedCostLineFormat = offer == OfferType.BuyTwoGetOne
                ? LocalizeScenarioText(nameof(costLineFormatForThree), costLineFormatForThree)
                : LocalizeScenarioText(nameof(costLineFormat), costLineFormat);
            string localizedDiscountLineFormat = LocalizeScenarioText(nameof(discountLineFormat), discountLineFormat);
            string line1 = string.Format(localizedCostLineFormat, currencySymbol, totalCost);
            string line2 = string.Format(localizedDiscountLineFormat, effectiveDiscountPercent);
            string body = $"{line1}\n{line2}";
            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);

            context.TooltipManager.ShowCriticalTooltip(title, body, anchor.position);

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (startDurationTimer && effectiveSeconds > 0f)
            {
                StopDurationRoutine();
                _durationRoutine = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
            }
        }

        private void BuildCostAndDiscount(out float totalCost, out float effectiveDiscountPercent)
        {
            // Same-item math: every item is full price except the last one in the offer.
            float unitPrice = ResolveUnitPrice();
            totalCost = Mathf.Max(0f, unitPrice * (OfferQuantity - DiscountRate));

            if (unitPrice <= 0f)
            {
                effectiveDiscountPercent = 0f;
            }
            else
            {
                float fullPrice = unitPrice * OfferQuantity;
                effectiveDiscountPercent = Mathf.Clamp((1f - (totalCost / fullPrice)) * 100f, 0f, 100f);
            }
        }

        private float ResolveUnitPrice()
        {
            // Try resolved items first; fall back to bindings if needed.
            foreach (var item in _resolvedItems)
            {
                if (item != null)
                {
                    return item.DiscountedPrice > 0f ? item.DiscountedPrice : item.OriginalPrice;
                }
            }

            foreach (var item in targetBindings.Select(b => b ? b.GetComponent<Item>() : null))
            {
                if (item != null)
                {
                    return item.DiscountedPrice > 0f ? item.DiscountedPrice : item.OriginalPrice;
                }
            }

            return 0f;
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

        #region Proximity

        private void StartProximityLoop(ScenarioContext context, List<ScenarioStateBinding> bindings)
        {
            if (context == null) return;

            ScenarioUtils.ResetProximityTooltipState(_proximityState);

            if (bindings == null || bindings.Count == 0)
            {
                Debug.LogWarning("ObstructionBogoDisclosureScenario: Proximity requested but no bindings were found.");
                return;
            }

            var allItems = context.Utils.GetAllItems();
            ScenarioUtils.PrimeProximityTooltipStateForActiveZone(
                context,
                playerTransform,
                bindings,
                allItems,
                _ => proximityRadius,
                proximityShowDelay,
                ignoreHeight,
                _proximityState);

            var sequence = new ScenarioSequence()
                .Then(0f, ctx => ProximityTick(ctx, bindings, allItems))
                .Then(proximityPollInterval, ctx => ProximityTick(ctx, bindings, allItems));

            _proximityHandle = ScenarioSequenceRunner.Run(sequence, context, loop: true);
        }

        private void ProximityTick(ScenarioContext context, List<ScenarioStateBinding> bindings, IEnumerable<Item> allItems)
        {
            float effectiveSeconds = context?.TooltipManager != null
                ? context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide)
                : Mathf.Max(0f, tooltipDurationSeconds);

            ScenarioUtils.ProximityTooltipTick(
                context,
                playerTransform,
                bindings,
                allItems,
                _ => proximityRadius,
                _ => string.Empty,
                proximityShowDelay,
                proximityHideDelay,
                limitDisplayDuration: effectiveSeconds > 0f,
                displayDurationSeconds: effectiveSeconds,
                ignoreHeight,
                target => ShowTooltip(context, target, startDurationTimer: false),
                () => context?.TooltipManager?.HideTooltip(),
                _proximityState);
        }

        private void StopProximityLoop()
        {
            if (_proximityHandle != null)
            {
                _proximityHandle.Stop();
                _proximityHandle = null;
            }
        }

        #endregion
    }
}
