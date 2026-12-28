using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Counters in-aisle nagging audio by surfacing factual info (online rating + calorie warning)
    /// near the triggered shelf/device. Supports always-on or proximity-gated display.
    /// </summary>
    public class NaggingInterventionScenario : StatefulScenarioBehaviour<NaggingInterventionScenario.NaggingState>
    {
        public enum NaggingState
        {
            Off,
            ShowRating,
            ShowCalories,
            ShowRatingAndCalories,
            ProximityRating,
            ProximityCalories,
            ProximityRatingAndCalories,
            // Legacy no-op kept to preserve serialized enum compatibility.
            PlayAudioOnly
        }

        [Header("Targets")]
        [Tooltip("Bindings for the shelf/device or items the audio nag refers to.")]
        [SerializeField] private List<ScenarioStateBinding> targetBindings = new List<ScenarioStateBinding>();
        [Tooltip("Binding ids to resolve if direct references are not set.")]
        [SerializeField] private List<string> targetBindingIds = new List<string>();
        [Tooltip("Optional fallback category for the targeted snack items.")]
        [SerializeField] private ItemCategory fallbackCategory;
        [Tooltip("Optional explicit items to include alongside bindings.")]
        [SerializeField] private List<Item> additionalItems = new List<Item>();

        [Header("Tooltip Copy")]
        [SerializeField] private string ratingTitle = "Online rating";
        [SerializeField, TextArea(2, 4)] private string ratingBody = "Online product rating: 2.1 / 5.0 (low)";
        [SerializeField] private string caloriesTitle = "Nutrition check";
        [SerializeField, TextArea(2, 4)] private string caloriesBody = "This has too many calories!";
        [Tooltip("Local auto-hide duration in seconds (used only when TooltipManager's global override is disabled).")]
        [SerializeField, Range(0f, 60f)] private float tooltipDurationSeconds = 0f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;

        [Header("Highlighting")]
        [Tooltip("Highlight targeted items when the scenario runs.")]
        [SerializeField] private bool highlightItems = true;
        [SerializeField] private ItemManager.ItemVisualState highlightState = ItemManager.ItemVisualState.Highlight;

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

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            StopProximityLoop();
            StopDurationRoutine();
            context?.TooltipManager?.HideTooltip();

            if (context == null)
            {
                Debug.LogWarning("NaggingInterventionScenario: missing ScenarioContext.");
                return;
            }

            var bindings = ResolveBindings();
            var items = ResolveItems(context, bindings);

            _resolvedItems.Clear();
            _resolvedItems.AddRange(items);

            if (state == NaggingState.Off)
            {
                return;
            }

            if (state == NaggingState.PlayAudioOnly)
            {
                return;
            }

            if (highlightItems && items.Count > 0 && context.ItemManager != null)
            {
                context.Utils.ApplyVisualPreset(items, highlightState);
            }

            bool includeRating = state == NaggingState.ShowRating ||
                                 state == NaggingState.ShowRatingAndCalories ||
                                 state == NaggingState.ProximityRating ||
                                 state == NaggingState.ProximityRatingAndCalories;

            bool includeCalories = state == NaggingState.ShowCalories ||
                                   state == NaggingState.ShowRatingAndCalories ||
                                   state == NaggingState.ProximityCalories ||
                                   state == NaggingState.ProximityRatingAndCalories;

            switch (state)
            {
                case NaggingState.ShowRating:
                case NaggingState.ShowCalories:
                case NaggingState.ShowRatingAndCalories:
                    ShowTooltip(context, ResolveAnchor(bindings, items), includeRating, includeCalories, startDurationTimer: true);
                    return;

                case NaggingState.ProximityRating:
                case NaggingState.ProximityCalories:
                case NaggingState.ProximityRatingAndCalories:
                    if (previewOnly)
                    {
                        ShowTooltip(context, ResolveAnchor(bindings, items), includeRating, includeCalories, startDurationTimer: false);
                        return;
                    }

                    if (playerTransform) context.SetPlayerTransform(playerTransform);
                    StartProximityLoop(context, bindings, includeRating, includeCalories);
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

        private void ShowTooltip(ScenarioContext context, Transform anchor, bool includeRating, bool includeCalories, bool startDurationTimer)
        {
            if (context?.TooltipManager == null || anchor == null) return;

            string title = BuildTitle(includeRating, includeCalories);
            string body = BuildBody(includeRating, includeCalories);

            context.TooltipManager.ShowCriticalTooltip(title, body, anchor.position);

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (startDurationTimer && effectiveSeconds > 0f)
            {
                StopDurationRoutine();
                _durationRoutine = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
            }
        }

        private string BuildTitle(bool includeRating, bool includeCalories)
        {
            if (includeRating && includeCalories)
            {
                return LocalizeScenarioText(nameof(ratingTitle), ratingTitle);
            }

            if (includeRating) return LocalizeScenarioText(nameof(ratingTitle), ratingTitle);
            if (includeCalories) return LocalizeScenarioText(nameof(caloriesTitle), caloriesTitle);
            return LocalizeScenarioText(nameof(ratingTitle), ratingTitle);
        }

        private string BuildBody(bool includeRating, bool includeCalories)
        {
            var parts = new List<string>();
            if (includeRating) parts.Add(LocalizeScenarioText(nameof(ratingBody), ratingBody));
            if (includeCalories) parts.Add(LocalizeScenarioText(nameof(caloriesBody), caloriesBody));
            return string.Join("\n", parts.Where(p => !string.IsNullOrEmpty(p)));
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

        private void StartProximityLoop(ScenarioContext context, List<ScenarioStateBinding> bindings, bool includeRating, bool includeCalories)
        {
            if (context == null) return;

            ScenarioUtils.ResetProximityTooltipState(_proximityState);

            var proximityBindings = ResolveProximityBindings(bindings);
            if (proximityBindings.Count == 0)
            {
                Debug.LogWarning("NaggingInterventionScenario: Proximity requested but no bindings or item/category targets were found.");
                return;
            }

            var allItems = context.Utils.GetAllItems();
            ScenarioUtils.PrimeProximityTooltipStateForActiveZone(
                context,
                playerTransform,
                proximityBindings,
                allItems,
                _ => proximityRadius,
                proximityShowDelay,
                ignoreHeight,
                _proximityState);

            var sequence = new ScenarioSequence()
                .Then(0f, ctx => ProximityTick(ctx, proximityBindings, allItems, includeRating, includeCalories))
                .Then(proximityPollInterval, ctx => ProximityTick(ctx, proximityBindings, allItems, includeRating, includeCalories));

            _proximityHandle = ScenarioSequenceRunner.Run(sequence, context, loop: true);
        }

        private List<ScenarioStateBinding> ResolveProximityBindings(List<ScenarioStateBinding> resolvedBindings)
        {
            var list = new List<ScenarioStateBinding>();

            if (resolvedBindings != null)
            {
                foreach (var binding in resolvedBindings)
                {
                    if (binding && !list.Contains(binding)) list.Add(binding);
                }
            }

            if (fallbackCategory)
            {
                var categoryBinding = ScenarioBindingRegistry.GetOrCreateBinding(fallbackCategory.gameObject, createIfMissing: true);
                if (categoryBinding && !list.Contains(categoryBinding)) list.Add(categoryBinding);
            }

            if (additionalItems != null)
            {
                foreach (var item in additionalItems)
                {
                    if (!item) continue;
                    var itemBinding = ScenarioBindingRegistry.GetOrCreateBinding(item.gameObject, createIfMissing: true);
                    if (itemBinding && !list.Contains(itemBinding)) list.Add(itemBinding);
                }
            }

            return list;
        }

        private void ProximityTick(ScenarioContext context, List<ScenarioStateBinding> bindings, IEnumerable<Item> allItems, bool includeRating, bool includeCalories)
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
                target => ShowTooltip(context, target, includeRating, includeCalories, startDurationTimer: false),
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
