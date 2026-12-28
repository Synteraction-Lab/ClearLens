using System;
using System.Collections.Generic;
using System.Linq;
using DarkPattern.Localization;
using DarkPattern.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.Serialization;

namespace DarkPattern.Shopping
{
    public enum ShoppingListId
    {
        ListA = 0,
        ListB = 1,
        PreList = 2
    }

    [Serializable]
    public sealed class ShoppingListEntry
    {
        [SerializeField] private Item targetItem;
        [SerializeField] private string amountLabel = "1";
        [FormerlySerializedAs("itemLabelOverride")]
        [SerializeField] private string itemName = string.Empty;

        public ShoppingListEntry()
        {
        }

        public ShoppingListEntry(string itemName, string amountLabel, Item targetItem = null)
        {
            this.targetItem = targetItem;
            this.itemName = string.IsNullOrWhiteSpace(itemName) ? string.Empty : itemName.Trim();
            this.amountLabel = SanitizeLabel(amountLabel, "1");
        }

        public ShoppingListEntry(Item targetItem, string amountLabel, string itemName = "")
        {
            this.targetItem = targetItem;
            this.itemName = string.IsNullOrWhiteSpace(itemName) ? string.Empty : itemName.Trim();
            this.amountLabel = SanitizeLabel(amountLabel, "1");
        }

        public Item TargetItem => targetItem;
        public string AmountLabel => SanitizeLabel(amountLabel, string.Empty);
        public string ItemName => string.IsNullOrWhiteSpace(itemName) ? string.Empty : itemName.Trim();
        public bool HasTargetItem => targetItem != null;
        public bool HasDisplayLabel => !string.IsNullOrWhiteSpace(ItemName) || targetItem != null;
        public bool HasAmountLabel => !string.IsNullOrWhiteSpace(AmountLabel);

        public string ResolveDisplayLabel()
        {
            if (targetItem != null)
            {
                return ResolveItemLabel(targetItem, ItemName);
            }

            if (!string.IsNullOrWhiteSpace(ItemName))
            {
                return DarkPatternLocalizationService.GetShoppingListEntryDisplayName(ItemName);
            }

            return DarkPatternLocalizationService.GetSystemString(
                DarkPatternLocalizationKeys.System.UnnamedItem,
                "Unnamed Item");
        }

        private static string ResolveItemLabel(Item item, string fallbackName = "")
        {
            if (item == null)
            {
                return string.Empty;
            }

            if (PriceTag.TryGetResolvedVisibleDisplayName(item, out string resolvedDisplayName) &&
                !string.IsNullOrWhiteSpace(resolvedDisplayName))
            {
                return resolvedDisplayName.Trim();
            }

            string fallback = !string.IsNullOrWhiteSpace(fallbackName)
                ? fallbackName
                : item.GetCanonicalPriceTagBaseName();
            if (string.IsNullOrWhiteSpace(fallback))
            {
                fallback = string.IsNullOrWhiteSpace(item.name) ? "Item" : item.name.Trim();
            }

            return DarkPatternLocalizationService.GetItemDisplayName(item, fallback);
        }

        private static string SanitizeLabel(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }
    }

    [Serializable]
    public sealed class ShoppingListDefinition
    {
        [SerializeField] private ShoppingListId listId = ShoppingListId.ListA;
        [SerializeField] private string displayName = "List A";
        [SerializeField] private List<ShoppingListEntry> entries = new List<ShoppingListEntry>();

        public ShoppingListDefinition()
        {
        }

        public ShoppingListDefinition(ShoppingListId listId, string displayName, IEnumerable<ShoppingListEntry> entries = null)
        {
            this.listId = listId;
            this.displayName = SanitizeDisplayName(displayName, listId);
            this.entries = entries != null ? entries.Where(entry => entry != null).ToList() : new List<ShoppingListEntry>();
        }

        public ShoppingListId ListId => listId;
        public string DisplayName => SanitizeDisplayName(displayName, listId);
        public IReadOnlyList<ShoppingListEntry> Entries => entries;
        public int ValidEntryCount => GetRenderableEntries().Count();

        public IEnumerable<ShoppingListEntry> GetRenderableEntries()
        {
            return entries.Where(entry => entry != null && entry.HasDisplayLabel && entry.HasAmountLabel);
        }

        public void ReplaceEntries(IEnumerable<ShoppingListEntry> newEntries)
        {
            entries = newEntries != null
                ? newEntries.Where(entry => entry != null).ToList()
                : new List<ShoppingListEntry>();
        }

        public void Normalize(ShoppingListId expectedListId, string fallbackName)
        {
            listId = expectedListId;
            displayName = SanitizeDisplayName(displayName, expectedListId, fallbackName);
            entries ??= new List<ShoppingListEntry>();
        }

        private static string SanitizeDisplayName(string value, ShoppingListId listId, string fallbackName = null)
        {
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value.Trim();
            }

            if (!string.IsNullOrWhiteSpace(fallbackName))
            {
                return fallbackName.Trim();
            }

            return GetDefaultDisplayName(listId);
        }

