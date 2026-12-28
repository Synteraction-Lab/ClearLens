using UnityEngine;
using UnityEditor;
using DarkPattern.UI;

/// <summary>
/// Editor window for testing the TooltipManager system
/// </summary>
public class TooltipManagerTest : EditorWindow
{
    // Test settings
    private string testTitle = "Test Tooltip";
    private string testDescription = "This is a test tooltip to verify the tooltip system works correctly.";
    private Vector3 tooltipOffset = new Vector3(0, 1.5f, 2f);

    // Category test settings
    private int testCategoryId = 1;
    private bool testCategory = false;

    // Status tracking
    private string statusMessage = "Ready";
    private bool tooltipsEnabled = true;

    // Position settings
    private bool useSceneViewCamera = true;
    private Vector3 customPosition = Vector3.zero;

    // Positioning mode settings (for testing new features)
    private bool testOptimalPositioning = true;
    private float testMinDistance = 1.0f;
    private float testMaxDistance = 2.0f;

    [MenuItem("DarkPattern/Tests/Tooltip Manager Test")]
    public static void ShowWindow()
    {
        var window = GetWindow<TooltipManagerTest>("Tooltip Test");
        window.minSize = new Vector2(350, 500);
    }

    private void OnEnable()
    {
        CheckTooltipManager();
    }

    private void OnGUI()
    {
        EditorGUILayout.Space(10);

        // Title
        EditorGUILayout.LabelField("Tooltip Manager Test", EditorStyles.boldLabel);
        EditorGUILayout.Space(5);

        // Status Section
        DrawStatusSection();
        EditorGUILayout.Space();

        // Test Settings Section
        DrawTestSettingsSection();
        EditorGUILayout.Space();

        // Position Settings Section
        DrawPositionSettingsSection();
        EditorGUILayout.Space();

        // Positioning Mode Section
        DrawPositioningModeSection();
        EditorGUILayout.Space();

        // Test Actions Section
        DrawTestActionsSection();
        EditorGUILayout.Space();

        // Instructions
        DrawInstructionsSection();

        // Auto-refresh in play mode
        if (EditorApplication.isPlaying)
        {
            Repaint();
        }
    }

    private void DrawStatusSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Status", EditorStyles.boldLabel);

        // Manager status
        bool managerExists = TooltipManager.Instance != null;
        string managerStatus = managerExists ? "Active" : "Not Found (Enter Play Mode)";
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.LabelField("Manager:", managerStatus);
        if (managerExists)
        {
            tooltipsEnabled = TooltipManager.Instance.IsEnabled();
            EditorGUILayout.LabelField($"Tooltips: {(tooltipsEnabled ? "Enabled" : "Disabled")}");
        }
        EditorGUILayout.EndHorizontal();

        // Status message
        EditorGUILayout.LabelField($"Last Action: {statusMessage}");

