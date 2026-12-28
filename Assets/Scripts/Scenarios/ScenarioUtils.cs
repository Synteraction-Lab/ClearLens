using System;
using System.Collections.Generic;
using System.Linq;
using DarkPattern.UI;
using UnityEngine;
using UnityEngine.UI;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Common helper methods for scenario scripts to drive visuals, tooltips, and navigation.
    /// </summary>
    public class ScenarioUtils
    {
        private readonly ItemManager _itemManager;
        private readonly TooltipManager _tooltipManager;
        private readonly NavigationManager _navigationManager;
        private Transform _player;
        private List<Item> _cachedItems;

        public Transform PlayerTransform
        {
            get => _player;
            set => _player = value;
        }

        public ScenarioUtils(ItemManager itemManager, TooltipManager tooltipManager, NavigationManager navigationManager, Transform player = null)
        {
            _itemManager = itemManager;
            _tooltipManager = tooltipManager;
            _navigationManager = navigationManager;
            _player = player;
        }

        #region Category / Items

        public void SetActiveCategories(IEnumerable<int> categoryIds, bool dimOthers)
        {
            _itemManager?.SetActiveCategories(categoryIds, dimOthers);
        }

        public void SetItemOverrideByName(string nameContains, ItemManager.ItemVisualState state)
        {
            if (!_itemManager || string.IsNullOrEmpty(nameContains)) return;
            foreach (var item in FindItems())
            {
                if (item.name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _itemManager.SetItemOverride(item, state);
                }
            }
        }

        public void ApplyVisualPreset(IEnumerable<Item> items, ItemManager.ItemVisualState state)
        {
            if (_itemManager == null || items == null) return;
            foreach (var item in items) _itemManager.SetItemOverride(item, state);
        }

        public void ClearItemOverrides() => _itemManager?.ClearItemOverrides();

        public List<Item> ItemsInCategory(int categoryId)
        {
            return _itemManager?.GetItemsByCategory(categoryId) ?? new List<Item>();
        }

        public IEnumerable<Item> ItemsByTag(string tag)
        {
            if (string.IsNullOrEmpty(tag)) yield break;
            foreach (var item in FindItems())
            {
                if (item.CompareTag(tag)) yield return item;
            }
        }

        public IEnumerable<Item> FindItems(Func<Item, bool> filter = null)
        {
            var items = GetAllItems();
            foreach (var item in items)
            {
                if (item == null) continue;
                if (filter == null || filter(item)) yield return item;
            }
        }

        /// <summary>
        /// Returns a cached list of all items, preferring the ItemManager's category lists to avoid scene-wide searches.
        /// Pass forceRefresh=true if the scene changed and you need an updated list.
        /// </summary>
        public List<Item> GetAllItems(bool forceRefresh = false)
        {
            if (!forceRefresh && _cachedItems != null) return _cachedItems;

            var list = new List<Item>();
            var seen = new HashSet<Item>();

            if (_itemManager != null && _itemManager.Categories != null)
            {
                foreach (var kvp in _itemManager.Categories)
                {
                    if (kvp.Value == null) continue;
                    foreach (var item in kvp.Value)
                    {
                        if (!item || seen.Contains(item)) continue;
                        seen.Add(item);
                        list.Add(item);
                    }
                }
            }
            else
            {
                foreach (var item in UnityEngine.Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
                {
                    if (!item || seen.Contains(item)) continue;
                    seen.Add(item);
                    list.Add(item);
                }
            }

            _cachedItems = list;
            return _cachedItems;
        }

        public void InvalidateItemCache()
        {
            _cachedItems = null;
        }

        public Item RandomItem(IEnumerable<Item> source = null)
        {
            var list = (source ?? FindItems()).Where(i => i != null).ToList();
            if (list.Count == 0) return null;
            return list[UnityEngine.Random.Range(0, list.Count)];
        }

        public Item NearestItem(Vector3 position, IEnumerable<Item> source = null)
        {
            Item nearest = null;
            float best = float.MaxValue;
            foreach (var item in source ?? FindItems())
            {
                if (!item) continue;
                float d = Vector3.Distance(position, item.transform.position);
                if (d < best)
                {
                    best = d;
                    nearest = item;
                }
            }
            return nearest;
        }

        public Item NearestItemInCategory(Vector3 position, int categoryId, bool ignoreHeight = true, IEnumerable<Item> source = null)
        {
            if (categoryId < 0) return null;

            Item nearest = null;
            float best = float.MaxValue;
            var items = source ?? ItemsInCategory(categoryId);

            foreach (var item in items)
            {
                if (!item) continue;
                if (!IsInCategory(item, categoryId)) continue;

                float d = Distance(position, item.transform.position, ignoreHeight);
                if (d < best)
                {
                    best = d;
                    nearest = item;
                }
            }

            return nearest;
        }

        public IEnumerable<Item> ItemsForBinding(ScenarioStateBinding binding, IEnumerable<Item> allItems)
        {
            if (binding == null || allItems == null) yield break;

            var boundItem = binding.GetComponent<Item>();
            if (boundItem)
            {
                yield return boundItem;
                yield break;
            }

            var category = binding.GetComponent<ItemCategory>();
            if (category)
            {
                foreach (var item in allItems)
                {
                    if (!item) continue;
                    var cat = item.GetComponentInParent<ItemCategory>();
                    if (cat && cat.categoryId == category.categoryId) yield return item;
                }
            }
        }

        public IEnumerable<Item> ItemsForBindings(IEnumerable<ScenarioStateBinding> bindings, IEnumerable<Item> allItems)
        {
            if (bindings == null || allItems == null) yield break;

            var seen = new HashSet<Item>();
            foreach (var binding in bindings)
            {
                if (!binding) continue;
                foreach (var item in ItemsForBinding(binding, allItems))
                {
                    if (item && seen.Add(item)) yield return item;
                }
            }
        }

        public bool ItemMatchesBinding(Item item, ScenarioStateBinding binding)
        {
            if (!item || !binding) return false;

            var boundItem = binding.GetComponent<Item>();
            if (boundItem && item == boundItem) return true;

            var category = binding.GetComponent<ItemCategory>();
            if (category)
            {
                var cat = item.GetComponentInParent<ItemCategory>();
                if (cat && cat.categoryId == category.categoryId) return true;
            }

            return false;
        }

        public bool ItemMatchesAnyBinding(Item item, IEnumerable<ScenarioStateBinding> bindings)
        {
            if (!item || bindings == null) return false;
            foreach (var binding in bindings)
            {
                if (ItemMatchesBinding(item, binding)) return true;
            }
            return false;
        }

        public ScenarioStateBinding FindNearestBinding(Vector3 origin, IEnumerable<ScenarioStateBinding> bindings, IEnumerable<Item> allItems, bool ignoreHeight, out Transform target)
        {
            target = null;
            if (bindings == null || allItems == null) return null;

            ScenarioStateBinding nearestBinding = null;
            float best = float.MaxValue;

            foreach (var binding in bindings)
            {
                if (!binding) continue;

                // Bound item
                var boundItem = binding.GetComponent<Item>();
                if (boundItem)
                {
                    float dist = Distance(origin, boundItem.transform.position, ignoreHeight);
                    if (dist < best)
                    {
                        best = dist;
                        nearestBinding = binding;
                        target = boundItem.transform;
                    }
                    continue;
                }

                // Items in bound category
                var category = binding.GetComponent<ItemCategory>();
                if (category)
                {
                    foreach (var item in ItemsForBinding(binding, allItems))
                    {
                        float dist = Distance(origin, item.transform.position, ignoreHeight);
                        if (dist < best)
                        {
                            best = dist;
                            nearestBinding = binding;
                            target = item.transform;
                        }
                    }

                    // Fallback to category transform if no item found
                    if (target == null && category.transform)
                    {
                        float dist = Distance(origin, category.transform.position, ignoreHeight);
                        if (dist < best)
                        {
                            best = dist;
                            nearestBinding = binding;
                            target = category.transform;
                        }
                    }

                    continue;
                }

                // Generic binding transform
                if (binding.transform)
                {
                    float dist = Distance(origin, binding.transform.position, ignoreHeight);
                    if (dist < best)
                    {
                        best = dist;
                        nearestBinding = binding;
                        target = binding.transform;
                    }
                }
            }

            return nearestBinding;
        }

        private bool IsInCategory(Item item, int categoryId)
        {
            var cat = item ? item.GetComponentInParent<ItemCategory>() : null;
            return cat && cat.categoryId == categoryId;
        }

        private float Distance(Vector3 a, Vector3 b, bool ignoreHeight)
        {
            if (ignoreHeight)
            {
                a.y = 0f;
                b.y = 0f;
            }
            return Vector3.Distance(a, b);
        }

        public Item FarthestItem(Vector3 position, IEnumerable<Item> source = null)
        {
            Item farthest = null;
            float best = 0f;
            foreach (var item in source ?? FindItems())
            {
                if (!item) continue;
                float d = Vector3.Distance(position, item.transform.position);
                if (d > best)
                {
                    best = d;
                    farthest = item;
                }
            }
            return farthest;
        }

        #endregion

        #region Tooltips

        public void ShowTooltip(string title, string description, Vector3 worldPos)
        {
            _tooltipManager?.ShowTooltip(title, description, worldPos);
        }

        public void ToggleTooltips(bool enabled) => _tooltipManager?.SetEnabled(enabled);

        #endregion

        #region Navigation

        public void NavigateToItemName(string nameContains)
        {
            if (_navigationManager == null) return;
            var target = FindItems().FirstOrDefault(i => i.name.IndexOf(nameContains, StringComparison.OrdinalIgnoreCase) >= 0);
            if (target)
            {
                _navigationManager.ShowPathToItem(target);
            }
        }

        public void NavigateToCategory(int categoryId)
        {
            _navigationManager?.ShowPathToCategoryItem(categoryId);
        }

        public void NavigateToPosition(Vector3 position)
        {
            _navigationManager?.ShowPathToPosition(position);
        }

        #endregion

        #region Proximity / Player

        public Transform FindPlayerTransform(bool cache = true)
        {
            // Kept for API compatibility; no automatic searching. Caller must provide the transform.
            return _player;
        }

        public bool IsWithinProximity(Transform target, float radius, bool ignoreHeight = true, Transform origin = null)
        {
            if (!target) return false;
            var from = origin ? origin : _player;
            if (!from) return false;

            Vector3 a = from.position;
            Vector3 b = target.position;
            if (ignoreHeight)
            {
                a.y = 0f;
                b.y = 0f;
            }

            return Vector3.Distance(a, b) <= radius;
        }

        #endregion

        #region Static Proximity Helper

        /// <summary>
        /// Shared timing/state container for proximity tooltip style behaviors.
        /// </summary>
        public class ProximityTooltipState
        {
            public ScenarioStateBinding ActiveBinding;
            public Transform ActiveTarget;
            public bool TooltipActive;
            public bool WarnedMissingPlayer;
            public double EnteredAt;
            public double ExitedAt;
            public double ShownAt;
            public bool SuppressedUntilExit;
        }

        public static void ResetProximityTooltipState(ProximityTooltipState state)
        {
            if (state == null) return;

            state.ActiveBinding = null;
            state.ActiveTarget = null;
            state.TooltipActive = false;
            state.WarnedMissingPlayer = false;
            state.EnteredAt = 0d;
            state.ExitedAt = 0d;
            state.ShownAt = 0d;
            state.SuppressedUntilExit = false;
        }

        public static void PrimeProximityTooltipStateForActiveZone(
            ScenarioContext context,
            Transform playerOverride,
            IEnumerable<ScenarioStateBinding> bindings,
            IEnumerable<Item> allItems,
            Func<ScenarioStateBinding, float> radiusProvider,
            float showDelaySeconds,
            bool ignoreHeight,
            ProximityTooltipState state)
        {
            if (context == null || bindings == null || allItems == null || state == null) return;

            var origin = playerOverride ? playerOverride : context.PlayerTransform;
            if (!origin)
            {
                return;
            }

            Transform proximityTarget;
            var nearestBinding = context.Utils.FindNearestBinding(origin.position, bindings, allItems, ignoreHeight, out proximityTarget);
            if (!nearestBinding || !proximityTarget)
            {
                return;
            }

            float radius = Mathf.Max(0f, radiusProvider != null ? radiusProvider(nearestBinding) : 0f);
            bool inside = radius > 0f && context.Utils.IsWithinProximity(proximityTarget, radius, ignoreHeight, origin);
            if (!inside)
            {
                return;
            }

            state.ActiveBinding = nearestBinding;
            state.ActiveTarget = proximityTarget;
            state.EnteredAt = ScenarioPlaybackClock.Now - Mathf.Max(0f, showDelaySeconds);
            state.ExitedAt = 0d;
            state.ShownAt = 0d;
            state.SuppressedUntilExit = false;
        }

        /// <summary>
        /// Handles proximity tooltip timing (show after delay inside radius, hide after delay outside).
        /// Scenario supplies radius/state-name providers and optional fallback show/hide handlers.
        /// </summary>
        public static void ProximityTooltipTick(
            ScenarioContext context,
            Transform playerOverride,
            IEnumerable<ScenarioStateBinding> bindings,
            IEnumerable<Item> allItems,
            Func<ScenarioStateBinding, float> radiusProvider,
            Func<ScenarioStateBinding, string> stateNameProvider,
            float showDelaySeconds,
            float hideDelaySeconds,
            bool limitDisplayDuration,
            float displayDurationSeconds,
            bool ignoreHeight,
            Action<Transform> fallbackShow,
            Action fallbackHide,
            ProximityTooltipState state)
        {
            if (context == null || bindings == null || allItems == null || state == null) return;

            var origin = playerOverride ? playerOverride : context.PlayerTransform;
            if (!origin)
            {
                if (!state.WarnedMissingPlayer)
                {
                    Debug.LogWarning("ProximityTooltipTick: PlayerTransform is not set; proximity check skipped.");
                    state.WarnedMissingPlayer = true;
                }
                return;
            }

            Transform proximityTarget;
            var nearestBinding = context.Utils.FindNearestBinding(origin.position, bindings, allItems, ignoreHeight, out proximityTarget);
            double now = ScenarioPlaybackClock.Now;

            bool hasTarget = nearestBinding && proximityTarget;
            bool bindingChanged = nearestBinding != state.ActiveBinding || proximityTarget != state.ActiveTarget;

            if (bindingChanged)
            {
                if (state.TooltipActive && fallbackHide != null)
                {
                    fallbackHide();
                }

                state.ActiveBinding = nearestBinding;
                state.ActiveTarget = proximityTarget;
                state.TooltipActive = false;
                state.EnteredAt = 0;
                state.ExitedAt = 0;
                state.ShownAt = 0;
                state.SuppressedUntilExit = false;
            }

            if (!hasTarget)
            {
                state.ActiveBinding = null;
                state.ActiveTarget = null;

                if (state.TooltipActive)
                {
                    if (state.ExitedAt == 0) state.ExitedAt = now;
                    if (now - state.ExitedAt >= hideDelaySeconds)
                    {
                        fallbackHide?.Invoke();
                        state.TooltipActive = false;
                        state.ExitedAt = 0;
                        state.ShownAt = 0;
                    }
                }

                state.SuppressedUntilExit = false;
                return;
            }

            float radius = Mathf.Max(0f, radiusProvider != null ? radiusProvider(nearestBinding) : 0f);
            bool inside = radius > 0f && context.Utils.IsWithinProximity(proximityTarget, radius, ignoreHeight, origin);

            if (inside)
            {
                if (state.SuppressedUntilExit) return;

                state.ExitedAt = 0;
                if (state.EnteredAt == 0) state.EnteredAt = now;

                if (!state.TooltipActive && now - state.EnteredAt >= showDelaySeconds)
                {
                    string stateName = stateNameProvider != null ? stateNameProvider(nearestBinding) : "";
                    bool applied = !string.IsNullOrEmpty(stateName) &&
                                   ScenarioBindingRegistry.ApplyState(nearestBinding.BindingId, stateName);

                    if (!applied) fallbackShow?.Invoke(proximityTarget);

                    state.TooltipActive = true;
                    state.ShownAt = now;
                }

                if (state.TooltipActive && limitDisplayDuration && displayDurationSeconds > 0f)
                {
                    if (now - state.ShownAt >= displayDurationSeconds)
                    {
                        fallbackHide?.Invoke();
                        state.TooltipActive = false;
                        state.ShownAt = 0;
                        state.SuppressedUntilExit = true;
                    }
                }
            }
            else
            {
                state.EnteredAt = 0;
                state.SuppressedUntilExit = false;
                if (state.ExitedAt == 0) state.ExitedAt = now;

                if (state.TooltipActive && now - state.ExitedAt >= hideDelaySeconds)
                {
                    fallbackHide?.Invoke();
                    state.TooltipActive = false;
                    state.ActiveBinding = null;
                    state.ActiveTarget = null;
                    state.ExitedAt = 0;
                    state.ShownAt = 0;
                }
            }
        }

        #endregion

        #region Static Utilities

        /// <summary>
        /// Resolves a binding by direct reference or by ID lookup through the registry.
        /// </summary>
        /// <param name="directRef">Direct reference to binding (preferred if available).</param>
        /// <param name="bindingId">Binding ID string for registry lookup.</param>
        /// <returns>The resolved binding, or null if not found.</returns>
        public static ScenarioStateBinding ResolveBinding(ScenarioStateBinding directRef, string bindingId)
        {
            if (directRef != null) return directRef;
            if (string.IsNullOrEmpty(bindingId)) return null;
            ScenarioBindingRegistry.Refresh();
            return ScenarioBindingRegistry.Get(bindingId);
        }

        /// <summary>
        /// Creates a fullscreen dim overlay Image parented to the given canvas.
        /// The overlay stretches to fill the canvas and has raycastTarget disabled.
        /// </summary>
        /// <param name="canvas">The canvas to parent the overlay to.</param>
        /// <param name="name">Name for the created GameObject.</param>
        /// <returns>The created Image component, or null if canvas is null.</returns>
        public static Image CreateCanvasDimOverlay(Canvas canvas, string name = "DimOverlay")
        {
            if (canvas == null) return null;

            var go = new GameObject(name);
            go.transform.SetParent(canvas.transform, false);

            var rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            rt.SetAsLastSibling();

            var img = go.AddComponent<Image>();
            img.raycastTarget = false;
            img.color = Color.clear;

            return img;
        }

        /// <summary>
        /// Resolves target items from bindings, a fallback category, or additional explicit items.
        /// </summary>
        /// <param name="allItems">Collection of all available items to search within.</param>
        /// <param name="bindings">Primary bindings to resolve items from.</param>
        /// <param name="fallbackCategory">Fallback category if bindings are null/empty.</param>
        /// <param name="additionalItems">Additional items to always include.</param>
        /// <returns>List of unique resolved items.</returns>
        public List<Item> ResolveTargetItems(
            IEnumerable<Item> allItems,
            IEnumerable<ScenarioStateBinding> bindings,
            ItemCategory fallbackCategory = null,
            IEnumerable<Item> additionalItems = null)
        {
            var results = new List<Item>();
            var itemList = allItems?.ToList() ?? new List<Item>();

            if (bindings != null && bindings.Any(b => b != null))
            {
                foreach (var binding in bindings)
                {
                    if (binding == null) continue;
                    foreach (var item in ItemsForBinding(binding, itemList))
                    {
                        AddUnique(results, item);
                    }
                }
            }
            else if (fallbackCategory != null)
            {
                foreach (var item in ItemsInCategory(fallbackCategory.categoryId))
                {
                    AddUnique(results, item);
                }
            }

            if (additionalItems != null)
            {
                foreach (var item in additionalItems)
                {
                    AddUnique(results, item);
                }
            }

            return results;
        }

        /// <summary>
        /// Adds an item to a list only if it's not null and not already present.
        /// </summary>
        public static void AddUnique<T>(List<T> list, T item) where T : class
        {
            if (item != null && !list.Contains(item))
            {
                list.Add(item);
            }
        }

        #endregion
    }
}