        private static string GetDefaultDisplayName(ShoppingListId listId)
        {
            return listId switch
            {
                ShoppingListId.ListA => "List A",
                ShoppingListId.ListB => "List B",
                ShoppingListId.PreList => "Pre List",
                _ => "Shopping List"
            };
        }
    }

    [DefaultExecutionOrder(-3950)]
    public class ShoppingListSessionService : MonoBehaviour
    {
        private const string RuntimeObjectName = "[Shopping List Session]";
        private const int MaxRecommendedEntries = 8;

        private static ShoppingListSessionService _instance;

        [SerializeField] private ShoppingListDefinition preList = new ShoppingListDefinition(ShoppingListId.PreList, "Pre List");
        [SerializeField] private ShoppingListDefinition listA = new ShoppingListDefinition(ShoppingListId.ListA, "List A");
        [SerializeField] private ShoppingListDefinition listB = new ShoppingListDefinition(ShoppingListId.ListB, "List B");
        [SerializeField] private ShoppingListId activeListId = ShoppingListId.ListA;
        [SerializeField] private bool panelVisible = true;
        [SerializeField] private bool autoGenerateFallbackListsWhenEmpty = true;

        private bool _hasGeneratedFallbackLists;

        public static ShoppingListSessionService Instance => _instance;

        public event Action Changed;

        public ShoppingListDefinition PreList => preList;
        public ShoppingListDefinition ListA => listA;
        public ShoppingListDefinition ListB => listB;
        public ShoppingListId ActiveListId => activeListId;
        public ShoppingListDefinition ActiveList => GetDefinition(activeListId);
        public bool IsPanelVisible => panelVisible;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Bootstrap()
        {
            if (!Application.isPlaying)
            {
                return;
            }

            GetOrCreateRuntimeInstance();
        }

        public static ShoppingListSessionService GetOrCreateRuntimeInstance()
        {
            if (_instance != null)
            {
                return _instance;
            }

            ShoppingListSessionService existingInstance = UnityEngine.Object.FindObjectsByType<ShoppingListSessionService>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault();
            if (existingInstance != null)
            {
                _instance = existingInstance;
                return existingInstance;
            }

            if (!Application.isPlaying)
            {
                return null;
            }

            GameObject runtimeObject = new GameObject(RuntimeObjectName);
            DontDestroyOnLoad(runtimeObject);
            _instance = runtimeObject.AddComponent<ShoppingListSessionService>();
            return _instance;
        }

        private void Awake()
        {
            if (_instance != null && _instance != this)
            {
                Destroy(gameObject);
                return;
            }

            _instance = this;
            DontDestroyOnLoad(gameObject);
            SceneManager.sceneLoaded += HandleSceneLoaded;
            EnsureInitialized();
        }

        private void OnDestroy()
        {
            if (_instance != this)
            {
                return;
            }

            SceneManager.sceneLoaded -= HandleSceneLoaded;
            _instance = null;
        }

        private void OnValidate()
        {
            EnsureDefinitions();
        }

        public ShoppingListDefinition GetDefinition(ShoppingListId listId)
        {
            return listId switch
            {
                ShoppingListId.PreList => preList,
                ShoppingListId.ListB => listB,
                _ => listA
            };
        }

        public void SetDefinition(ShoppingListId listId, ShoppingListDefinition definition)
        {
            EnsureDefinitions();

            string defaultDisplayName = GetDefaultDisplayName(listId);
            ShoppingListDefinition sanitizedDefinition = definition ?? new ShoppingListDefinition(listId, defaultDisplayName);
            sanitizedDefinition.Normalize(listId, defaultDisplayName);

            if (listId == ShoppingListId.PreList)
            {
                preList = sanitizedDefinition;
            }
            else if (listId == ShoppingListId.ListB)
            {
                listB = sanitizedDefinition;
            }
            else
            {
                listA = sanitizedDefinition;
            }

            NotifyChanged();
        }

        public void SetActiveList(ShoppingListId listId, bool forceVisible = true)
        {
            EnsureInitialized();

            bool changed = activeListId != listId;
            activeListId = listId;

            if (forceVisible)
            {
                changed |= !panelVisible;
                panelVisible = true;
            }

            if (changed)
            {
                NotifyChanged();
            }
        }

        public void SetVisible(bool visible)
        {
            EnsureInitialized();
            if (panelVisible == visible)
            {
                return;
            }

            panelVisible = visible;
            NotifyChanged();
        }

        public void ToggleVisible()
        {
            SetVisible(!panelVisible);
        }

        public IReadOnlyList<string> GetValidationMessages()
        {
            EnsureDefinitions();

            List<string> messages = new List<string>();
            ValidateDefinition(preList, messages);
            ValidateDefinition(listA, messages);
            ValidateDefinition(listB, messages);
            return messages;
        }

        private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            EnsureInitialized();
            ShoppingListDisplay.EnsureRuntimeDisplay();
            NotifyChanged();
        }

        private void EnsureInitialized()
        {
            EnsureDefinitions();
            TryGenerateFallbackLists();
        }

        private void EnsureDefinitions()
        {
            preList ??= new ShoppingListDefinition(ShoppingListId.PreList, "Pre List");
            listA ??= new ShoppingListDefinition(ShoppingListId.ListA, "List A");
            listB ??= new ShoppingListDefinition(ShoppingListId.ListB, "List B");
            preList.Normalize(ShoppingListId.PreList, "Pre List");
            listA.Normalize(ShoppingListId.ListA, "List A");
            listB.Normalize(ShoppingListId.ListB, "List B");
        }

        private void TryGenerateFallbackLists()
        {
            if (!Application.isPlaying || !autoGenerateFallbackListsWhenEmpty || _hasGeneratedFallbackLists)
            {
                return;
            }

            if (preList.ValidEntryCount > 0 || listA.ValidEntryCount > 0 || listB.ValidEntryCount > 0)
            {
                return;
            }

            List<Item> availableItems = UnityEngine.Object.FindObjectsByType<Item>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)
                .Where(item => item != null && item.gameObject.activeInHierarchy)
                .OrderBy(item => ResolveItemLabel(item), StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.name, StringComparer.OrdinalIgnoreCase)
                .Take(12)
                .ToList();

            if (availableItems.Count == 0)
            {
                return;
            }

            List<ShoppingListEntry> preListEntries = new List<ShoppingListEntry>();
            List<ShoppingListEntry> firstListEntries = new List<ShoppingListEntry>();
            List<ShoppingListEntry> secondListEntries = new List<ShoppingListEntry>();
            List<ShoppingListEntry>[] buckets = { preListEntries, firstListEntries, secondListEntries };

            for (int index = 0; index < availableItems.Count; index++)
            {
                ShoppingListEntry entry = new ShoppingListEntry(ResolveItemLabel(availableItems[index]), "1", availableItems[index]);
                buckets[index % buckets.Length].Add(entry);
            }

            List<ShoppingListEntry> fallbackSource = buckets.FirstOrDefault(bucket => bucket.Count > 0) ?? new List<ShoppingListEntry>();
            foreach (List<ShoppingListEntry> bucket in buckets.Where(bucket => bucket.Count == 0))
            {
                bucket.AddRange(fallbackSource.Select(CloneEntry));
            }

            preList.ReplaceEntries(preListEntries.Take(4));
            listA.ReplaceEntries(firstListEntries.Take(4));
            listB.ReplaceEntries(secondListEntries.Take(4));
            _hasGeneratedFallbackLists = true;

            Debug.LogWarning("ShoppingListSessionService: No authored shopping lists were found, so fallback Pre List/List A/List B entries were generated from visible scene items.");
        }

        private void ValidateDefinition(ShoppingListDefinition definition, List<string> messages)
        {
            if (definition == null)
            {
                return;
            }

            string listName = definition.DisplayName;
            if (!definition.GetRenderableEntries().Any())
            {
                messages.Add($"{listName} has no valid shopping items.");
            }

            HashSet<Item> seenItems = new HashSet<Item>();
            int entryIndex = 0;
            foreach (ShoppingListEntry entry in definition.Entries)
            {
                entryIndex++;
                if (entry == null)
                {
                    messages.Add($"{listName} entry {entryIndex} is missing.");
                    continue;
                }

                if (!entry.HasDisplayLabel)
                {
                    messages.Add($"{listName} entry {entryIndex} is missing its item name.");
                }

                if (!entry.HasAmountLabel)
                {
                    messages.Add($"{listName} entry {entryIndex} is missing its amount.");
                }

                if (entry.TargetItem != null && !seenItems.Add(entry.TargetItem))
                {
                    messages.Add($"{listName} contains '{entry.ResolveDisplayLabel()}' more than once.");
                }
            }

            if (definition.ValidEntryCount > MaxRecommendedEntries)
            {
                messages.Add($"{listName} has {definition.ValidEntryCount} items; keep lists at {MaxRecommendedEntries} or fewer for the compact panel.");
            }
        }

        private void NotifyChanged()
        {
            Changed?.Invoke();
        }

        private static string ResolveItemLabel(Item item)
        {
            if (item == null)
            {
                return string.Empty;
            }

            if (PriceTag.TryGetResolvedVisibleDisplayName(item, out string resolvedDisplayName) &&
                !string.IsNullOrWhiteSpace(resolvedDisplayName))
            {
                return resolvedDisplayName.Trim();
            }

            string canonical = item.GetCanonicalPriceTagBaseName();
            string fallback = string.IsNullOrWhiteSpace(canonical) ? item.name : canonical.Trim();
            return DarkPatternLocalizationService.GetItemDisplayName(item, fallback);
        }

        private static string GetDefaultDisplayName(ShoppingListId listId)
        {
            return listId switch
            {
                ShoppingListId.PreList => "Pre List",
                ShoppingListId.ListA => "List A",
                ShoppingListId.ListB => "List B",
                _ => "Shopping List"
            };
        }

        private static ShoppingListEntry CloneEntry(ShoppingListEntry entry)
        {
            if (entry == null)
            {
                return null;
            }

            return new ShoppingListEntry(entry.TargetItem, entry.AmountLabel, entry.ItemName);
        }
    }
}
