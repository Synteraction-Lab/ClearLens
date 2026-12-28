using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;

/// <summary>
/// Simple visual rendering test for ItemManager highlight features.
/// Focus: Trigger visual states and observe results in Scene View.
/// </summary>
public class ItemManagerRenderingTest : EditorWindow
{
    private ItemManager itemManager;
    private List<int> availableCategories = new List<int>();
    private string statusMessage = "";

    [MenuItem("DarkPattern/Tests/Item Manager Rendering Test")]
    public static void ShowWindow()
    {
        var window = GetWindow<ItemManagerRenderingTest>("Item Rendering Test");
        window.minSize = new Vector2(350, 400);
    }

    private void OnEnable()
    {
        RefreshItemManager();
    }

    private void RefreshItemManager()
    {
        itemManager = FindObjectOfType<ItemManager>();

        if (itemManager == null)
        {
            statusMessage = "ItemManager not found. Please load a scene with ItemManager.";
            availableCategories.Clear();
            return;
        }

        // Get available categories from ItemManager
        availableCategories = itemManager.Categories.Keys.OrderBy(k => k).ToList();

        // Count total items
        int totalItems = 0;
        foreach (var cat in itemManager.Categories.Values)
            totalItems += cat.Count;

        statusMessage = $"Found ItemManager with {availableCategories.Count} categories, {totalItems} total items.";
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(10);
        EditorGUILayout.LabelField("Item Manager Visual Rendering Test", EditorStyles.boldLabel);
        EditorGUILayout.Space(5);

        // Status
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Status", EditorStyles.boldLabel);
        EditorGUILayout.LabelField(statusMessage);

        if (GUILayout.Button("Refresh"))
        {
            RefreshItemManager();
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(10);

        if (itemManager == null)
        {
            EditorGUILayout.HelpBox("Please load a scene with ItemManager to begin testing.", MessageType.Warning);
            return;
        }

        // Single Category Tests
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Single Category Tests", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("Click to highlight individual categories:");

        foreach (int categoryId in availableCategories)
        {
            int itemCount = itemManager.Categories[categoryId].Count;
            int withEffect = itemManager.Categories[categoryId].Count(item => item && item.EffectState);

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField($"Category {categoryId} ({itemCount} items, {withEffect} with effect):", GUILayout.Width(200));

            if (GUILayout.Button($"Highlight"))
            {
                itemManager.HighlightCategory(categoryId);
                statusMessage = $"Highlighted category {categoryId}";
            }

            EditorGUILayout.EndHorizontal();
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(10);

        // Multi-Category Tests
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Multi-Category Tests", EditorStyles.boldLabel);

        if (availableCategories.Count >= 2)
        {
            if (GUILayout.Button("Highlight First Two Categories"))
            {
                var firstTwo = availableCategories.Take(2);
                itemManager.SetActiveCategories(firstTwo, dimOthers: false);
                statusMessage = $"Highlighted categories {string.Join(", ", firstTwo)}, others neutral";
            }
        }

        if (GUILayout.Button("Highlight All Categories"))
        {
            itemManager.SetActiveCategories(availableCategories, dimOthers: false);
            statusMessage = "All categories highlighted";
        }

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(10);

        // Reset Tests
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Reset Tests", EditorStyles.boldLabel);

        if (GUILayout.Button("Reset All"))
        {
            itemManager.SetActiveCategories(new int[0], dimOthers: false);
            statusMessage = "Reset all categories to normal state";
        }

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(10);

        // Quick Actions
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Quick Visual Scenarios", EditorStyles.boldLabel);

        if (GUILayout.Button("Test Scenario 1: Single Highlight"))
        {
            if (availableCategories.Count > 0)
            {
                itemManager.SetActiveCategory(availableCategories[0], dimOthers: false);
                statusMessage = "Scenario 1: Single category highlighted, others neutral";
            }
        }

        if (GUILayout.Button("Test Scenario 2: Multiple Active"))
        {
            if (availableCategories.Count >= 2)
            {
                itemManager.SetActiveCategories(availableCategories.Take(2), dimOthers: false);
                statusMessage = "Scenario 2: Multiple active categories, others neutral";
            }
        }

        if (GUILayout.Button("Test Scenario 3: All Active"))
        {
            itemManager.SetActiveCategories(availableCategories, dimOthers: false);
            statusMessage = "Scenario 3: All categories active/highlighted";
        }

        if (GUILayout.Button("Test Scenario 4: None Active"))
        {
            itemManager.SetActiveCategories(new int[0], dimOthers: false);
            statusMessage = "Scenario 4: No active categories, all neutral";
        }

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space(10);

        // Instructions
        EditorGUILayout.HelpBox(
            "Visual Test Instructions:\n" +
            "1. Click buttons to trigger different visual states\n" +
            "2. Observe the results in Scene View\n" +
            "3. Highlighted items should have cyan tint\n" +
            "4. Use Reset All to return to normal state",
            MessageType.Info);

        EditorGUILayout.Space(10);

        // Diagnostics
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Diagnostics", EditorStyles.boldLabel);

        int totalItemsWithoutEffect = 0;
        foreach (var kvp in itemManager.Categories)
        {
            totalItemsWithoutEffect += kvp.Value.Count(item => !item || !item.EffectState);
        }

        if (totalItemsWithoutEffect > 0)
        {
            EditorGUILayout.HelpBox($"WARNING: {totalItemsWithoutEffect} items missing VisualEffectState component!\n" +
                                     "These items will not show highlight effects.\n" +
                                     "Check console for details after clicking a test button.",
                                     MessageType.Warning);
        }
        else
        {
            EditorGUILayout.LabelField("✓ All items have VisualEffectState components");
        }

        EditorGUILayout.LabelField($"Active Categories: {string.Join(", ", itemManager.ActiveCategoryIds)}");

        EditorGUILayout.EndVertical();
    }
}
