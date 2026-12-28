using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using DarkPattern.Outlines;

namespace DarkPattern.Scenarios
{
    using EPOOutline; // used instead of DarkPattern.Outlines when installed, see OutlinedBehaviour

    /// <summary>
    /// Surfaces honest discount information for a category by visually ranking items by their actual discount.
    /// States:
    /// - Off: restore visuals
    /// - HighlightTrueDeals / HighlightTrueDealsWithTooltip: emphasize items that meet/exceed the claimed discount and optionally dim the rest
    /// - RankByDiscount / RankByDiscountWithTooltip: outline all items with intensity/color based on discount; optionally dim weak deals
    /// </summary>
    public class DiscountTransparencyScenario : StatefulScenarioBehaviour<DiscountTransparencyScenario.TransparencyState>
    {
        public enum TransparencyState
        {
            Off,
            HighlightTrueDeals,
            HighlightTrueDealsWithTooltip,
            RankByDiscount,
            RankByDiscountWithTooltip
        }

        private class OutlineCache
        {
            public bool Enabled;
            public Color Color;
            public float Dilate;
            public float Blur;
        }

        [Header("Target")]
        [Tooltip("ScenarioStateBinding for the category to audit (preferred over id).")]
        [SerializeField] private ScenarioStateBinding categoryBinding;
        [Tooltip("Binding id for the category to audit.")]
        [SerializeField] private string categoryBindingId = "";
        [Tooltip("Direct category reference (optional).")]
        [SerializeField] private ItemCategory category;
        [Tooltip("Optional explicit items to include alongside the category.")]
        [SerializeField] private List<Item> additionalItems = new List<Item>();

        [Header("Claim Settings")]
        [Tooltip("Claimed discount (0.9 = 90% off).")]
        [SerializeField, Range(0f, 1f)] private float claimedDiscount = 0.9f;
        [SerializeField] private string tooltipTitle = "Discount check";
        [SerializeField, TextArea(2, 4)] private string tooltipSummaryFormat = "{0} of {1} items meet the advertised {2:P0} off. Best deal: {3:P0}, weakest: {4:P0}.";
        [Header("Tooltip Timing")]
        [Tooltip("Local auto-hide duration in seconds (used only when TooltipManager's global override is disabled).")]
        [SerializeField, Range(0f, 60f)] private float tooltipDurationSeconds = 0f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;
        [Tooltip("When enabled (and using a WithTooltip state), the summary shows via proximity tooltips instead of always-on.")]
        [SerializeField] private bool useProximityTooltips = true;
        [SerializeField, Range(0.5f, 6f)] private float proximityRadius = 2f;
        [SerializeField, Range(0f, 3f)] private float proximityShowDelay = 0.4f;
        [SerializeField, Range(0f, 3f)] private float proximityHideDelay = 0.3f;
        [SerializeField, Range(0.05f, 1f)] private float proximityPollInterval = 0.25f;
        [SerializeField] private bool ignoreHeight = true;
        [SerializeField] private Transform playerTransform;

        [Header("Ranking Visuals")]
        [Tooltip("Gradient used to color outlines from weakest (0) to strongest (1) discount.")]
        [SerializeField] private Gradient outlineGradient;
        [SerializeField, Range(0f, 1f)] private float minDilate = 0.2f;
        [SerializeField, Range(0f, 1f)] private float maxDilate = 1f;
        [SerializeField, Range(0f, 1f)] private float minBlur = 0.1f;
        [SerializeField, Range(0f, 1f)] private float maxBlur = 1f;

        private readonly Dictionary<Outlinable, OutlineCache> _outlineCache = new Dictionary<Outlinable, OutlineCache>();
        private readonly ScenarioUtils.ProximityTooltipState _proximityTooltipState = new ScenarioUtils.ProximityTooltipState();
        private ScenarioSequenceRunner.SequenceHandle _proximityHandle;
        private List<Item> _lastRunItems = new List<Item>();
        private Coroutine _tooltipTimer;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            if (context == null)
            {
                Debug.LogWarning("DiscountTransparencyScenario: missing ScenarioContext.");
                return;
            }

            StopProximityLoop();
            HideTooltip(context);
            RestoreVisuals(context);
            _lastRunItems.Clear();

            var items = ResolveItems(context).ToList();
            if (items.Count == 0)
            {
                Debug.LogWarning("DiscountTransparencyScenario: no items found for the configured category/binding.");
                return;
            }
            _lastRunItems.AddRange(items);

            switch (state)
            {
                case TransparencyState.Off:
                    return;
                case TransparencyState.HighlightTrueDeals:
                case TransparencyState.HighlightTrueDealsWithTooltip:
                    ApplyHighlightTrueDeals(context, items);
                    break;
                case TransparencyState.RankByDiscount:
                case TransparencyState.RankByDiscountWithTooltip:
                    ApplyRankByDiscount(context, items);
                    break;
            }

