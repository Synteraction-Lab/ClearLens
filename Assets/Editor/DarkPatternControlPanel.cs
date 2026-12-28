using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using DarkPattern.Localization;
using DarkPattern.Shopping;
using DarkPattern.Scenarios;
using DarkPattern.UI;
using DarkPattern.XR;

/// <summary>
/// Central control panel for scenario logic, per-item overrides, bindings, navigation, and tooltips.
/// Uses existing runtime managers (ItemManager, TooltipManager, NavigationManager).
/// </summary>
public class DarkPatternControlPanel : EditorWindow
{
    private readonly string[] _tabs = { "Scenarios", "Overrides", "Bindings", "Nav & Tooltips", "Shopping List" };
    private int _tabIndex;

    private ItemManager _itemManager;
    private TooltipManager _tooltipManager;
    private NavigationManager _navigationManager;
    private ShoppingListSessionService _shoppingListSession;
    private AccessibilityHeightOverride _heightOverride;

    private List<Item> _items = new List<Item>();
    private List<ItemCategory> _categories = new List<ItemCategory>();
    private int _navItemIndex;
    private int _navCategoryIndex;

    private List<ScenarioBehaviour> _scenarios = new List<ScenarioBehaviour>();
    private ScenarioBehaviour _selectedScenario;
    private readonly Dictionary<ScenarioBehaviour, string> _stateSelections = new Dictionary<ScenarioBehaviour, string>();
    private readonly HashSet<ScenarioBehaviour> _activeMutuallyExclusiveScenarios = new HashSet<ScenarioBehaviour>();
    private ScenarioBehaviour _lastScenario;

    private List<ScenarioStateBinding> _bindings = new List<ScenarioStateBinding>();
    private string _bindingFilter = "";

    private Vector2 _scroll;
    private string _itemFilter = "";

    [MenuItem("DarkPattern/Tools/Control Panel")]
    public static void ShowWindow()
    {
        var window = GetWindow<DarkPatternControlPanel>("DarkPattern Control");
        window.minSize = new Vector2(520, 480);
        window.RefreshAll();
    }

    private void OnEnable()
    {
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
        RefreshAll();
    }

    private void OnDisable()
    {
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            if (GUILayout.Button("Refresh", EditorStyles.toolbarButton, GUILayout.Width(70)))
            {
                RefreshAll();
            }

            GUILayout.FlexibleSpace();
            GUILayout.Label(StatusText(), EditorStyles.miniLabel);
        }

        DrawLanguageSection();
        EditorGUILayout.Space(4);

