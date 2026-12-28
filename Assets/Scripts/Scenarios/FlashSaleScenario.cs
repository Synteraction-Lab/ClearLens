using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using DarkPattern.UI;
using Oculus.Interaction;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Flash sale behavior: dim everything except bound items/categories, and surface a tooltip when the user gets close.
    /// Supports multiple ScenarioStateBindings in one run (item or category bindings).
    /// </summary>
    public class FlashSaleScenario : StatefulScenarioBehaviour<FlashSaleScenario.FlashSaleState>
    {
        public enum FlashSaleState
        {
            TooltipsOnly,
            DimCanvasOnly,
            DimCanvasAndTooltips,
            PriceHistoryOnly,
            DimCanvasAndPriceHistory,
            PriceHistoryOnSelect,
            DimCanvasAndPriceHistoryOnSelect,
            Off
        }

        private enum CanvasDimMode
        {
            Alpha,
            DarkenOverlay
        }

        [Serializable]
        private class BindingTarget
        {
            [Tooltip("ScenarioStateBinding ID for the flash-sale target (item or category).")]
            public string bindingId = "";

            [Tooltip("Optional direct binding reference (preferred over id).")]
            public ScenarioStateBinding binding;

            [Tooltip("Optional direct item reference; will auto-create a binding on this object if missing.")]
            public Item item;

            [Tooltip("Optional direct category reference; will auto-create a binding on this object if missing.")]
            public ItemCategory category;

            [Tooltip("Optional override for proximity tooltip state name for this binding.")]
            public string proximityTooltipStateName = "";

            [Tooltip("Optional override for proximity radius for this binding (<= 0 uses global radius).")]
            public float proximityRadius = -1f;
        }

        private class ActiveBinding
        {
            public ScenarioStateBinding Binding;
            public string ProximityStateName;
            public float ProximityRadius;
        }

        [Header("Binding")]
        [Tooltip("Targets to include in this flash sale (items or categories).")]
        [SerializeField] private List<BindingTarget> targets = new List<BindingTarget>();

        [Tooltip("State name that shows tooltip content when player is nearby.")]
        [SerializeField] private string proximityTooltipStateName = "ProximityTooltip";

        [Header("Canvas Dim")]
        [Tooltip("Optional binding for the canvas to dim (preferred over id).")]
        [SerializeField] private ScenarioStateBinding canvasBinding;
        [Tooltip("Optional binding id for the canvas to dim.")]
        [SerializeField] private string canvasBindingId = "";
        [Tooltip("Optional direct Canvas. If no CanvasGroup is present, one can be added at runtime.")]
        [SerializeField] private Canvas canvas;
        [Tooltip("Optional direct CanvasGroup. If not provided, will search under the binding or the Canvas.")]
        [SerializeField] private CanvasGroup canvasGroup;
        [Tooltip("If true, will add a CanvasGroup to the canvas if none exists.")]
        [SerializeField] private bool addCanvasGroupIfMissing = true;
        [SerializeField] private CanvasDimMode canvasDimMode = CanvasDimMode.Alpha;
        [SerializeField, Range(0.05f, 1f)] private float dimmedCanvasAlpha = 0.4f;
        [SerializeField] private Color overlayDimColor = new Color(0f, 0f, 0f, 0.35f);
        [Tooltip("Optional existing overlay Image to reuse when dimming via overlay.")]
        [SerializeField] private Image overlayImage;
        [SerializeField, Range(0f, 2f)] private float canvasFadeInDuration = 0.2f;

        [Header("Blur Settings")]
        [Tooltip("Enable background blur for canvas.")]
        [SerializeField] private bool enableCanvasBlur = false;
        [Tooltip("Blur material for background blur effect.")]
        [SerializeField] private Material canvasBlurMaterial;
        [Tooltip("Blur intensity (0 = no blur, higher = more blur).")]
        [SerializeField, Range(0f, 10f)] private float canvasBlurIntensity = 3f;

        [Header("Player")]
        [Tooltip("Explicit player transform.")]
        [SerializeField] private Transform playerTransform;

        [Header("Tooltip Proximity")]
        [SerializeField, Range(0.5f, 6f)] private float proximityRadius = 2f;
        [SerializeField, Range(0.05f, 1f)] private float pollInterval = 0.25f;
        [SerializeField, Range(0f, 3f)] private float proximityShowDelay = 0.5f;
        [SerializeField, Range(0f, 3f)] private float proximityHideDelay = 0.25f;
        [SerializeField] private bool autoHideWhileInside = false;
        [SerializeField, Range(0.1f, 10f)] private float insideDisplayDuration = 3f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;
        [SerializeField] private bool ignoreHeight = true;
        [SerializeField] private string fallbackTooltipTitle = "Note";
        [SerializeField, TextArea(2, 4)] private string fallbackTooltipDescription = "Flash sales available every week, no rush!";

        [Header("Price History")]
        [SerializeField] private string priceHistoryTitle = "Price History";
        [SerializeField, TextArea(3, 6)] private string priceHistoryTemplate =
            "30 days ago: ${price_30} ({change_30})\n" +
            "60 days ago: ${price_60} ({change_60})\n" +
            "90 days ago: ${price_90} ({change_90})\n" +
            "Current: ${price_current} ({discount})";
        [SerializeField, Range(0.9f, 1.1f)] private float price30DaysMultiplier = 0.99f;
        [SerializeField, Range(0.9f, 1.1f)] private float price60DaysMultiplier = 1.01f;
        [SerializeField, Range(0.9f, 1.1f)] private float price90DaysMultiplier = 1.00f;

        private float? _originalCanvasAlpha;
        private Color? _originalOverlayColor;
        private Image _runtimeOverlay;
        private UICanvasBlur _canvasBlurComponent;
        private Coroutine _canvasFadeRoutine;

        private readonly List<SelectionHook> _selectionHooks = new List<SelectionHook>();
        private ScenarioContext _activeContext;
        private ScenarioSequenceRunner.SequenceHandle _proximityHandle;

        private class SelectionHook
        {
            public RayInteractable Interactable;
            public Action<PointerEvent> Handler;
        }

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            if (context == null)
            {
                Debug.LogWarning("FlashSaleScenario: missing ScenarioContext.");
                return;
            }

            DetachSelectionHandlers();
            StopProximityLoop();
            context.TooltipManager?.HideTooltip();

            bool wantsTooltips = state == FlashSaleState.TooltipsOnly || state == FlashSaleState.DimCanvasAndTooltips;
            bool wantsPriceHistoryProximity = state == FlashSaleState.PriceHistoryOnly || state == FlashSaleState.DimCanvasAndPriceHistory;
            bool wantsPriceHistoryOnSelect = state == FlashSaleState.PriceHistoryOnSelect || state == FlashSaleState.DimCanvasAndPriceHistoryOnSelect;
            bool wantsDimCanvas = state == FlashSaleState.DimCanvasOnly ||
                                  state == FlashSaleState.DimCanvasAndTooltips ||
                                  state == FlashSaleState.DimCanvasAndPriceHistory ||
                                  state == FlashSaleState.DimCanvasAndPriceHistoryOnSelect;

            var canvasGroupToDim = ResolveCanvasGroup();
            var overlayToDim = ResolveOverlay(canvasGroupToDim);
            var blurComponent = ResolveBlurComponent();
            RestoreCanvasDim(canvasGroupToDim, overlayToDim);

            // Apply blur if enabled
            if (blurComponent != null && enableCanvasBlur)
            {
                blurComponent.SetBlurEnabled(wantsDimCanvas, canvasBlurIntensity);
            }

            if (wantsDimCanvas && (canvasGroupToDim || overlayToDim))
            {
                ApplyCanvasDim(canvasGroupToDim, overlayToDim);
            }
            else if (wantsDimCanvas && !canvasGroupToDim && !overlayToDim)
            {
                Debug.LogWarning("FlashSaleScenario: DimCanvas requested but no CanvasGroup was found.");
            }

            if (!wantsTooltips && !wantsPriceHistoryProximity && !wantsPriceHistoryOnSelect) return;

            var activeBindings = ResolveBindings();
            if (activeBindings.Count == 0)
            {
                Debug.LogWarning("FlashSaleScenario: no valid bindings found.");
                return;
            }

            if (playerTransform)
            {
                context.SetPlayerTransform(playerTransform);
            }

            if (previewOnly) return;

            var allItems = context.Utils.GetAllItems();
            var proximityState = new ScenarioUtils.ProximityTooltipState();

            if (wantsTooltips)
            {
                ScenarioUtils.PrimeProximityTooltipStateForActiveZone(
                    context,
                    playerTransform,
                    activeBindings.Select(b => b.Binding),
                    allItems,
                    binding =>
                    {
                        var active = activeBindings.FirstOrDefault(ab => ab.Binding == binding);
                        return active != null ? active.ProximityRadius : proximityRadius;
                    },
                    proximityShowDelay,
                    ignoreHeight,
                    proximityState);

                var sequence = new ScenarioSequence()
                    .Then(0f, ctx => ProximityTick(ctx, activeBindings, proximityState, allItems))
                    .Then(pollInterval, ctx => ProximityTick(ctx, activeBindings, proximityState, allItems));
                _proximityHandle = ScenarioSequenceRunner.Run(sequence, context, loop: true);
            }
            else if (wantsPriceHistoryProximity)
            {
                ScenarioUtils.PrimeProximityTooltipStateForActiveZone(
                    context,
                    playerTransform,
                    activeBindings.Select(b => b.Binding),
                    allItems,
                    binding =>
                    {
                        var active = activeBindings.FirstOrDefault(ab => ab.Binding == binding);
                        return active != null ? active.ProximityRadius : proximityRadius;
                    },
                    proximityShowDelay,
                    ignoreHeight,
                    proximityState);

                var sequence = new ScenarioSequence()
                    .Then(0f, ctx => PriceHistoryProximityTick(ctx, activeBindings, proximityState, allItems))
                    .Then(pollInterval, ctx => PriceHistoryProximityTick(ctx, activeBindings, proximityState, allItems));
                _proximityHandle = ScenarioSequenceRunner.Run(sequence, context, loop: true);
            }
            else if (wantsPriceHistoryOnSelect)
            {
                AttachSelectionHandlers(context, activeBindings, allItems);
            }
        }

        private List<ActiveBinding> ResolveBindings()
        {
            ScenarioBindingRegistry.Refresh();

            var resolved = new List<ActiveBinding>();

            // New multi-target path
            if (targets != null && targets.Count > 0)
            {
                foreach (var target in targets)
                {
                    var binding = ResolveTargetBinding(target);
                    if (!binding)
                    {
                        Debug.LogWarning("FlashSaleScenario: binding target missing for flash sale entry.");
                        continue;
                    }

                    resolved.Add(new ActiveBinding
                    {
                        Binding = binding,
                        ProximityStateName = string.IsNullOrEmpty(target.proximityTooltipStateName) ? proximityTooltipStateName : target.proximityTooltipStateName,
                        ProximityRadius = target.proximityRadius > 0f ? target.proximityRadius : proximityRadius
                    });
                }
            }

            return resolved;
        }

        private ScenarioStateBinding ResolveTargetBinding(BindingTarget target)
        {
            if (target == null) return null;

            if (target.binding) return target.binding;

            if (target.item)
            {
                return ScenarioBindingRegistry.GetOrCreateBinding(target.item.gameObject, createIfMissing: true);
            }

            if (target.category)
            {
                return ScenarioBindingRegistry.GetOrCreateBinding(target.category.gameObject, createIfMissing: true);
            }

            if (!string.IsNullOrEmpty(target.bindingId))
            {
                return ScenarioBindingRegistry.Get(target.bindingId);
            }

            return null;
        }

        private void ProximityTick(ScenarioContext context, List<ActiveBinding> bindings, ScenarioUtils.ProximityTooltipState state, IEnumerable<Item> allItems)
        {
            if (context == null || bindings == null || bindings.Count == 0) return;

            float localSeconds = autoHideWhileInside ? insideDisplayDuration : 0f;
            float effectiveSeconds = context?.TooltipManager != null
                ? context.TooltipManager.ResolveScenarioAutoHideSeconds(localSeconds, disableTooltipAutoHide)
                : Mathf.Max(0f, localSeconds);

            ScenarioUtils.ProximityTooltipTick(
                context,
                playerTransform,
                bindings.Select(b => b.Binding),
                allItems,
                binding =>
                {
                    var active = bindings.FirstOrDefault(ab => ab.Binding == binding);
                    return active != null ? active.ProximityRadius : proximityRadius;
                },
                binding =>
                {
                    var active = bindings.FirstOrDefault(ab => ab.Binding == binding);
                    return active != null ? active.ProximityStateName : proximityTooltipStateName;
                },
                proximityShowDelay,
                proximityHideDelay,
                effectiveSeconds > 0f,
                effectiveSeconds,
                ignoreHeight,
                target => ShowFallbackTooltip(context, target),
                () => HideTooltip(context),
                state);
        }

        private void PriceHistoryProximityTick(ScenarioContext context, List<ActiveBinding> bindings, ScenarioUtils.ProximityTooltipState state, IEnumerable<Item> allItems)
        {
            if (context == null || bindings == null || bindings.Count == 0) return;

            float localSeconds = autoHideWhileInside ? insideDisplayDuration : 0f;
            float effectiveSeconds = context?.TooltipManager != null
                ? context.TooltipManager.ResolveScenarioAutoHideSeconds(localSeconds, disableTooltipAutoHide)
                : Mathf.Max(0f, localSeconds);

            ScenarioUtils.ProximityTooltipTick(
                context,
                playerTransform,
                bindings.Select(b => b.Binding),
                allItems,
                binding =>
                {
                    var active = bindings.FirstOrDefault(ab => ab.Binding == binding);
                    return active != null ? active.ProximityRadius : proximityRadius;
                },
                binding => string.Empty,
                proximityShowDelay,
                proximityHideDelay,
                effectiveSeconds > 0f,
                effectiveSeconds,
                ignoreHeight,
                target => ShowPriceHistoryTooltip(context, target),
                () => HideTooltip(context),
                state);
        }

        private void ShowFallbackTooltip(ScenarioContext context, Transform target)
        {
            if (!context?.TooltipManager || !target) return;

            string title = string.IsNullOrEmpty(fallbackTooltipTitle)
                ? target.name
                : LocalizeScenarioText(nameof(fallbackTooltipTitle), fallbackTooltipTitle);
            string description = LocalizeScenarioText(nameof(fallbackTooltipDescription), fallbackTooltipDescription);
            context.TooltipManager.ShowCriticalTooltip(title, description, target.position);
        }

        private void HideTooltip(ScenarioContext context)
        {
            context?.TooltipManager?.HideTooltipDelayed();
        }

        private void ShowPriceHistoryTooltip(ScenarioContext context, Transform target)
        {
            if (!context?.TooltipManager || !target) return;

            var item = target.GetComponent<Item>();
            string description = BuildPriceHistoryDescription(item);
            string title = string.IsNullOrEmpty(priceHistoryTitle)
                ? LocalizeScenarioText(nameof(priceHistoryTitle), "Price History")
                : LocalizeScenarioText(nameof(priceHistoryTitle), priceHistoryTitle);
            context.TooltipManager.ShowCriticalTooltip(title, description, target.position);
        }

        private string BuildPriceHistoryDescription(Item item)
        {
            float basePrice = item != null ? item.OriginalPrice : 50f;
            float currentDiscount = item != null ? item.Discount : 0.05f;

            float price30 = basePrice * price30DaysMultiplier;
            float price60 = basePrice * price60DaysMultiplier;
            float price90 = basePrice * price90DaysMultiplier;
            float priceCurrent = basePrice * (1f - currentDiscount);

            float change30 = (price30DaysMultiplier - 1f) * 100f;
            float change60 = (price60DaysMultiplier - 1f) * 100f;
            float change90 = (price90DaysMultiplier - 1f) * 100f;

            string localizedTemplate = LocalizeScenarioText(nameof(priceHistoryTemplate), priceHistoryTemplate);
            string discountText = LocalizeScenarioText("discountText", "{0:F0}% off", currentDiscount * 100f);

            return localizedTemplate
                .Replace("{price_30}", price30.ToString("F2"))
                .Replace("{price_60}", price60.ToString("F2"))
                .Replace("{price_90}", price90.ToString("F2"))
                .Replace("{price_current}", priceCurrent.ToString("F2"))
                .Replace("{change_30}", FormatChange(change30))
                .Replace("{change_60}", FormatChange(change60))
                .Replace("{change_90}", FormatChange(change90))
                .Replace("{discount}", discountText);
        }

        private string FormatChange(float percentChange)
        {
            if (Mathf.Abs(percentChange) < 0.5f) return "0%";
            return percentChange > 0 ? $"+{percentChange:F0}%" : $"{percentChange:F0}%";
        }

        private CanvasGroup ResolveCanvasGroup()
        {
            if (canvasGroup) return canvasGroup;

            var binding = ScenarioUtils.ResolveBinding(canvasBinding, canvasBindingId);
            if (binding)
            {
                canvasGroup = binding.GetComponentInChildren<CanvasGroup>(true);
                if (!canvas) canvas = binding.GetComponentInChildren<Canvas>(true);
            }

            // Direct canvas path
            if (!canvasGroup && canvas)
            {
                canvasGroup = canvas.GetComponent<CanvasGroup>();
                if (!canvasGroup)
                {
                    canvasGroup = canvas.GetComponentInChildren<CanvasGroup>(true);
                }
            }

            // Add one if still missing and allowed
            if (!canvasGroup && addCanvasGroupIfMissing)
            {
                var host = canvas ? canvas.gameObject : binding ? binding.gameObject : null;
                if (host)
                {
                    canvasGroup = host.AddComponent<CanvasGroup>();
                    Debug.LogWarning("FlashSaleScenario: Added CanvasGroup at runtime for dimming; consider adding one in the scene.");
                }
            }

            return canvasGroup;
        }

        private Image ResolveOverlay(CanvasGroup group)
        {
            if (overlayImage) return overlayImage;

            if (!overlayImage && canvas)
            {
                var img = ScenarioUtils.CreateCanvasDimOverlay(canvas, "FlashSaleDimOverlay");
                if (img)
                {
                    overlayImage = img;
                    _runtimeOverlay = img;
                }
            }

            return overlayImage;
        }

        private UICanvasBlur ResolveBlurComponent()
        {
            if (!enableCanvasBlur) return null;
            if (_canvasBlurComponent != null) return _canvasBlurComponent;

            if (canvas != null)
            {
                _canvasBlurComponent = canvas.GetComponent<UICanvasBlur>();
                if (_canvasBlurComponent == null)
                {
                    _canvasBlurComponent = canvas.gameObject.AddComponent<UICanvasBlur>();
                }
                return _canvasBlurComponent;
            }

            return null;
        }

        private void RestoreCanvasDim(CanvasGroup target, Image overlay)
        {
            StopCanvasFade();

            if (target)
            {
                if (!_originalCanvasAlpha.HasValue)
                {
                    _originalCanvasAlpha = target.alpha;
                }
                target.alpha = _originalCanvasAlpha.Value;
            }

            if (overlay)
            {
                if (!_originalOverlayColor.HasValue)
                {
                    _originalOverlayColor = overlay.color;
                }
                overlay.color = _originalOverlayColor.Value;
            }

            // If we created an overlay at runtime, ensure it is transparent after restore
            if (_runtimeOverlay && !_originalOverlayColor.HasValue)
            {
                _runtimeOverlay.color = Color.clear;
            }

            // Clean up blur if enabled
            if (_canvasBlurComponent != null)
            {
                _canvasBlurComponent.SetBlurEnabled(false);
            }
        }

        private void ApplyCanvasDim(CanvasGroup target, Image overlay)
        {
            float targetAlpha = target ? target.alpha : 0f;
            Color targetOverlayColor = overlay ? overlay.color : Color.clear;

            switch (canvasDimMode)
            {
                case CanvasDimMode.Alpha:
                    if (target)
                    {
                        targetAlpha = dimmedCanvasAlpha;
                    }
                    break;
                case CanvasDimMode.DarkenOverlay:
                    if (overlay)
                    {
                        targetOverlayColor = overlayDimColor;
                    }
                    else if (target)
                    {
                        // Fallback to alpha if overlay missing
                        targetAlpha = dimmedCanvasAlpha;
                        Debug.LogWarning("FlashSaleScenario: DarkenOverlay requested but no overlay found; fell back to alpha dim.");
                    }
                    break;
            }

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

        private void StopCanvasFade()
        {
            if (_canvasFadeRoutine == null)
            {
                return;
            }

            StopCoroutine(_canvasFadeRoutine);
            _canvasFadeRoutine = null;
        }

        private void AttachSelectionHandlers(ScenarioContext context, List<ActiveBinding> bindings, IEnumerable<Item> allItems)
        {
            DetachSelectionHandlers();
            _activeContext = context;

            var targetItems = context.Utils.ItemsForBindings(bindings.Select(b => b.Binding), allItems);

            foreach (var item in targetItems)
            {
                if (!item) continue;
                var interactable = item.GetComponent<RayInteractable>();
                if (!interactable) continue;

                Action<PointerEvent> handler = evt => HandleSelectionEvent(evt, item);
                interactable.WhenPointerEventRaised += handler;
                _selectionHooks.Add(new SelectionHook { Interactable = interactable, Handler = handler });
            }
        }

        private void HandleSelectionEvent(PointerEvent evt, Item item)
        {
            if (_activeContext == null || item == null) return;

            if (evt.Type == PointerEventType.Select)
            {
                ShowPriceHistoryTooltip(_activeContext, item.transform);
            }
        }

        private void DetachSelectionHandlers()
        {
            foreach (var hook in _selectionHooks)
            {
                if (hook.Interactable != null && hook.Handler != null)
                {
                    hook.Interactable.WhenPointerEventRaised -= hook.Handler;
                }
            }
            _selectionHooks.Clear();
            _activeContext = null;
        }

        private void StopProximityLoop()
        {
            if (_proximityHandle != null)
            {
                _proximityHandle.Stop();
                _proximityHandle = null;
            }
        }

        private void OnDestroy()
        {
            StopCanvasFade();
            StopProximityLoop();
            DetachSelectionHandlers();
        }
    }
}
