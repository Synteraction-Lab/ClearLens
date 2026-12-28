using System.Collections.Generic;
using DarkPattern.Localization;
using UnityEngine;
using TMPro;

namespace DarkPattern.UI
{
    /// <summary>
    /// Singleton manager for the VR tooltip system.
    /// Handles showing/hiding tooltips for items and categories with smart priority logic.
    /// </summary>
        public class TooltipManager : MonoBehaviour
        {
            public static TooltipManager Instance { get; private set; }

            private const string LogPrefix = "[TooltipManager]";

            public struct TooltipRotationSettings
            {
                public bool allowX;
                public bool allowY;
                public bool allowZ;
                public Vector3 lockedEulerAngles;
                public bool useInitialRotationForLockedAxes;
            }

        [Header("Prefab Setup")]
        [Tooltip("The tooltip UI prefab to instantiate")]
        [SerializeField] private GameObject tooltipPrefab;

        [Header("Settings")]
        [SerializeField] private float fadeSpeed = 8f;
        [SerializeField] private float verticalOffset = 0.3f;
        [SerializeField] private float followSpeed = 5f;
        [SerializeField] private float hideDelay = 0.2f;

        [Header("Scenario Auto-Hide (Global)")]
        [Tooltip("When > 0, scenario-driven tooltips will auto-hide after this many seconds (overrides per-scenario durations). Set to 0 to disable global override and use per-scenario values.")]
        [SerializeField, Range(0f, 60f)] private float scenarioTooltipAutoHideSeconds = 10f;

        [Tooltip("When enabled, category tooltips stay at the first hovered item's position. When disabled, they jump to each newly hovered item.")]
        [SerializeField] private bool useStableCategoryPositioning = true;

        [Header("Positioning Mode")]
        [Tooltip("When enabled, tooltips appear between camera and object at optimal distance. When disabled, they appear at object position.")]
        [SerializeField] private bool useOptimalPositioning = true;

        [Tooltip("Minimum distance from camera for tooltip placement (meters)")]
        [Range(0.5f, 2.0f)]
        [SerializeField] private float minDistanceFromCamera = 1.0f;

        [Tooltip("Maximum distance from camera for tooltip placement (meters)")]
        [Range(1.0f, 3.5f)]
        [SerializeField] private float maxDistanceFromCamera = 2.0f;

        [Tooltip("Position along ray from camera to object (0 = at camera, 1 = at object)")]
        [Range(0f, 1f)]
        [SerializeField] private float positionAlongRay = 0.6f;

        [Tooltip("Keep standard object-anchored tooltips from dropping too far below the viewer height.")]
        [SerializeField] private bool clampMinimumHeightRelativeToCamera = true;

        [Tooltip("How far below the camera the tooltip is allowed to sit before it is lifted upward.")]
        [Range(0f, 1f)]
        [SerializeField] private float maxDropBelowCamera = 0.18f;

        [Header("Occlusion Handling")]
        [Tooltip("If enabled, a ray is cast from camera to tooltip and the tooltip is pulled toward the camera to sit in front of occluders.")]
        [SerializeField] private bool useOcclusionRaycast = false;

        [Tooltip("Layer mask used for occlusion raycasts.")]
        [SerializeField] private LayerMask occlusionLayerMask = ~0;

        [Tooltip("How far in front of the hit point (toward the camera) to place the tooltip when an occluder is detected.")]
        [SerializeField] private float occlusionPadding = 0.05f;

        [Tooltip("Maximum distance (meters) the tooltip can be pulled toward the camera to avoid occlusion. Set high to allow aggressive adjustment.")]
        [SerializeField] private float maxOcclusionPullTowardsCamera = 4f;

        [Tooltip("When enabled, the first occlusion-adjusted position is cached and reused instead of re-evaluating each frame.")]
        [SerializeField] private bool lockOcclusionAfterFirstHit = false;

        [Header("Critical Tooltip Escalation")]
        [Tooltip("If enabled, critical tooltips can switch to render-priority mode when repositioning still cannot keep them readable.")]
        [SerializeField] private bool usePriorityRenderingForCriticalTooltips = true;

        [Tooltip("Horizontal fallback offset applied to critical tooltips when they need a viewer-biased readable position.")]
        [Range(0f, 0.5f)]
        [SerializeField] private float criticalFallbackSideOffset = 0.22f;

        [Tooltip("Vertical fallback offset applied to critical tooltips when they need a viewer-biased readable position.")]
        [Range(-0.3f, 0.3f)]
        [SerializeField] private float criticalFallbackVerticalOffset = -0.02f;

        [Tooltip("Forward fallback offset applied to critical tooltips when they need a viewer-biased readable position.")]
        [Range(0.4f, 1.5f)]
        [SerializeField] private float criticalFallbackForwardOffset = 0.9f;

        [Header("Rotation Constraints")]
        [Tooltip("Allow billboard rotation around the X axis (disable to keep tooltip upright relative to ground).")]
        [SerializeField] private bool allowRotationX = true;

