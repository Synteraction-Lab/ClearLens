using System.Collections;
using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using DarkPattern.Localization;
using DarkPattern.UI;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Counters a forced-action shelf tag by surfacing the fine print ("Digital Coupon Only")
    /// in a red callout or tooltip and optionally asking the shopper verbally.
    /// Supports always-on or proximity-gated display.
    /// </summary>
    public class ForcedActionCouponScenario : StatefulScenarioBehaviour<ForcedActionCouponScenario.CouponState>
    {
        public enum CouponState
        {
            Off,
            HighlightFootnote,
            HighlightFootnoteAndVoice,
            TooltipOnly,
            ProximityHighlightFootnote,
            ProximityHighlightFootnoteAndVoice,
            ProximityTooltipOnly
        }

        [Header("Targets")]
        [Tooltip("Bindings that point at the shelf tag/item.")]
        [SerializeField] private List<ScenarioStateBinding> targetBindings = new List<ScenarioStateBinding>();
        [Tooltip("Binding ids to resolve if direct references are not set.")]
        [SerializeField] private List<string> targetBindingIds = new List<string>();
        [Tooltip("Optional fallback category for the items under this tag.")]
        [SerializeField] private ItemCategory fallbackCategory;
        [Tooltip("Optional explicit items to include alongside bindings.")]
        [SerializeField] private List<Item> additionalItems = new List<Item>();

        [Header("Footnote")]
        [Tooltip("Graphic (Text/TMP/Image) representing the 'Digital Coupon Only' footnote.")]
        [SerializeField] private Graphic footnoteGraphic;
        [Tooltip("Optional root GameObject that holds the footnote text (will be toggled on).")]
        [SerializeField] private GameObject footnoteRoot;
        [Tooltip("If assigned, override the footnote text with this copy.")]
        [SerializeField] private string footnoteText = "Digital Coupon Only";
        [Tooltip("Apply the text override when a text component is present.")]
        [SerializeField] private bool applyFootnoteTextOverride = true;

        [Header("Highlight")]
        [Tooltip("Red outline color for the annotated box.")]
        [SerializeField] private Color highlightColor = new Color(1f, 0.2f, 0.2f, 1f);
        [Tooltip("Outline thickness (pixels) around the footnote.")]
        [SerializeField, Range(0f, 12f)] private float highlightThickness = 7f;
        [SerializeField, Range(0f, 2f)] private float highlightFadeInDuration = 0.2f;

        [Header("Tooltip")]
        [Tooltip("Tooltip-only states use this message. Highlight states use it only when the footnote graphic is missing.")]
        [SerializeField] private bool showTooltipFallback = true;
        [SerializeField] private string tooltipTitle = "Digital coupon required";
        [SerializeField, TextArea(2, 4)] private string tooltipBody = "You need a digital coupon to get this discount.";
        [Tooltip("Local auto-hide duration in seconds (used only when TooltipManager's global override is disabled).")]
        [SerializeField, Range(0f, 60f)] private float tooltipDurationSeconds = 0f;
        [Tooltip("If enabled, this scenario will not auto-hide tooltips (even if TooltipManager's global override is enabled).")]
        [SerializeField] private bool disableTooltipAutoHide = false;

        private enum AudioBehaviour
        {
            None,
            PlayOnce,
            Loop
        }

        [Header("Audio")]
        [Tooltip("Optional audio cue that asks 'Do you have any digital coupon?'")]
        [SerializeField] private AudioBehaviour audioBehaviour = AudioBehaviour.None;
        [SerializeField] private AudioSource audioSource;
        [Tooltip("Default/English audio cue used for non-Chinese locales.")]
        [SerializeField] private AudioClip audioClip;
        [Tooltip("Chinese audio cue used when the active locale code starts with 'zh'. Falls back to the default clip when unassigned.")]
        [SerializeField] private AudioClip chineseAudioClip;
        [SerializeField] private bool stopAudioWhenSilent = true;
        [Tooltip("If true, play audio when the footnote is shown.")]
        [SerializeField] private bool playAudioOnShow = true;
        [Tooltip("If true, audio auto-plays when entering proximity states.")]
        [SerializeField] private bool autoPlayOnProximity = true;

        [Header("Proximity")]
        [SerializeField, Range(0.5f, 6f)] private float proximityRadius = 2f;
        [SerializeField, Range(0f, 3f)] private float proximityShowDelay = 0.4f;
        [SerializeField, Range(0f, 3f)] private float proximityHideDelay = 0.25f;
        [SerializeField, Range(0.05f, 1f)] private float proximityPollInterval = 0.25f;
        [SerializeField] private bool ignoreHeight = true;
        [SerializeField] private Transform playerTransform;

        private readonly UIOutlineHighlighter _footnoteHighlighter = new UIOutlineHighlighter();
        private readonly ScenarioUtils.ProximityTooltipState _proximityState = new ScenarioUtils.ProximityTooltipState();
        private ScenarioSequenceRunner.SequenceHandle _proximityHandle;
        private Coroutine _durationRoutine;
        private string _originalFootnoteText;
        private bool _hasSavedFootnoteText;
        private bool _footnoteWasActive;
        private bool _hasSavedFootnoteActive;
        private bool _highlightActive;
        private bool _audioPlaying;
        private Coroutine _highlightFadeRoutine;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            StopProximityLoop();
            StopDurationRoutine();
            RestoreFootnoteVisuals();
            context?.TooltipManager?.HideTooltip();
            StopAudio();

            if (context == null)
            {
                Debug.LogWarning("ForcedActionCouponScenario: missing ScenarioContext.");
                return;
            }

            var bindings = ResolveBindings();
            var items = ResolveItems(context, bindings);
            var anchor = ResolveAnchor(bindings, items);
            var primaryItem = ResolvePrimaryItem(anchor, items);

            if (state == CouponState.Off)
            {
                return;
            }

            bool includeVoice = UsesVoice(state);
            bool useProximity = UsesProximity(state);
            bool highlightFootnote = UsesFootnoteHighlight(state);
            bool showTooltip = UsesTooltipState(state) || (!footnoteGraphic && showTooltipFallback);

            if (useProximity)
            {
                if (previewOnly)
                {
                    ShowIntervention(context, anchor, primaryItem, highlightFootnote, showTooltip, includeVoice: false, startDurationTimer: false, triggerAudio: false);
                    return;
                }

                if (playerTransform) context.SetPlayerTransform(playerTransform);
                StartProximityLoop(context, bindings, items, highlightFootnote, showTooltip, includeVoice);
                return;
            }

            ShowIntervention(
                context,
                anchor,
                primaryItem,
                highlightFootnote,
                showTooltip,
                includeVoice,
                startDurationTimer: true,
                triggerAudio: includeVoice && playAudioOnShow && !previewOnly);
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

        private static Item ResolvePrimaryItem(Transform anchor, List<Item> items)
        {
            if (items == null || items.Count == 0) return null;
            if (anchor == null) return items[0];

            foreach (var item in items)
            {
                if (item && item.transform == anchor)
                {
                    return item;
                }
            }

            return items[0];
        }

        #endregion

        #region Intervention

        private static bool UsesVoice(CouponState couponState)
        {
            return couponState == CouponState.HighlightFootnoteAndVoice ||
                   couponState == CouponState.ProximityHighlightFootnoteAndVoice;
        }

        private static bool UsesProximity(CouponState couponState)
        {
            return couponState == CouponState.ProximityHighlightFootnote ||
                   couponState == CouponState.ProximityHighlightFootnoteAndVoice ||
                   couponState == CouponState.ProximityTooltipOnly;
        }

        private static bool UsesFootnoteHighlight(CouponState couponState)
        {
            return couponState == CouponState.HighlightFootnote ||
                   couponState == CouponState.HighlightFootnoteAndVoice ||
                   couponState == CouponState.ProximityHighlightFootnote ||
                   couponState == CouponState.ProximityHighlightFootnoteAndVoice;
        }

        private static bool UsesTooltipState(CouponState couponState)
        {
            return couponState == CouponState.TooltipOnly ||
                   couponState == CouponState.ProximityTooltipOnly;
        }

        private void ShowIntervention(ScenarioContext context, Transform anchor, Item item, bool highlightFootnote, bool showTooltip, bool includeVoice, bool startDurationTimer, bool triggerAudio)
        {
            if (highlightFootnote)
            {
                ApplyFootnoteHighlight();
            }

            if (showTooltip)
            {
                ShowTooltip(context, anchor, item, startDurationTimer);
            }

            if (includeVoice && triggerAudio)
            {
                PlayAudioCue(anchor);
            }
        }

        private void ApplyFootnoteHighlight()
        {
            if (footnoteRoot)
            {
                if (!_hasSavedFootnoteActive)
                {
                    _footnoteWasActive = footnoteRoot.activeSelf;
                    _hasSavedFootnoteActive = true;
                }

                footnoteRoot.SetActive(true);
            }

            ApplyFootnoteText();

            if (footnoteGraphic)
            {
                if (highlightFadeInDuration <= 0f)
                {
                    if (_footnoteHighlighter.Apply(footnoteGraphic, highlightColor, highlightThickness))
                    {
                        _highlightActive = true;
                    }
                }
                else
                {
                    var startColor = highlightColor;
                    startColor.a = 0f;
                    if (_footnoteHighlighter.Apply(footnoteGraphic, startColor, 0f))
                    {
                        _highlightActive = true;
                        _highlightFadeRoutine = StartCoroutine(FadeFootnoteHighlight());
                    }
                }
            }
        }

        private void ApplyFootnoteText()
        {
            if (!applyFootnoteTextOverride) return;
            if (string.IsNullOrEmpty(footnoteText)) return;
            string localizedFootnoteText = LocalizeScenarioText(nameof(footnoteText), footnoteText);

            if (footnoteGraphic is TextMeshProUGUI tmp)
            {
                if (!_hasSavedFootnoteText)
                {
                    _originalFootnoteText = tmp.text;
                    _hasSavedFootnoteText = true;
                }
                tmp.text = localizedFootnoteText;
            }
            else if (footnoteGraphic is Text text)
            {
                if (!_hasSavedFootnoteText)
                {
                    _originalFootnoteText = text.text;
                    _hasSavedFootnoteText = true;
                }
                text.text = localizedFootnoteText;
            }
        }

        private void RestoreFootnoteVisuals()
        {
            StopHighlightFade();

            if (_highlightActive)
            {
                _footnoteHighlighter.Restore();
                _highlightActive = false;
            }

            if (_hasSavedFootnoteText && footnoteGraphic)
            {
                if (footnoteGraphic is TextMeshProUGUI tmp)
                {
                    tmp.text = _originalFootnoteText;
                }
                else if (footnoteGraphic is Text uiText)
                {
                    uiText.text = _originalFootnoteText;
                }
            }

            _hasSavedFootnoteText = false;

            if (_hasSavedFootnoteActive && footnoteRoot)
            {
                footnoteRoot.SetActive(_footnoteWasActive);
            }

            _hasSavedFootnoteActive = false;
        }

        private IEnumerator FadeFootnoteHighlight()
        {
            float duration = Mathf.Max(0.0001f, highlightFadeInDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += ScenarioPlaybackClock.UnscaledDelta;
                float t = Mathf.Clamp01(elapsed / duration);
                var color = highlightColor;
                color.a *= t;
                _footnoteHighlighter.Apply(footnoteGraphic, color, highlightThickness * t);
                yield return null;
            }

            _footnoteHighlighter.Apply(footnoteGraphic, highlightColor, highlightThickness);
            _highlightFadeRoutine = null;
        }

        private void StopHighlightFade()
        {
            if (_highlightFadeRoutine == null)
            {
                return;
            }

            StopCoroutine(_highlightFadeRoutine);
            _highlightFadeRoutine = null;
        }

        #endregion

        #region Tooltip

        private void ShowTooltip(ScenarioContext context, Transform anchor, Item item, bool startDurationTimer)
        {
            if (context?.TooltipManager == null || anchor == null) return;

            string title = LocalizeScenarioText(nameof(tooltipTitle), tooltipTitle);
            context.TooltipManager.ShowCriticalTooltip(title, BuildTooltipBody(item), anchor.position);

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
            StopAudio();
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

        private string BuildTooltipBody(Item item)
        {
            if (!item)
            {
                return LocalizeScenarioText(nameof(tooltipBody), tooltipBody);
            }

            string productLabel = item.GetTooltipDisplayName(preferCustomTitle: false);
            if (string.IsNullOrWhiteSpace(productLabel))
            {
                productLabel = item.name;
            }

            return LocalizeScenarioText(
                "tooltipBodyWithProduct",
                "You need a digital coupon to get this discount for {0}.",
                productLabel);
        }

        #endregion

        #region Proximity

        private void StartProximityLoop(ScenarioContext context, List<ScenarioStateBinding> bindings, List<Item> items, bool highlightFootnote, bool showTooltip, bool includeVoice)
        {
            if (context == null) return;

            ScenarioUtils.ResetProximityTooltipState(_proximityState);

            var proximityBindings = ResolveProximityBindings(bindings);
            if (proximityBindings.Count == 0)
            {
                Debug.LogWarning("ForcedActionCouponScenario: Proximity requested but no bindings or item/category targets were found.");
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
                .Then(0f, ctx => ProximityTick(ctx, proximityBindings, allItems, items, highlightFootnote, showTooltip, includeVoice))
                .Then(proximityPollInterval, ctx => ProximityTick(ctx, proximityBindings, allItems, items, highlightFootnote, showTooltip, includeVoice));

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

        private void ProximityTick(ScenarioContext context, List<ScenarioStateBinding> bindings, IEnumerable<Item> allItems, List<Item> items, bool highlightFootnote, bool showTooltip, bool includeVoice)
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
                target => ShowIntervention(context, target, ResolvePrimaryItem(target, items), highlightFootnote, showTooltip, includeVoice, startDurationTimer: false, triggerAudio: includeVoice && autoPlayOnProximity),
                () =>
                {
                    context?.TooltipManager?.HideTooltip();
                    RestoreFootnoteVisuals();
                    StopAudio();
                },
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

        #region Audio

        private void PlayAudioCue(Transform anchor)
        {
            if (audioBehaviour == AudioBehaviour.None) return;

            AudioClip activeClip = ResolveLocalizedAudioClip();
            if (!activeClip) return;

            var source = EnsureAudioSource(anchor);
            if (!source)
            {
                Debug.LogWarning("ForcedActionCouponScenario: AudioSource could not be resolved.");
                return;
            }

            switch (audioBehaviour)
            {
                case AudioBehaviour.PlayOnce:
                    source.loop = false;
                    source.PlayOneShot(activeClip);
                    _audioPlaying = true;
                    break;
                case AudioBehaviour.Loop:
                    if (source.isPlaying && source.clip == activeClip) return;
                    source.loop = true;
                    source.clip = activeClip;
                    source.Play();
                    _audioPlaying = true;
                    break;
            }
        }

        private AudioClip ResolveLocalizedAudioClip()
        {
            if (IsChineseLocale(DarkPatternLocalizationService.SelectedLocaleCode) && chineseAudioClip)
            {
                return chineseAudioClip;
            }

            return audioClip;
        }

        private static bool IsChineseLocale(string localeCode)
        {
            return !string.IsNullOrEmpty(localeCode) &&
                   localeCode.StartsWith("zh", System.StringComparison.OrdinalIgnoreCase);
        }

        private AudioSource EnsureAudioSource(Transform anchor)
        {
            if (audioSource) return audioSource;

            if (anchor)
            {
                audioSource = anchor.GetComponent<AudioSource>();
                if (!audioSource) audioSource = anchor.gameObject.AddComponent<AudioSource>();
            }
            else
            {
                audioSource = gameObject.GetComponent<AudioSource>();
                if (!audioSource) audioSource = gameObject.AddComponent<AudioSource>();
            }

            return audioSource;
        }

        private void StopAudio()
        {
            if (!stopAudioWhenSilent) return;
            if (!audioSource) return;
            if (!_audioPlaying) return;

            audioSource.Stop();
            _audioPlaying = false;
        }

        #endregion
    }
}
