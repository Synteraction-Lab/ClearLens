using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using DarkPattern.Cart;
using UnityEngine;
using UnityEngine.UI;
using DarkPattern.UI;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Flags misleading multi-buy offers (e.g., "2 for $6" when the unit price is already $3).
    /// States:
    /// - Tooltips: warn on the ad canvas (optional proximity timing) and outline the unit price.
    /// - HighlightUnitPrice: only outline the unit price.
    /// - DimCanvas: only dim the ad canvas alpha.
    /// - Off: restore visuals.
    /// </summary>
    public class MultiBuyTruthCheckScenario : StatefulScenarioBehaviour<MultiBuyTruthCheckScenario.MultiBuyState>, ICartPromotionProvider
    {
        public enum MultiBuyState
        {
            Off,
            Tooltips,
            HighlightUnitPrice,
            DimCanvas
        }

        [Header("Ad / Offer")]
        [Tooltip("CanvasGroup of the ad. Required for dimming and tooltip placement.")]
        [SerializeField] private CanvasGroup adCanvasGroup;
        [Tooltip("Alpha to apply when dimming the ad canvas (DimCanvas state).")]
        [SerializeField, Range(0.05f, 1f)] private float dimmedCanvasAlpha = 0.4f;
        [Tooltip("Optional overlay image for dimming. Will be created if missing.")]
        [SerializeField] private Image adDimOverlay;
        [Tooltip("Whether to create a full-rect overlay on the ad canvas if none is provided.")]
        [SerializeField] private bool createDimOverlayIfMissing = true;
        [Tooltip("Color applied to the dim overlay (if available).")]
        [SerializeField] private Color adDimOverlayColor = new Color(0f, 0f, 0f, 0.45f);
        [SerializeField, Range(0f, 2f)] private float canvasFadeInDuration = 0.2f;

        [Header("Offer Math / Tooltip")]
        [Tooltip("Quantity in the advertised bundle (e.g., 2 for $6).")]
        [SerializeField, Min(1)] private int bundleQuantity = 2;
        [Tooltip("Total price of the advertised bundle.")]
        [SerializeField, Range(0f, 999f)] private float bundleTotalPrice = 6f;
        [Tooltip("Currency symbol to prefix prices with.")]
        [SerializeField] private string currencySymbol = "$";
        [SerializeField] private string adTooltipTitle = "Check the math";
        [SerializeField, TextArea(2, 4)] private string adTooltipBody = "";
        [Tooltip("Local auto-hide duration in seconds (used only when TooltipManager's global override is disabled).")]
        [SerializeField, Range(0f, 60f)] private float tooltipDurationSeconds = 0f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;
        [Tooltip("Use proximity tooltips instead of automatic show/hide.")]
        [SerializeField] private bool useProximityTooltips = false;
        [SerializeField, Range(0.5f, 6f)] private float proximityRadius = 2f;
        [SerializeField, Range(0f, 3f)] private float proximityShowDelay = 0.4f;
        [SerializeField, Range(0f, 3f)] private float proximityHideDelay = 0.25f;
        [SerializeField, Range(0.05f, 1f)] private float proximityPollInterval = 0.25f;
        [SerializeField] private bool ignoreHeight = true;
        [SerializeField] private Transform playerTransform;

        [Header("Tooltip Rotation Override")]
        [Tooltip("Override tooltip rotation axes when showing tooltips for this scenario.")]
        [SerializeField] private bool overrideTooltipRotation = true;
        [SerializeField] private bool tooltipAllowRotationX = true;
        [SerializeField] private bool tooltipAllowRotationY = true;
        [SerializeField] private bool tooltipAllowRotationZ = true;
        [SerializeField] private Vector3 tooltipLockedEulerAngles = Vector3.zero;
        [SerializeField] private bool tooltipUseInitialRotationForLockedAxes = false;

        [Header("Unit Price Highlight")]
        [Tooltip("Area that contains the unit price text; used to locate a Graphic if not set explicitly.")]
        [SerializeField] private RectTransform unitPriceTarget;
        [Tooltip("Graphic to outline for highlighting the unit price (Text, TMP, Image, etc.).")]
        [SerializeField] private Graphic unitPriceGraphic;
        [Tooltip("Color for the red highlight border around the unit price.")]
        [SerializeField] private Color unitPriceHighlightColor = new Color(1f, 0.2f, 0.2f, 1f);
        [Tooltip("Thickness (in pixels) for the unit price outline.")]
        [SerializeField, Range(0f, 12f)] private float unitPriceHighlightThickness = 3f;
        [SerializeField, Range(0f, 2f)] private float highlightFadeInDuration = 0.2f;

        [Header("Items")]
        [Tooltip("Scenario bindings that represent the items the offer applies to (items or categories).")]
        [SerializeField] private List<ScenarioStateBinding> itemBindings = new List<ScenarioStateBinding>();
        [Tooltip("Optional fallback category if no bindings are provided.")]
        [SerializeField] private ItemCategory fallbackCategory;
        [Tooltip("Optional extra items to include explicitly.")]
        [SerializeField] private List<Item> additionalItems = new List<Item>();

        private float? _originalCanvasAlpha;
        private readonly ScenarioUtils.ProximityTooltipState _proximityState = new ScenarioUtils.ProximityTooltipState();
        private ScenarioSequenceRunner.SequenceHandle _proximityHandle;
        private Coroutine _durationRoutine;
        private readonly UIOutlineHighlighter _unitPriceHighlighter = new UIOutlineHighlighter();
        private TooltipManager.TooltipRotationSettings? _savedTooltipRotation;
        private Image _runtimeDimOverlay;
        private Color? _originalDimOverlayColor;
        private Coroutine _canvasFadeRoutine;
        private Coroutine _highlightFadeRoutine;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            if (context == null)
            {
                Debug.LogWarning("MultiBuyTruthCheckScenario: missing ScenarioContext.");
                return;
            }

            StopVisualAnimations();
            RestoreVisuals(context);

            if (state == MultiBuyState.Off) return;

            switch (state)
            {
                case MultiBuyState.Tooltips:
                {
                    var items = ResolveItems(context).ToList();

                    MaybeShowTooltip(context, items, previewOnly);
                    break;
                }
                case MultiBuyState.HighlightUnitPrice:
                    ApplyUnitPriceHighlight();
                    break;
                case MultiBuyState.DimCanvas:
                {
                    var canvasGroup = ResolveCanvasGroup();
                    if (canvasGroup)
                    {
                        ApplyCanvasDim(canvasGroup);
                    }
                    else
                    {
                        Debug.LogWarning("MultiBuyTruthCheckScenario: DimCanvas state requested but no CanvasGroup assigned or found on the ad.");
                    }
                    break;
                }
            }
        }

        #region Resolve / Restore

        private CanvasGroup ResolveCanvasGroup()
        {
            if (adCanvasGroup) return adCanvasGroup;

            adCanvasGroup = GetComponent<CanvasGroup>();
            if (adCanvasGroup) return adCanvasGroup;

            adCanvasGroup = GetComponentInChildren<CanvasGroup>(true);
            return adCanvasGroup;
        }

        private void RestoreVisuals(ScenarioContext context)
        {
            StopProximityTooltipLoop();
            StopDurationRoutine(context);
            RestoreCanvasDim();
            RestoreUnitPriceHighlight();
            RestoreTooltipRotation(context);
        }

        private void RestoreCanvasDim()
        {
            if (adCanvasGroup)
            {
                if (!_originalCanvasAlpha.HasValue)
                {
                    _originalCanvasAlpha = adCanvasGroup.alpha;
                }
                adCanvasGroup.alpha = _originalCanvasAlpha.Value;
            }

            if (_runtimeDimOverlay)
            {
                if (_originalDimOverlayColor.HasValue)
                {
                    _runtimeDimOverlay.color = _originalDimOverlayColor.Value;
                }
                else
                {
                    _runtimeDimOverlay.color = Color.clear;
                }
            }
        }

        #endregion

        #region Items

        private IEnumerable<Item> ResolveItems(ScenarioContext context)
        {
            var results = new List<Item>();
            if (context?.Utils == null) return results;

            ScenarioBindingRegistry.Refresh();

            if (itemBindings != null && itemBindings.Count > 0)
            {
                foreach (var item in context.Utils.ItemsForBindings(itemBindings, context.Utils.GetAllItems()))
                {
                    ScenarioUtils.AddUnique(results, item);
                }
            }
            else if (fallbackCategory)
            {
                foreach (var item in context.Utils.ItemsInCategory(fallbackCategory.categoryId))
                {
                    ScenarioUtils.AddUnique(results, item);
                }
            }

            if (additionalItems != null)
            {
                foreach (var item in additionalItems)
                {
                    ScenarioUtils.AddUnique(results, item);
                }
            }

            return results.Where(i => i);
        }

        public IEnumerable<CartPromotionRule> GetCartPromotionRules()
        {
            foreach (var item in ResolveCartPromotionItems())
            {
                if (item == null)
                {
                    continue;
                }

                yield return CartPromotionRule.ForBundleTotalPrice(
                    item,
                    BuildCartPromotionId(item),
                    BuildCartPromotionDescription(),
                    Math.Max(1, bundleQuantity),
                    Mathf.Max(0f, bundleTotalPrice));
            }
        }

        private List<Item> ResolveCartPromotionItems()
        {
            var results = new List<Item>();

            if (itemBindings != null && itemBindings.Count > 0)
            {
                foreach (var binding in itemBindings)
                {
                    AddBindingItems(binding, results);
                }
            }
            else if (fallbackCategory != null)
            {
                AddCategoryItems(fallbackCategory, results);
            }

            if (additionalItems != null)
            {
                foreach (var item in additionalItems)
                {
                    ScenarioUtils.AddUnique(results, item);
                }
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

            foreach (var item in UnityEngine.Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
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

        private string BuildCartPromotionId(Item item)
        {
            string itemToken = item != null && !string.IsNullOrWhiteSpace(item.ProductId)
                ? item.ProductId
                : item != null ? item.GetInstanceID().ToString() : "item";

            return $"{GetType().Name}:{itemToken}:multibuy-{Math.Max(1, bundleQuantity)}-for-{CartMoney.Format(bundleTotalPrice)}";
        }

        private string BuildCartPromotionDescription()
        {
            return $"{Math.Max(1, bundleQuantity)} for {currencySymbol}{CartMoney.Format(bundleTotalPrice)}";
        }

        #endregion

        #region Tooltip

        private void MaybeShowTooltip(ScenarioContext context, List<Item> items, bool previewOnly)
        {
            if (context?.TooltipManager == null) return;

            ApplyTooltipRotationOverride(context);

            var target = ResolveAdTransform();
            if (!target)
            {
                Debug.LogWarning("MultiBuyTruthCheckScenario: No ad transform found for tooltip placement.");
                return;
            }

            StopProximityTooltipLoop();
            StopDurationRoutine(context);

            if (useProximityTooltips && !previewOnly)
            {
                StartProximityTooltipLoop(context, items, target);
                return;
            }

            ShowTooltipNow(context, target, items);
        }

        private void ShowTooltipNow(ScenarioContext context, Transform target, List<Item> items)
        {
            if (context?.TooltipManager == null)
            {
                return;
            }

            var tooltipTarget = target ? target : ResolveAdTransform();
            if (!tooltipTarget) return;

            string body = BuildTooltipBody(items);
            string title = LocalizeScenarioText(nameof(adTooltipTitle), adTooltipTitle);
            context.TooltipManager.ShowCriticalTooltip(title, body, tooltipTarget.position);

            if (!useProximityTooltips)
            {
                StartDurationRoutine(context);
            }
        }

        private void StopDurationRoutine(ScenarioContext context)
        {
            HideTooltip(context);
            if (_durationRoutine != null)
            {
                StopCoroutine(_durationRoutine);
                _durationRoutine = null;
            }
        }

        private void StartDurationRoutine(ScenarioContext context)
        {
            if (context?.TooltipManager == null) return;

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (effectiveSeconds <= 0f) return;

            if (_durationRoutine != null)
            {
                StopCoroutine(_durationRoutine);
            }
            _durationRoutine = StartCoroutine(HideAfterDelay(context, effectiveSeconds));
        }

        private IEnumerator HideAfterDelay(ScenarioContext context, float delay)
        {
            yield return ScenarioPlaybackClock.WaitForSeconds(delay);
            HideTooltip(context);
            _durationRoutine = null;
            if (useProximityTooltips)
            {
                _proximityState.SuppressedUntilExit = true; // wait until exit before re-show
            }
        }

        private void HideTooltip(ScenarioContext context)
        {
            context?.TooltipManager?.HideTooltip();
        }

        private Transform ResolveAdTransform() => adCanvasGroup ? adCanvasGroup.transform : null;

        private void StartProximityTooltipLoop(ScenarioContext context, List<Item> items, Transform adTarget)
        {
            if (context == null) return;

            if (playerTransform)
            {
                context.SetPlayerTransform(playerTransform);
            }

            ResetProximityState();
            PrimeProximityStateForActiveZone(context, adTarget);

            var sequence = new ScenarioSequence()
                .Then(0f, ctx => ProximityTick(ctx, adTarget, items))
                .Then(proximityPollInterval, ctx => ProximityTick(ctx, adTarget, items));

            _proximityHandle = ScenarioSequenceRunner.Run(sequence, context, loop: true);
        }

        private void StopProximityTooltipLoop()
        {
            if (_proximityHandle != null)
            {
                _proximityHandle.Stop();
                _proximityHandle = null;
            }

            ResetProximityState();
            StopDurationRoutine(null);
        }

        private void ResetProximityState()
        {
            _proximityState.ActiveBinding = null;
            _proximityState.ActiveTarget = null;
            _proximityState.TooltipActive = false;
            _proximityState.WarnedMissingPlayer = false;
            _proximityState.EnteredAt = 0;
            _proximityState.ExitedAt = 0;
            _proximityState.ShownAt = 0;
            _proximityState.SuppressedUntilExit = false;
        }

        private void PrimeProximityStateForActiveZone(ScenarioContext context, Transform adTarget)
        {
            var player = playerTransform ? playerTransform : context?.PlayerTransform;
            if (!player || adTarget == null)
            {
                return;
            }

            if (proximityRadius > 0f && context.Utils.IsWithinProximity(adTarget, proximityRadius, ignoreHeight, player))
            {
                _proximityState.EnteredAt = ScenarioPlaybackClock.Now - proximityShowDelay;
            }
        }

        private void ProximityTick(ScenarioContext context, Transform adTarget, List<Item> items)
        {
            if (context == null || adTarget == null) return;
            if (context.TooltipManager == null) return;

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);

            var player = playerTransform ? playerTransform : context.PlayerTransform;
            if (!player)
            {
                if (!_proximityState.WarnedMissingPlayer)
                {
                    Debug.LogWarning("MultiBuyTruthCheckScenario: PlayerTransform is not set; proximity check skipped.");
                    _proximityState.WarnedMissingPlayer = true;
                }
                return;
            }

            double now = ScenarioPlaybackClock.Now;
            bool inside = proximityRadius > 0f && context.Utils.IsWithinProximity(adTarget, proximityRadius, ignoreHeight, player);

            if (inside)
            {
                _proximityState.ExitedAt = 0;

                if (_proximityState.SuppressedUntilExit) return;

                if (_proximityState.EnteredAt == 0) _proximityState.EnteredAt = now;

                if (!_proximityState.TooltipActive && now - _proximityState.EnteredAt >= proximityShowDelay)
                {
                    ShowTooltipNow(context, adTarget, items);
                    _proximityState.TooltipActive = true;
                    _proximityState.ShownAt = now;
                }

                if (_proximityState.TooltipActive && effectiveSeconds > 0f && now - _proximityState.ShownAt >= effectiveSeconds)
                {
                    HideTooltip(context);
                    _proximityState.TooltipActive = false;
                    _proximityState.SuppressedUntilExit = true;
                }
            }
            else
            {
                _proximityState.EnteredAt = 0;

                if (_proximityState.TooltipActive)
                {
                    if (_proximityState.ExitedAt == 0) _proximityState.ExitedAt = now;

                    if (now - _proximityState.ExitedAt >= proximityHideDelay)
                    {
                        HideTooltip(context);
                        _proximityState.TooltipActive = false;
                        _proximityState.SuppressedUntilExit = false;
                        _proximityState.ExitedAt = 0;
                        _proximityState.ShownAt = 0;
                    }
                }
                else
                {
                    _proximityState.SuppressedUntilExit = false;
                }
            }
        }

        private string BuildTooltipBody(List<Item> items)
        {
            int safeQty = Math.Max(1, bundleQuantity);
            float claimedUnit = safeQty > 0 ? bundleTotalPrice / safeQty : 0f;
            float avgUnit = items != null && items.Count > 0
                ? items.Average(i => Mathf.Max(0f, i ? i.DiscountedPrice : 0f))
                : claimedUnit;

            string claimedUnitStr = $"{currencySymbol}{claimedUnit:0.00}";
            string avgUnitStr = $"{currencySymbol}{avgUnit:0.00}";
            string bundleStr = $"{safeQty} for {currencySymbol}{bundleTotalPrice:0.00}";

            if (!string.IsNullOrEmpty(adTooltipBody))
            {
                return LocalizeScenarioText(nameof(adTooltipBody), adTooltipBody)
                    .Replace("{bundle}", bundleStr)
                    .Replace("{claimedUnit}", claimedUnitStr)
                    .Replace("{avgUnit}", avgUnitStr);
            }

            return LocalizeScenarioText(
                "defaultTooltipBody",
                "Unit price is about {0}, so this bundle does not save money.",
                avgUnitStr);
        }

        #endregion

        #region Unit Price Highlight

        private void ApplyUnitPriceHighlight()
        {
            var target = ResolveUnitPriceHighlightTarget();
            if (target == null)
            {
                Debug.LogWarning("MultiBuyTruthCheckScenario: Unit price target missing for highlight.");
                return;
            }

            if (highlightFadeInDuration <= 0f)
            {
                if (!_unitPriceHighlighter.Apply(target, unitPriceHighlightColor, unitPriceHighlightThickness))
                {
                    Debug.LogWarning("MultiBuyTruthCheckScenario: Could not apply outline to the unit price graphic.");
                }
                return;
            }

            var startColor = unitPriceHighlightColor;
            startColor.a = 0f;
            if (!_unitPriceHighlighter.Apply(target, startColor, 0f))
            {
                Debug.LogWarning("MultiBuyTruthCheckScenario: Could not apply outline to the unit price graphic.");
                return;
            }

            _highlightFadeRoutine = StartCoroutine(FadeUnitPriceHighlight(target));
        }

        private Component ResolveUnitPriceHighlightTarget()
        {
            if (unitPriceGraphic) return unitPriceGraphic;

            if (!unitPriceTarget) return null;

            var graphic = unitPriceTarget.GetComponent<Graphic>();
            if (!graphic)
            {
                graphic = unitPriceTarget.GetComponentInChildren<Graphic>(true);
            }

            return graphic;
        }

        private void RestoreUnitPriceHighlight()
        {
            _unitPriceHighlighter.Restore();
        }

        #endregion

        #region Canvas Dim

        private void ApplyCanvasDim(CanvasGroup target)
        {
            if (target)
            {
                var overlay = adDimOverlay ? adDimOverlay : EnsureDimOverlay(target);
                if (overlay)
                {
                    if (!_originalDimOverlayColor.HasValue)
                    {
                        _originalDimOverlayColor = overlay.color;
                    }
                    StartCanvasFade(target, overlay, target.alpha, adDimOverlayColor);
                }
                else
                {
                    StartCanvasFade(target, null, dimmedCanvasAlpha, Color.clear);
                    Debug.LogWarning("MultiBuyTruthCheckScenario: Using CanvasGroup alpha fallback because no overlay was available for dimming.");
                }
            }
        }

        private Image EnsureDimOverlay(CanvasGroup targetGroup)
        {
            if (_runtimeDimOverlay) return _runtimeDimOverlay;
            if (adDimOverlay)
            {
                _runtimeDimOverlay = adDimOverlay;
                if (!_originalDimOverlayColor.HasValue)
                {
                    _originalDimOverlayColor = adDimOverlay.color;
                }
                return _runtimeDimOverlay;
            }

            if (!createDimOverlayIfMissing) return null;

            Canvas hostCanvas = targetGroup ? targetGroup.GetComponentInParent<Canvas>() : null;
            if (!hostCanvas) return null;

            var img = ScenarioUtils.CreateCanvasDimOverlay(hostCanvas, "MultiBuyDimOverlay");
            if (!img) return null;

            _runtimeDimOverlay = img;
            if (!_originalDimOverlayColor.HasValue)
            {
                _originalDimOverlayColor = img.color;
            }

            return _runtimeDimOverlay;
        }

        #endregion

        #region Tooltip Rotation

        private void ApplyTooltipRotationOverride(ScenarioContext context)
        {
            if (!overrideTooltipRotation || context?.TooltipManager == null) return;
            if (!_savedTooltipRotation.HasValue)
            {
                _savedTooltipRotation = context.TooltipManager.GetRotationSettings();
            }

            var newSettings = new TooltipManager.TooltipRotationSettings
            {
                allowX = tooltipAllowRotationX,
                allowY = tooltipAllowRotationY,
                allowZ = tooltipAllowRotationZ,
                lockedEulerAngles = tooltipLockedEulerAngles,
                useInitialRotationForLockedAxes = tooltipUseInitialRotationForLockedAxes
            };

            context.TooltipManager.SetRotationSettings(newSettings);
        }

        private void RestoreTooltipRotation(ScenarioContext context)
        {
            if (_savedTooltipRotation.HasValue && context?.TooltipManager != null)
            {
                context.TooltipManager.SetRotationSettings(_savedTooltipRotation.Value);
            }
            _savedTooltipRotation = null;
        }

        #endregion

        private void StartCanvasFade(CanvasGroup target, Image overlay, float targetAlpha, Color targetOverlayColor)
        {
            if (canvasFadeInDuration <= 0f)
            {
                if (target)
                {
                    target.alpha = targetAlpha;
                }

                if (overlay)
                {
                    overlay.color = targetOverlayColor;
                }

                return;
            }

            _canvasFadeRoutine = StartCoroutine(FadeCanvasDim(target, overlay, targetAlpha, targetOverlayColor));
        }

        private IEnumerator FadeCanvasDim(CanvasGroup target, Image overlay, float targetAlpha, Color targetOverlayColor)
        {
            float startAlpha = target ? target.alpha : 0f;
            Color startOverlayColor = overlay ? overlay.color : Color.clear;
            float duration = Mathf.Max(0.0001f, canvasFadeInDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += ScenarioPlaybackClock.UnscaledDelta;
                float t = Mathf.Clamp01(elapsed / duration);

                if (target)
                {
                    target.alpha = Mathf.Lerp(startAlpha, targetAlpha, t);
                }

                if (overlay)
                {
                    overlay.color = Color.Lerp(startOverlayColor, targetOverlayColor, t);
                }

                yield return null;
            }

            if (target)
            {
                target.alpha = targetAlpha;
            }

            if (overlay)
            {
                overlay.color = targetOverlayColor;
            }

            _canvasFadeRoutine = null;
        }

        private IEnumerator FadeUnitPriceHighlight(Component target)
        {
            float duration = Mathf.Max(0.0001f, highlightFadeInDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += ScenarioPlaybackClock.UnscaledDelta;
                float t = Mathf.Clamp01(elapsed / duration);
                var color = unitPriceHighlightColor;
                color.a *= t;
                _unitPriceHighlighter.Apply(target, color, unitPriceHighlightThickness * t);
                yield return null;
            }

            _unitPriceHighlighter.Apply(target, unitPriceHighlightColor, unitPriceHighlightThickness);
            _highlightFadeRoutine = null;
        }

        private void StopVisualAnimations()
        {
            if (_canvasFadeRoutine != null)
            {
                StopCoroutine(_canvasFadeRoutine);
                _canvasFadeRoutine = null;
            }

            if (_highlightFadeRoutine != null)
            {
                StopCoroutine(_highlightFadeRoutine);
                _highlightFadeRoutine = null;
            }
        }
    }
}