        [Tooltip("Allow billboard rotation around the Y axis (disable to keep original heading).")]
        [SerializeField] private bool allowRotationY = true;

        [Tooltip("Allow billboard rotation around the Z axis (disable to prevent roll).")]
        [SerializeField] private bool allowRotationZ = true;

        [Tooltip("Euler angles used when a rotation axis is disabled. Defaults keep tooltip upright (x=0,z=0).")]
        [SerializeField] private Vector3 lockedEulerAngles = new Vector3(0f, 0f, 0f);

        [Tooltip("If true, use the prefab's initial rotation for any locked axes instead of the custom values above.")]
        [SerializeField] private bool useInitialRotationForLockedAxes = false;

        [Header("Distance Scaling")]
        [Tooltip("When enabled, tooltip scales based on distance from camera for consistent perceived size")]
        [SerializeField] private bool useDistanceScaling = false;

        [Tooltip("Base scale of the tooltip (at 1 meter distance)")]
        [Range(0.0005f, 0.003f)]
        [SerializeField] private float baseScale = 0.001f;

        [Tooltip("Minimum scale multiplier to prevent tooltip from becoming too small")]
        [Range(0.3f, 1f)]
        [SerializeField] private float minScaleMultiplier = 0.5f;

        [Header("Tooltip Data")]
        [SerializeField] private List<TooltipData> categoryTooltips = new List<TooltipData>();

        // Runtime UI components (cached after prefab instantiation)
        private GameObject _tooltipInstance;
        private Canvas _tooltipCanvas;
        private CanvasGroup _tooltipCanvasGroup;
        private TextMeshProUGUI _titleText;
        private TextMeshProUGUI _descriptionText;
        private RectTransform _cardPanel;
        private Vector2 _cardBaseSize;
        private SpatialUIVisibilityController _visibilityController;
        private Vector3 _initialEulerAngles;

        // Runtime state
        private Transform _camera;
        private Vector3 _baseTargetPosition;
        private Vector3 _targetPosition;
        private bool _occlusionLocked;
        private Vector3 _lockedOcclusionPosition;
        private bool _isVisible;
        private bool _tooltipsEnabled = true;
        private bool _currentTooltipIsCritical;
        private bool _priorityRenderingActive;
        private Vector3 _currentTooltipAnchorPosition;

        // Category hover tracking
        private Dictionary<int, int> _categoryHoverCounts = new Dictionary<int, int>();
        private Dictionary<int, TooltipData> _categoryDataLookup = new Dictionary<int, TooltipData>();
        private HashSet<int> _disabledCategories = new HashSet<int>();
        private Dictionary<int, Vector3> _categoryTooltipPositions = new Dictionary<int, Vector3>();

        // Currently showing tooltip info
        private int _currentCategoryId = -1;
        private Item _currentItem = null;
        private readonly HashSet<int> _selectionHideSuppressedItemIds = new HashSet<int>();
        private bool _useViewerAnchoredPlacement;
        private Transform _viewerPlacementAnchor;
        private Vector3 _viewerPlacementOffset;
        private bool _viewerPlacementKeepUpright;
        private bool _tooltipPositionFrozen;

        private void Awake()
        {
            // Singleton setup
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning($"{LogPrefix} Duplicate instance on '{name}' destroyed; existing instance is on '{Instance.name}'.");
                Destroy(gameObject);
                return;
            }
            Instance = this;
            Debug.Log($"{LogPrefix} Instance created on GameObject '{name}'.");

            // Instantiate tooltip from prefab and cache components
            InstantiateTooltipUI();

            // Build category lookup dictionary
            BuildCategoryLookup();
            DarkPatternLocalizationService.LocaleChanged += HandleLocaleChanged;
        }

