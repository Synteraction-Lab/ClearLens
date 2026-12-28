using System.Collections;
using System.Collections.Generic;
using DarkPattern.Outlines;
using UnityEngine;
using UnityEngine.Serialization;

namespace DarkPattern.Scenarios
{
    using EPOOutline; // used instead of DarkPattern.Outlines when installed, see OutlinedBehaviour

    /// <summary>
    /// Misdirection scenario: packaging is visually emphasized as misleadingly large vs actual contents.
    /// Provides two independent interventions:
    /// - X-ray style emphasis via an outline
    /// - Warning tooltip (optionally proximity-gated with duration)
    /// </summary>
    public class MisdirectionScenario : StatefulScenarioBehaviour<MisdirectionScenario.MisdirectionState>
    {
        public enum MisdirectionState
        {
            Off,
            XRayOnly,
            WarningsOnly,
            XRayAndWarnings
        }

        private class OutlineCache
        {
            public bool ComponentEnabled;
            public bool ParamsEnabled;
            public Color Color;
            public float Dilate;
            public float Blur;
        }

        [Header("Targets")]
        [Tooltip("Target objects to highlight. Tooltip/proximity anchoring uses the first valid target unless a binding is set.")]
        [FormerlySerializedAs("xRayTargets")]
        [SerializeField] private List<GameObject> targets = new List<GameObject>();
        [Tooltip("Optional ScenarioStateBinding (preferred over id). If set, overrides Target.")]
        [SerializeField] private ScenarioStateBinding targetBinding;
        [Tooltip("Optional binding id to resolve if direct binding ref is not set.")]
        [SerializeField] private string targetBindingId = "";
        [Tooltip("If true, adds a ScenarioStateBinding component to the target automatically when needed.")]
        [SerializeField] private bool autoAddBindingIfMissing = true;

        [Header("X-Ray Outline")]
        [Tooltip("If true, will add an Outlinable component to the target if missing.")]
        [SerializeField] private bool autoAddOutlinableIfMissing = true;
        [SerializeField] private Color outlineColor = new Color(1f, 0f, 0f, 1f);
        [SerializeField, Range(0f, 1f)] private float outlineDilate = 0.85f;
        [SerializeField, Range(0f, 1f)] private float outlineBlur = 0.9f;
        [SerializeField, Min(0.05f)] private float xRayBlinkIntervalSeconds = 1f;

        [Header("Warnings Tooltip")]
        [SerializeField] private string tooltipTitle = "Warning";
        [SerializeField, TextArea(2, 4)] private string tooltipBody = "Packaging may look larger than the actual product inside.";
        [Tooltip("Local auto-hide duration in seconds (used only when TooltipManager's global override is disabled). When using proximity gating, a hidden tooltip won't re-show until you exit and re-enter.")]
        [SerializeField, Range(0f, 60f)] private float tooltipDurationSeconds = 4f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;
        [SerializeField] private bool useProximityTooltips = true;
        [SerializeField, Range(0.5f, 6f)] private float proximityRadius = 2f;
        [SerializeField, Range(0f, 3f)] private float proximityShowDelay = 0.25f;
        [SerializeField, Range(0f, 3f)] private float proximityHideDelay = 0.25f;
        [SerializeField, Range(0.05f, 1f)] private float proximityPollInterval = 0.25f;
        [SerializeField] private bool ignoreHeight = true;
        [SerializeField] private Transform playerTransform;

        private readonly ScenarioUtils.ProximityTooltipState _proximityState = new ScenarioUtils.ProximityTooltipState();
        private readonly Dictionary<Outlinable, OutlineCache> _outlineCaches = new Dictionary<Outlinable, OutlineCache>();
        private readonly List<Outlinable> _activeOutlines = new List<Outlinable>();
        private readonly List<Transform> _resolvedTargets = new List<Transform>();
        private ScenarioSequenceRunner.SequenceHandle _proximityHandle;
        private Coroutine _durationRoutine;
        private Coroutine _xRayBlinkRoutine;
        private bool _xRayBlinkVisible = true;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            if (context == null)
            {
                Debug.LogWarning("MisdirectionScenario: missing ScenarioContext.");
                return;
            }

            StopProximityLoop();
            StopDurationRoutine();
            context?.TooltipManager?.HideTooltip();

            bool wantsXRay = state == MisdirectionState.XRayOnly || state == MisdirectionState.XRayAndWarnings;
            bool wantsWarnings = state == MisdirectionState.WarningsOnly || state == MisdirectionState.XRayAndWarnings;

            var targetTransform = ResolveTargetTransform();
            var targetBindingResolved = ResolveTargetBinding(targetTransform != null ? targetTransform.gameObject : null);

            if (wantsXRay)
            {
                ApplyXRay(targetTransform);
            }
            else
            {
                RestoreXRay();
            }

