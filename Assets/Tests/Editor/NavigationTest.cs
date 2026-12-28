using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;

public class NavigationTest : EditorWindow
{
    private NavigationManager navigationManager;
    private NavigationPath currentPath;
    private List<Item> availableItems = new List<Item>();
    private string[] itemNames;
    private int selectedItemIndex = 0;
    private int categoryId = 0;
    private Vector3 targetPosition = Vector3.zero;
    private string statusMessage = "Ready";

    // Path diagnostics
    private NavMeshPath testPath;
    private bool pathValid = false;
    private float pathLength = 0f;
    private int cornerCount = 0;
    private float distanceToTarget = 0f;

    // Visualization settings
    private bool showPathPreview = true;
    private Color pathColor = new Color(0f, 1f, 0f, 0.8f);
    private Color destinationColor = Color.red;
    private bool autoUpdate = false;

    [MenuItem("DarkPattern/Tests/Navigation Test")]
    public static void ShowWindow()
    {
        var window = GetWindow<NavigationTest>("Navigation Test");
        window.minSize = new Vector2(350, 450);
    }

    private void OnEnable()
    {
        RefreshNavigationSystem();
        testPath = new NavMeshPath();

        // Subscribe to scene GUI
        SceneView.duringSceneGui += OnSceneGUI;
    }

    private void OnDisable()
    {
        // Unsubscribe from scene GUI
        SceneView.duringSceneGui -= OnSceneGUI;
    }

    private void RefreshNavigationSystem()
    {
        navigationManager = FindObjectOfType<NavigationManager>();

        if (navigationManager == null)
        {
            // Try to create one if it doesn't exist
            GameObject go = GameObject.Find("NavigationManager");
            if (go == null)
            {
                go = new GameObject("NavigationManager");
            }
            navigationManager = go.GetComponent<NavigationManager>();
            if (navigationManager == null)
            {
                navigationManager = go.AddComponent<NavigationManager>();
            }
            statusMessage = "Created NavigationManager";
        }
        else
        {
            statusMessage = "NavigationManager found";
        }

        // Find current path
        currentPath = FindObjectOfType<NavigationPath>();

        // Refresh item list
        RefreshItemList();
    }

    private void RefreshItemList()
    {
        availableItems = FindObjectsOfType<Item>().OrderBy(i => i.gameObject.name).ToList();
        itemNames = new string[availableItems.Count + 1];
        itemNames[0] = "-- Select Item --";
        for (int i = 0; i < availableItems.Count; i++)
        {
            itemNames[i + 1] = availableItems[i].gameObject.name;
        }
    }

    private Vector3 GetPlayerPosition()
    {
        // Try to find OVR camera rig first (for VR)
        GameObject ovrRig = GameObject.Find("OVRCameraRig");
        if (ovrRig != null)
        {
            Transform centerEye = ovrRig.transform.Find("TrackingSpace/CenterEyeAnchor");
            if (centerEye != null)
                return centerEye.position;
            return ovrRig.transform.position;
        }

        // Fallback to main camera
        Camera mainCam = Camera.main;
        if (mainCam != null)
        {
            return mainCam.transform.position;
        }

        // Fallback to scene view camera
        if (SceneView.lastActiveSceneView != null)
        {
            return SceneView.lastActiveSceneView.camera.transform.position;
        }

        return Vector3.zero;
    }

    private void UpdatePathDiagnostics(Vector3 destination)
    {
        Vector3 playerPos = GetPlayerPosition();
        NavMeshHit navHit;

        // Project positions for accurate path calculation
        Vector3 walkablePlayerPos = playerPos;
        if (NavMesh.SamplePosition(playerPos, out navHit, 2.0f, NavMesh.AllAreas))
            walkablePlayerPos = navHit.position;

        Vector3 walkableDestination = destination;
        if (NavMesh.SamplePosition(destination, out navHit, 10.0f, NavMesh.AllAreas))
            walkableDestination = navHit.position;

        if (NavMesh.CalculatePath(walkablePlayerPos, walkableDestination, NavMesh.AllAreas, testPath))
        {
            pathValid = testPath.status == NavMeshPathStatus.PathComplete;
            cornerCount = testPath.corners.Length;

            // Calculate path length
            pathLength = 0f;
            for (int i = 1; i < testPath.corners.Length; i++)
            {
                pathLength += Vector3.Distance(testPath.corners[i - 1], testPath.corners[i]);
            }

            distanceToTarget = Vector3.Distance(playerPos, destination);
        }
        else
        {
            pathValid = false;
            pathLength = 0f;
            cornerCount = 0;
            distanceToTarget = 0f;
        }
    }