        private void OnDestroy()
        {
            DarkPatternLocalizationService.LocaleChanged -= HandleLocaleChanged;
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void InstantiateTooltipUI()
        {
            if (tooltipPrefab == null)
            {
                Debug.LogError($"{LogPrefix} No tooltip prefab assigned!");
                return;
            }

            // Instantiate the tooltip prefab as child of this manager
            _tooltipInstance = Instantiate(tooltipPrefab, transform);
            _tooltipInstance.name = "TooltipCanvas";
            Debug.Log($"{LogPrefix} Tooltip prefab instantiated as '{_tooltipInstance.name}'.");
            _initialEulerAngles = _tooltipInstance.transform.eulerAngles;

            // Cache Canvas components
            _tooltipCanvas = _tooltipInstance.GetComponent<Canvas>();
            _tooltipCanvasGroup = _tooltipInstance.GetComponent<CanvasGroup>();

            if (_tooltipCanvas == null)
            {
                Debug.LogError($"{LogPrefix} Tooltip prefab must have a Canvas component!");
                return;
            }

            // Find and cache text components
            Transform backgroundPanel = _tooltipInstance.transform.Find("BackgroundPanel");
            if (backgroundPanel != null)
            {
                _cardPanel = backgroundPanel as RectTransform;
                if (_cardPanel != null)
                    _cardBaseSize = _cardPanel.sizeDelta;

                Transform titleTransform = backgroundPanel.Find("TitleText");
                Transform descTransform = backgroundPanel.Find("DescriptionText");

                if (titleTransform != null)
                    _titleText = titleTransform.GetComponent<TextMeshProUGUI>();

                if (descTransform != null)
                    _descriptionText = descTransform.GetComponent<TextMeshProUGUI>();
            }

            // Log warnings for missing components
            if (_titleText == null)
                Debug.LogWarning($"{LogPrefix} TitleText not found in tooltip prefab!");

            if (_descriptionText == null)
                Debug.LogWarning($"{LogPrefix} DescriptionText not found in tooltip prefab!");

            // Force world-space so rotation/billboard works
            if (_tooltipCanvas != null && _tooltipCanvas.renderMode != RenderMode.WorldSpace)
            {
                Debug.LogWarning($"{LogPrefix} Tooltip canvas render mode was '{_tooltipCanvas.renderMode}', switching to WorldSpace for billboard support.");
                _tooltipCanvas.renderMode = RenderMode.WorldSpace;
            }
            if (_tooltipCanvas != null && _tooltipCanvas.worldCamera == null && Camera.main != null)
            {
                _tooltipCanvas.worldCamera = Camera.main;
            }

            _visibilityController = _tooltipInstance.GetComponent<SpatialUIVisibilityController>();
            if (_visibilityController == null)
            {
                _visibilityController = _tooltipInstance.AddComponent<SpatialUIVisibilityController>();
            }

            _visibilityController.Configure(SpatialUIVisibilityClass.ContextualAssistance, usePriorityRendering: false);
        }

        private void Start()
        {
            _camera = Camera.main?.transform;
            if (_camera == null)
            {
                Debug.LogError($"{LogPrefix} No main camera found! Tooltips will not face the camera.");
            }
            else
            {
                Debug.Log($"{LogPrefix} Using main camera '{_camera.name}'.");
            }

            if (_tooltipCanvas != null && _tooltipCanvas.worldCamera == null && _camera != null)
            {
                _tooltipCanvas.worldCamera = _camera.GetComponent<Camera>();
            }

            // Initialize UI state
            if (_tooltipCanvasGroup != null)
            {
                _tooltipCanvasGroup.alpha = 0f;
            }
            if (_tooltipCanvas != null)
            {
                _tooltipCanvas.enabled = false;
            }

            Debug.Log($"{LogPrefix} Initialized. CanvasGroup={(_tooltipCanvasGroup != null)}, CanvasEnabledInitially={(_tooltipCanvas != null && _tooltipCanvas.enabled)}");
        }

        private void LateUpdate()
        {
            if (!_tooltipCanvas || !_tooltipCanvas.enabled) return;
            if (!_tooltipInstance) return;

            EnsureCamera();
            FaceTooltipToCamera();
            ApplyDistanceScaling();

            if (_useViewerAnchoredPlacement && !_tooltipPositionFrozen)
            {
                _baseTargetPosition = ResolveViewerAnchoredPosition();
            }

            if (_tooltipPositionFrozen)
            {
                _targetPosition = _baseTargetPosition;
            }
            else
            {
                _targetPosition = ResolvePresentationTargetPosition(_baseTargetPosition);

                if (!_useViewerAnchoredPlacement)
                {
                    _targetPosition = ClampMinimumHeightRelativeToCamera(_targetPosition);
                }
            }

            // Smooth position following
            _tooltipInstance.transform.position = Vector3.Lerp(_tooltipInstance.transform.position, _targetPosition, DarkPattern.Scenarios.ScenarioPlaybackClock.Delta * followSpeed);

            // Fade animation
            float targetAlpha = _isVisible ? 1f : 0f;
            _tooltipCanvasGroup.alpha = Mathf.Lerp(_tooltipCanvasGroup.alpha, targetAlpha, DarkPattern.Scenarios.ScenarioPlaybackClock.Delta * fadeSpeed);

            // Disable canvas when fully transparent
            if (!_isVisible && _tooltipCanvasGroup.alpha < 0.01f)
            {
                _tooltipCanvas.enabled = false;
                // Only log when actually turning off
                Debug.Log($"{LogPrefix} Canvas disabled after fade-out.");
            }
        }

        #region Public API

        /// <summary>
        /// Called when an item starts being hovered
        /// </summary>
        public void OnItemHoverEnter(Item item, int categoryId)
        {
            Debug.Log($"{LogPrefix} OnItemHoverEnter item='{item.name}', categoryId={categoryId}, tooltipsEnabled={_tooltipsEnabled}");

            if (!_tooltipsEnabled || _disabledCategories.Contains(categoryId)) return;

            // Data validation - check if there's any tooltip data to show
            bool hasCustomTooltip = !string.IsNullOrEmpty(item.customTooltipTitle);
            bool hasCategoryData = _categoryDataLookup.ContainsKey(categoryId);

            // If no data available at all, don't show tooltip
            if (!hasCustomTooltip && !hasCategoryData)
            {
                Debug.Log($"{LogPrefix} No tooltip data for item='{item.name}', categoryId={categoryId} (no custom title and no category data).");
                return; // Silently ignore - no tooltip data available
            }

            // Track hover count for this category
            _categoryHoverCounts.TryAdd(categoryId, 0);

            _categoryHoverCounts[categoryId]++;

            // First item in category being hovered - show tooltip
            if (_categoryHoverCounts[categoryId] == 1)
            {
                // Check if item has custom tooltip, otherwise show category tooltip
                if (hasCustomTooltip)
                {
                    Debug.Log($"{LogPrefix} Showing ITEM tooltip for '{item.name}'.");
                    ShowItemTooltip(item);
                }
                else if (hasCategoryData)
                {
                    if (useStableCategoryPositioning)
                    {
                        // Store the first item's position for stable category tooltip
                        _categoryTooltipPositions[categoryId] = item.transform.position;
                        Debug.Log($"{LogPrefix} Showing CATEGORY tooltip for categoryId={categoryId} at stable position {item.transform.position}.");
                        ShowCategoryTooltip(categoryId, _categoryTooltipPositions[categoryId]);
                    }
                    else
                    {
                        // Original behavior - tooltip at current item
                        Debug.Log($"{LogPrefix} Showing CATEGORY tooltip for categoryId={categoryId} at dynamic position {item.transform.position}.");
                        ShowCategoryTooltip(categoryId, item.transform.position);
                    }
                }
            }
            // Multiple items in same category - always show category tooltip
            else if (_categoryHoverCounts[categoryId] > 1 && _currentItem != null)
            {
                // Switch from item tooltip to category tooltip (only if category data exists)
                if (hasCategoryData)
                {
                    if (useStableCategoryPositioning)
                    {
                        // Use the stored position if available, otherwise use current item position
                        Vector3 tooltipPosition = _categoryTooltipPositions.ContainsKey(categoryId)
                            ? _categoryTooltipPositions[categoryId]
                            : item.transform.position;

                        // Store position if not already stored (edge case)
                        if (!_categoryTooltipPositions.ContainsKey(categoryId))
                        {
                            _categoryTooltipPositions[categoryId] = item.transform.position;
                        }

                        ShowCategoryTooltip(categoryId, tooltipPosition);
                    }
                    else
                    {
                        // Original behavior - tooltip jumps to latest hovered item
                        ShowCategoryTooltip(categoryId, item.transform.position);
                    }
                }
            }
        }

        /// <summary>
        /// Called when an item stops being hovered
        /// </summary>
        public void OnItemHoverExit(Item item, int categoryId)
        {
            Debug.Log($"{LogPrefix} OnItemHoverExit item='{item?.name}', categoryId={categoryId}");

            if (!_categoryHoverCounts.ContainsKey(categoryId)) return;

            _categoryHoverCounts[categoryId]--;

            // Last item in category stopped hovering - hide tooltip
            if (_categoryHoverCounts[categoryId] <= 0)
            {
                _categoryHoverCounts[categoryId] = 0;

                // Clear the stored position for this category so it resets next time
                // Only clear if using stable positioning
                if (useStableCategoryPositioning)
                {
                    _categoryTooltipPositions.Remove(categoryId);
                }

                Debug.Log($"{LogPrefix} Last hover in categoryId={categoryId} ended. Scheduling HideTooltipDelayed().");
                HideTooltipDelayed();
            }
        }

        /// <summary>
        /// Manually show a category tooltip
        /// </summary>
        public void ShowCategoryTooltip(int categoryId, Vector3 worldPosition)
        {
            Debug.Log($"{LogPrefix} ShowCategoryTooltip categoryId={categoryId} at position={worldPosition}");

            if (!_tooltipsEnabled || _disabledCategories.Contains(categoryId)) return;

            if (_categoryDataLookup.TryGetValue(categoryId, out TooltipData data))
            {
                _currentCategoryId = categoryId;
                _currentItem = null;
                string title = DarkPatternLocalizationService.GetString(
                    DarkPatternLocalizationService.ScenariosTableName,
                    $"tooltip.category.{categoryId}.title",
                    data.title);
                string description = DarkPatternLocalizationService.GetString(
                    DarkPatternLocalizationService.ScenariosTableName,
                    $"tooltip.category.{categoryId}.description",
                    data.description);
                ShowTooltip(title, description, worldPosition);
            }
            else
            {
                Debug.LogWarning($"{LogPrefix} No tooltip data found for category {categoryId}");
            }
        }

        /// <summary>
        /// Manually show an item-specific tooltip
        /// </summary>
        public void ShowItemTooltip(Item item)
        {
            Debug.Log($"{LogPrefix} ShowItemTooltip item='{item.name}'");

            if (!_tooltipsEnabled || item == null) return;

            _currentItem = item;
            _currentCategoryId = -1;

            string title = item.GetTooltipDisplayName(preferCustomTitle: true);
            string description = DarkPatternLocalizationService.GetItemTooltipDescription(item, item.customTooltipDescription);

            ShowTooltip(title, description, item.transform.position);
        }

        private void HandleLocaleChanged()
        {
            HideTooltip();
        }

        /// <summary>
        /// Immediately hide the tooltip
        /// </summary>
        public void HideTooltip()
        {
            Debug.Log($"{LogPrefix} HideTooltip called.");

            _isVisible = false;
            _currentCategoryId = -1;
            _currentItem = null;
            _occlusionLocked = false;
            _currentTooltipIsCritical = false;
            _tooltipPositionFrozen = false;
            SetPriorityRendering(false);
            ClearViewerAnchoredPlacement();
        }

        public void HideTooltipFromItemSelection(Item item)
        {
            if (item != null && _selectionHideSuppressedItemIds.Contains(item.GetInstanceID()))
            {
                Debug.Log($"{LogPrefix} HideTooltipFromItemSelection suppressed for item '{item.name}'.");
                return;
            }

            HideTooltip();
        }

        public void SetItemSelectionHideSuppressed(Item item, bool suppressed)
        {
            if (item == null) return;

            int itemId = item.GetInstanceID();
            if (suppressed)
            {
                _selectionHideSuppressedItemIds.Add(itemId);
            }
            else
            {
                _selectionHideSuppressedItemIds.Remove(itemId);
            }
        }

        /// <summary>
        /// Hide tooltip after a delay
        /// </summary>
        public void HideTooltipDelayed()
        {
            Debug.Log($"{LogPrefix} HideTooltipDelayed scheduled (delay={hideDelay}).");

            CancelInvoke(nameof(HideTooltip));
            Invoke(nameof(HideTooltip), hideDelay);
        }

        /// <summary>
        /// Enable or disable all tooltips globally
        /// </summary>
        public void SetEnabled(bool enabled)
        {
            Debug.Log($"{LogPrefix} SetEnabled({enabled})");

            _tooltipsEnabled = enabled;
            if (!enabled)
            {
                HideTooltip();
                _categoryHoverCounts.Clear();
            }
        }

        /// <summary>
        /// Enable or disable tooltips for a specific category
        /// </summary>
        public void SetCategoryEnabled(int categoryId, bool enabled)
        {
            Debug.Log($"{LogPrefix} SetCategoryEnabled(categoryId={categoryId}, enabled={enabled})");

            if (enabled)
                _disabledCategories.Remove(categoryId);
            else
            {
                _disabledCategories.Add(categoryId);

                // Hide tooltip if currently showing this category
                if (_currentCategoryId == categoryId)
                {
                    HideTooltip();
                }
            }
        }

        /// <summary>
        /// Check if tooltips are globally enabled
        /// </summary>
        public bool IsEnabled() => _tooltipsEnabled;

        /// <summary>
        /// Check if a specific category's tooltips are enabled
        /// </summary>
        public bool IsCategoryEnabled(int categoryId) => !_disabledCategories.Contains(categoryId);

        /// <summary>
        /// Set whether category tooltips use stable positioning (stay at first item) or dynamic positioning (jump to latest item)
        /// </summary>
        public void SetStableCategoryPositioning(bool enableStable)
        {
            useStableCategoryPositioning = enableStable;

            // Clear stored positions when switching to dynamic mode
            if (!enableStable)
            {
                _categoryTooltipPositions.Clear();
            }
        }

        /// <summary>
        /// Get whether stable category positioning is enabled
        /// </summary>
        public bool GetStableCategoryPositioning() => useStableCategoryPositioning;

        /// <summary>
        /// Makes the card taller when the description needs more lines than the prefab size has room for.
        /// Cards whose text already fits keep the prefab size.
        /// </summary>
        private void FitCardToText()
        {
            if (!_cardPanel || !_descriptionText) return;

            _cardPanel.sizeDelta = _cardBaseSize;
            Rect textArea = _descriptionText.rectTransform.rect;
            float neededHeight = _descriptionText.GetPreferredValues(_descriptionText.text, textArea.width, Mathf.Infinity).y;
            float extraHeight = Mathf.Max(0f, Mathf.Ceil(neededHeight - textArea.height));

            Vector2 cardSize = _cardBaseSize + new Vector2(0f, extraHeight);
            _cardPanel.sizeDelta = cardSize;
            if (_tooltipInstance && _tooltipInstance.transform is RectTransform canvasRect)
                canvasRect.sizeDelta = cardSize;
        }

        /// <summary>
        /// Manually show a tooltip with custom content
        /// </summary>
        public void ShowTooltip(string title, string description, Vector3 worldPosition, bool critical = false)
        {
            Debug.Log($"{LogPrefix} ShowTooltip title='{title}', descLength={(description != null ? description.Length : 0)}, position={worldPosition}, critical={critical}");
            ClearViewerAnchoredPlacement();
            _currentTooltipIsCritical = critical;
            _tooltipPositionFrozen = false;
            _currentTooltipAnchorPosition = worldPosition;
            SetPriorityRendering(false);

            EnsureCamera();

            if (_titleText)
                _titleText.text = title;

            if (_descriptionText)
                _descriptionText.text = description;

            FitCardToText();

            // Calculate tooltip position based on positioning mode
            if (useOptimalPositioning && _camera != null)
            {
                // Calculate direction from camera to object
                Vector3 direction = (worldPosition - _camera.position).normalized;
                float totalDistance = Vector3.Distance(_camera.position, worldPosition);

                // Position at percentage along ray, clamped to readable range
                float targetDistance = Mathf.Clamp(
                    totalDistance * positionAlongRay,
                    minDistanceFromCamera,
                    maxDistanceFromCamera
                );

                // Position tooltip between camera and object
                _targetPosition = _camera.position + (direction * targetDistance);

                // Still apply vertical offset if desired
                _targetPosition += Vector3.up * verticalOffset;

                Debug.Log($"{LogPrefix} Optimal positioning: distance={targetDistance:F2}m (total={totalDistance:F2}m)");
            }
            else
            {
                // Classic positioning - at object position plus vertical offset
                _targetPosition = worldPosition + Vector3.up * verticalOffset;
                Debug.Log($"{LogPrefix} Classic positioning at object position");
            }

            _baseTargetPosition = _targetPosition;
            _occlusionLocked = false;
            _targetPosition = ResolvePresentationTargetPosition(_baseTargetPosition);

            _targetPosition = ClampMinimumHeightRelativeToCamera(_targetPosition);

            if (_tooltipCanvas && _tooltipInstance)
            {
                _tooltipCanvas.enabled = true;
                _tooltipInstance.transform.position = _targetPosition; // Set initial position immediately
                FaceTooltipToCamera();
                Debug.Log($"{LogPrefix} TooltipCanvas enabled at position={_targetPosition}");
            }

            _isVisible = true;
            CancelInvoke(nameof(HideTooltip)); // Cancel any pending hide
        }

        /// <summary>
        /// Shows a tooltip that stays offset from the viewer and updates continuously while visible.
        /// Useful for tutorial/demo messaging that should not block the center of the view.
        /// </summary>
        public void ShowViewerAnchoredTooltip(string title, string description, Transform viewerAnchor, Vector3 viewerOffset, bool keepUpright = true)
        {
            Debug.Log($"{LogPrefix} ShowViewerAnchoredTooltip title='{title}', viewerOffset={viewerOffset}");

            EnsureCamera();

            _viewerPlacementAnchor = viewerAnchor;
            _viewerPlacementOffset = viewerOffset;
            _viewerPlacementKeepUpright = keepUpright;
            _useViewerAnchoredPlacement = true;
            _currentTooltipIsCritical = false;
            _tooltipPositionFrozen = false;
            SetPriorityRendering(false);

            if (_titleText)
                _titleText.text = title;

            if (_descriptionText)
                _descriptionText.text = description;

            FitCardToText();

            _baseTargetPosition = ResolveViewerAnchoredPosition();
            _targetPosition = _baseTargetPosition;
            _occlusionLocked = false;

            if (_tooltipCanvas && _tooltipInstance)
            {
                _tooltipCanvas.enabled = true;
                _tooltipInstance.transform.position = _targetPosition;
                FaceTooltipToCamera();
                Debug.Log($"{LogPrefix} Viewer-anchored tooltip enabled at position={_targetPosition}");
            }

            _isVisible = true;
            CancelInvoke(nameof(HideTooltip));
        }

        /// <summary>
        /// Freezes the current viewer-anchored tooltip at its current world position.
        /// The tooltip remains visible and can still face the camera, but it no longer follows the viewer.
        /// </summary>
        public void FreezeViewerAnchoredTooltip()
        {
            if (!_tooltipInstance || !_useViewerAnchoredPlacement)
            {
                return;
            }

            _baseTargetPosition = _tooltipInstance.transform.position;
            _targetPosition = _baseTargetPosition;
            _tooltipPositionFrozen = true;
            ClearViewerAnchoredPlacement();
            SetPriorityRendering(false);
            Debug.Log($"{LogPrefix} Viewer-anchored tooltip frozen at position={_baseTargetPosition}");
        }

        public void ShowCriticalTooltip(string title, string description, Vector3 worldPosition)
        {
            ShowTooltip(title, description, worldPosition, critical: true);
        }

        /// <summary>
        /// Resolves the tooltip auto-hide duration for scenarios, applying the global override when enabled.
        /// </summary>
        /// <param name="localSeconds">Scenario's local duration setting (used only when global override is disabled).</param>
        /// <param name="disableAutoHide">If true, auto-hide is disabled for this scenario.</param>
        /// <returns>Effective duration in seconds. 0 means "do not auto-hide".</returns>
        public float ResolveScenarioAutoHideSeconds(float localSeconds, bool disableAutoHide)
        {
            if (disableAutoHide) return 0f;

            if (scenarioTooltipAutoHideSeconds > 0f)
            {
                return scenarioTooltipAutoHideSeconds;
            }

            return Mathf.Max(0f, localSeconds);
        }

        public TooltipRotationSettings GetRotationSettings()
        {
            return new TooltipRotationSettings
            {
                allowX = allowRotationX,
                allowY = allowRotationY,
                allowZ = allowRotationZ,
                lockedEulerAngles = lockedEulerAngles,
                useInitialRotationForLockedAxes = useInitialRotationForLockedAxes
            };
        }

        public void SetRotationSettings(TooltipRotationSettings settings)
        {
            allowRotationX = settings.allowX;
            allowRotationY = settings.allowY;
            allowRotationZ = settings.allowZ;
            lockedEulerAngles = settings.lockedEulerAngles;
            useInitialRotationForLockedAxes = settings.useInitialRotationForLockedAxes;
        }

        #endregion

        #region Private Methods

        private void BuildCategoryLookup()
        {
            _categoryDataLookup.Clear();
            foreach (var data in categoryTooltips)
            {
                if (data != null)
                {
                    _categoryDataLookup[data.categoryId] = data;
                }
            }

            Debug.Log($"{LogPrefix} BuildCategoryLookup complete. Categories loaded: {_categoryDataLookup.Count}");
        }

        private void EnsureCamera()
        {
            var mainCam = Camera.main;
            if (!mainCam) return;

            bool cameraChanged = _camera == null || _camera != mainCam.transform;
            if (cameraChanged)
            {
                _camera = mainCam.transform;
                Debug.Log($"{LogPrefix} Camera reference refreshed from Camera.main '{mainCam.name}'.");
            }

            if (_tooltipCanvas != null && _tooltipCanvas.worldCamera != mainCam)
            {
                _tooltipCanvas.worldCamera = mainCam;
            }
        }

        private void FaceTooltipToCamera()
        {
            if (_tooltipInstance == null) return;
            EnsureCamera();
            if (_camera == null) return;

            Vector3 toCamera = _camera.position - _tooltipInstance.transform.position;
            if (toCamera.sqrMagnitude < 0.0001f) return;

            Quaternion lookRotation = Quaternion.LookRotation(toCamera.normalized, _camera.up);
            Vector3 lockEuler = useInitialRotationForLockedAxes ? _initialEulerAngles : lockedEulerAngles;
            Vector3 euler = lookRotation.eulerAngles;

            if (!allowRotationX) euler.x = lockEuler.x;
            if (!allowRotationY) euler.y = lockEuler.y;
            if (!allowRotationZ) euler.z = lockEuler.z;

            _tooltipInstance.transform.rotation = Quaternion.Euler(euler);
        }

        private void ApplyDistanceScaling()
        {
            if (!useDistanceScaling || _camera == null || _tooltipInstance == null) return;

            float distance = Vector3.Distance(_tooltipInstance.transform.position, _camera.position);
            float scaleMultiplier = Mathf.Max(minScaleMultiplier, distance);
            float finalScale = baseScale * scaleMultiplier;
            _tooltipInstance.transform.localScale = Vector3.one * finalScale;
        }

        private Vector3 ResolvePresentationTargetPosition(Vector3 desiredBasePosition)
        {
            if (_useViewerAnchoredPlacement)
            {
                SetPriorityRendering(false);
                return desiredBasePosition;
            }

            if (_currentTooltipIsCritical)
            {
                Vector3 criticalPosition = ResolveCriticalTooltipPosition(desiredBasePosition, out bool usePriorityRendering);
                SetPriorityRendering(usePriorityRendering);
                return criticalPosition;
            }

            if (useOcclusionRaycast && lockOcclusionAfterFirstHit && _occlusionLocked)
            {
                SetPriorityRendering(false);
                return _lockedOcclusionPosition;
            }

            Vector3 adjustedPosition = GetOcclusionAdjustedPosition(desiredBasePosition, useOcclusionRaycast, out bool hit);
            if (useOcclusionRaycast && lockOcclusionAfterFirstHit && hit)
            {
                _occlusionLocked = true;
                _lockedOcclusionPosition = adjustedPosition;
            }

            SetPriorityRendering(false);
            return adjustedPosition;
        }

        private Vector3 ResolveCriticalTooltipPosition(Vector3 desiredBasePosition, out bool usePriorityRendering)
        {
            usePriorityRendering = false;

            Vector3 adjustedBase = GetOcclusionAdjustedPosition(desiredBasePosition, enableRaycast: true, out bool baseOccluded);
            if (!baseOccluded)
            {
                return adjustedBase;
            }

            Vector3 fallbackPosition = ResolveCriticalFallbackPosition();
            Vector3 adjustedFallback = GetOcclusionAdjustedPosition(fallbackPosition, enableRaycast: true, out bool fallbackOccluded);
            if (!fallbackOccluded)
            {
                return adjustedFallback;
            }

            usePriorityRendering = usePriorityRenderingForCriticalTooltips;
            return fallbackPosition;
        }

        private Vector3 ResolveCriticalFallbackPosition()
        {
            Transform viewer = ResolveViewerPlacementAnchor();
            if (viewer == null)
            {
                return _baseTargetPosition;
            }

            float sideSign = 1f;
            Vector3 localTarget = viewer.InverseTransformPoint(_currentTooltipAnchorPosition);
            if (Mathf.Abs(localTarget.x) > 0.01f)
            {
                sideSign = Mathf.Sign(localTarget.x);
            }

            Vector3 fallbackOffset = new Vector3(
                Mathf.Abs(criticalFallbackSideOffset) * sideSign,
                criticalFallbackVerticalOffset,
                criticalFallbackForwardOffset);

            Vector3 forward = Vector3.ProjectOnPlane(viewer.forward, Vector3.up);
            if (forward.sqrMagnitude <= 0.0001f)
            {
                forward = Vector3.forward;
            }
            else
            {
                forward.Normalize();
            }

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            return viewer.position + (right * fallbackOffset.x) + (Vector3.up * fallbackOffset.y) + (forward * fallbackOffset.z);
        }

        private void SetPriorityRendering(bool enabled)
        {
            if (_priorityRenderingActive == enabled)
            {
                return;
            }

            _priorityRenderingActive = enabled;
            if (_visibilityController != null)
            {
                _visibilityController.SetPriorityRendering(enabled);
            }
        }

        private Vector3 GetOcclusionAdjustedPosition(Vector3 desiredWorldPosition, bool enableRaycast, out bool occlusionHit)
        {
            occlusionHit = false;
            if (!enableRaycast || _camera == null) return desiredWorldPosition;

            Vector3 cameraPos = _camera.position;
            Vector3 toTooltip = desiredWorldPosition - cameraPos;
            float desiredDistance = toTooltip.magnitude;
            if (desiredDistance < 0.0001f) return desiredWorldPosition;

            Vector3 direction = toTooltip / desiredDistance;
            Ray ray = new Ray(cameraPos, direction);

            if (Physics.Raycast(ray, out RaycastHit hit, desiredDistance, occlusionLayerMask, QueryTriggerInteraction.Ignore))
            {
                occlusionHit = true;
                float targetDistance = Mathf.Max(hit.distance - occlusionPadding, 0.05f);

                if (maxOcclusionPullTowardsCamera > 0f)
                {
                    float minDistanceAllowed = desiredDistance - maxOcclusionPullTowardsCamera;
                    targetDistance = Mathf.Max(targetDistance, minDistanceAllowed);
                }

                return cameraPos + direction * Mathf.Clamp(targetDistance, 0.01f, desiredDistance);
            }

            return desiredWorldPosition;
        }

        private Vector3 ClampMinimumHeightRelativeToCamera(Vector3 desiredWorldPosition)
        {
            if (!clampMinimumHeightRelativeToCamera || _camera == null)
            {
                return desiredWorldPosition;
            }

            float minY = _camera.position.y - maxDropBelowCamera;
            if (desiredWorldPosition.y < minY)
            {
                desiredWorldPosition.y = minY;
            }

            return desiredWorldPosition;
        }

        private void ClearViewerAnchoredPlacement()
        {
            _useViewerAnchoredPlacement = false;
            _viewerPlacementAnchor = null;
            _viewerPlacementOffset = Vector3.zero;
            _viewerPlacementKeepUpright = false;
        }

        private Vector3 ResolveViewerAnchoredPosition()
        {
            Transform viewer = ResolveViewerPlacementAnchor();
            if (viewer == null)
            {
                return _baseTargetPosition;
            }

            if (!_viewerPlacementKeepUpright)
            {
                return viewer.TransformPoint(_viewerPlacementOffset);
            }

            Vector3 forward = Vector3.ProjectOnPlane(viewer.forward, Vector3.up);
            if (forward.sqrMagnitude <= 0.0001f)
            {
                forward = Vector3.forward;
            }
            else
            {
                forward.Normalize();
            }

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            return viewer.position + (right * _viewerPlacementOffset.x) + (Vector3.up * _viewerPlacementOffset.y) + (forward * _viewerPlacementOffset.z);
        }

        private Transform ResolveViewerPlacementAnchor()
        {
            if (_viewerPlacementAnchor != null)
            {
                return _viewerPlacementAnchor;
            }

            EnsureCamera();
            return _camera;
        }

        /// <summary>
        /// Add or update category tooltip data at runtime
        /// </summary>
        public void RegisterCategoryTooltip(TooltipData data)
        {
            if (data != null)
            {
                _categoryDataLookup[data.categoryId] = data;

                // Also update the serialized list if not present
                if (!categoryTooltips.Contains(data))
                {
                    categoryTooltips.Add(data);
                }
            }
        }

        #endregion

        #region Editor Helpers

        private void OnValidate()
        {
            // Rebuild lookup when data changes in editor
            if (Application.isPlaying)
            {
                BuildCategoryLookup();
            }
        }

        #endregion
    }
}