            if (!wantsWarnings)
            {
                context?.TooltipManager?.HideTooltip();
                return;
            }

            if (!targetTransform)
            {
                Debug.LogWarning("MisdirectionScenario: No target transform found for tooltip placement.");
                return;
            }

            if (useProximityTooltips && !previewOnly)
            {
                StartProximityLoop(context, targetBindingResolved);
            }
            else
            {
                ShowTooltipNow(context, targetTransform);
                StartDurationRoutine(context);
            }
        }

        private Transform ResolveTargetTransform()
        {
            if (targetBinding) return targetBinding.transform;

            var resolvedBinding = ScenarioUtils.ResolveBinding(null, targetBindingId);
            if (resolvedBinding) return resolvedBinding.transform;

            var primaryTarget = ResolvePrimaryTargetFromList();
            if (primaryTarget) return primaryTarget.transform;

            return transform;
        }

        private GameObject ResolvePrimaryTargetFromList()
        {
            if (targets == null) return null;

            for (int i = 0; i < targets.Count; i++)
            {
                var candidate = targets[i];
                if (candidate) return candidate;
            }

            return null;
        }

        private ScenarioStateBinding ResolveTargetBinding(GameObject resolvedTarget)
        {
            if (targetBinding) return targetBinding;

            var resolved = ScenarioUtils.ResolveBinding(null, targetBindingId);
            if (resolved) return resolved;

            if (!resolvedTarget) return null;
            return ScenarioBindingRegistry.GetOrCreateBinding(resolvedTarget, createIfMissing: autoAddBindingIfMissing);
        }

        #region Outline

        private void ApplyXRay(Transform targetTransform)
        {
            RestoreXRay();
            ResolveTargetTransforms(targetTransform);

            if (_resolvedTargets.Count == 0)
            {
                Debug.LogWarning("MisdirectionScenario: X-ray requested but target is missing.");
                return;
            }

            for (int i = 0; i < _resolvedTargets.Count; i++)
            {
                ApplyXRayToTarget(_resolvedTargets[i]);
            }

            if (_activeOutlines.Count == 0)
            {
                Debug.LogWarning("MisdirectionScenario: X-ray requested but no Outlinable could be resolved/created.");
                return;
            }

            StartXRayBlink();
        }

        private void ResolveTargetTransforms(Transform primaryTargetTransform)
        {
            _resolvedTargets.Clear();

            if (targets != null)
            {
                for (int i = 0; i < targets.Count; i++)
                {
                    var targetObject = targets[i];
                    if (!targetObject) continue;

                    AddResolvedTarget(targetObject.transform);
                }
            }

            if (_resolvedTargets.Count == 0 && primaryTargetTransform)
            {
                AddResolvedTarget(primaryTargetTransform);
            }
        }

        private void AddResolvedTarget(Transform targetTransform)
        {
            if (!targetTransform) return;

            for (int i = 0; i < _resolvedTargets.Count; i++)
            {
                if (_resolvedTargets[i] == targetTransform)
                {
                    return;
                }
            }

            _resolvedTargets.Add(targetTransform);
        }

        private void ApplyXRayToTarget(Transform targetTransform)
        {
            if (!targetTransform) return;

            bool created = false;
            var outlinable = targetTransform.GetComponent<Outlinable>();
            if (!outlinable)
            {
                if (autoAddOutlinableIfMissing)
                {
                    outlinable = targetTransform.gameObject.AddComponent<Outlinable>();
                    created = true;
                }
                else
                {
                    outlinable = targetTransform.GetComponentInChildren<Outlinable>(includeInactive: true);
                }
            }

            if (!outlinable)
            {
                Debug.LogWarning($"MisdirectionScenario: X-ray requested for '{targetTransform.name}' but no Outlinable could be resolved/created.");
                return;
            }

            if (_outlineCaches.ContainsKey(outlinable))
            {
                return;
            }

            CacheOutline(outlinable, treatAsDisabled: created);
            EnsureOutlinableHasRenderers(outlinable, targetTransform, created);

            var props = outlinable.OutlineParameters;
            props.Enabled = true;
            props.Color = outlineColor;
            props.DilateShift = outlineDilate;
            props.BlurShift = outlineBlur;
            outlinable.enabled = true;
            _activeOutlines.Add(outlinable);
        }