            bool wantsTooltip = state == TransparencyState.HighlightTrueDealsWithTooltip ||
                                state == TransparencyState.RankByDiscountWithTooltip;
            if (wantsTooltip && context.TooltipManager != null)
            {
                if (useProximityTooltips && !previewOnly)
                {
                    StartProximityLoop(context, items);
                }
                else if (!previewOnly)
                {
                    ShowSummaryTooltip(context, items, null);
                }
            }
        }

        private IEnumerable<Item> ResolveItems(ScenarioContext context)
        {
            var items = new List<Item>();
            var binding = ScenarioUtils.ResolveBinding(categoryBinding, categoryBindingId);
            var targetCategory = category;

            if (binding)
            {
                var boundItem = binding.GetComponent<Item>();
                if (boundItem) ScenarioUtils.AddUnique(items, boundItem);

                var boundCategory = binding.GetComponent<ItemCategory>();
                if (boundCategory) targetCategory = boundCategory;
            }

            if (targetCategory && context?.Utils != null)
            {
                foreach (var item in context.Utils.ItemsInCategory(targetCategory.categoryId))
                {
                    ScenarioUtils.AddUnique(items, item);
                }
            }

            if (binding && context?.Utils != null)
            {
                foreach (var item in context.Utils.ItemsForBinding(binding, context.Utils.GetAllItems()))
                {
                    ScenarioUtils.AddUnique(items, item);
                }
            }

            if (additionalItems != null)
            {
                foreach (var item in additionalItems)
                {
                    ScenarioUtils.AddUnique(items, item);
                }
            }

            return items.Where(i => i);
        }

        private void ApplyHighlightTrueDeals(ScenarioContext context, List<Item> items)
        {
            if (context?.ItemManager == null) return;

            foreach (var item in items)
            {
                if (!item) continue;

                bool meetsClaim = item.Discount >= claimedDiscount;
                if (meetsClaim)
                {
                    ApplyOutline(item, 1f);
                }
            }
        }

        private void ApplyRankByDiscount(ScenarioContext context, List<Item> items)
        {
            if (context == null) return;

            float min = items.Min(i => Mathf.Max(0f, i ? i.Discount : 0f));
            float max = items.Max(i => Mathf.Max(0f, i ? i.Discount : 0f));
            float range = Mathf.Max(0.0001f, max - min);

            foreach (var item in items)
            {
                if (!item) continue;

                float discount = Mathf.Max(0f, item.Discount);
                float t = Mathf.Clamp01((discount - min) / range);
                ApplyOutline(item, t);

                // Only highlight strong deals; leave others at their existing material state to avoid dimming.
                if (discount >= claimedDiscount)
                {
                    TrackOutline(item);
                }
            }
        }

        private void ShowSummaryTooltip(ScenarioContext context, List<Item> items)
        {
            ShowSummaryTooltip(context, items, null);
        }

        private void ShowSummaryTooltip(ScenarioContext context, List<Item> items, Transform target)
        {
            if (context?.TooltipManager == null || items == null || items.Count == 0) return;

            int total = items.Count(i => i);
            int meetsClaim = items.Count(i => i && i.Discount >= claimedDiscount);
            float best = items.Max(i => i ? i.Discount : 0f);
            float weakest = items.Min(i => i ? i.Discount : 0f);

            string localizedSummaryFormat = LocalizeScenarioText(nameof(tooltipSummaryFormat), tooltipSummaryFormat);
            string body = string.Format(localizedSummaryFormat, meetsClaim, total, claimedDiscount, best, weakest);
            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);
            Vector3 pos = target ? target.position : ResolveTooltipPosition(items);
            context.TooltipManager.ShowCriticalTooltip(title, body, pos);

