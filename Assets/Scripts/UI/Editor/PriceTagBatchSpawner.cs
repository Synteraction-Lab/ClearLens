using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DarkPattern.UI.Editor
{
    /// <summary>
    /// Batch-instantiates price tag prefabs for Items in the scene so they can be art-directed in place.
    /// </summary>
    public class PriceTagBatchSpawner : ScriptableWizard
    {
        [Header("Prefab")]
        public PriceTag priceTagPrefab;

        [Header("Placement")]
        [Tooltip("Offset applied in world space (y: negative to go slightly below item)")]
        public float verticalOffset = -0.05f;

        [Tooltip("Optional additional world-space offset (overrides verticalOffset if set)")]
        public Vector3 offset = Vector3.zero;

        [Tooltip("Optional rotation override for spawned tags (leave zero to inherit parent)")]
        public Vector3 rotationOverride = Vector3.zero;

        [Tooltip("Optional parent for all spawned tags (defaults to each item's parent)")]
        public Transform parentOverride;

        [Header("Hierarchy")]
        [Tooltip("If enabled, generated tags are parented under this path (created if missing)")]
        public bool placeUnderPriceTagRoot = true;

        [Tooltip("Root path in the hierarchy for generated tags (e.g. 'PriceTag' or 'Environment/PriceTags')")]
        public string priceTagRootPath = "PriceTag";

        [Header("Scope")]
        [Tooltip("If true, only Items in the current selection are tagged. If false, all Items in the scene are tagged.")]
        public bool useSelectionOnly = true;

        [Header("Cleanup")]
        [Tooltip("Remove existing price tags in the target scope before generating new ones")]
        public bool removeExistingTags = false;

        [Tooltip("If true, only removes tags that originated from the provided prefab")]
        public bool onlyRemoveMatchingPrefab = true;

        [Header("Grouping")]
        [Tooltip("If enabled, items sharing the same price tag label that are close together will share one tag.")]
        public bool mergeSameClass = true;

        [Tooltip("Max distance between items with the same price tag label to share a tag.")]
        public float mergeDistance = 0.35f;

        private Transform _cachedRoot;

        [MenuItem("Tools/Price Tags/Generate For Items...", priority = 2000)]
        private static void CreateWizard()
        {
            DisplayWizard<PriceTagBatchSpawner>("Generate Price Tags", "Generate");
        }

        private void OnWizardUpdate()
        {
            helpString = priceTagPrefab ? "Configure options, then Generate." : "Assign a PriceTag prefab.";
            isValid = priceTagPrefab != null;
            mergeDistance = Mathf.Max(0.01f, mergeDistance);
        }

        private void OnWizardCreate()
        {
            if (!priceTagPrefab) return;

            PriceTagIdentityUtility.RefreshAllLoadedItems();

            Item[] items = useSelectionOnly ? GetSelectedItems() : FindObjectsOfType<Item>(true);
            if (items == null || items.Length == 0)
            {
                Debug.LogWarning("[PriceTagBatchSpawner] No Items found to tag.");
                return;
            }

            int createdCount = 0;
            Undo.IncrementCurrentGroup();
            int undoGroup = Undo.GetCurrentGroup();

            int removedCount = 0;
            if (removeExistingTags)
            {
                removedCount = RemoveExistingTags(items);
            }

            var itemsByDisplayName = GroupByDisplayName(items);

            foreach (var kvp in itemsByDisplayName)
            {
                var targets = kvp.Value;
                if (mergeSameClass)
                {
                    foreach (var cluster in BuildClusters(targets))
                    {
                        Item anchor = SelectRepresentative(cluster);
                        createdCount += SpawnTag(anchor, cluster.Length);
                    }
                }
                else
                {
                    foreach (var target in targets)
                    {
                        createdCount += SpawnTag(target, 1);
                    }
                }
            }

            Undo.CollapseUndoOperations(undoGroup);
            Debug.Log($"[PriceTagBatchSpawner] Removed {removedCount} old tag(s), generated {createdCount} price tag(s) for {items.Length} item(s).");
        }

        private Dictionary<string, List<Item>> GroupByDisplayName(IEnumerable<Item> items)
        {
            var dict = new Dictionary<string, List<Item>>();

            foreach (var item in items)
            {
                if (item == null) continue;
                string displayName = item.GetCanonicalPriceTagBaseName();
                if (!dict.TryGetValue(displayName, out var list))
                {
                    list = new List<Item>();
                    dict[displayName] = list;
                }
                list.Add(item);
            }

            return dict;
        }

        private List<Item[]> BuildClusters(List<Item> items)
        {
            var clusters = new List<List<Item>>();

            foreach (var item in items)
            {
                bool added = false;
                foreach (var cluster in clusters)
                {
                    if (Vector3.Distance(item.transform.position, GetCenter(cluster)) <= mergeDistance)
                    {
                        cluster.Add(item);
                        added = true;
                        break;
                    }
                }

                if (!added)
                {
                    clusters.Add(new List<Item> { item });
                }
            }

            return clusters.Select(c => c.ToArray()).ToList();
        }

        private int RemoveExistingTags(IEnumerable<Item> items)
        {
            var roots = new HashSet<Transform>();
            foreach (var item in items)
            {
                if (item == null) continue;
                Transform parent = parentOverride ? parentOverride : item.transform.parent;
                if (parent != null)
                {
                    roots.Add(parent);
                }
            }

            var priceTagRoot = GetPriceTagRoot(createIfMissing: false);
            if (priceTagRoot != null)
            {
                roots.Add(priceTagRoot);
            }

            int removed = 0;
            foreach (var root in roots)
            {
                var tags = root.GetComponentsInChildren<PriceTag>(true);
                foreach (var tag in tags)
                {
                    if (tag == null) continue;
                    if (onlyRemoveMatchingPrefab && priceTagPrefab != null)
                    {
                        var sourceComponent = PrefabUtility.GetCorrespondingObjectFromSource(tag);
                        var sourceGameObject = PrefabUtility.GetCorrespondingObjectFromSource(tag.gameObject);
                        bool matchesPrefab = sourceComponent == priceTagPrefab ||
                                             (sourceGameObject != null && sourceGameObject == priceTagPrefab.gameObject);
                        if (!matchesPrefab) continue;
                    }

                    Undo.DestroyObjectImmediate(tag.gameObject);
                    removed++;
                }
            }

            return removed;
        }

        private Item SelectRepresentative(Item[] cluster)
        {
            if (cluster == null || cluster.Length == 0) return null;

            Transform sceneCamera = SceneView.lastActiveSceneView != null
                ? SceneView.lastActiveSceneView.camera.transform
                : null;

            if (sceneCamera == null)
            {
                return cluster[0];
            }

            Item closest = null;
            float closestDistance = float.MaxValue;

            foreach (var item in cluster)
            {
                if (item == null) continue;
                float dist = Vector3.Distance(item.transform.position, sceneCamera.position);
                if (dist < closestDistance)
                {
                    closestDistance = dist;
                    closest = item;
                }
            }

            return closest ?? cluster[0];
        }

        private int SpawnTag(Item anchorItem, int clusterSize)
        {
            if (anchorItem == null) return 0;

            Transform parent = GetSpawnParent(anchorItem);

            var spawned = PrefabUtility.InstantiatePrefab(priceTagPrefab, parent) as PriceTag;
            if (spawned == null) return 0;

            Vector3 chosenOffset = offset != Vector3.zero ? offset : new Vector3(0f, verticalOffset, 0f);
            Vector3 targetPosition = anchorItem.transform.position + chosenOffset;
            spawned.transform.position = targetPosition;

            if (rotationOverride != Vector3.zero)
            {
                spawned.transform.rotation = Quaternion.Euler(rotationOverride);
            }
            else
            {
                spawned.transform.rotation = parent ? parent.rotation : Quaternion.identity;
            }
            spawned.name = $"PriceTag_{anchorItem.GetInstanceID()}";

            spawned.SetItem(anchorItem);

            Undo.RegisterCreatedObjectUndo(spawned.gameObject, "Create Price Tag");

            if (clusterSize > 1)
            {
                Debug.Log($"[PriceTagBatchSpawner] '{spawned.name}' covers {clusterSize} nearby items for label '{anchorItem.GetCanonicalPriceTagBaseName()}'.");
            }

            return 1;
        }

        private Item[] GetSelectedItems()
        {
            var results = new HashSet<Item>();

            foreach (var go in Selection.gameObjects)
            {
                if (go == null) continue;

                foreach (var item in go.GetComponentsInParent<Item>(true))
                {
                    results.Add(item);
                }

                foreach (var item in go.GetComponentsInChildren<Item>(true))
                {
                    results.Add(item);
                }
            }

            return results.ToArray();
        }

        private Vector3 GetCenter(List<Item> cluster)
        {
            if (cluster == null || cluster.Count == 0) return Vector3.zero;

            Vector3 sum = Vector3.zero;
            int count = 0;
            foreach (var item in cluster)
            {
                if (item == null) continue;
                sum += item.transform.position;
                count++;
            }

            return count > 0 ? sum / count : Vector3.zero;
        }

        private Transform GetSpawnParent(Item anchorItem)
        {
            if (parentOverride) return parentOverride;

            var root = GetPriceTagRoot(createIfMissing: true);
            if (root) return root;

            return anchorItem.transform.parent;
        }

        private Transform GetPriceTagRoot(bool createIfMissing)
        {
            if (!placeUnderPriceTagRoot || string.IsNullOrWhiteSpace(priceTagRootPath))
            {
                return null;
            }

            if (_cachedRoot != null) return _cachedRoot;

            string[] parts = priceTagRootPath.Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return null;

            Transform current = null;

            // Find or create the first root object
            var activeScene = SceneManager.GetActiveScene();
            foreach (var rootObj in activeScene.GetRootGameObjects())
            {
                if (rootObj.name == parts[0])
                {
                    current = rootObj.transform;
                    break;
                }
            }

            if (current == null)
            {
                if (!createIfMissing) return null;
                current = new GameObject(parts[0]).transform;
                Undo.RegisterCreatedObjectUndo(current.gameObject, "Create Price Tag Root");
            }

            // Walk/create child path
            for (int i = 1; i < parts.Length; i++)
            {
                Transform next = current.Find(parts[i]);
                if (next == null)
                {
                    if (!createIfMissing) return null;
                    var child = new GameObject(parts[i]).transform;
                    child.SetParent(current);
                    next = child;
                    Undo.RegisterCreatedObjectUndo(child.gameObject, "Create Price Tag Root");
                }
                current = next;
            }

            _cachedRoot = current;
            return _cachedRoot;
        }
    }
}
