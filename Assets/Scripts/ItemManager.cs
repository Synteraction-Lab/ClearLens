using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class ItemManager : MonoBehaviour
{
    public static ItemManager Instance { get; private set; }
    public Dictionary<int, List<Item>> Categories { get; } = new Dictionary<int, List<Item>>();

    public enum ItemVisualState
    {
        None,
        // Legacy serialized value. Runtime handling logs a warning and leaves items neutral.
        Dim,
        Highlight
    }

#pragma warning disable CS0414 // Kept for serialized scene compatibility with older ItemManager components.
    [SerializeField, Range(0f, 1f)] private float dimAmount = 0.6f;
    [SerializeField, Range(0f, 1f)] private float highlightAmount = 1f;
#pragma warning restore CS0414

    private readonly HashSet<int> _activeCategoryIds = new HashSet<int>();
    public IReadOnlyCollection<int> ActiveCategoryIds => _activeCategoryIds;

    // Per-item overrides applied after category logic.
    private readonly Dictionary<Item, ItemVisualState> _itemOverrides = new Dictionary<Item, ItemVisualState>();
    private const string LegacyItemDimmingGuidance =
        "Legacy item material dimming is disabled; leaving item materials neutral. Use Highlight, tooltip, navigation, or UI/canvas dimming instead.";

    void Awake()
    {
        if (Instance && Instance != this) { Destroy(this.gameObject); return; }
        Instance = this;
    }

    public void Register(int id, Item item)
    {
        EnsureCategory(id);

        var list = Categories[id];
        if (!list.Contains(item))
            list.Add(item);
    }

    public void EnsureCategory(int id)
    {
        if (!Categories.TryGetValue(id, out var list))
        {
            list = new List<Item>();
            Categories.Add(id, list);
        }
    }

    public void Unregister(int id, Item item = null)
    {
        if (!Categories.ContainsKey(id)) return;
        if (item != null)
        {
            Categories[id].Remove(item);
            if (Categories[id].Count == 0) Categories.Remove(id);
            return;
        }

        Categories.Remove(id);
    }

    public void DimCategory(int id)
    {
        if (!Categories.ContainsKey(id))
        {
            Debug.LogWarning($"DimCategory({id}): Category not found");
            return;
        }

        WarnLegacyItemDimmingDisabled(nameof(DimCategory));
        VisualEffectState.ResetSampleLog(); // Reset for new operation

        var items = Categories[id];
        int totalItems = items.Count;
        int outlineDisabledCount = 0;
        int effectResetCount = 0;

        foreach (var item in items)
        {
            if (item)
            {
                if (item.Outlinable)
                {
                    item.Outlinable.enabled = false;
                    outlineDisabledCount++;
                }

                if (item.EffectState)
                {
                    item.EffectState.SetState(0f, 0f);
                    effectResetCount++;
                }
            }
        }

        ApplyItemOverrides();

        Debug.Log($"DimCategory({id}): {totalItems} items - " +
                  $"Effect reset:{effectResetCount}, Outline disabled:{outlineDisabledCount}");
    }

    public void HighlightCategory(int id)
    {
        if (!Categories.ContainsKey(id))
        {
            Debug.LogWarning($"HighlightCategory({id}): Category not found");
            return;
        }

        VisualEffectState.ResetSampleLog(); // Reset for new operation

        var items = Categories[id];
        int totalItems = items.Count;
        int outlineEnabledCount = 0;
        int effectResetCount = 0;

        foreach (var item in items)
        {
            if (item)
            {
                // Enable outline if present
                if (item.Outlinable)
                {
                    item.Outlinable.enabled = true;
                    outlineEnabledCount++;
                }

                // Reset dim effect if EffectState present (remove dimming)
                if (item.EffectState)
                {
                    item.EffectState.SetState(0f, 0f); // Reset to neutral
                    effectResetCount++;
                }
            }
        }

        ApplyItemOverrides();

        Debug.Log($"HighlightCategory({id}): {totalItems} items - " +
                  $"Outline enabled:{outlineEnabledCount}, Effect reset:{effectResetCount}");
    }

    /// <summary>
    /// Replace all active categories with this set.
    /// dimOthers = true is a legacy dimming request and now leaves non-active categories neutral.
    /// dimOthers = false -> non-active stay neutral.
    /// </summary>
    public void SetActiveCategories(IEnumerable<int> categoryIds, bool dimOthers = true)
    {
        _activeCategoryIds.Clear();
        if (categoryIds != null)
        {
            foreach (var id in categoryIds)
                _activeCategoryIds.Add(id);
        }

        string activeIds = _activeCategoryIds.Count > 0
            ? "[" + string.Join(",", _activeCategoryIds) + "]"
            : "none";
        Debug.Log($"SetActiveCategories: {activeIds} active, dimOthers={dimOthers}");

        UpdateVisualStates(dimOthers, nameof(SetActiveCategories));
    }

    /// <summary>
    /// Convenience: single active category (wraps SetActiveCategories).
    /// </summary>
    public void SetActiveCategory(int id, bool dimOthers = true)
    {
        SetActiveCategories(new[] { id }, dimOthers);
    }

    /// <summary>
    /// Add a category to the active set.
    /// </summary>
    public void AddActiveCategory(int id, bool dimOthers = true)
    {
        _activeCategoryIds.Add(id);
        UpdateVisualStates(dimOthers, nameof(AddActiveCategory));
    }

    /// <summary>
    /// Remove a category from the active set.
    /// </summary>
    public void RemoveActiveCategory(int id, bool dimOthers = true)
    {
        _activeCategoryIds.Remove(id);
        UpdateVisualStates(dimOthers, nameof(RemoveActiveCategory));
    }

    /// <summary>
    /// Apply or clear a visual override for a specific item.
    /// </summary>
    public void SetItemOverride(Item item, ItemVisualState state)
    {
        if (!item) return;

        if (state == ItemVisualState.None)
        {
            _itemOverrides.Remove(item);
            ApplyCategoryVisualState(item);
            return;
        }

        if (state == ItemVisualState.Dim)
        {
            WarnLegacyItemDimmingDisabled(nameof(SetItemOverride));
            _itemOverrides.Remove(item);
            ApplyCategoryVisualState(item);
            return;
        }

        _itemOverrides[item] = state;
        ApplySingleItemOverride(item, state);
    }

    /// <summary>
    /// Clear all per-item overrides and reset affected items to their non-dimmed category visuals.
    /// </summary>
    public void ClearItemOverrides()
    {
        if (_itemOverrides.Count == 0) return;

        var affectedItems = _itemOverrides.Keys.Where(item => item).ToList();
        _itemOverrides.Clear();

        VisualEffectState.ResetSampleLog(); // Reset for new operation
        foreach (var item in affectedItems)
        {
            ApplyCategoryVisualState(item);
        }
    }

    private void UpdateVisualStates(bool dimOthers, string callerName)
    {
        if (dimOthers)
        {
            WarnLegacyItemDimmingDisabled(callerName);
        }

        VisualEffectState.ResetSampleLog(); // Reset for new operation

        int totalItems = 0;
        int outlineEnabledCount = 0;
        int neutralCount = 0;
        int missingComponents = 0;

        foreach (var kvp in Categories)
        {
            bool isActive = _activeCategoryIds.Contains(kvp.Key);

            foreach (var item in kvp.Value)
            {
                totalItems++;

                if (!item)
                {
                    missingComponents++;
                    continue;
                }

                if (isActive)
                {
                    // Enable outline for active categories
                    if (item.Outlinable)
                    {
                        item.Outlinable.enabled = true;
                        outlineEnabledCount++;
                    }

                    if (item.EffectState)
                    {
                        item.EffectState.SetState(0f, 0f); // neutral/bright
                        neutralCount++;
                    }
                }
                else
                {
                    if (item.Outlinable)
                    {
                        item.Outlinable.enabled = false;
                    }

                    if (item.EffectState)
                    {
                        item.EffectState.SetState(0f, 0f); // neutral
                        neutralCount++;
                    }
                }
            }
        }

        ApplyItemOverrides();

        Debug.Log($"UpdateVisualStates: {totalItems} total items - " +
                  $"Outlined:{outlineEnabledCount}, Neutral:{neutralCount}" +
                  (missingComponents > 0 ? $", Missing:{missingComponents}" : ""));
    }

    /// <summary>
    /// Get all items in a specific category
    /// </summary>
    public List<Item> GetItemsByCategory(int categoryId)
    {
        if (Categories.TryGetValue(categoryId, out var items))
        {
            return new List<Item>(items); // Return a copy to prevent external modification
        }
        return new List<Item>(); // Return empty list if category doesn't exist
    }

    private void ApplyItemOverrides()
    {
        foreach (var kvp in _itemOverrides)
        {
            ApplySingleItemOverride(kvp.Key, kvp.Value);
        }
    }

    private void ApplySingleItemOverride(Item item, ItemVisualState state)
    {
        if (!item) return;

        switch (state)
        {
            case ItemVisualState.Dim:
                WarnLegacyItemDimmingDisabled(nameof(SetItemOverride));
                ApplyCategoryVisualState(item);
                break;
            case ItemVisualState.Highlight:
                if (item.Outlinable)
                {
                    item.Outlinable.enabled = true;
                }
                if (item.EffectState)
                {
                    item.EffectState.SetState(0f, 0f);
                }
                break;
            case ItemVisualState.None:
            default:
                break;
        }
    }

    private void ApplyCategoryVisualState(Item item)
    {
        if (!item) return;

        bool isActive = IsItemInActiveCategory(item);
        if (item.Outlinable)
        {
            item.Outlinable.enabled = isActive;
        }

        if (item.EffectState)
        {
            item.EffectState.SetState(0f, 0f);
        }
    }

    private bool IsItemInActiveCategory(Item item)
    {
        if (!item || _activeCategoryIds.Count == 0) return false;

        foreach (var categoryId in _activeCategoryIds)
        {
            if (Categories.TryGetValue(categoryId, out var items) && items.Contains(item))
            {
                return true;
            }
        }

        return false;
    }

    private static void WarnLegacyItemDimmingDisabled(string callerName)
    {
        Debug.LogWarning($"ItemManager.{callerName}: {LegacyItemDimmingGuidance}");
    }
}