        private void EnsureOutlinableHasRenderers(Outlinable outlinable, Transform targetTransform, bool created)
        {
            if (!outlinable || !targetTransform) return;

            // Only auto-populate renderers when the Outlinable is on the root target; otherwise we'd only
            // populate the child subtree and potentially miss the intended packaging renderers.
            bool isRoot = outlinable.transform == targetTransform;
            if (!isRoot) return;

            bool hasTargets = outlinable.OutlineTargets != null && outlinable.OutlineTargets.Count > 0;
            bool hasRendererInHierarchy = false;

            if (hasTargets)
            {
                foreach (var t in outlinable.OutlineTargets)
                {
                    var r = t != null ? t.Renderer : null;
                    if (r && r.transform.IsChildOf(targetTransform))
                    {
                        hasRendererInHierarchy = true;
                        break;
                    }
                }
            }

            // EPO won't render outlines unless renderers/submeshes are registered as OutlineTargets.
            if (created || !hasTargets || !hasRendererInHierarchy)
            {
                outlinable.AddAllChildRenderersToRenderingList(RenderersAddingMode.All);
            }
        }

        private void CacheOutline(Outlinable outlinable, bool treatAsDisabled)
        {
            if (!outlinable || _outlineCaches.ContainsKey(outlinable)) return;

            var props = outlinable.OutlineParameters;
            _outlineCaches[outlinable] = new OutlineCache
            {
                ComponentEnabled = treatAsDisabled ? false : outlinable.enabled,
                ParamsEnabled = treatAsDisabled ? false : props.Enabled,
                Color = props.Color,
                Dilate = props.DilateShift,
                Blur = props.BlurShift
            };
        }

        private void RestoreXRay()
        {
            StopXRayBlink();

            foreach (var pair in _outlineCaches)
            {
                var outline = pair.Key;
                var cache = pair.Value;
                if (!outline || cache == null) continue;

                var props = outline.OutlineParameters;
                props.Enabled = cache.ParamsEnabled;
                props.Color = cache.Color;
                props.DilateShift = cache.Dilate;
                props.BlurShift = cache.Blur;
                outline.enabled = cache.ComponentEnabled;
            }

            _activeOutlines.Clear();
            _outlineCaches.Clear();
            _resolvedTargets.Clear();
        }

        private void StartXRayBlink()
        {
            StopXRayBlink();
            _xRayBlinkVisible = true;
            SetXRayBlinkVisibility(true);
            _xRayBlinkRoutine = StartCoroutine(BlinkXRay());
        }

        private IEnumerator BlinkXRay()
        {
            while (_activeOutlines.Count > 0)
            {
                yield return ScenarioPlaybackClock.WaitForSeconds(Mathf.Max(0.05f, xRayBlinkIntervalSeconds));
                _xRayBlinkVisible = !_xRayBlinkVisible;
                SetXRayBlinkVisibility(_xRayBlinkVisible);
            }

            _xRayBlinkRoutine = null;
        }

        private void SetXRayBlinkVisibility(bool visible)
        {
            for (int i = 0; i < _activeOutlines.Count; i++)
            {
                var outline = _activeOutlines[i];
                if (!outline) continue;

                outline.OutlineParameters.Enabled = visible;
            }
        }

        private void StopXRayBlink()
        {
            if (_xRayBlinkRoutine != null)
            {
                StopCoroutine(_xRayBlinkRoutine);
                _xRayBlinkRoutine = null;
            }

            _xRayBlinkVisible = true;
        }

        #endregion

        #region Tooltip

        private void ShowTooltipNow(ScenarioContext context, Transform anchor)
        {
            if (context?.TooltipManager == null || !anchor) return;
            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);
            string body = LocalizeScenarioText(nameof(tooltipBody), tooltipBody);
            context.TooltipManager.ShowCriticalTooltip(title, body, anchor.position);
        }

        private IEnumerator HideTooltipAfterDelay(ScenarioContext context, float seconds)
        {
            yield return ScenarioPlaybackClock.WaitForSeconds(seconds);
            context?.TooltipManager?.HideTooltip();
            _durationRoutine = null;
        }

        private void StartDurationRoutine(ScenarioContext context)
        {
            if (context?.TooltipManager == null) return;

            float effectiveSeconds = context.TooltipManager.ResolveScenarioAutoHideSeconds(tooltipDurationSeconds, disableTooltipAutoHide);
            if (effectiveSeconds <= 0f) return;

            _durationRoutine = StartCoroutine(HideTooltipAfterDelay(context, effectiveSeconds));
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

        private void StartProximityLoop(ScenarioContext context, ScenarioStateBinding binding)
        {
            if (context == null) return;

            ScenarioUtils.ResetProximityTooltipState(_proximityState);

            var bindings = new List<ScenarioStateBinding>();
            if (binding) bindings.Add(binding);

            if (bindings.Count == 0)
            {
                Debug.LogWarning("MisdirectionScenario: Proximity requested but no target binding was found/created.");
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
                target => ShowTooltipNow(context, target),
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

        private void OnDisable()
        {
            StopProximityLoop();
            StopDurationRoutine();
            RestoreXRay();
        }
    }
}
