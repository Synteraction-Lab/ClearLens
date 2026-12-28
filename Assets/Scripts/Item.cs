using UnityEngine;
using DarkPattern;
using DarkPattern.Localization;
using DarkPattern.UI;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using System;

public class Item : OutlinedBehaviour
{
    [HideInInspector] public Renderer Renderer;
    [HideInInspector] public VisualEffectState EffectState;

    [Header("Tooltip Settings")]
    [Tooltip("Custom tooltip title for this specific item (leave empty to use category tooltip)")]
    public string customTooltipTitle = "";

    [Tooltip("Custom tooltip description for this specific item")]
    [TextArea(2, 4)]
    public string customTooltipDescription = "";

    [Tooltip("Disable tooltip for this specific item")]
    public bool disableTooltip = false;

    [Header("Price Tag")]
    [Tooltip("Legacy migration field. Runtime display names are resolved from productId through localization.")]
    [SerializeField, HideInInspector] private string priceTagNameOverride = "";

    [Tooltip("Stable per-item numeric identifier used when identical price tag names need disambiguation.")]
    [SerializeField, HideInInspector] private int stablePriceTagId = 0;

    [SerializeField, HideInInspector] private string stablePriceTagGuid = "";
    [SerializeField, HideInInspector] private int stablePriceTagIdVersion = 0;
    [SerializeField, HideInInspector] private string stablePriceTagAssignedBaseName = "";

    [Tooltip("Stable machine-readable product identifier used by cart exports.")]
    [SerializeField] private string productId = "";

    [Header("Pricing")]
    [Tooltip("Original/sticker price before any discounts")]
    [SerializeField] private float originalPrice = 0f;

    [Tooltip("Discount as a percentage (0.2 = 20% off)")]
    [Range(0f, 1f)]
    [SerializeField] private float discount = 0f;

    [Tooltip("Optional discounted price override. When enabled, this value is used instead of the percentage discount and also drives the effective discount percentage.")]
    [SerializeField] private bool overrideDiscountedPrice = false;

    [Tooltip("Discounted price used when the override is enabled.")]
    [SerializeField, Min(0f)] private float discountedPriceOverride = 0f;

    [Header("Unit Price Normalization")]
    [Tooltip("Optional package weight in grams used by UnitPriceNormalizationScenario. Leave at 0 to use the scenario fallback weight.")]
    [SerializeField, Min(0f)] private float weightGrams = 0f;

    // Pricing helpers
    public float OriginalPrice => originalPrice;
    public float Discount => CalculateEffectiveDiscount();
    public float DiscountedPrice => CalculateEffectiveDiscountedPrice();
    public bool HasDiscountedPriceOverride => overrideDiscountedPrice;
    public float DiscountedPriceOverride => Mathf.Max(0f, discountedPriceOverride);
    public float WeightGrams => Mathf.Max(0f, weightGrams);
    public bool HasWeightGrams => WeightGrams > 0f;
    public int StablePriceTagId => stablePriceTagId;
    public string StablePriceTagGuid => stablePriceTagGuid;
    public int StablePriceTagIdVersion => stablePriceTagIdVersion;
    public string StablePriceTagAssignedBaseName => stablePriceTagAssignedBaseName;
    public string ProductId => string.IsNullOrWhiteSpace(productId) ? string.Empty : productId.Trim();
    public bool HasProductId => !string.IsNullOrWhiteSpace(ProductId);

    // Meta Interaction (Ray-based)
    private RayInteractable _rayInteractable;
    private ItemCategory _parentCategory;
    private int _categoryId = 0;

    // Cached class name extracted from GameObject name (prefix before '_')
    private string _className;

    // Outline configuration
    private static readonly Color OutlineColor = new Color(1f, 1f, 1f); // White
    private const float OutlineWidth = 3f;

    // Hover timing with grace period (anti-jitter)
    private float _hoverStartTime = 0f;
    private float _lastHoverExitTime = 0f;
    private bool _isCurrentlyHovering = false;
    private Coroutine _showTooltipCoroutine = null;

    // Timing constants
    private const float SHOW_DELAY = 0.4f;      // 400ms before showing tooltip
    private const float GRACE_PERIOD = 0.3f;    // 300ms grace period for re-entry

