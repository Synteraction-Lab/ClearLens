using UnityEngine;

public class ItemCategory : MonoBehaviour
{
    public int categoryId;

    void Start()
    {
        if (!ItemManager.Instance) return;

        // Ensure the category bucket exists even if there are no child items
        ItemManager.Instance.EnsureCategory(categoryId);

        // Register all child items in this category
        foreach (var item in GetComponentsInChildren<Item>(true))
        {
            ItemManager.Instance.Register(categoryId, item);
        }

        int count = 0;
        if (ItemManager.Instance.Categories.TryGetValue(categoryId, out var list) && list != null)
        {
            count = list.Count;
        }

        Debug.Log($"Registered {count} items for category {categoryId}");
    }

    void OnDestroy()
    {
        if (!ItemManager.Instance) return;

        foreach (var item in GetComponentsInChildren<Item>(true))
        {
            ItemManager.Instance.Unregister(categoryId, item);
        }
    }
}