            StopTooltipTimer();
            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (effectiveSeconds > 0f)
            {
                _tooltipTimer = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
            }
        }

        private IEnumerator HideTooltipAfterDelay(ScenarioContext context, float seconds)
        {
            yield return ScenarioPlaybackClock.WaitForSeconds(seconds);
            context?.TooltipManager?.HideTooltip();
            _tooltipTimer = null;
        }

        #region Proximity Tooltip Support

        private void StartProximityLoop(ScenarioContext context, List<Item> items)
        {
            if (context == null) return;

            if (playerTransform) context.SetPlayerTransform(playerTransform);

            ScenarioUtils.ResetProximityTooltipState(_proximityTooltipState);

            var bindings = ResolveProximityBindings(items);
            if (bindings.Count == 0)
            {
                Debug.LogWarning("DiscountTransparencyScenario: Proximity tooltips enabled but no bindings were found.");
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
                _proximityTooltipState);

            var seq = new ScenarioSequence()
                .Then(0f, ctx => ProximityTick(ctx, bindings, allItems))
                .Then(proximityPollInterval, ctx => ProximityTick(ctx, bindings, allItems));

            _proximityHandle = ScenarioSequenceRunner.Run(seq, context, loop: true);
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
                binding => proximityRadius,
                binding => string.Empty,
                proximityShowDelay,
                proximityHideDelay,
                limitDisplayDuration: effectiveSeconds > 0f,
                displayDurationSeconds: effectiveSeconds,
                ignoreHeight,
                target => ShowSummaryTooltip(context, _lastRunItems, target),
                () => HideTooltip(context),
                _proximityTooltipState);
        }

        private void HideTooltip(ScenarioContext context)
        {
            StopTooltipTimer();
            context?.TooltipManager?.HideTooltip();
        }

        private void StopProximityLoop()
        {
            if (_proximityHandle != null)
            {
                _proximityHandle.Stop();
                _proximityHandle = null;
            }
        }

        private List<ScenarioStateBinding> ResolveProximityBindings(List<Item> items)
        {
            var list = new List<ScenarioStateBinding>();

            var binding = ScenarioUtils.ResolveBinding(categoryBinding, categoryBindingId);
            if (binding) list.Add(binding);

            if (!binding && category)
            {
                var created = ScenarioBindingRegistry.GetOrCreateBinding(category.gameObject, createIfMissing: true);
                if (created) list.Add(created);
            }

            if (additionalItems != null)
            {
                foreach (var item in additionalItems)
                {
                    if (!item) continue;
                    var b = ScenarioBindingRegistry.GetOrCreateBinding(item.gameObject, createIfMissing: true);
                    if (b && !list.Contains(b)) list.Add(b);
                }
            }

            return list.Where(b => b).Distinct().ToList();
        }

        #endregion

        private Vector3 ResolveTooltipPosition(List<Item> items)
        {
            foreach (var item in items)
            {
                if (item) return item.transform.position;
            }

            return Vector3.zero;
        }

        private void ApplyOutline(Item item, float strength)
        {
            if (!item) return;
            var outlinable = item.Outlinable ? item.Outlinable : item.GetComponent<Outlinable>();
            if (!outlinable) return;

            CacheOutline(outlinable);

            Gradient gradient = GetGradient();
            var props = outlinable.OutlineParameters;
            props.Enabled = true;
            props.Color = gradient.Evaluate(strength);
            props.DilateShift = Mathf.Lerp(minDilate, maxDilate, strength);
            props.BlurShift = Mathf.Lerp(minBlur, maxBlur, strength);
            outlinable.enabled = true;
        }

        private void CacheOutline(Outlinable outlinable)
        {
            if (!outlinable || _outlineCache.ContainsKey(outlinable)) return;
            var props = outlinable.OutlineParameters;
            _outlineCache[outlinable] = new OutlineCache
            {
                Enabled = outlinable.enabled,
                Color = props.Color,
                Dilate = props.DilateShift,
                Blur = props.BlurShift
            };
        }

        private void TrackOutline(Item item)
        {
            if (!item || !item.Outlinable) return;
            item.Outlinable.enabled = true;
            item.Outlinable.OutlineParameters.Enabled = true;
        }

        private void RestoreVisuals(ScenarioContext context)
        {
            StopTooltipTimer();
            StopProximityLoop();

            foreach (var kvp in _outlineCache)
            {
                var outline = kvp.Key;
                if (!outline) continue;

                var props = outline.OutlineParameters;
                props.Color = kvp.Value.Color;
                props.DilateShift = kvp.Value.Dilate;
                props.BlurShift = kvp.Value.Blur;
                outline.enabled = kvp.Value.Enabled;
            }
            _outlineCache.Clear();

            ScenarioUtils.ResetProximityTooltipState(_proximityTooltipState);
        }

        private void StopTooltipTimer()
        {
            if (_tooltipTimer != null)
            {
                StopCoroutine(_tooltipTimer);
                _tooltipTimer = null;
            }
        }

        private Gradient GetGradient()
        {
            if (outlineGradient != null) return outlineGradient;

            outlineGradient = new Gradient
            {
                colorKeys = new[]
                {
                    new GradientColorKey(new Color(0.85f, 0.2f, 0.2f), 0f),
                    new GradientColorKey(Color.yellow, 0.5f),
                    new GradientColorKey(new Color(0.2f, 0.9f, 0.3f), 1f)
                },
                alphaKeys = new[]
                {
                    new GradientAlphaKey(1f, 0f),
                    new GradientAlphaKey(1f, 1f)
                }
            };

            return outlineGradient;
        }
    }
}