    private void OnGUI()
    {
        EditorGUILayout.Space();

        // Status Section
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Status", EditorStyles.boldLabel);
        EditorGUILayout.LabelField($"Status: {statusMessage}");

        if (GUILayout.Button("Refresh"))
        {
            RefreshNavigationSystem();
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Quick Navigation Tests
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Quick Tests", EditorStyles.boldLabel);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Navigate to Random Item"))
        {
            if (availableItems.Count > 0)
            {
                Item randomItem = availableItems[Random.Range(0, availableItems.Count)];
                NavigateToItem(randomItem);
                statusMessage = $"Navigating to: {randomItem.gameObject.name}";
            }
            else
            {
                statusMessage = "No items found in scene";
            }
        }

        if (GUILayout.Button("Clear Path"))
        {
            if (navigationManager != null)
            {
                navigationManager.HidePath();
                statusMessage = "Path cleared";
            }
        }
        EditorGUILayout.EndHorizontal();

        // Path status
        bool isActive = navigationManager != null && navigationManager.IsPathActive();
        EditorGUILayout.LabelField($"Path Active: {(isActive ? "✓" : "✗")}");

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Item Navigation
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Item Navigation", EditorStyles.boldLabel);

        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Select Item:", GUILayout.Width(80));
        if (itemNames != null && itemNames.Length > 0)
        {
            selectedItemIndex = EditorGUILayout.Popup(selectedItemIndex, itemNames);
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.LabelField($"Items Found: {availableItems.Count}");

        if (GUILayout.Button("Navigate to Selected Item") && selectedItemIndex > 0)
        {
            Item selectedItem = availableItems[selectedItemIndex - 1];
            NavigateToItem(selectedItem);
            statusMessage = $"Navigating to: {selectedItem.gameObject.name}";
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Category Navigation
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Category Navigation", EditorStyles.boldLabel);

        categoryId = EditorGUILayout.IntField("Category ID:", categoryId);

        // Show items in category count
        if (ItemManager.Instance != null && ItemManager.Instance.Categories.ContainsKey(categoryId))
        {
            int itemCount = ItemManager.Instance.Categories[categoryId].Count;
            EditorGUILayout.LabelField($"Items in Category: {itemCount}");
        }
        else
        {
            EditorGUILayout.LabelField("Items in Category: 0");
        }

        if (GUILayout.Button("Navigate to Category Item"))
        {
            if (navigationManager != null)
            {
                navigationManager.ShowPathToCategoryItem(categoryId);
                statusMessage = $"Navigating to category {categoryId} item";

                // Update diagnostics
                Vector3? dest = navigationManager.GetCurrentDestination();
                if (dest.HasValue)
                {
                    UpdatePathDiagnostics(dest.Value);
                }
            }
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Position Navigation
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Position Navigation", EditorStyles.boldLabel);

        targetPosition = EditorGUILayout.Vector3Field("Target Position:", targetPosition);

        if (navigationManager != null)
        {
            Vector3? currentDest = navigationManager.GetCurrentDestination();
            if (currentDest.HasValue)
            {
                EditorGUILayout.LabelField($"Current Destination: {currentDest.Value}");
            }
        }

        if (GUILayout.Button("Navigate to Position"))
        {
            if (navigationManager != null)
            {
                navigationManager.ShowPathToPosition(targetPosition);
                statusMessage = $"Navigating to: {targetPosition}";
                UpdatePathDiagnostics(targetPosition);
            }
        }
        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Path Visualization Settings
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Visualization Settings", EditorStyles.boldLabel);

        showPathPreview = EditorGUILayout.Toggle("Show Path Preview", showPathPreview);
        pathColor = EditorGUILayout.ColorField("Path Color", pathColor);
        destinationColor = EditorGUILayout.ColorField("Destination Color", destinationColor);
        autoUpdate = EditorGUILayout.Toggle("Auto-Update Path", autoUpdate);

        EditorGUILayout.EndVertical();
        EditorGUILayout.Space();

        // Path Diagnostics
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Path Diagnostics", EditorStyles.boldLabel);

        EditorGUILayout.LabelField($"Path Valid: {(pathValid ? "✓" : "✗")}");
        EditorGUILayout.LabelField($"Path Length: {pathLength:F1}m");
        EditorGUILayout.LabelField($"Corner Count: {cornerCount}");
        EditorGUILayout.LabelField($"Distance to Target: {distanceToTarget:F1}m");

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Test Scenarios
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Test Scenarios", EditorStyles.boldLabel);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Farthest Item"))
        {
            NavigateToFarthestItem();
        }
        if (GUILayout.Button("Nearest Item"))
        {
            NavigateToNearestItem();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("Category Tour"))
        {
            StartCategoryTour();
        }
        if (GUILayout.Button("Test Partial Path"))
        {
            TestPartialPath();
        }
        EditorGUILayout.EndHorizontal();

        EditorGUILayout.EndVertical();

        EditorGUILayout.Space();

        // Instructions
        EditorGUILayout.HelpBox(
            "Navigation Test Tool:\n" +
            "• Tests navigation path calculation and visualization\n" +
            "• Requires NavMesh to be baked in scene\n" +
            "• Works with Item components for navigation targets\n" +
            "• Preview paths in Scene view when enabled",
            MessageType.Info
        );

        EditorGUILayout.Space();

        // System Diagnostics
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("System Diagnostics", EditorStyles.boldLabel);

        // Check NavMesh
        NavMeshTriangulation triangulation = NavMesh.CalculateTriangulation();
        bool navMeshBaked = triangulation.vertices.Length > 0;
        EditorGUILayout.LabelField($"NavMesh Baked: {(navMeshBaked ? "✓" : "✗ - Please bake NavMesh")}");

        // Check player transform
        Vector3 playerPos = GetPlayerPosition();
        bool playerFound = playerPos != Vector3.zero;
        EditorGUILayout.LabelField($"Player Transform: {(playerFound ? "✓ Found" : "✗ Not found")}");

        // Check NavigationPath
        EditorGUILayout.LabelField($"NavigationPath: {(currentPath != null ? "✓ Active" : "✗ Not active")}");

        // Check material
        if (navigationManager != null)
        {
            var managerObj = navigationManager.gameObject;
            var serializedObj = new SerializedObject(navigationManager);
            var materialProp = serializedObj.FindProperty("defaultPathMaterial");
            bool hasMaterial = materialProp != null && materialProp.objectReferenceValue != null;
            EditorGUILayout.LabelField($"Path Material: {(hasMaterial ? "✓ Assigned" : "⚠ Not assigned")}");
        }

        EditorGUILayout.EndVertical();

        // Auto-update in editor
        if (autoUpdate && navigationManager != null)
        {
            Vector3? dest = navigationManager.GetCurrentDestination();
            if (dest.HasValue)
            {
                UpdatePathDiagnostics(dest.Value);
                SceneView.RepaintAll();
            }
        }
    }