    // Debug: Track initialization summary
    private static int _totalInitialized = 0;
    private static int _withEffectState = 0;
    private static int _withoutEffectState = 0;
    private static int _withOutlinable = 0;
    private static int _withoutOutlinable = 0;
    private static bool _hasReportedSummary = false;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        _className = ExtractClassName();

        Renderer = GetComponent<Renderer>();
        EffectState = GetComponent<VisualEffectState>();

        SetUpOutline(Renderer, OutlineColor);

        // Setup Meta Interaction and tooltips
        SetupMetaInteraction();
        SetupTooltipIntegration();

        // Track initialization
        _totalInitialized++;
        if (EffectState != null)
            _withEffectState++;
        else
            _withoutEffectState++;

        if (Outlinable != null)
            _withOutlinable++;
        else
            _withoutOutlinable++;

        // Report summary after a batch of items (using Invoke to delay)
        if (!_hasReportedSummary)
        {
            _hasReportedSummary = true;
            Invoke(nameof(ReportInitializationSummary), 0.1f);
        }
    }

    private void SetupMetaInteraction()
    {
        // Ensure there is a collider to interact with
        var collider = GetComponent<Collider>();
        if (collider == null)
        {
            return;
        }

        // Create or reuse a ColliderSurface so the RayInteractable can raycast against this item
        var colliderSurface = GetComponent<ColliderSurface>();
        if (colliderSurface == null)
        {
            colliderSurface = gameObject.AddComponent<ColliderSurface>();
        }
        colliderSurface.InjectCollider(collider);

        // Create or reuse a RayInteractable and hook pointer events for hover / select
        _rayInteractable = GetComponent<RayInteractable>();
        if (_rayInteractable == null)
        {
            _rayInteractable = gameObject.AddComponent<RayInteractable>();
        }

        // Configure the RayInteractable to use this item's surface
        _rayInteractable.InjectAllRayInteractable(colliderSurface);

        // Subscribe to pointer events so we can drive outlines and tooltips
        _rayInteractable.WhenPointerEventRaised += HandlePointerEvent;
    }

    private void SetupTooltipIntegration()
    {
        // Find parent category
        _parentCategory = GetComponentInParent<ItemCategory>();
        if (_parentCategory != null)
        {
            _categoryId = _parentCategory.categoryId;
        }
    }

    private void HandlePointerEvent(PointerEvent evt)
    {
        switch (evt.Type)
        {
            case PointerEventType.Hover:
                OnHoverEntered();
                break;
            case PointerEventType.Unhover:
            case PointerEventType.Cancel:
                OnHoverExited();
                break;
            case PointerEventType.Select:
                OnSelectEntered();
                break;
        }
    }

    private void OnHoverEntered()
    {
        // Don't show tooltip if disabled for this item
        if (disableTooltip) return;

        bool triggerHeld = IsTriggerHeld();

        if (Outlinable && triggerHeld)
        {
            Outlinable.enabled = true;
        }

        if (triggerHeld)
        {
            _hoverStartTime = Time.time;
            _isCurrentlyHovering = true;

            if (_showTooltipCoroutine != null)
            {
                StopCoroutine(_showTooltipCoroutine);
                _showTooltipCoroutine = null;
            }

            if (TooltipManager.Instance != null)
            {
                TooltipManager.Instance.OnItemHoverEnter(this, _categoryId);
            }

            return;
        }

        float timeSinceExit = Time.time - _lastHoverExitTime;

        // Check if this is a quick re-entry within the grace period
        if (timeSinceExit <= GRACE_PERIOD && _showTooltipCoroutine != null)
        {
            // Quick re-entry - don't reset the timer, just mark as hovering again
            _isCurrentlyHovering = true;
            // The coroutine is still running or was recently cancelled
        }
        else
        {
            // Fresh hover or re-entry after grace period - reset everything
            _hoverStartTime = Time.time;
            _isCurrentlyHovering = true;

            // Cancel any existing coroutine and start fresh
            if (_showTooltipCoroutine != null)
            {
                StopCoroutine(_showTooltipCoroutine);
            }
            _showTooltipCoroutine = StartCoroutine(ShowTooltipDelayed());
        }
    }

    private void OnHoverExited()
    {
        // Hide outline when not hovered
        if (Outlinable)
        {
            Outlinable.enabled = false;
        }

        // Record exit time and mark as not hovering
        _lastHoverExitTime = Time.time;
        _isCurrentlyHovering = false;

        // Don't cancel the coroutine immediately - let grace period handle it
        // The coroutine will check _isCurrentlyHovering and exit if needed

        // Notify tooltip manager to hide with delay
        if (TooltipManager.Instance != null)
        {
            TooltipManager.Instance.OnItemHoverExit(this, _categoryId);
        }
    }

    private System.Collections.IEnumerator ShowTooltipDelayed()
    {
        float elapsed = 0f;

        // Wait for the show delay, checking if we're still hovering
        while (elapsed < SHOW_DELAY)
        {
            // Check if hover was cancelled
            if (!_isCurrentlyHovering)
            {
                // Check if we're within grace period for quick re-entry
                float timeSinceExit = Time.time - _lastHoverExitTime;
                if (timeSinceExit > GRACE_PERIOD)
                {
                    // Grace period expired, cancel showing tooltip
                    _showTooltipCoroutine = null;
                    yield break;
                }
                // Otherwise, continue waiting (might re-enter within grace period)
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        // After delay, check once more if we should show the tooltip
        if (_isCurrentlyHovering && TooltipManager.Instance != null)
        {
            TooltipManager.Instance.OnItemHoverEnter(this, _categoryId);
        }

        _showTooltipCoroutine = null;
    }

    private void OnSelectEntered()
    {
        // Hide tooltip when item is selected/grabbed
        if (TooltipManager.Instance != null)
        {
            TooltipManager.Instance.HideTooltipFromItemSelection(this);
        }
    }

    private void ReportInitializationSummary()
    {
        Debug.Log($"Items initialized: {_totalInitialized} total, " +
                  $"{_withEffectState} have EffectState, {_withoutEffectState} missing EffectState, " +
                  $"{_withOutlinable} have Outlinable, {_withoutOutlinable} missing Outlinable");

        // Reset for next scene load
        _totalInitialized = 0;
        _withEffectState = 0;
        _withoutEffectState = 0;
        _withOutlinable = 0;
        _withoutOutlinable = 0;
        _hasReportedSummary = false;
    }

    void OnDestroy()
    {
        // Cleanup hover coroutine
        if (_showTooltipCoroutine != null)
        {
            StopCoroutine(_showTooltipCoroutine);
            _showTooltipCoroutine = null;
        }

        // Cleanup Meta interaction events
        if (_rayInteractable != null)
        {
            _rayInteractable.WhenPointerEventRaised -= HandlePointerEvent;
        }
    }

    public string GetClassName()
    {
        return string.IsNullOrEmpty(_className) ? ExtractClassName() : _className;
    }

    public string GetPriceTagDisplayName(bool preferClassName)
    {
        string fallbackName = preferClassName ? GetClassName() : name;
        string fallback = string.IsNullOrWhiteSpace(fallbackName) ? "Item" : fallbackName.Trim();
        return DarkPatternLocalizationService.GetItemDisplayName(this, fallback);
    }

    public string GetCanonicalPriceTagBaseName()
    {
        string className = GetClassName();
        if (!string.IsNullOrWhiteSpace(className))
        {
            return className.Trim();
        }

        return string.IsNullOrWhiteSpace(name) ? "Item" : name.Trim();
    }

    public string GetLegacyPriceTagNameOverrideForMigration()
    {
        return string.IsNullOrWhiteSpace(priceTagNameOverride) ? string.Empty : priceTagNameOverride.Trim();
    }

    public string GetTooltipDisplayName(bool preferCustomTitle = true)
    {
        if (preferCustomTitle && !string.IsNullOrWhiteSpace(customTooltipTitle))
        {
            return DarkPatternLocalizationService.GetItemTooltipTitle(this, customTooltipTitle.Trim());
        }

        if (PriceTag.TryGetResolvedVisibleDisplayName(this, out string resolvedDisplayName))
        {
            return resolvedDisplayName;
        }

        string baseName = GetCanonicalPriceTagBaseName();
        return DarkPatternLocalizationService.GetItemDisplayName(this, baseName);
    }

    public string GetStablePriceTagDisplayName(bool preferClassName)
    {
        string baseDisplayName = GetCanonicalPriceTagBaseName();
        return stablePriceTagId > 0 ? $"{baseDisplayName} #{stablePriceTagId}" : baseDisplayName;
    }

    public string FormatStablePriceTagDisplayName(string baseDisplayName)
    {
        if (string.IsNullOrWhiteSpace(baseDisplayName))
        {
            baseDisplayName = "Item";
        }

        return stablePriceTagId > 0 ? $"{baseDisplayName.Trim()} #{stablePriceTagId}" : baseDisplayName.Trim();
    }

    public string FormatStablePriceTagCollisionDisplayName(string baseDisplayName, int tokenLength = 4)
    {
        string stableDisplayName = FormatStablePriceTagDisplayName(baseDisplayName);
        return $"{stableDisplayName}-{GetStablePriceTagCollisionToken(tokenLength)}";
    }

    public string GetStablePriceTagCollisionToken(int tokenLength = 4)
    {
        tokenLength = Mathf.Max(1, tokenLength);

        string guidSource = stablePriceTagGuid;
        if (string.IsNullOrWhiteSpace(guidSource))
        {
            return Math.Abs(GetInstanceID()).ToString();
        }

        string normalized = guidSource.Replace("-", string.Empty).ToUpperInvariant();
        if (normalized.Length <= tokenLength)
        {
            return normalized;
        }

        return normalized.Substring(0, tokenLength);
    }

    public string GetFormattedPrice()
    {
        float clampedOriginal = Mathf.Max(0f, originalPrice);
        float clampedDiscount = Discount;
        float finalPrice = DiscountedPrice;

        if (clampedDiscount > 0f)
        {
            return $"${finalPrice:0.00} ({clampedDiscount * 100f:0}% off, was ${clampedOriginal:0.00})";
        }

        return $"${clampedOriginal:0.00}";
    }

    public void SetPricing(float newOriginalPrice, float newDiscount, bool useDiscountedPriceOverride = false, float newDiscountedPriceOverride = 0f)
    {
        originalPrice = Mathf.Max(0f, newOriginalPrice);
        discount = Mathf.Clamp01(newDiscount);
        overrideDiscountedPrice = useDiscountedPriceOverride;
        discountedPriceOverride = Mathf.Max(0f, newDiscountedPriceOverride);
    }

    public void SetDiscountedPriceOverride(bool isEnabled, float overriddenDiscountedPrice)
    {
        overrideDiscountedPrice = isEnabled;
        discountedPriceOverride = Mathf.Max(0f, overriddenDiscountedPrice);
    }

    private string ExtractClassName()
    {
        if (string.IsNullOrEmpty(gameObject.name)) return "Item";

        string[] parts = gameObject.name.Split('_');
        if (parts.Length > 0 && !string.IsNullOrWhiteSpace(parts[0]))
        {
            return parts[0];
        }

        return gameObject.name;
    }

    private void OnValidate()
    {
        priceTagNameOverride = string.IsNullOrWhiteSpace(priceTagNameOverride) ? string.Empty : priceTagNameOverride.Trim();
        productId = string.IsNullOrWhiteSpace(productId) ? string.Empty : productId.Trim();
        originalPrice = Mathf.Max(0f, originalPrice);
        discount = Mathf.Clamp01(discount);
        discountedPriceOverride = Mathf.Max(0f, discountedPriceOverride);
        weightGrams = Mathf.Max(0f, weightGrams);
    }

    private float CalculateEffectiveDiscountedPrice()
    {
        float clampedOriginal = Mathf.Max(0f, originalPrice);
        if (overrideDiscountedPrice)
        {
            return Mathf.Clamp(Mathf.Max(0f, discountedPriceOverride), 0f, clampedOriginal);
        }

        return Mathf.Max(0f, clampedOriginal * (1f - Mathf.Clamp01(discount)));
    }

    private float CalculateEffectiveDiscount()
    {
        float clampedOriginal = Mathf.Max(0f, originalPrice);
        if (clampedOriginal <= 0.0001f)
        {
            return 0f;
        }

        float finalPrice = CalculateEffectiveDiscountedPrice();
        return Mathf.Clamp01((clampedOriginal - finalPrice) / clampedOriginal);
    }

    private bool IsTriggerHeld()
    {
        const float triggerThreshold = 0.1f;

#if UNITY_EDITOR || UNITY_STANDALONE
        if (RuntimeInputCompatibility.GetMouseButton(0))
        {
            return true;
        }
#endif

        return OVRInput.Get(OVRInput.Axis1D.PrimaryIndexTrigger) > triggerThreshold ||
               OVRInput.Get(OVRInput.Axis1D.SecondaryIndexTrigger) > triggerThreshold;
    }
}
