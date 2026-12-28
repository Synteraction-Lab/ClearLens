using System;
using System.Collections.Generic;
using System.Linq;
using DarkPattern.UI;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace DarkPattern.UI.Editor
{
    public static class PriceTagIdentityUtility
    {
        private const int StablePriceTagIdSchemeVersion = 3;
        private const string StablePriceTagIdFieldName = "stablePriceTagId";
        private const string StablePriceTagGuidFieldName = "stablePriceTagGuid";
        private const string StablePriceTagIdVersionFieldName = "stablePriceTagIdVersion";
        private const string StablePriceTagAssignedBaseNameFieldName = "stablePriceTagAssignedBaseName";
        private const string ProductIdFieldName = "productId";

        [MenuItem("Tools/Price Tags/Repair Item Identities", priority = 2001)]
        private static void RepairItemIdentitiesMenu()
        {
            RefreshAllLoadedItems();
        }

        [MenuItem("Tools/Price Tags/Refresh Visible Price Tags", priority = 2002)]
        private static void RefreshVisiblePriceTagsMenu()
        {
            RefreshVisibleLabels();
        }

        [MenuItem("Tools/Price Tags/Repair Cart Product IDs", priority = 2003)]
        private static void RepairCartProductIdsMenu()
        {
            RefreshAllLoadedItems();
        }

        public static void RefreshAllLoadedItems()
        {
            if (Application.isPlaying)
            {
                return;
            }

            Item[] items = GetBoundSceneItems()
                .OrderBy(item => GetHierarchyPath(item.transform), StringComparer.OrdinalIgnoreCase)
                .ThenBy(item => item.GetInstanceID())
                .ToArray();

            var usedGuids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var reservedIdsByBaseName = new Dictionary<string, HashSet<int>>(StringComparer.OrdinalIgnoreCase);
            var pendingAssignments = new List<PendingAssignment>();

            foreach (var item in items)
            {
                if (item == null) continue;

                var serializedObject = new SerializedObject(item);
                var guidProperty = serializedObject.FindProperty(StablePriceTagGuidFieldName);
                var idProperty = serializedObject.FindProperty(StablePriceTagIdFieldName);
                var versionProperty = serializedObject.FindProperty(StablePriceTagIdVersionFieldName);
                var assignedBaseNameProperty = serializedObject.FindProperty(StablePriceTagAssignedBaseNameFieldName);
                string canonicalBaseName = NormalizeBaseName(item.GetCanonicalPriceTagBaseName());
                bool changed = false;

                string guidValue = guidProperty.stringValue;
                if (string.IsNullOrWhiteSpace(guidValue) || !usedGuids.Add(guidValue))
                {
                    guidProperty.stringValue = Guid.NewGuid().ToString("N");
                    changed = true;
                    usedGuids.Add(guidProperty.stringValue);
                }

                int idValue = idProperty.intValue;
                bool usesCurrentScheme = versionProperty.intValue == StablePriceTagIdSchemeVersion;
                bool baseNameMatchesGroup = string.Equals(
                    NormalizeStoredBaseName(assignedBaseNameProperty.stringValue),
                    canonicalBaseName,
                    StringComparison.OrdinalIgnoreCase);

                HashSet<int> reservedIds = GetOrCreateReservedIds(reservedIdsByBaseName, canonicalBaseName);
                bool canPreserveId = usesCurrentScheme &&
                                     baseNameMatchesGroup &&
                                     idValue > 0 &&
                                     reservedIds.Add(idValue);

                if (!canPreserveId)
                {
                    pendingAssignments.Add(new PendingAssignment(item, canonicalBaseName));
                }
                else
                {
                    if (versionProperty.intValue != StablePriceTagIdSchemeVersion)
                    {
                        versionProperty.intValue = StablePriceTagIdSchemeVersion;
                        changed = true;
                    }

                    if (!string.Equals(assignedBaseNameProperty.stringValue, canonicalBaseName, StringComparison.Ordinal))
                    {
                        assignedBaseNameProperty.stringValue = canonicalBaseName;
                        changed = true;
                    }
                }

                if (changed)
                {
                    serializedObject.ApplyModifiedPropertiesWithoutUndo();
                    EditorUtility.SetDirty(item);
                    EditorSceneManager.MarkSceneDirty(item.gameObject.scene);
                }
            }

            foreach (var pendingAssignment in pendingAssignments)
            {
                if (pendingAssignment.Item == null) continue;

                var serializedObject = new SerializedObject(pendingAssignment.Item);
                var idProperty = serializedObject.FindProperty(StablePriceTagIdFieldName);
                var versionProperty = serializedObject.FindProperty(StablePriceTagIdVersionFieldName);
                var assignedBaseNameProperty = serializedObject.FindProperty(StablePriceTagAssignedBaseNameFieldName);
                HashSet<int> reservedIds = GetOrCreateReservedIds(reservedIdsByBaseName, pendingAssignment.CanonicalBaseName);

                int nextId = 1;
                while (reservedIds.Contains(nextId))
                {
                    nextId++;
                }

                idProperty.intValue = nextId;
                versionProperty.intValue = StablePriceTagIdSchemeVersion;
                assignedBaseNameProperty.stringValue = pendingAssignment.CanonicalBaseName;
                reservedIds.Add(nextId);

                serializedObject.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(pendingAssignment.Item);
                EditorSceneManager.MarkSceneDirty(pendingAssignment.Item.gameObject.scene);
            }

            RepairProductIds(items);
            RefreshVisibleLabels();
        }

        public static void RefreshVisibleLabels()
        {
            if (Application.isPlaying)
            {
                return;
            }

            PriceTag.RefreshAllVisibleTags();
        }

        private static bool IsSceneItem(Item item)
        {
            return item != null &&
                   item.gameObject.scene.IsValid() &&
                   !EditorUtility.IsPersistent(item) &&
                   (item.hideFlags & HideFlags.NotEditable) == 0;
        }

        private static IEnumerable<Item> GetBoundSceneItems()
        {
            return Resources.FindObjectsOfTypeAll<PriceTag>()
                .Where(IsScenePriceTag)
                .Select(tag => tag.BoundItem)
                .Where(IsSceneItem)
                .Distinct();
        }

        private static bool IsScenePriceTag(PriceTag priceTag)
        {
            return priceTag != null &&
                   priceTag.gameObject.scene.IsValid() &&
                   !EditorUtility.IsPersistent(priceTag) &&
                   (priceTag.hideFlags & HideFlags.NotEditable) == 0 &&
                   priceTag.BoundItem != null;
        }

        private static string GetHierarchyPath(Transform current)
        {
            string path = current.name;
            while (current.parent != null)
            {
                current = current.parent;
                path = $"{current.name}/{path}";
            }

            return $"{current.gameObject.scene.path}/{path}";
        }

        private static HashSet<int> GetOrCreateReservedIds(IDictionary<string, HashSet<int>> reservedIdsByBaseName, string canonicalBaseName)
        {
            if (!reservedIdsByBaseName.TryGetValue(canonicalBaseName, out var reservedIds))
            {
                reservedIds = new HashSet<int>();
                reservedIdsByBaseName[canonicalBaseName] = reservedIds;
            }

            return reservedIds;
        }

        private static string NormalizeBaseName(string baseName)
        {
            return string.IsNullOrWhiteSpace(baseName) ? "Item" : baseName.Trim();
        }

        private static string NormalizeStoredBaseName(string baseName)
        {
            return string.IsNullOrWhiteSpace(baseName) ? string.Empty : baseName.Trim();
        }

        private static void RepairProductIds(IEnumerable<Item> items)
        {
            var usedProductIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in items)
            {
                if (item == null)
                {
                    continue;
                }

                var serializedObject = new SerializedObject(item);
                var productIdProperty = serializedObject.FindProperty(ProductIdFieldName);
                string normalizedProductId = NormalizeProductId(productIdProperty.stringValue);
                bool needsRepair = string.IsNullOrWhiteSpace(normalizedProductId) || !usedProductIds.Add(normalizedProductId);

                if (needsRepair)
                {
                    normalizedProductId = GenerateUniqueProductId(item, usedProductIds);
                }

                if (string.Equals(productIdProperty.stringValue, normalizedProductId, StringComparison.Ordinal))
                {
                    continue;
                }

                productIdProperty.stringValue = normalizedProductId;
                serializedObject.ApplyModifiedPropertiesWithoutUndo();
                EditorUtility.SetDirty(item);
                EditorSceneManager.MarkSceneDirty(item.gameObject.scene);
            }
        }

        private static string GenerateUniqueProductId(Item item, ISet<string> usedProductIds)
        {
            string normalizedBaseName = NormalizeBaseName(item != null ? item.GetCanonicalPriceTagBaseName() : "Item");
            string slug = Slugify(normalizedBaseName);
            string baseCandidate = item != null && item.StablePriceTagId > 0
                ? $"{slug}-{item.StablePriceTagId:000}"
                : $"{slug}-{item?.GetStablePriceTagCollisionToken(6).ToLowerInvariant() ?? "000001"}";

            string candidate = baseCandidate;
            int suffix = 2;
            while (!usedProductIds.Add(candidate))
            {
                candidate = $"{baseCandidate}-{suffix}";
                suffix++;
            }

            return candidate;
        }

        private static string NormalizeProductId(string productId)
        {
            return string.IsNullOrWhiteSpace(productId) ? string.Empty : productId.Trim();
        }

        private static string Slugify(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "item";
            }

            var characters = value.Trim().ToLowerInvariant().ToCharArray();
            var slugCharacters = new List<char>(characters.Length);
            bool previousWasSeparator = false;

            foreach (char current in characters)
            {
                if (char.IsLetterOrDigit(current))
                {
                    slugCharacters.Add(current);
                    previousWasSeparator = false;
                    continue;
                }

                if (previousWasSeparator)
                {
                    continue;
                }

                slugCharacters.Add('-');
                previousWasSeparator = true;
            }

            string slug = new string(slugCharacters.ToArray()).Trim('-');
            return string.IsNullOrWhiteSpace(slug) ? "item" : slug;
        }

        private sealed class PendingAssignment
        {
            public PendingAssignment(Item item, string canonicalBaseName)
            {
                Item = item;
                CanonicalBaseName = canonicalBaseName;
            }

            public Item Item { get; }
            public string CanonicalBaseName { get; }
        }
    }
}