    private void NavigateToItem(Item item)
    {
        if (navigationManager != null && item != null)
        {
            navigationManager.ShowPathToItem(item);
            UpdatePathDiagnostics(item.transform.position);
        }
    }

    private void NavigateToFarthestItem()
    {
        if (availableItems.Count == 0) return;

        Vector3 playerPos = GetPlayerPosition();
        Item farthestItem = null;
        float maxDistance = 0f;

        foreach (var item in availableItems)
        {
            float distance = Vector3.Distance(playerPos, item.transform.position);
            if (distance > maxDistance)
            {
                maxDistance = distance;
                farthestItem = item;
            }
        }

        if (farthestItem != null)
        {
            NavigateToItem(farthestItem);
            statusMessage = $"Navigating to farthest: {farthestItem.gameObject.name} ({maxDistance:F1}m)";
        }
    }

    private void NavigateToNearestItem()
    {
        if (availableItems.Count == 0) return;

        Vector3 playerPos = GetPlayerPosition();
        Item nearestItem = null;
        float minDistance = float.MaxValue;

        foreach (var item in availableItems)
        {
            float distance = Vector3.Distance(playerPos, item.transform.position);
            if (distance < minDistance)
            {
                minDistance = distance;
                nearestItem = item;
            }
        }

        if (nearestItem != null)
        {
            NavigateToItem(nearestItem);
            statusMessage = $"Navigating to nearest: {nearestItem.gameObject.name} ({minDistance:F1}m)";
        }
    }