        _tabIndex = GUILayout.Toolbar(_tabIndex, _tabs);
        EditorGUILayout.Space();

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        switch (_tabIndex)
        {
            case 0: DrawScenariosTab(); break;
            case 1: DrawOverridesTab(); break;
            case 2: DrawBindingsTab(); break;
            case 3: DrawNavTooltipTab(); break;
            case 4: DrawShoppingListTab(); break;
        }
        EditorGUILayout.EndScrollView();
    }

    private void DrawLanguageSection()
    {
        string[] localeCodes = DarkPatternLocalizationService.SupportedLocaleCodes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .ToArray();
        if (localeCodes.Length == 0)
        {
            return;
        }

        string selectedLocale = DarkPatternLocalizationService.SelectedLocaleCode;
        int selectedIndex = Array.FindIndex(localeCodes, code => string.Equals(code, selectedLocale, StringComparison.OrdinalIgnoreCase));
        if (selectedIndex < 0)
        {
            selectedIndex = 0;
        }

        string[] labels = localeCodes.Select(GetLocaleDisplayName).ToArray();
        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Language", GUILayout.Width(72));
            int nextIndex = EditorGUILayout.Popup(selectedIndex, labels);
            if (nextIndex != selectedIndex && nextIndex >= 0 && nextIndex < localeCodes.Length)
            {
                if (!DarkPatternLocalizationService.SetLocale(localeCodes[nextIndex]))
                {
                    EditorUtility.DisplayDialog(
                        "Language Switch Failed",
                        "Unity Localization is not ready or the selected locale is not configured. Run DarkPattern/Localization/Repair Localization Project Settings, then try again.",
                        "OK");
                    return;
                }

                PriceTag.RefreshAllVisibleTags();
                RefreshAll();
                Repaint();
            }
        }

        bool missingConfiguredLocale = localeCodes.Any(code => !DarkPatternLocalizationService.TryGetLocale(code, out _));
        if (missingConfiguredLocale)
        {
            EditorGUILayout.HelpBox(
                "Unity Localization settings are not ready for all configured locales. Repair project settings before testing language switching.",
                MessageType.Warning);
            if (GUILayout.Button("Repair Localization Project Settings"))
            {
                IReadOnlyList<string> repairMessages = DarkPattern.Localization.Editor.DarkPatternLocalizationJsonTool.RepairLocalizationProjectSettings();
                EditorUtility.DisplayDialog(
                    "Repair Localization Project Settings",
                    repairMessages == null || repairMessages.Count == 0 ? "Done." : string.Join("\n", repairMessages),
                    "OK");
                RefreshAll();
                Repaint();
            }
        }
    }

    private static string GetLocaleDisplayName(string localeCode)
    {
        return localeCode switch
        {
            "en" => "English",
            "zh-Hans" => "Simplified Chinese",
            "qps-ploc" => "Pseudo",
            _ => localeCode
        };
    }

    private void DrawScenariosTab()
    {
        EditorGUILayout.LabelField("Scenario Behaviours (in scene)", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Play Last", GUILayout.Width(100)))
            {
                PlayLastScenario();
            }
            if (ScenarioSequenceRunner.ActiveCount > 0 && GUILayout.Button($"Stop Sequences ({ScenarioSequenceRunner.ActiveCount})", GUILayout.Width(200)))
            {
                ScenarioSequenceRunner.StopAll();
            }
        }

        if (_scenarios.Count == 0)
        {
            EditorGUILayout.HelpBox("No ScenarioBehaviour components found in the scene.", MessageType.Info);
        }

        foreach (var scenario in _scenarios)
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.BeginHorizontal();
                bool isSelected = _selectedScenario == scenario;
                string label = scenario ? scenario.name : "<null>";
                if (GUILayout.Toggle(isSelected, label, "Button"))
                {
                    _selectedScenario = scenario;
                }
                using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying || !scenario))
                {
                    if (GUILayout.Button("Teleport", GUILayout.Width(75)))
                    {
                        TeleportScenario(scenario);
                    }
                }
                using (new EditorGUI.DisabledScope(!scenario || ScenarioRunRequiresPlayMode(scenario) && !EditorApplication.isPlaying))
                {
                    if (GUILayout.Button("Run", GUILayout.Width(70)))
                    {
                        RunScenario(scenario, previewOnly: false);
                    }
                }
                if (GUILayout.Button("Preview", GUILayout.Width(70)))
                {
                    RunScenario(scenario, previewOnly: true);
                }
                if (GUILayout.Button("Stop Seq", GUILayout.Width(80)))
                {
                    ScenarioSequenceRunner.StopAll();
                }
                EditorGUILayout.EndHorizontal();

                DrawStateSelector(scenario);
                DrawCurrentStateLabel(scenario);
                EditorGUILayout.LabelField($"GameObject: {(scenario ? scenario.gameObject.name : "-")}", EditorStyles.miniLabel);
            }
        }
    }

    private void DrawOverridesTab()
    {
        DrawAccessibilityHeightSection();
        EditorGUILayout.Space();

        EditorGUILayout.LabelField("Per-Item Overrides", EditorStyles.boldLabel);

        if (_itemManager == null)
        {
            EditorGUILayout.HelpBox("ItemManager not found in scene.", MessageType.Warning);
            return;
        }

        EditorGUILayout.BeginHorizontal();
        _itemFilter = EditorGUILayout.TextField("Filter (name contains)", _itemFilter);
        if (GUILayout.Button("Clear Overrides", GUILayout.Width(140)))
        {
            _itemManager.ClearItemOverrides();
        }
        EditorGUILayout.EndHorizontal();

        foreach (var item in _items)
        {
            if (item == null) continue;
            if (!string.IsNullOrEmpty(_itemFilter) && !item.name.Contains(_itemFilter, StringComparison.OrdinalIgnoreCase))
                continue;

            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(item.name, GUILayout.Width(200));
                EditorGUILayout.LabelField("State", GUILayout.Width(40));
                if (GUILayout.Button("Highlight", GUILayout.Width(80)))
                {
                    _itemManager.SetItemOverride(item, ItemManager.ItemVisualState.Highlight);
                }
                if (GUILayout.Button("Clear", GUILayout.Width(60)))
                {
                    _itemManager.SetItemOverride(item, ItemManager.ItemVisualState.None);
                }
            }
        }

    }

    private void DrawBindingsTab()
    {
        EditorGUILayout.LabelField("Scenario State Bindings", EditorStyles.boldLabel);

        _bindingFilter = EditorGUILayout.TextField("Filter (id/tag/name)", _bindingFilter);

        if (_bindings.Count == 0)
        {
            EditorGUILayout.HelpBox("No ScenarioStateBinding components found in the scene.", MessageType.Info);
            return;
        }

        var groups = _bindings
            .Where(b => b)
            .GroupBy(b => (b.Tags != null && b.Tags.Count > 0) ? string.Join(",", b.Tags) : "<untagged>");

        foreach (var group in groups)
        {
            EditorGUILayout.LabelField($"Tag(s): {group.Key}", EditorStyles.miniBoldLabel);
            foreach (var binding in group)
            {
                if (!binding) continue;
                if (!string.IsNullOrEmpty(_bindingFilter))
                {
                    bool match = binding.name.IndexOf(_bindingFilter, StringComparison.OrdinalIgnoreCase) >= 0
                                 || binding.BindingId.IndexOf(_bindingFilter, StringComparison.OrdinalIgnoreCase) >= 0
                                 || (binding.Tags != null && binding.Tags.Any(t => t.IndexOf(_bindingFilter, StringComparison.OrdinalIgnoreCase) >= 0));
                    if (!match) continue;
                }

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField(binding.name, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"BindingId: {binding.BindingId}", EditorStyles.miniLabel);
                    EditorGUILayout.LabelField($"Tags: {(binding.Tags != null && binding.Tags.Count > 0 ? string.Join(", ", binding.Tags) : "-")}", EditorStyles.miniLabel);

                    foreach (var state in binding.States)
                    {
                        using (new EditorGUILayout.HorizontalScope())
                        {
                            EditorGUILayout.LabelField(state.stateName, GUILayout.Width(140));
                            if (GUILayout.Button("Apply", GUILayout.Width(60)))
                            {
                                binding.ApplyState(state.stateName);
                            }
                        }
                    }
                }
            }
        }
    }

    private void DrawNavTooltipTab()
    {
        EditorGUILayout.LabelField("Navigation", EditorStyles.boldLabel);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (_navigationManager == null)
            {
                EditorGUILayout.HelpBox("NavigationManager not found.", MessageType.Warning);
            }
            else
            {
                EditorGUILayout.LabelField("Navigate to Item", EditorStyles.miniBoldLabel);
                if (_items.Count > 0)
                {
                    var itemNames = _items.Select(i => i ? i.name : "<null>").ToArray();
                    _navItemIndex = Mathf.Clamp(_navItemIndex, 0, itemNames.Length - 1);
                    EditorGUILayout.BeginHorizontal();
                    _navItemIndex = EditorGUILayout.Popup("Item", _navItemIndex, itemNames);
                    if (GUILayout.Button("Show Path", GUILayout.Width(120)))
                    {
                        var item = (_navItemIndex >= 0 && _navItemIndex < _items.Count) ? _items[_navItemIndex] : null;
                        if (item)
                        {
                            _navigationManager.ShowPathToItem(item);
                        }
                        else
                        {
                            Debug.LogWarning("Select a valid item to navigate to.");
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                }
                else
                {
                    EditorGUILayout.HelpBox("No Items found in the scene.", MessageType.Info);
                }

                EditorGUILayout.Space(6);
                EditorGUILayout.LabelField("Navigate to Category (random item)", EditorStyles.miniBoldLabel);
                if (_categories.Count > 0)
                {
                    var categoryLabels = _categories.Select(c => c ? $"{c.name} (id:{c.categoryId})" : "<null>").ToArray();
                    _navCategoryIndex = Mathf.Clamp(_navCategoryIndex, 0, categoryLabels.Length - 1);
                    EditorGUILayout.BeginHorizontal();
                    _navCategoryIndex = EditorGUILayout.Popup("Category", _navCategoryIndex, categoryLabels);
                    if (GUILayout.Button("Show Path", GUILayout.Width(120)))
                    {
                        var category = (_navCategoryIndex >= 0 && _navCategoryIndex < _categories.Count) ? _categories[_navCategoryIndex] : null;
                        if (category)
                        {
                            _navigationManager.ShowPathToCategoryItem(category.categoryId);
                        }
                        else
                        {
                            Debug.LogWarning("Select a valid category to navigate to.");
                        }
                    }
                    EditorGUILayout.EndHorizontal();
                }
                else
                {
                    EditorGUILayout.HelpBox("No ItemCategory components found in the scene.", MessageType.Info);
                }

                EditorGUILayout.Space();
                EditorGUILayout.BeginHorizontal();
                if (GUILayout.Button("Show Path to Selected"))
                {
                    var selected = Selection.activeGameObject ? Selection.activeGameObject.GetComponent<Item>() : null;
                    if (selected)
                    {
                        _navigationManager.ShowPathToItem(selected);
                    }
                    else
                    {
                        Debug.LogWarning("Select an object with Item component.");
                    }
                }
                if (GUILayout.Button("Hide Path", GUILayout.Width(100)))
                {
                    _navigationManager.HidePath();
                }
                EditorGUILayout.EndHorizontal();
            }
        }

        EditorGUILayout.Space();
        EditorGUILayout.LabelField("Tooltips", EditorStyles.boldLabel);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (_tooltipManager == null)
            {
                EditorGUILayout.HelpBox("TooltipManager not found.", MessageType.Warning);
            }
            else
            {
                bool enabled = _tooltipManager.IsEnabled();
                bool newEnabled = EditorGUILayout.Toggle("Tooltips Enabled", enabled);
                if (newEnabled != enabled)
                {
                    _tooltipManager.SetEnabled(newEnabled);
                }

                bool stable = _tooltipManager.GetStableCategoryPositioning();
                bool newStable = EditorGUILayout.Toggle("Stable Category Positioning", stable);
                if (newStable != stable)
                {
                    _tooltipManager.SetStableCategoryPositioning(newStable);
                }

                if (GUILayout.Button("Show sample at selected"))
                {
                    var target = Selection.activeTransform;
                    if (target)
                    {
                        _tooltipManager.ShowTooltip("Sample Tooltip", "Preview from control panel.", target.position);
                    }
                    else
                    {
                        Debug.LogWarning("Select a transform to preview tooltip position.");
                    }
                }

                if (GUILayout.Button("Hide Tooltip"))
                {
                    _tooltipManager.HideTooltip();
                }
            }
        }
    }

    private void DrawAccessibilityHeightSection()
    {
        EditorGUILayout.LabelField("Accessibility Height", EditorStyles.boldLabel);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            if (_heightOverride == null)
            {
                EditorGUILayout.HelpBox("AccessibilityHeightOverride is not attached to the VR camera rig.", MessageType.Info);

                using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
                {
                    if (GUILayout.Button("Attach To Camera Rig"))
                    {
                        AttachHeightOverrideToRig();
                    }
                }

                if (EditorApplication.isPlaying)
                {
                    EditorGUILayout.HelpBox("Exit Play mode to attach the component permanently to the scene.", MessageType.None);
                }

                return;
            }

            EditorGUILayout.LabelField("Mode", _heightOverride.Mode.ToString());
            EditorGUILayout.LabelField("Target Height", $"{_heightOverride.TargetStandingHeight:F2} m");
            EditorGUILayout.LabelField("Last Sampled Height", _heightOverride.HasCalibration ? $"{_heightOverride.LastSampledHeadHeight:F2} m" : "Not calibrated");
            EditorGUILayout.LabelField("Applied Offset", $"{_heightOverride.CurrentAppliedOffset:F2} m");

            if (EditorApplication.isPlaying)
            {
                float liveHeadHeight;
                string liveHeightText = _heightOverride.TryGetCurrentHeadHeight(out liveHeadHeight)
                    ? $"{liveHeadHeight:F2} m"
                    : "Unavailable";
                EditorGUILayout.LabelField("Current Head Height", liveHeightText);
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
                {
                    if (GUILayout.Button("Override To 1.7m"))
                    {
                        if (!_heightOverride.CalibrateAndEnableOverride())
                        {
                            Debug.LogWarning("Accessibility height override could not calibrate a valid head height. Stand upright and try again.");
                        }
                    }

                    if (GUILayout.Button("Turn Off"))
                    {
                        _heightOverride.TurnOffOverride();
                    }
                }
            }
        }
    }

    private void DrawShoppingListTab()
    {
        EditorGUILayout.LabelField("Shopping List", EditorStyles.boldLabel);

        RefreshShoppingListRef();

        if (_shoppingListSession == null)
        {
            EditorGUILayout.HelpBox(
                EditorApplication.isPlaying
                    ? "ShoppingListSessionService is not available yet."
                    : "Enter Play mode to use the experimenter controls. Add ShoppingListSessionService to a scene object if you want to author persistent Pre List/List A/List B definitions.",
                MessageType.Info);
            return;
        }

        ShoppingListDisplay.EnsureRuntimeDisplay();
        ShoppingListDisplay[] displays = FindObjectsOfType<ShoppingListDisplay>(true);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Runtime", EditorStyles.boldLabel);
            EditorGUILayout.LabelField($"Active List: {_shoppingListSession.ActiveList.DisplayName}", EditorStyles.miniLabel);
            EditorGUILayout.LabelField($"Visible: {(_shoppingListSession.IsPanelVisible ? "Yes" : "No")}", EditorStyles.miniLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                bool preListActive = _shoppingListSession.ActiveListId == ShoppingListId.PreList;
                bool listAActive = _shoppingListSession.ActiveListId == ShoppingListId.ListA;
                bool listBActive = _shoppingListSession.ActiveListId == ShoppingListId.ListB;

                if (GUILayout.Toggle(preListActive, "Pre List", "Button"))
                {
                    if (!preListActive)
                    {
                        _shoppingListSession.SetActiveList(ShoppingListId.PreList, forceVisible: true);
                    }
                }

                if (GUILayout.Toggle(listAActive, "List A", "Button"))
                {
                    if (!listAActive)
                    {
                        _shoppingListSession.SetActiveList(ShoppingListId.ListA, forceVisible: true);
                    }
                }

                if (GUILayout.Toggle(listBActive, "List B", "Button"))
                {
                    if (!listBActive)
                    {
                        _shoppingListSession.SetActiveList(ShoppingListId.ListB, forceVisible: true);
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show", GUILayout.Height(24f)))
                {
                    _shoppingListSession.SetVisible(true);
                }

                if (GUILayout.Button("Hide", GUILayout.Height(24f)))
                {
                    _shoppingListSession.SetVisible(false);
                }

                if (GUILayout.Button("Snap To Viewer", GUILayout.Height(24f)))
                {
                    foreach (ShoppingListDisplay display in displays.Where(display => display != null))
                    {
                        display.SnapToViewer();
                    }
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Side Offset", GUILayout.Height(24f)))
                {
                    foreach (ShoppingListDisplay display in displays.Where(display => display != null))
                    {
                        display.SetCenteredInView(false);
                    }
                }

                if (GUILayout.Button("Center View", GUILayout.Height(24f)))
                {
                    foreach (ShoppingListDisplay display in displays.Where(display => display != null))
                    {
                        display.SetCenteredInView(true);
                    }
                }
            }
        }

        IReadOnlyList<string> validationMessages = _shoppingListSession.GetValidationMessages();
        foreach (string message in validationMessages)
        {
            EditorGUILayout.HelpBox(message, MessageType.Warning);
        }

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Current List Preview", EditorStyles.boldLabel);

            ShoppingListDefinition activeList = _shoppingListSession.ActiveList;
            ShoppingListEntry[] entries = activeList.GetRenderableEntries().ToArray();
            if (entries.Length == 0)
            {
                EditorGUILayout.HelpBox("No valid entries are configured for the active list.", MessageType.Info);
            }
            else
            {
                foreach (ShoppingListEntry entry in entries)
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField(entry.ResolveDisplayLabel());
                        EditorGUILayout.LabelField(entry.AmountLabel, GUILayout.Width(100f));
                    }
                }
            }
        }
    }

    private void RunScenario(ScenarioBehaviour scenario, bool previewOnly)
    {
        if (!scenario)
        {
            Debug.LogWarning("No Scenario selected.");
            return;
        }

        if (!previewOnly && ScenarioRunRequiresPlayMode(scenario) && !EditorApplication.isPlaying)
        {
            Debug.LogWarning($"Scenario '{scenario.name}' requires Play mode for controller hover/select input. Use Preview for a static tooltip check.");
            return;
        }

        PruneActiveMutuallyExclusiveScenarios();
        var context = BuildScenarioContext();

        if (!previewOnly && scenario.PlaybackMode == ScenarioPlaybackMode.MutuallyExclusive)
        {
            DeactivateOtherMutuallyExclusiveScenarios(scenario, context);
        }

        ApplySelectedState(scenario, scenario);
        scenario.Run(context, previewOnly);
        SyncScenarioStateSelection(scenario);

        UpdateMutuallyExclusiveTracking(scenario, previewOnly);
        _lastScenario = scenario;
    }

    private void TeleportScenario(ScenarioBehaviour scenario)
    {
        if (!scenario)
        {
            Debug.LogWarning("No Scenario selected.");
            return;
        }

        if (!EditorApplication.isPlaying)
        {
            Debug.LogWarning("Teleport is only available in Play mode.");
            return;
        }

        ScenarioContext context = BuildScenarioContext();
        if (!ScenarioTeleportUtility.TryTeleportToScenario(scenario, context, out string failureReason))
        {
            Debug.LogWarning($"Failed to teleport to scenario '{scenario.name}': {failureReason}");
            return;
        }
    }

    private void PlayLastScenario()
    {
        if (!_lastScenario) return;
        RunScenario(_lastScenario, previewOnly: false);
    }

    private void RefreshAll()
    {
        RefreshSceneRefs();
        RefreshItems();
        RefreshCategories();
        RefreshBindings();
        RefreshScenarios();
    }

    private void HandlePlayModeStateChanged(PlayModeStateChange stateChange)
    {
        if (stateChange == PlayModeStateChange.ExitingPlayMode)
        {
            ClearScenarioRuntimeCache();
            Repaint();
            return;
        }

        if (stateChange != PlayModeStateChange.EnteredPlayMode &&
            stateChange != PlayModeStateChange.EnteredEditMode)
        {
            return;
        }

        ClearScenarioRuntimeCache();
        RefreshAll();
        Repaint();
    }

    private void ClearScenarioRuntimeCache()
    {
        _selectedScenario = null;
        _lastScenario = null;
        _stateSelections.Clear();
        _activeMutuallyExclusiveScenarios.Clear();
    }

    private static bool ScenarioRunRequiresPlayMode(ScenarioBehaviour scenario)
    {
        return scenario is OnlinePriceAnnotationScenario;
    }

    private void RefreshSceneRefs()
    {
        // In play mode, prefer the runtime singletons to avoid accidentally grabbing an inactive/duplicate manager.
        if (EditorApplication.isPlaying)
        {
            _itemManager = ItemManager.Instance;
            _tooltipManager = TooltipManager.Instance;
            _navigationManager = NavigationManager.Instance;
            _shoppingListSession = ShoppingListSessionService.GetOrCreateRuntimeInstance();
            _heightOverride = FindObjectOfType<AccessibilityHeightOverride>();
            return;
        }

        _itemManager = FindObjectOfType<ItemManager>();
        _tooltipManager = FindObjectOfType<TooltipManager>();
        _navigationManager = FindObjectOfType<NavigationManager>();
        _shoppingListSession = FindObjectOfType<ShoppingListSessionService>();
        _heightOverride = FindObjectOfType<AccessibilityHeightOverride>();
    }

    private ScenarioContext BuildScenarioContext()
    {
        RefreshSceneRefs();
        return new ScenarioContext(_itemManager, _tooltipManager, _navigationManager, ResolveCurrentPlayerTransform());
    }

    private Transform ResolveCurrentPlayerTransform()
    {
        if (_navigationManager != null && _navigationManager.PlayerTransform != null)
        {
            return _navigationManager.PlayerTransform;
        }

        return Camera.main != null ? Camera.main.transform : null;
    }

    private void RefreshItems()
    {
        _items = FindObjectsOfType<Item>().OrderBy(i => i.name).ToList();
        _navItemIndex = Mathf.Clamp(_navItemIndex, 0, Mathf.Max(0, _items.Count - 1));
    }

    private void RefreshCategories()
    {
        _categories = FindObjectsOfType<ItemCategory>().OrderBy(c => c.name).ToList();
        _navCategoryIndex = Mathf.Clamp(_navCategoryIndex, 0, Mathf.Max(0, _categories.Count - 1));
    }

    private void RefreshScenarios()
    {
        _scenarios = FindObjectsOfType<ScenarioBehaviour>(true)
            .OrderBy(s => s.name)
            .ToList();
        PruneActiveMutuallyExclusiveScenarios();
    }

    private void DeactivateOtherMutuallyExclusiveScenarios(ScenarioBehaviour nextScenario, ScenarioContext context)
    {
        var scenariosToDeactivate = _activeMutuallyExclusiveScenarios
            .Where(active => active && active != nextScenario)
            .ToList();

        foreach (var activeScenario in scenariosToDeactivate)
        {
            activeScenario.Deactivate(context);
            SyncScenarioStateSelection(activeScenario);
            _activeMutuallyExclusiveScenarios.Remove(activeScenario);
        }
    }

    private void UpdateMutuallyExclusiveTracking(ScenarioBehaviour scenario, bool previewOnly)
    {
        if (!scenario || previewOnly || scenario.PlaybackMode != ScenarioPlaybackMode.MutuallyExclusive)
        {
            return;
        }

        if (scenario.IsInactive)
        {
            _activeMutuallyExclusiveScenarios.Remove(scenario);
        }
        else
        {
            _activeMutuallyExclusiveScenarios.Add(scenario);
        }
    }

    private void PruneActiveMutuallyExclusiveScenarios()
    {
        _activeMutuallyExclusiveScenarios.RemoveWhere(scenario => !scenario);
    }

    private void RefreshBindings()
    {
        ScenarioBindingRegistry.Refresh();
        _bindings = ScenarioBindingRegistry.All.ToList();
    }

    private void RefreshShoppingListRef()
    {
        if (EditorApplication.isPlaying)
        {
            _shoppingListSession = ShoppingListSessionService.GetOrCreateRuntimeInstance();
            return;
        }

        if (_shoppingListSession == null)
        {
            _shoppingListSession = FindObjectOfType<ShoppingListSessionService>();
        }
    }

    private void AttachHeightOverrideToRig()
    {
        GameObject rigRoot = GameObject.Find("[BuildingBlock] Camera Rig");
        if (rigRoot == null)
        {
            Debug.LogWarning("Could not find '[BuildingBlock] Camera Rig' in the active scene.");
            return;
        }

        AccessibilityHeightOverride existing = rigRoot.GetComponent<AccessibilityHeightOverride>();
        if (existing != null)
        {
            _heightOverride = existing;
            Selection.activeGameObject = rigRoot;
            return;
        }

        Undo.AddComponent<AccessibilityHeightOverride>(rigRoot);
        EditorUtility.SetDirty(rigRoot);
        _heightOverride = rigRoot.GetComponent<AccessibilityHeightOverride>();
        Selection.activeGameObject = rigRoot;
    }

    private string StatusText()
    {
        string itemStatus = _itemManager ? $"Items:{_items.Count}" : "No ItemManager";
        string tooltipStatus = _tooltipManager ? "Tooltip ✓" : "Tooltip ✗";
        string navStatus = _navigationManager ? "Nav ✓" : "Nav ✗";
        string seqStatus = ScenarioSequenceRunner.ActiveCount > 0 ? $"Seq:{ScenarioSequenceRunner.ActiveCount}" : "";
        return $"{itemStatus} | {tooltipStatus} | {navStatus}" + (string.IsNullOrEmpty(seqStatus) ? "" : $" | {seqStatus}");
    }

    private void DrawStateSelector(ScenarioBehaviour scenario)
    {
        if (!scenario) return;

        if (scenario is IScenarioStateful stateful)
        {
            string[] controlPanelStates = GetControlPanelStates(stateful);
            if (controlPanelStates.Length == 0)
            {
                return;
            }

            string displayedState = GetDisplayedState(scenario, stateful, controlPanelStates);
            int currentIndex = FindStateIndex(controlPanelStates, displayedState);
            if (currentIndex < 0)
            {
                currentIndex = 0;
            }

            int newIndex = EditorGUILayout.Popup("State", currentIndex, controlPanelStates);
            if (newIndex != currentIndex)
            {
                _stateSelections[scenario] = controlPanelStates[Mathf.Clamp(newIndex, 0, controlPanelStates.Length - 1)];
            }
        }
    }

    private void DrawCurrentStateLabel(ScenarioBehaviour scenario)
    {
        if (scenario is not IScenarioStateful stateful)
        {
            return;
        }

        string current = stateful.CurrentState;
        if (string.IsNullOrWhiteSpace(current))
        {
            return;
        }

        EditorGUILayout.LabelField($"Current: {current}", EditorStyles.miniLabel);
    }

    private string GetDisplayedState(ScenarioBehaviour scenario, IScenarioStateful stateful, IReadOnlyList<string> controlPanelStates)
    {
        if (!scenario || stateful == null || controlPanelStates == null || controlPanelStates.Count == 0)
        {
            return string.Empty;
        }

        if (_stateSelections.TryGetValue(scenario, out string stored) && !string.IsNullOrWhiteSpace(stored))
        {
            int storedIndex = FindStateIndex(controlPanelStates, stored);
            if (storedIndex >= 0)
            {
                return controlPanelStates[storedIndex];
            }
        }

        var current = stateful.CurrentState;
        if (!string.IsNullOrEmpty(current))
        {
            int currentIndex = FindStateIndex(controlPanelStates, current);
            if (currentIndex >= 0)
            {
                return controlPanelStates[currentIndex];
            }
        }

        return controlPanelStates[0];
    }

    private void SyncScenarioStateSelection(ScenarioBehaviour scenario)
    {
        if (!scenario || scenario is not IScenarioStateful stateful)
        {
            return;
        }

        string current = stateful.CurrentState;
        if (string.IsNullOrWhiteSpace(current))
        {
            _stateSelections.Remove(scenario);
            return;
        }

        string[] states = GetControlPanelStates(stateful);
        int currentIndex = FindStateIndex(states, current);
        if (currentIndex >= 0)
        {
            _stateSelections[scenario] = states[currentIndex];
        }
        else
        {
            _stateSelections.Remove(scenario);
        }
    }

    private void ApplySelectedState(ScenarioBehaviour key, ScenarioBehaviour target)
    {
        if (!key || !target) return;

        if (target is IScenarioStateful stateful)
        {
            string[] states = GetControlPanelStates(stateful);
            if (states.Length == 0)
            {
                return;
            }

            string selectedState = GetPendingStateSelection(key, stateful, states);
            if (!string.IsNullOrEmpty(selectedState))
            {
                stateful.SetState(selectedState);
            }
        }
    }

    private string GetPendingStateSelection(ScenarioBehaviour scenario, IScenarioStateful stateful, IReadOnlyList<string> controlPanelStates)
    {
        if (!scenario || stateful == null || controlPanelStates == null || controlPanelStates.Count == 0)
        {
            return string.Empty;
        }

        if (_stateSelections.TryGetValue(scenario, out string stored) && !string.IsNullOrWhiteSpace(stored))
        {
            int storedIndex = FindStateIndex(controlPanelStates, stored);
            if (storedIndex >= 0)
            {
                return controlPanelStates[storedIndex];
            }
        }

        string current = stateful.CurrentState;
        int currentIndex = FindStateIndex(controlPanelStates, current);
        return currentIndex >= 0 ? controlPanelStates[currentIndex] : string.Empty;
    }

    private static string[] GetControlPanelStates(IScenarioStateful stateful)
    {
        if (stateful?.AvailableStates == null || stateful.AvailableStates.Count == 0)
        {
            return Array.Empty<string>();
        }

        var visibleStates = new List<string>();
        var visibleLookup = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string state in stateful.AvailableStates)
        {
            if (string.IsNullOrWhiteSpace(state))
            {
                continue;
            }

            string trimmed = state.Trim();
            if (visibleLookup.Add(trimmed))
            {
                visibleStates.Add(trimmed);
            }
        }

        if (stateful is not IScenarioControlPanelStateFilter filter ||
            filter.HiddenControlPanelStates == null ||
            filter.HiddenControlPanelStates.Count == 0)
        {
            return visibleStates.ToArray();
        }

        var hiddenLookup = new HashSet<string>(
            filter.HiddenControlPanelStates
                .Where(state => !string.IsNullOrWhiteSpace(state))
                .Select(state => state.Trim()),
            StringComparer.OrdinalIgnoreCase);

        if (hiddenLookup.Count == 0)
        {
            return visibleStates.ToArray();
        }

        return visibleStates
            .Where(state => !hiddenLookup.Contains(state))
            .ToArray();
    }

    private static int FindStateIndex(IReadOnlyList<string> states, string stateName)
    {
        if (states == null || string.IsNullOrWhiteSpace(stateName))
        {
            return -1;
        }

        for (int i = 0; i < states.Count; i++)
        {
            if (string.Equals(states[i], stateName, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return -1;
    }
}