        if (GUILayout.Button("Refresh Status"))
        {
            CheckTooltipManager();
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawTestSettingsSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Test Settings", EditorStyles.boldLabel);

        testTitle = EditorGUILayout.TextField("Title:", testTitle);
        EditorGUILayout.LabelField("Description:");
        testDescription = EditorGUILayout.TextArea(testDescription, GUILayout.Height(40));
        tooltipOffset = EditorGUILayout.Vector3Field("Position Offset:", tooltipOffset);

        EditorGUILayout.Space(5);

        testCategory = EditorGUILayout.Toggle("Test Category Tooltip", testCategory);
        if (testCategory)
        {
            testCategoryId = EditorGUILayout.IntField("Category ID:", testCategoryId);
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawPositionSettingsSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Position Settings", EditorStyles.boldLabel);

        useSceneViewCamera = EditorGUILayout.Toggle("Use Scene Camera", useSceneViewCamera);

        if (!useSceneViewCamera)
        {
            customPosition = EditorGUILayout.Vector3Field("Custom Position:", customPosition);
        }
        else
        {
            Vector3 currentPos = GetTestPosition();
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField("Current Position:");
            GUI.enabled = false;
            EditorGUILayout.Vector3Field("", currentPos);
            GUI.enabled = true;
            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawPositioningModeSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Positioning Mode Settings", EditorStyles.boldLabel);

        testOptimalPositioning = EditorGUILayout.Toggle("Use Optimal Positioning", testOptimalPositioning);

        if (testOptimalPositioning)
        {
            EditorGUILayout.HelpBox("Tooltip will appear between camera and object at optimal distance", MessageType.Info);
            testMinDistance = EditorGUILayout.Slider("Min Distance from Camera", testMinDistance, 0.5f, 2.0f);
            testMaxDistance = EditorGUILayout.Slider("Max Distance from Camera", testMaxDistance, 1.0f, 3.5f);

            if (testMinDistance > testMaxDistance)
            {
                testMinDistance = testMaxDistance;
            }
        }
        else
        {
            EditorGUILayout.HelpBox("Tooltip will appear at object position (classic mode)", MessageType.Info);
        }

        EditorGUILayout.EndVertical();
    }

    private void DrawTestActionsSection()
    {
        EditorGUILayout.BeginVertical(EditorStyles.helpBox);
        EditorGUILayout.LabelField("Test Actions", EditorStyles.boldLabel);

        if (!EditorApplication.isPlaying)
        {
            EditorGUILayout.HelpBox("Enter Play Mode to test tooltips", MessageType.Warning);
        }

        GUI.enabled = EditorApplication.isPlaying && TooltipManager.Instance != null;

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Show Tooltip"))
        {
            ShowTooltip();
        }

        if (GUILayout.Button("Hide Tooltip"))
        {
            HideTooltip();
        }

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("Hide Delayed"))
        {
            HideTooltipDelayed();
        }

        if (GUILayout.Button("Toggle Enabled"))
        {
            ToggleEnabled();
        }

        EditorGUILayout.EndHorizontal();

        if (testCategory)
        {
            if (GUILayout.Button("Show Category Tooltip"))
            {
                ShowCategoryTooltip();
            }
        }

        GUI.enabled = true;

        EditorGUILayout.EndVertical();
    }

    private void DrawInstructionsSection()
    {
        EditorGUILayout.HelpBox(
            "Tooltip Test Instructions:\n" +
            "1. Enter Play Mode to enable testing\n" +
            "2. Configure test settings above\n" +
            "3. Click buttons to test tooltip functions\n" +
            "4. Observe results in Scene/Game view\n" +
            "5. Check console for debug messages",
            MessageType.Info);
    }

    private void ShowTooltip()
    {
        if (TooltipManager.Instance != null)
        {
            Vector3 position = GetTestPosition() + tooltipOffset;
            TooltipManager.Instance.ShowTooltip(testTitle, testDescription, position);
            statusMessage = $"Showing tooltip at {position:F2}";
            Debug.Log($"[TooltipTest] Showing tooltip: '{testTitle}' at {position}");
        }
        else
        {
            statusMessage = "ERROR: TooltipManager.Instance is null!";
            Debug.LogError("[TooltipTest] TooltipManager.Instance is null!");
        }
    }

    private void HideTooltip()
    {
        if (TooltipManager.Instance != null)
        {
            TooltipManager.Instance.HideTooltip();
            statusMessage = "Hiding tooltip immediately";
            Debug.Log("[TooltipTest] Hiding tooltip");
        }
    }

    private void HideTooltipDelayed()
    {
        if (TooltipManager.Instance != null)
        {
            TooltipManager.Instance.HideTooltipDelayed();
            statusMessage = "Hiding tooltip with delay";
            Debug.Log("[TooltipTest] Hiding tooltip with delay");
        }
    }

    private void ShowCategoryTooltip()
    {
        if (TooltipManager.Instance != null)
        {
            Vector3 position = GetTestPosition() + tooltipOffset;
            TooltipManager.Instance.ShowCategoryTooltip(testCategoryId, position);
            statusMessage = $"Showing category {testCategoryId} tooltip";
            Debug.Log($"[TooltipTest] Showing category tooltip for ID: {testCategoryId}");
        }
    }

    private void ToggleEnabled()
    {
        if (TooltipManager.Instance != null)
        {
            bool currentState = TooltipManager.Instance.IsEnabled();
            TooltipManager.Instance.SetEnabled(!currentState);
            tooltipsEnabled = !currentState;
            statusMessage = $"Tooltips {(tooltipsEnabled ? "enabled" : "disabled")}";
            Debug.Log($"[TooltipTest] Tooltips {(tooltipsEnabled ? "enabled" : "disabled")}");
        }
    }

    private Vector3 GetTestPosition()
    {
        if (!useSceneViewCamera)
        {
            return customPosition;
        }

        // Try to get position from main camera first (in play mode)
        if (EditorApplication.isPlaying)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                return mainCam.transform.position;
            }
        }

        // Fallback to scene view camera
        if (SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
        {
            return SceneView.lastActiveSceneView.camera.transform.position;
        }

        // Final fallback
        return Vector3.zero;
    }

    private void CheckTooltipManager()
    {
        if (TooltipManager.Instance != null)
        {
            statusMessage = "TooltipManager found and ready";
            tooltipsEnabled = TooltipManager.Instance.IsEnabled();
        }
        else
        {
            statusMessage = "TooltipManager not found - Enter Play Mode";
        }
    }
}