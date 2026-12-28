using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using TMPro;
using UnityEngine.UI;
using DarkPattern.UI;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Scenario that manipulates a bound UI (canvas + two buttons) across several emotional states.
    /// States:
    /// - Default: restore original visuals
    /// - DimCanvas: darken canvas with an overlay
    /// - DimButton: darken a chosen button
    /// - MatchButtonColors: copy the OK/primary button colors to the deny/secondary button (including text)
    /// - HighlightSecondaryButton: outline the secondary button with a red box
    /// - PlayAudioOnly: play the configured audio cue (no visual changes)
    /// - DimCanvasAndHighlightSecondaryButton: darken the canvas and highlight the secondary button
    /// </summary>
    public class EmotionalManipulationScenario : StatefulScenarioBehaviour<EmotionalManipulationScenario.EmotionalState>
    {
        public enum EmotionalState
        {
            Default = 0,
            DimCanvas = 1,
            DimButton = 2,
            MatchButtonColors = 3,
            HighlightSecondaryButton = 4,
            PlayAudioOnly = 5,
            DimCanvasAndHighlightSecondaryButton = 6
        }

        private enum AudioBehaviour
        {
            None,
            PlayOnce,
            Loop
        }

        private class TargetRefs
        {
            public Transform Root;
            public CanvasGroup CanvasGroup;
            public Canvas Canvas;
            public Image CanvasOverlay;
            public bool CreatedOverlay;
            public Button PrimaryButton;
            public Button SecondaryButton;
            public Button DimTarget;
            public readonly List<Button> Buttons = new List<Button>();
        }

        [Header("Binding")]
        [Tooltip("ScenarioStateBinding for the UI root (preferred over id). Optional if direct references are assigned.")]
        [SerializeField] private ScenarioStateBinding binding;
        [Tooltip("ScenarioStateBinding id for the UI root. Optional if direct references are assigned.")]
        [SerializeField] private string bindingId = "";

        [Tooltip("Optional direct reference to the canvas. If omitted, will search under the binding.")]
        [SerializeField] private Canvas canvas;

        [Tooltip("Optional direct reference to the canvas group. If omitted, will search under the binding.")]
        [SerializeField] private CanvasGroup canvasGroup;

        [Tooltip("Optional overlay image for dimming the canvas. Will be created if missing.")]
        [SerializeField] private Image canvasOverlay;

        [Tooltip("Buttons under the bound canvas. Used for color changes.")]
        [SerializeField] private Button primaryButton;
        [SerializeField] private Button secondaryButton;

        [Tooltip("Which button gets dimmed in the DimButton state. Defaults to the first available button.")]
        [SerializeField] private Button buttonToDim;

        [Header("Dim Settings")]
        [SerializeField] private Color canvasDimOverlayColor = new Color(0f, 0f, 0f, 0.45f);
        [SerializeField] private bool createCanvasOverlayIfMissing = true;
        [SerializeField, Range(0f, 2f)] private float canvasFadeInDuration = 0.2f;
        [SerializeField] private Color buttonDimOverlayColor = new Color(0f, 0f, 0f, 0.35f);
        [SerializeField, Range(0f, 1f)] private float buttonTextContrastLerp = 0.35f;

        [Header("Highlight Settings")]
        [Tooltip("Creates a red outline around the secondary button.")]
        [SerializeField] private Color highlightBorderColor = new Color(1f, 0.2f, 0.2f, 1f);
        [SerializeField] private float highlightBorderThickness = 2f;
        [SerializeField, Range(0f, 2f)] private float highlightFadeInDuration = 0.2f;

        [Header("Blur Settings")]
        [Tooltip("Enable background blur for canvas dimming.")]
        [SerializeField] private bool enableCanvasBlur = false;
        [Tooltip("Blur material for background blur effect.")]
        [SerializeField] private Material canvasBlurMaterial;
        [Tooltip("Blur intensity for canvas dimming.")]
        [SerializeField, Range(0f, 10f)] private float canvasBlurIntensity = 3f;

        [Header("Audio Behaviour")]
        [SerializeField] private AudioBehaviour audioBehaviour = AudioBehaviour.None;

        [Header("Match Color Override")]
        [Tooltip("Override the matched button color instead of copying the source button colors.")]
        [SerializeField] private bool overrideMatchColor = false;
        [SerializeField] private Color matchColorOverride = new Color(0.82f, 0.2f, 0.2f, 1f);
        [SerializeField, Range(0f, 0.5f)] private float matchHighlightLerp = 0.12f;
        [SerializeField, Range(0f, 0.5f)] private float matchPressedLerp = 0.18f;
        [SerializeField, Range(0f, 1f)] private float matchDisabledAlpha = 0.4f;

        [Header("Audio Settings")]
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip audioClip;
        [SerializeField] private bool stopAudioWhenSilent = true;

        private readonly Dictionary<Button, ColorBlock> _originalButtonColors = new Dictionary<Button, ColorBlock>();
        private readonly Dictionary<Graphic, Color> _originalGraphicColors = new Dictionary<Graphic, Color>();
        private float? _originalCanvasAlpha;
        private Color? _originalCanvasOverlayColor;
        private Image _runtimeCanvasOverlay;
        private UICanvasBlur _canvasBlurComponent;
        private readonly UIOutlineHighlighter _outlineHighlighter = new UIOutlineHighlighter();
        private Transform _liftedCanvasBranch;
        private int _liftedCanvasBranchSiblingIndex = -1;
        private Coroutine _canvasFadeRoutine;
        private Coroutine _highlightFadeRoutine;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            if (context == null)
            {
                Debug.LogWarning("EmotionalManipulationScenario: missing ScenarioContext.");
                return;
            }

            var targets = ResolveTargets();
            if (targets == null || (targets.CanvasGroup == null && targets.Canvas == null && targets.Buttons.Count == 0))
            {
                Debug.LogWarning("EmotionalManipulationScenario: No valid UI components found on binding.");
                return;
            }

            CacheDefaults(targets);
            RestoreDefaults(targets);

            switch (state)
            {
                case EmotionalState.Default:
                    break;
                case EmotionalState.DimCanvas:
                    ApplyDimCanvas(targets);
                    break;
                case EmotionalState.DimButton:
                    ApplyDimButton(targets.DimTarget);
                    break;
                case EmotionalState.MatchButtonColors:
                    ApplyMatchColors(targets.PrimaryButton, targets.SecondaryButton);
                    break;
                case EmotionalState.HighlightSecondaryButton:
                    ApplySecondaryHighlight(targets);
                    break;
                case EmotionalState.PlayAudioOnly:
                    PlayAudioCue(targets);
                    break;
                case EmotionalState.DimCanvasAndHighlightSecondaryButton:
                    ApplyDimCanvas(targets);
                    KeepSecondaryButtonAboveDimOverlay(targets);
                    ApplySecondaryHighlight(targets);
                    break;
            }
        }

        private TargetRefs ResolveTargets()
        {
            var targets = new TargetRefs
            {
                Canvas = canvas,
                CanvasGroup = canvasGroup,
                CanvasOverlay = canvasOverlay,
                PrimaryButton = primaryButton,
                SecondaryButton = secondaryButton,
                DimTarget = buttonToDim
            };

            var root = ResolveBindingRoot();
            targets.Root = root;

            if (root)
            {
                if (!targets.Canvas)
                {
                    targets.Canvas = root.GetComponentInChildren<Canvas>(true);
                }
                if (!targets.CanvasGroup)
                {
                    targets.CanvasGroup = root.GetComponentInChildren<CanvasGroup>(true);
                }

                foreach (var button in root.GetComponentsInChildren<Button>(true))
                {
                    AddButtonUnique(targets.Buttons, button);
                }
            }

            AddButtonUnique(targets.Buttons, targets.PrimaryButton);
            AddButtonUnique(targets.Buttons, targets.SecondaryButton);
            AddButtonUnique(targets.Buttons, targets.DimTarget);

            if (!targets.PrimaryButton && targets.Buttons.Count > 0)
            {
                targets.PrimaryButton = targets.Buttons[0];
            }
            if (!targets.SecondaryButton && targets.Buttons.Count > 1)
            {
                targets.SecondaryButton = targets.Buttons[1];
            }
            if (!targets.DimTarget)
            {
                targets.DimTarget = targets.PrimaryButton ?? targets.SecondaryButton ?? targets.Buttons.FirstOrDefault();
            }

            if (targets.Canvas) canvas = targets.Canvas;
            if (targets.CanvasGroup) canvasGroup = targets.CanvasGroup;
            if (targets.CanvasOverlay) canvasOverlay = targets.CanvasOverlay;

            return targets;
        }

        private Transform ResolveBindingRoot()
        {
            var resolved = ScenarioUtils.ResolveBinding(binding, bindingId);
            if (!resolved)
            {
                if (!string.IsNullOrEmpty(bindingId))
                {
                    Debug.LogWarning($"EmotionalManipulationScenario: binding '{bindingId}' not found.");
                }
                return null;
            }

            return resolved.transform;
        }

        private void CacheDefaults(TargetRefs targets)
        {
            if (targets == null) return;

            if (!_originalCanvasAlpha.HasValue && targets.CanvasGroup)
            {
                _originalCanvasAlpha = targets.CanvasGroup.alpha;
            }
            if (!_originalCanvasOverlayColor.HasValue && targets.CanvasOverlay)
            {
                _originalCanvasOverlayColor = targets.CanvasOverlay.color;
            }

            foreach (var button in targets.Buttons)
            {
                if (button && !_originalButtonColors.ContainsKey(button))
                {
                    _originalButtonColors[button] = button.colors;
                }

                if (!button) continue;
                foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
                {
                    if (graphic && !_originalGraphicColors.ContainsKey(graphic))
                    {
                        _originalGraphicColors[graphic] = graphic.color;
                    }
                }
            }
        }

        private void RestoreDefaults(TargetRefs targets)
        {
            if (targets == null) return;

            StopVisualAnimations();

            if (_originalCanvasAlpha.HasValue && targets.CanvasGroup)
            {
                targets.CanvasGroup.alpha = _originalCanvasAlpha.Value;
            }
            if (_originalCanvasOverlayColor.HasValue && targets.CanvasOverlay)
            {
                targets.CanvasOverlay.color = _originalCanvasOverlayColor.Value;
            }
            else if (_runtimeCanvasOverlay)
            {
                _runtimeCanvasOverlay.color = Color.clear;
            }

            foreach (var button in targets.Buttons)
            {
                if (!button) continue;
                if (_originalButtonColors.TryGetValue(button, out var colors))
                {
                    button.colors = colors;
                }

                foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
                {
                    if (graphic && _originalGraphicColors.TryGetValue(graphic, out var color))
                    {
                        graphic.color = color;
                    }
                }
            }

            // Clean up blur
            if (_canvasBlurComponent != null)
            {
                _canvasBlurComponent.SetBlurEnabled(false);
                _canvasBlurComponent = null;
            }

            _outlineHighlighter.Restore();
            RestoreLiftedCanvasBranch();

            if (audioBehaviour == AudioBehaviour.None && stopAudioWhenSilent)
            {
                StopAudio();
            }
        }

        private void ApplyDimCanvas(TargetRefs targets)
        {
            if (targets == null) return;

            // Setup blur if enabled
            if (enableCanvasBlur && targets.Canvas != null)
            {
                _canvasBlurComponent = targets.Canvas.GetComponent<UICanvasBlur>();
                if (_canvasBlurComponent == null)
                {
                    _canvasBlurComponent = targets.Canvas.gameObject.AddComponent<UICanvasBlur>();
                }
                _canvasBlurComponent.SetBlurEnabled(true, canvasBlurIntensity);
            }

            var overlay = targets.CanvasOverlay ? targets.CanvasOverlay : EnsureCanvasOverlay(targets);
            if (overlay)
            {
                StartCanvasFade(targets.CanvasGroup, overlay, targets.CanvasGroup ? targets.CanvasGroup.alpha : 0f, canvasDimOverlayColor);
            }
            else if (targets.CanvasGroup)
            {
                StartCanvasFade(targets.CanvasGroup, null, Mathf.Clamp01(canvasDimOverlayColor.a), Color.clear);
                Debug.LogWarning("EmotionalManipulationScenario: Using CanvasGroup alpha fallback because no overlay was available.");
            }
            else
            {
                Debug.LogWarning("EmotionalManipulationScenario: DimCanvas state requires a Canvas or overlay to darken.");
            }
        }

        private void ApplyDimButton(Button button)
        {
            if (!button)
            {
                Debug.LogWarning("EmotionalManipulationScenario: DimButton state requires a button reference.");
                return;
            }

            var original = button.colors;
            if (_originalButtonColors.TryGetValue(button, out var cached))
            {
                original = cached;
            }

            var colors = original;
            colors.normalColor = DarkenWithOverlay(original.normalColor, buttonDimOverlayColor);
            colors.highlightedColor = DarkenWithOverlay(original.highlightedColor, buttonDimOverlayColor);
            colors.pressedColor = DarkenWithOverlay(original.pressedColor, buttonDimOverlayColor);
            colors.selectedColor = DarkenWithOverlay(original.selectedColor, buttonDimOverlayColor);
            button.colors = colors;

            ApplyGraphicDim(button, buttonDimOverlayColor, colors.normalColor, buttonTextContrastLerp);
        }

        private void ApplyMatchColors(Button sourceButton, Button targetButton)
        {
            if (!sourceButton)
            {
                Debug.LogWarning("EmotionalManipulationScenario: MatchButtonColors requires a primary/OK button.");
                return;
            }

            if (!targetButton)
            {
                Debug.LogWarning("EmotionalManipulationScenario: MatchButtonColors requires a secondary/deny button.");
                return;
            }

            var sourceColors = sourceButton.colors;
            var appliedColors = overrideMatchColor
                ? BuildOverrideColorBlock(sourceColors, matchColorOverride)
                : sourceColors;

            targetButton.colors = appliedColors;

            if (sourceButton.targetGraphic && targetButton.targetGraphic)
            {
                targetButton.targetGraphic.color = overrideMatchColor ? appliedColors.normalColor : sourceButton.targetGraphic.color;
            }
            else
            {
                SetGraphicColor(targetButton, appliedColors.normalColor);
            }

            CopyTextColor(sourceButton, targetButton);
        }

        private void ApplySecondaryHighlight(TargetRefs targets)
        {
            var button = targets?.SecondaryButton ?? targets?.Buttons.Skip(1).FirstOrDefault();
            if (!button)
            {
                Debug.LogWarning("EmotionalManipulationScenario: HighlightSecondaryButton requires a secondary/deny button.");
                return;
            }

            if (highlightFadeInDuration <= 0f)
            {
                if (!_outlineHighlighter.Apply(button, highlightBorderColor, highlightBorderThickness))
                {
                    Debug.LogWarning("EmotionalManipulationScenario: Could not add outline to secondary button.");
                }
                return;
            }

            var startColor = highlightBorderColor;
            startColor.a = 0f;
            if (!_outlineHighlighter.Apply(button, startColor, 0f))
            {
                Debug.LogWarning("EmotionalManipulationScenario: Could not add outline to secondary button.");
                return;
            }

            _highlightFadeRoutine = StartCoroutine(FadeSecondaryHighlight(button));
        }

        private void KeepSecondaryButtonAboveDimOverlay(TargetRefs targets)
        {
            var button = targets?.SecondaryButton ?? targets?.Buttons.Skip(1).FirstOrDefault();
            if (!button || !targets?.Canvas)
            {
                return;
            }

            var overlay = targets.CanvasOverlay ? targets.CanvasOverlay : EnsureCanvasOverlay(targets);
            if (!overlay)
            {
                Debug.LogWarning("EmotionalManipulationScenario: Combined dim/highlight state could not keep the secondary button above the dim layer because no overlay was available.");
                return;
            }

            var canvasRoot = targets.Canvas.transform;
            var canvasBranch = FindDirectCanvasChild(button.transform, canvasRoot);
            if (!canvasBranch || canvasBranch == overlay.transform)
            {
                return;
            }

            if (_liftedCanvasBranch != canvasBranch)
            {
                RestoreLiftedCanvasBranch();
                _liftedCanvasBranch = canvasBranch;
                _liftedCanvasBranchSiblingIndex = canvasBranch.GetSiblingIndex();
            }

            canvasBranch.SetAsLastSibling();
        }

        private static Color DarkenWithOverlay(Color original, Color overlay)
        {
            float t = Mathf.Clamp01(overlay.a);
            var target = new Color(overlay.r, overlay.g, overlay.b, original.a);
            return Color.Lerp(original, target, t);
        }

        private void ApplyGraphicDim(Button button, Color overlay, Color backgroundColor, float textContrastLerp)
        {
            if (!button) return;

            float textLerp = Mathf.Clamp01(textContrastLerp);

            foreach (var graphic in button.GetComponentsInChildren<Graphic>(true))
            {
                if (!graphic) continue;
                var baseColor = _originalGraphicColors.TryGetValue(graphic, out var cached) ? cached : graphic.color;
                var darkened = DarkenWithOverlay(baseColor, overlay);

                if (graphic is TextMeshProUGUI || graphic is Text)
                {
                    darkened = Color.Lerp(darkened, backgroundColor, textLerp);
                }

                graphic.color = darkened;
            }
        }

        private Image EnsureCanvasOverlay(TargetRefs targets)
        {
            if (targets == null) return null;
            if (targets.CanvasOverlay) return targets.CanvasOverlay;
            if (!createCanvasOverlayIfMissing) return null;

            var hostCanvas = targets.Canvas;
            if (!hostCanvas)
            {
                if (!targets.CanvasGroup) return null;
                hostCanvas = targets.CanvasGroup.GetComponentInParent<Canvas>();
                targets.Canvas = hostCanvas;
            }

            if (!hostCanvas) return null;

            var img = ScenarioUtils.CreateCanvasDimOverlay(hostCanvas, "EmotionalDimOverlay");
            if (!img) return null;

            targets.CanvasOverlay = img;
            canvasOverlay = img;
            canvas = hostCanvas;
            targets.CreatedOverlay = true;
            _runtimeCanvasOverlay = img;
            if (!_originalCanvasOverlayColor.HasValue)
            {
                _originalCanvasOverlayColor = img.color;
            }

            return img;
        }

        private ColorBlock BuildOverrideColorBlock(ColorBlock template, Color baseColor)
        {
            var colors = template;
            colors.normalColor = baseColor;
            colors.highlightedColor = Color.Lerp(baseColor, Color.white, matchHighlightLerp);
            colors.pressedColor = Color.Lerp(baseColor, Color.black, matchPressedLerp);
            colors.selectedColor = Color.Lerp(baseColor, Color.white, matchHighlightLerp * 0.5f);

            float disabledAlpha = Mathf.Clamp01(matchDisabledAlpha);
            colors.disabledColor = new Color(baseColor.r, baseColor.g, baseColor.b, disabledAlpha);
            return colors;
        }

        private void PlayAudioCue(TargetRefs targets)
        {
            var source = EnsureAudioSource(targets);
            if (!source)
            {
                Debug.LogWarning("EmotionalManipulationScenario: AudioSource could not be resolved.");
                return;
            }

            if (!audioClip)
            {
                if (stopAudioWhenSilent)
                {
                    StopAudio();
                }

                Debug.LogWarning("EmotionalManipulationScenario: Audio clip missing for playback.");
                return;
            }

            source.clip = audioClip;
            source.loop = audioBehaviour == AudioBehaviour.Loop;

            if (audioBehaviour == AudioBehaviour.PlayOnce)
            {
                source.Stop();
                source.Play();
            }
            else if (!source.isPlaying)
            {
                source.Play();
            }
        }

        private AudioSource EnsureAudioSource(TargetRefs targets)
        {
            if (audioSource) return audioSource;

            Transform root = transform;
            if (targets != null && targets.Root)
            {
                root = targets.Root;
            }

            audioSource = root.GetComponent<AudioSource>();
            if (!audioSource)
            {
                audioSource = root.gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
            }

            return audioSource;
        }

        private void StopAudio()
        {
            if (audioSource && audioSource.isPlaying)
            {
                audioSource.Stop();
            }
        }

        private void RestoreLiftedCanvasBranch()
        {
            if (!_liftedCanvasBranch) return;

            var parent = _liftedCanvasBranch.parent;
            if (parent)
            {
                int siblingCount = parent.childCount;
                int targetIndex = _liftedCanvasBranchSiblingIndex;
                if (targetIndex < 0)
                {
                    targetIndex = siblingCount - 1;
                }

                _liftedCanvasBranch.SetSiblingIndex(Mathf.Clamp(targetIndex, 0, Mathf.Max(0, siblingCount - 1)));
            }

            _liftedCanvasBranch = null;
            _liftedCanvasBranchSiblingIndex = -1;
        }

        private static Transform FindDirectCanvasChild(Transform target, Transform canvasRoot)
        {
            if (!target || !canvasRoot) return null;

            Transform current = target;
            Transform candidate = null;
            while (current && current != canvasRoot)
            {
                candidate = current;
                current = current.parent;
            }

            return current == canvasRoot ? candidate : null;
        }

        private static void SetGraphicColor(Button button, Color color)
        {
            if (button && button.targetGraphic)
            {
                button.targetGraphic.color = color;
            }
        }

        private static void CopyTextColor(Button source, Button target)
        {
            if (!source || !target) return;

            var sourceTmp = source.GetComponentInChildren<TextMeshProUGUI>(true);
            var targetTmp = target.GetComponentInChildren<TextMeshProUGUI>(true);
            if (sourceTmp && targetTmp)
            {
                targetTmp.color = sourceTmp.color;
                return;
            }

            var sourceText = source.GetComponentInChildren<Text>(true);
            var targetText = target.GetComponentInChildren<Text>(true);
            if (sourceText && targetText)
            {
                targetText.color = sourceText.color;
            }
        }

        private static void AddButtonUnique(ICollection<Button> list, Button button)
        {
            if (list == null || button == null) return;
            if (!list.Contains(button)) list.Add(button);
        }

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

            _canvasFadeRoutine = StartCoroutine(FadeCanvas(target, overlay, targetAlpha, targetOverlayColor));
        }

        private IEnumerator FadeCanvas(CanvasGroup target, Image overlay, float targetAlpha, Color targetOverlayColor)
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

        private IEnumerator FadeSecondaryHighlight(Button button)
        {
            float duration = Mathf.Max(0.0001f, highlightFadeInDuration);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += ScenarioPlaybackClock.UnscaledDelta;
                float t = Mathf.Clamp01(elapsed / duration);
                var color = highlightBorderColor;
                color.a *= t;
                _outlineHighlighter.Apply(button, color, highlightBorderThickness * t);
                yield return null;
            }

            _outlineHighlighter.Apply(button, highlightBorderColor, highlightBorderThickness);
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