    private void StartCategoryTour()
    {
        if (ItemManager.Instance == null) return;

        var categories = ItemManager.Instance.Categories.Keys.ToList();
        if (categories.Count > 0)
        {
            int randomCategory = categories[Random.Range(0, categories.Count)];
            if (navigationManager != null)
            {
                navigationManager.ShowPathToCategoryItem(randomCategory);
                statusMessage = $"Category tour: navigating to category {randomCategory}";

                Vector3? dest = navigationManager.GetCurrentDestination();
                if (dest.HasValue)
                {
                    UpdatePathDiagnostics(dest.Value);
                }
            }
        }
        else
        {
            statusMessage = "No categories found";
        }
    }

    private void TestPartialPath()
    {
        // Try to navigate to an unreachable position (very high up)
        Vector3 unreachablePos = GetPlayerPosition() + Vector3.up * 100f + Vector3.forward * 10f;

        if (navigationManager != null)
        {
            navigationManager.ShowPathToPosition(unreachablePos);
            statusMessage = "Testing partial path to unreachable position";
            UpdatePathDiagnostics(unreachablePos);
        }
    }

    private void OnSceneGUI(SceneView sceneView)
    {
        if (!showPathPreview || testPath == null) return;

        // Draw path
        if (testPath.corners != null && testPath.corners.Length > 1)
        {
            Handles.color = pathColor;

            for (int i = 0; i < testPath.corners.Length - 1; i++)
            {
                Handles.DrawLine(testPath.corners[i], testPath.corners[i + 1]);

                // Draw corner markers
                Handles.color = Color.white;
                Handles.DrawWireCube(testPath.corners[i], Vector3.one * 0.1f);
                Handles.color = pathColor;
            }

            // Draw last corner
            if (testPath.corners.Length > 0)
            {
                Handles.color = Color.white;
                Handles.DrawWireCube(testPath.corners[testPath.corners.Length - 1], Vector3.one * 0.1f);
            }
        }

        // Draw destination
        if (navigationManager != null)
        {
            Vector3? dest = navigationManager.GetCurrentDestination();
            if (dest.HasValue)
            {
                Handles.color = destinationColor;
                Handles.DrawWireArc(dest.Value, Vector3.up, Vector3.forward, 360, 0.5f);
                Handles.DrawLine(dest.Value, dest.Value + Vector3.up * 2f);

                // Draw info text
                Vector3 textPos = dest.Value + Vector3.up * 2.5f;
                string info = $"Distance: {distanceToTarget:F1}m\nPath: {pathLength:F1}m";
                Handles.Label(textPos, info, EditorStyles.whiteBoldLabel);
            }
        }

        // Draw player position
        Vector3 playerPos = GetPlayerPosition();
        if (playerPos != Vector3.zero)
        {
            Handles.color = Color.yellow;
            Handles.DrawWireArc(playerPos, Vector3.up, Vector3.forward, 360, 0.3f);
        }
    }
}