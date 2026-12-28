using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Counters misleading “favorite” tags (e.g., “Dave's Favorite!”) by surfacing a corrective tooltip
    /// and optionally highlighting the tagged items. Supports always-on or proximity-gated messaging.
    /// </summary>
    public class SocialProofCorrectionScenario : StatefulScenarioBehaviour<SocialProofCorrectionScenario.SocialProofState>
    {
        public enum SocialProofState
        {
            Off,
            AlwaysOnTooltip,
            ProximityTooltip,
        }

        [Header("Targets")]
        [Tooltip("Bindings for the handwritten notes or items being called out.")]
        [SerializeField] private List<ScenarioStateBinding> noteBindings = new List<ScenarioStateBinding>();
        [Tooltip("Binding ids to resolve if direct references are not set.")]
        [SerializeField] private List<string> noteBindingIds = new List<string>();
        [Tooltip("Optional fallback category for the high-margin items (used to highlight).")]
        [SerializeField] private ItemCategory fallbackCategory;
        [Tooltip("Optional explicit items to include alongside bindings.")]
        [SerializeField] private List<Item> additionalItems = new List<Item>();

        [Header("Tooltip")]
        [SerializeField] private string tooltipTitle = "Social proof check";
        [SerializeField, TextArea(2, 4)] private string tooltipBody = "This is incorrect. Dave has no favorite wine.";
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
                Debug.LogWarning("SocialProofCorrectionScenario: missing ScenarioContext.");
                return;
            }

            var bindings = ResolveBindings();
            var items = ResolveItems(context, bindings);

            _resolvedItems.Clear();
            _resolvedItems.AddRange(items);

            if (state == SocialProofState.Off)
            {
                context.ItemManager?.ClearItemOverrides();
                return;
            }

            if (highlightItems && items.Count > 0 && context.ItemManager != null)
            {
                context.Utils.ApplyVisualPreset(items, highlightState);
            }

            switch (state)
            {
                case SocialProofState.AlwaysOnTooltip:
                    ShowCorrectionTooltip(context, ResolveAnchor(bindings, items), startDurationTimer: true);
                    return;

                case SocialProofState.ProximityTooltip:
                    if (previewOnly)
                    {
                        ShowCorrectionTooltip(context, ResolveAnchor(bindings, items), startDurationTimer: false);
                        return;
                    }

                    if (playerTransform) context.SetPlayerTransform(playerTransform);
                    StartProximityLoop(context, bindings, items);
                    return;
            }
        }

        #region Resolve

        private List<ScenarioStateBinding> ResolveBindings()
        {
            var results = new List<ScenarioStateBinding>();

            foreach (var binding in noteBindings)
            {
                if (binding && !results.Contains(binding)) results.Add(binding);
            }

            foreach (var id in noteBindingIds)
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

        private void ShowCorrectionTooltip(ScenarioContext context, Transform anchor, bool startDurationTimer)
        {
            if (context?.TooltipManager == null || anchor == null) return;

            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);
            string body = LocalizeScenarioText(nameof(tooltipBody), tooltipBody);
            context.TooltipManager.ShowCriticalTooltip(title, body, anchor.position);

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (startDurationTimer && effectiveSeconds > 0f)
            {
                StopDurationRoutine();
                _durationRoutine = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
            }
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

        private void StartProximityLoop(ScenarioContext context, List<ScenarioStateBinding> bindings, List<Item> items)
        {
            if (context == null) return;

            ScenarioUtils.ResetProximityTooltipState(_proximityState);

            bool hasBindings = bindings != null && bindings.Count > 0;
            bool hasItems = items != null && items.Count > 0;

            if (!hasBindings && !hasItems)
            {
                Debug.LogWarning("SocialProofCorrectionScenario: ProximityTooltip requested but no bindings or items were found.");
                return;
            }

            var allItems = context.Utils.GetAllItems();

            if (hasBindings)
            {
                ScenarioUtils.PrimeProximityTooltipStateForActiveZone(
                    context,
                    playerTransform,
                    bindings,
                    allItems,
                    _ => proximityRadius,
                    proximityShowDelay,
                    ignoreHeight,
                    _proximityState);
            }
            else
            {
                PrimeProximityStateForItems(context, items);
            }

            var sequence = new ScenarioSequence()
                .Then(0f, ctx => ProximityTick(ctx, bindings, allItems, items))
                .Then(proximityPollInterval, ctx => ProximityTick(ctx, bindings, allItems, items));

            _proximityHandle = ScenarioSequenceRunner.Run(sequence, context, loop: true);
        }

        private void ProximityTick(ScenarioContext context, List<ScenarioStateBinding> bindings, IEnumerable<Item> allItems, List<Item> items)
        {
            float effectiveSeconds = context?.TooltipManager != null
                ? context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide)
                : Mathf.Max(0f, tooltipDurationSeconds);

            if (bindings != null && bindings.Count > 0)
            {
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
                    target => ShowCorrectionTooltip(context, target, startDurationTimer: false),
                    () => context?.TooltipManager?.HideTooltip(),
                    _proximityState);

                return;
            }

            ProximityTickForItems(context, items, effectiveSeconds);
        }

        private void StopProximityLoop()
        {
            if (_proximityHandle != null)
            {
                _proximityHandle.Stop();
                _proximityHandle = null;
            }
        }

        private void PrimeProximityStateForItems(ScenarioContext context, IEnumerable<Item> items)
        {
            if (context == null || items == null) return;

            var origin = playerTransform ? playerTransform : context.PlayerTransform;
            if (!origin) return;

            Transform nearestTarget = FindNearestItemTarget(origin.position, items);
            if (!nearestTarget) return;

            bool inside = context.Utils.IsWithinProximity(nearestTarget, proximityRadius, ignoreHeight, origin);
            if (!inside) return;

            _proximityState.ActiveBinding = null;
            _proximityState.ActiveTarget = nearestTarget;
            _proximityState.EnteredAt = ScenarioPlaybackClock.Now - Mathf.Max(0f, proximityShowDelay);
            _proximityState.ExitedAt = 0d;
            _proximityState.ShownAt = 0d;
            _proximityState.SuppressedUntilExit = false;
        }

        private void ProximityTickForItems(ScenarioContext context, IEnumerable<Item> items, float effectiveSeconds)
        {
            if (context == null || items == null) return;

            var origin = playerTransform ? playerTransform : context.PlayerTransform;
            if (!origin)
            {
                if (!_proximityState.WarnedMissingPlayer)
                {
                    Debug.LogWarning("SocialProofCorrectionScenario: PlayerTransform is not set; proximity check skipped.");
                    _proximityState.WarnedMissingPlayer = true;
                }

                return;
            }

            Transform nearestTarget = FindNearestItemTarget(origin.position, items);
            double now = ScenarioPlaybackClock.Now;
            bool hasTarget = nearestTarget != null;
            bool targetChanged = nearestTarget != _proximityState.ActiveTarget;

            if (targetChanged)
            {
                if (_proximityState.TooltipActive)
                {
                    context.TooltipManager?.HideTooltip();
                }

                _proximityState.ActiveBinding = null;
                _proximityState.ActiveTarget = nearestTarget;
                _proximityState.TooltipActive = false;
                _proximityState.EnteredAt = 0d;
                _proximityState.ExitedAt = 0d;
                _proximityState.ShownAt = 0d;
                _proximityState.SuppressedUntilExit = false;
            }

            if (!hasTarget)
            {
                _proximityState.ActiveBinding = null;
                _proximityState.ActiveTarget = null;

                if (_proximityState.TooltipActive)
                {
                    if (_proximityState.ExitedAt == 0d) _proximityState.ExitedAt = now;
                    if (now - _proximityState.ExitedAt >= proximityHideDelay)
                    {
                        context.TooltipManager?.HideTooltip();
                        _proximityState.TooltipActive = false;
                        _proximityState.ExitedAt = 0d;
                        _proximityState.ShownAt = 0d;
                    }
                }

                _proximityState.SuppressedUntilExit = false;
                return;
            }

            bool inside = context.Utils.IsWithinProximity(nearestTarget, proximityRadius, ignoreHeight, origin);
            if (inside)
            {
                if (_proximityState.SuppressedUntilExit) return;

                _proximityState.ExitedAt = 0d;
                if (_proximityState.EnteredAt == 0d) _proximityState.EnteredAt = now;

                if (!_proximityState.TooltipActive && now - _proximityState.EnteredAt >= proximityShowDelay)
                {
                    ShowCorrectionTooltip(context, nearestTarget, startDurationTimer: false);
                    _proximityState.TooltipActive = true;
                    _proximityState.ShownAt = now;
                }

                if (_proximityState.TooltipActive && effectiveSeconds > 0f && now - _proximityState.ShownAt >= effectiveSeconds)
                {
                    context.TooltipManager?.HideTooltip();
                    _proximityState.TooltipActive = false;
                    _proximityState.ShownAt = 0d;
                    _proximityState.SuppressedUntilExit = true;
                }

                return;
            }

            _proximityState.EnteredAt = 0d;
            _proximityState.SuppressedUntilExit = false;
            if (_proximityState.ExitedAt == 0d) _proximityState.ExitedAt = now;

            if (_proximityState.TooltipActive && now - _proximityState.ExitedAt >= proximityHideDelay)
            {
                context.TooltipManager?.HideTooltip();
                _proximityState.TooltipActive = false;
                _proximityState.ActiveTarget = null;
                _proximityState.ExitedAt = 0d;
                _proximityState.ShownAt = 0d;
            }
        }

        private Transform FindNearestItemTarget(Vector3 origin, IEnumerable<Item> items)
        {
            Transform nearest = null;
            float best = float.MaxValue;

            foreach (var item in items)
            {
                if (!item) continue;

                float distance = Distance(origin, item.transform.position);
                if (distance < best)
                {
                    best = distance;
                    nearest = item.transform;
                }
            }

            return nearest;
        }

        private float Distance(Vector3 a, Vector3 b)
        {
            if (ignoreHeight)
            {
                a.y = 0f;
                b.y = 0f;
            }

            return Vector3.Distance(a, b);
        }

        #endregion
    }
}
