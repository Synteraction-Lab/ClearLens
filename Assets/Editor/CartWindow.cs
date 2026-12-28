using System;
using System.IO;
using System.Linq;
using DarkPattern.Cart;
using DarkPattern.UI;
using DarkPattern.UI.Editor;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CartWindow : EditorWindow
{
    private enum WindowTab
    {
        Cart = 0,
        Autosaves = 1
    }

    private Vector2 _catalogScroll;
    private Vector2 _cartScroll;
    private string _searchFilter = string.Empty;
    private string _statusMessage = string.Empty;
    private MessageType _statusMessageType = MessageType.Info;
    private WindowTab _activeTab = WindowTab.Cart;
    private CartSessionService _subscribedSession;
    private CartDisplay[] _cachedRuntimeDisplays = Array.Empty<CartDisplay>();
    private CartAutosaveSummary[] _cachedAutosaves = Array.Empty<CartAutosaveSummary>();
    private string _cachedAutosaveSceneName = string.Empty;
    private bool _runtimeDisplayCacheDirty = true;
    private bool _autosaveCacheDirty = true;
    private double _nextRuntimeDisplayRepaintTime;

    private const double RuntimeDisplayRepaintIntervalSeconds = 0.5d;

    [MenuItem("DarkPattern/Tools/Cart")]
    public static void ShowWindow()
    {
        var window = GetWindow<CartWindow>("Cart");
        window.minSize = new Vector2(880f, 560f);
        window.Show();
    }

    private void OnEnable()
    {
        EditorApplication.playModeStateChanged += HandlePlayModeStateChanged;
    }

    private void OnDisable()
    {
        EditorApplication.playModeStateChanged -= HandlePlayModeStateChanged;
        BindSession(null);
    }

    private void OnInspectorUpdate()
    {
        if (!EditorApplication.isPlaying)
        {
            return;
        }

        BindSession(CartSessionService.Instance);

        if (_activeTab != WindowTab.Cart)
        {
            return;
        }

        double now = EditorApplication.timeSinceStartup;
        if (now < _nextRuntimeDisplayRepaintTime)
        {
            return;
        }

        _nextRuntimeDisplayRepaintTime = now + RuntimeDisplayRepaintIntervalSeconds;
        Repaint();
    }

    private void OnGUI()
    {
        DrawToolbar();

        if (!EditorApplication.isPlaying)
        {
            BindSession(null);
            DrawEditModeGuide();
            return;
        }

        CartSessionService session = CartSessionService.GetOrCreateRuntimeInstance();
        if (session == null)
        {
            BindSession(null);
            EditorGUILayout.HelpBox("Cart session is not available yet. Enter Play mode and try again.", MessageType.Warning);
            return;
        }

        BindSession(session);
        DrawStatus();
        DrawSessionHeader(session);
        DrawTabs();

        switch (_activeTab)
        {
            case WindowTab.Autosaves:
                DrawAutosaves(session);
                break;

            case WindowTab.Cart:
            default:
                DrawRuntimeDisplayControls();
                DrawExportReadiness(session);
                DrawCartWorkspace(session);
                break;
        }
    }

    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            GUILayout.Label("Cart", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();

            if (GUILayout.Button("Repair Product Identities", EditorStyles.toolbarButton, GUILayout.Width(170f)))
            {
                if (EditorApplication.isPlaying)
                {
                    SetStatus("Repair product identities outside Play mode so the scene keeps the assigned IDs.", MessageType.Warning);
                }
                else
                {
                    PriceTagIdentityUtility.RefreshAllLoadedItems();
                    SetStatus("Repaired bound item identities and refreshed visible price tags.", MessageType.Info);
                }
            }

            if (GUILayout.Button("Refresh Labels", EditorStyles.toolbarButton, GUILayout.Width(110f)))
            {
                if (EditorApplication.isPlaying)
                {
                    SetStatus("Refresh labels outside Play mode. During Play mode, use Refresh Catalog.", MessageType.Info);
                }
                else
                {
                    PriceTagIdentityUtility.RefreshVisibleLabels();
                    SetStatus("Refreshed visible price-tag labels.", MessageType.Info);
                }
            }
        }
    }

    private void DrawEditModeGuide()
    {
        DrawStatus();

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Preflight", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "Enter Play mode to work with the participant cart live. Before starting, repair item identities so every price-tagged product has a stable product ID and display label.",
                MessageType.Info);

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Repair Product Identities", GUILayout.Height(28f)))
                {
                    PriceTagIdentityUtility.RefreshAllLoadedItems();
                    SetStatus("Repaired bound item identities and refreshed visible price tags.", MessageType.Info);
                }

                if (GUILayout.Button("Refresh Visible Labels", GUILayout.Height(28f)))
                {
                    PriceTagIdentityUtility.RefreshVisibleLabels();
                    SetStatus("Refreshed visible price-tag labels.", MessageType.Info);
                }
            }
        }
    }

    private void DrawSessionHeader(CartSessionService session)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("Live Session", EditorStyles.boldLabel);

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawMetric("Catalog", session.CatalogEntries.Count.ToString());
                DrawMetric("Lines", session.CartLines.Count.ToString());
                DrawMetric("Units", session.CartLines.Sum(line => line != null ? line.Quantity : 0).ToString());
                DrawMetric("Total", $"${session.Total:0.00}");
            }

            EditorGUI.BeginChangeCheck();
            string participantId = EditorGUILayout.TextField("Participant ID", session.ParticipantId);
            if (EditorGUI.EndChangeCheck())
            {
                session.SetParticipantId(participantId);
                ClearStatus();
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Refresh Catalog", GUILayout.Height(26f)))
                {
                    session.RefreshCatalog();
                    SetStatus("Catalog refreshed from visible, enabled price tags.", MessageType.Info);
                }

                if (GUILayout.Button("Clear Cart", GUILayout.Height(26f)))
                {
                    session.ClearCart();
                    SetStatus("Cleared the live cart session.", MessageType.Info);
                }

                if (GUILayout.Button("Export JSON", GUILayout.Height(26f)))
                {
                    ExportSession(session);
                }
            }
        }
    }

    private void DrawExportReadiness(CartSessionService session)
    {
        int missingCatalogIds = session.CatalogEntries.Count(entry => entry != null && !entry.HasProductId);
        if (missingCatalogIds > 0)
        {
            EditorGUILayout.HelpBox(
                $"{missingCatalogIds} visible catalog item(s) are missing product IDs. Export is blocked for selected items until identities are repaired outside Play mode.",
                MessageType.Warning);
        }

        CartExportValidationResult validation = session.ValidateForExport();
        if (!validation.IsValid)
        {
            EditorGUILayout.HelpBox(string.Join("\n", validation.Errors), MessageType.Error);
        }
    }

    private void DrawTabs()
    {
        string[] labels = { "Cart", "Autosaves" };
        WindowTab selectedTab = (WindowTab)GUILayout.Toolbar((int)_activeTab, labels);
        if (selectedTab != _activeTab)
        {
            _activeTab = selectedTab;
            if (_activeTab == WindowTab.Autosaves)
            {
                InvalidateAutosaveCache();
            }
            else
            {
                InvalidateRuntimeDisplayCache();
            }

            Repaint();
        }
    }

    private void DrawCartWorkspace(CartSessionService session)
    {
        float leftColumnWidth = Mathf.Max(360f, position.width * 0.58f);

        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(leftColumnWidth), GUILayout.ExpandHeight(true)))
            {
                DrawCatalogPanel(session);
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true)))
            {
                DrawCartPanel(session);
            }
        }
    }

    private void DrawAutosaves(CartSessionService session)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("Autosaves", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Refresh", GUILayout.Width(82f)))
                {
                    InvalidateAutosaveCache();
                    Repaint();
                }
            }

            CartAutosaveSummary[] autosaves = GetAutosaves();

            if (autosaves.Length == 0)
            {
                EditorGUILayout.HelpBox("No recoverable cart autosaves were found for the active scene.", MessageType.Info);
                return;
            }

            foreach (CartAutosaveSummary autosave in autosaves)
            {
                DrawAutosaveRow(session, autosave);
            }
        }
    }

    private void DrawAutosaveRow(CartSessionService session, CartAutosaveSummary autosave)
    {
        if (autosave == null)
        {
            return;
        }

        string participantLabel = string.IsNullOrWhiteSpace(autosave.ParticipantId) ? "Participant pending" : autosave.ParticipantId;
        string savedAtLabel = TryFormatAutosaveTime(autosave.SavedAtUtc);
        bool isCurrentAutosave = string.Equals(session.CurrentAutosaveId, autosave.AutosaveId, StringComparison.Ordinal);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(participantLabel, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(
                        $"{savedAtLabel}  |  {autosave.ItemCount} item(s)  |  ${autosave.Total:0.00}",
                        EditorStyles.miniLabel);

                    if (isCurrentAutosave)
                    {
                        EditorGUILayout.LabelField("Current live session autosave", EditorStyles.miniBoldLabel);
                    }
                }

                GUILayout.FlexibleSpace();

                if (GUILayout.Button("Load", GUILayout.Width(72f)))
                {
                    LoadAutosave(session, autosave);
                }

                if (GUILayout.Button("Delete", GUILayout.Width(72f)))
                {
                    DeleteAutosave(session, autosave);
                }
            }
        }
    }

    private void DrawRuntimeDisplayControls()
    {
        CartDisplay[] displays = GetRuntimeDisplays(ensureExists: true);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUILayout.LabelField("VR Cart Panel", EditorStyles.boldLabel);

            if (displays.Length == 0)
            {
                EditorGUILayout.HelpBox(
                    "Runtime cart panel is not available yet. Enter Play mode and the cart system will create one automatically.",
                    MessageType.Info);
                return;
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                DrawMetric("Displays", displays.Length.ToString());
                DrawMetric("Visible", displays.Count(display => display != null && display.IsVisible).ToString());
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Show Panel", GUILayout.Height(24f)))
                {
                    SetCartDisplaysVisible(displays, true);
                    SetStatus("Set runtime cart panel(s) visible.", MessageType.Info);
                }

                if (GUILayout.Button("Hide Panel", GUILayout.Height(24f)))
                {
                    SetCartDisplaysVisible(displays, false);
                    SetStatus("Hid runtime cart panel(s).", MessageType.Info);
                }

                if (GUILayout.Button("Toggle Panel", GUILayout.Height(24f)))
                {
                    ToggleCartDisplays(displays);
                    SetStatus("Toggled runtime cart panel visibility.", MessageType.Info);
                }

                if (GUILayout.Button("Snap To Viewer", GUILayout.Height(24f)))
                {
                    SnapCartDisplays(displays);
                    SetStatus("Snapped runtime cart panel(s) in front of the active viewer.", MessageType.Info);
                }
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Side Offset", GUILayout.Height(24f)))
                {
                    SetCartDisplaysCentered(displays, false);
                    SetStatus("Switched runtime cart panel(s) to side-offset placement.", MessageType.Info);
                }

                if (GUILayout.Button("Center View", GUILayout.Height(24f)))
                {
                    SetCartDisplaysCentered(displays, true);
                    SetStatus("Centered runtime cart panel(s) in the viewer with no tilt.", MessageType.Info);
                }
            }
        }
    }

    private void DrawCatalogPanel(CartSessionService session)
    {
        EditorGUILayout.LabelField("Catalog", EditorStyles.boldLabel);
        _searchFilter = EditorGUILayout.TextField("Search", _searchFilter);
        EditorGUILayout.Space(2f);

        var filteredEntries = session.CatalogEntries
            .Where(entry => MatchesSearch(entry, _searchFilter))
            .ToArray();

        if (filteredEntries.Length == 0)
        {
            EditorGUILayout.HelpBox("No visible price-tagged products match the current search.", MessageType.Info);
            return;
        }

        _catalogScroll = EditorGUILayout.BeginScrollView(_catalogScroll);
        foreach (CartCatalogEntry entry in filteredEntries)
        {
            DrawCatalogEntry(session, entry);
        }
        EditorGUILayout.EndScrollView();
    }

    private void DrawCatalogEntry(CartSessionService session, CartCatalogEntry entry)
    {
        int currentQuantity = session.GetQuantity(entry);

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(entry.DisplayName, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField(
                        entry.HasProductId ? entry.ProductId : "Missing product ID",
                        EditorStyles.miniLabel);
                }

                GUILayout.FlexibleSpace();
                GUILayout.Label($"${entry.UnitPrice:0.00}", EditorStyles.boldLabel, GUILayout.Width(72f));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("-", GUILayout.Width(28f)))
                {
                    session.AdjustQuantity(entry, -1);
                }

                int updatedQuantity = EditorGUILayout.DelayedIntField(currentQuantity, GUILayout.Width(48f));
                if (updatedQuantity != currentQuantity)
                {
                    session.SetQuantity(entry, updatedQuantity);
                }

                if (GUILayout.Button("+", GUILayout.Width(28f)))
                {
                    session.AdjustQuantity(entry, 1);
                }

                GUILayout.Space(8f);
                EditorGUILayout.LabelField($"Line Total: ${entry.CalculateLineTotal(currentQuantity):0.00}", GUILayout.Width(140f));
            }

            if (!entry.HasProductId)
            {
                EditorGUILayout.HelpBox(
                    "This product can be reviewed live, but export is blocked until a product ID is repaired outside Play mode.",
                    MessageType.Warning);
            }
        }
    }

    private void DrawCartPanel(CartSessionService session)
    {
        EditorGUILayout.LabelField("Current Cart", EditorStyles.boldLabel);
        EditorGUILayout.Space(2f);

        if (session.CartLines.Count == 0)
        {
            EditorGUILayout.HelpBox("The live cart is empty.", MessageType.Info);
        }
        else
        {
            _cartScroll = EditorGUILayout.BeginScrollView(_cartScroll);
            foreach (CartLineSnapshot line in session.CartLines.Where(line => line != null && line.Quantity > 0))
            {
                DrawCartLine(session, line);
            }
            EditorGUILayout.EndScrollView();
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField($"Total: ${session.Total:0.00}", EditorStyles.boldLabel);
    }

    private void DrawCartLine(CartSessionService session, CartLineSnapshot line)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(line.DisplayName, EditorStyles.boldLabel);
                    EditorGUILayout.LabelField($"Qty {line.Quantity}  @ ${line.UnitPrice:0.00}", EditorStyles.miniLabel);
                }

                GUILayout.FlexibleSpace();
                GUILayout.Label($"${line.LineTotal:0.00}", EditorStyles.boldLabel, GUILayout.Width(72f));
            }

            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Remove", GUILayout.Width(90f)))
                {
                    session.RemoveLine(line);
                }

                GUILayout.FlexibleSpace();
            }

            if (!line.HasProductId)
            {
                EditorGUILayout.HelpBox("Missing product ID blocks export.", MessageType.Warning);
            }
        }
    }

    private void ExportSession(CartSessionService session)
    {
        CartExportValidationResult validation = session.ValidateForExport();
        if (!validation.IsValid)
        {
            SetStatus(string.Join("\n", validation.Errors), MessageType.Error);
            return;
        }

        string participantId = string.IsNullOrWhiteSpace(session.ParticipantId) ? "participant" : SanitizeFileSegment(session.ParticipantId);
        string defaultFileName = $"{participantId}-cart-{DateTime.UtcNow:yyyyMMdd-HHmmss}.json";
        string defaultDirectory = GetDefaultExportDirectory();
        string exportPath = EditorUtility.SaveFilePanel("Export Cart", defaultDirectory, defaultFileName, "json");

        if (string.IsNullOrWhiteSpace(exportPath))
        {
            SetStatus("Export cancelled.", MessageType.Info);
            return;
        }

        try
        {
            File.WriteAllText(exportPath, session.CreateExportJson(prettyPrint: true));
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            // The autosave is kept, so nothing is lost; the researcher can retry or pick another folder.
            SetStatus($"Export failed, the autosave was kept: {exception.Message}", MessageType.Error);
            return;
        }

        session.ClearCurrentAutosave();
        InvalidateAutosaveCache();
        bool insideAssets = exportPath.StartsWith(Application.dataPath, StringComparison.OrdinalIgnoreCase);
        if (insideAssets)
        {
            AssetDatabase.Refresh();
            SetStatus($"Exported cart snapshot to {exportPath}\nThis file is inside Assets/ and may be committed to version control. Participant data belongs in {defaultDirectory}.", MessageType.Warning);
            return;
        }

        SetStatus($"Exported cart snapshot to {exportPath}", MessageType.Info);
    }

    // Participant exports default to <project>/ParticipantData/, which is outside Assets/ and git-ignored.
    private static string GetDefaultExportDirectory()
    {
        string projectRoot = Directory.GetParent(Application.dataPath)?.FullName ?? Application.dataPath;
        string directory = Path.Combine(projectRoot, "ParticipantData");
        try
        {
            Directory.CreateDirectory(directory);
            return directory;
        }
        catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
        {
            return projectRoot;
        }
    }

    private void DrawMetric(string label, string value)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(110f)))
        {
            EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel);
            EditorGUILayout.LabelField(value, EditorStyles.boldLabel);
        }
    }

    private void DrawStatus()
    {
        if (string.IsNullOrWhiteSpace(_statusMessage))
        {
            return;
        }

        EditorGUILayout.HelpBox(_statusMessage, _statusMessageType);
    }

    private void SetStatus(string message, MessageType messageType)
    {
        _statusMessage = message ?? string.Empty;
        _statusMessageType = messageType;
        Repaint();
    }

    private void ClearStatus()
    {
        _statusMessage = string.Empty;
        _statusMessageType = MessageType.Info;
    }

    private void HandlePlayModeStateChanged(PlayModeStateChange stateChange)
    {
        if (stateChange == PlayModeStateChange.EnteredPlayMode ||
            stateChange == PlayModeStateChange.ExitingPlayMode)
        {
            ClearStatus();
            BindSession(stateChange == PlayModeStateChange.EnteredPlayMode ? CartSessionService.Instance : null);
            InvalidateRuntimeDisplayCache();
            InvalidateAutosaveCache();
            Repaint();
        }
    }

    private void BindSession(CartSessionService session)
    {
        if (_subscribedSession == session)
        {
            return;
        }

        if (_subscribedSession != null)
        {
            _subscribedSession.Changed -= HandleSessionChanged;
        }

        _subscribedSession = session;

        if (_subscribedSession != null)
        {
            _subscribedSession.Changed += HandleSessionChanged;
        }
    }

    private void HandleSessionChanged()
    {
        InvalidateAutosaveCache();
        Repaint();
    }

    private void InvalidateRuntimeDisplayCache()
    {
        _runtimeDisplayCacheDirty = true;
        _nextRuntimeDisplayRepaintTime = 0d;
    }

    private void InvalidateAutosaveCache()
    {
        _autosaveCacheDirty = true;
    }

    private CartDisplay[] GetRuntimeDisplays(bool ensureExists)
    {
        if (ensureExists && (_runtimeDisplayCacheDirty || _cachedRuntimeDisplays.Length == 0))
        {
            CartDisplay.EnsureRuntimeDisplay();
            _runtimeDisplayCacheDirty = true;
        }

        if (_runtimeDisplayCacheDirty)
        {
            _cachedRuntimeDisplays = UnityEngine.Object.FindObjectsByType<CartDisplay>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            _runtimeDisplayCacheDirty = false;
        }

        return _cachedRuntimeDisplays ?? Array.Empty<CartDisplay>();
    }

    private CartAutosaveSummary[] GetAutosaves()
    {
        string sceneName = SceneManager.GetActiveScene().name;
        if (_autosaveCacheDirty || !string.Equals(_cachedAutosaveSceneName, sceneName, StringComparison.Ordinal))
        {
            _cachedAutosaves = CartAutosaveStore.List(sceneName).ToArray();
            _cachedAutosaveSceneName = sceneName;
            _autosaveCacheDirty = false;
        }

        return _cachedAutosaves ?? Array.Empty<CartAutosaveSummary>();
    }

    private static bool MatchesSearch(CartCatalogEntry entry, string searchFilter)
    {
        if (entry == null)
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(searchFilter))
        {
            return true;
        }

        return entry.DisplayName.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0 ||
               entry.ProductId.IndexOf(searchFilter, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static string SanitizeFileSegment(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return "participant";
        }

        char[] invalidCharacters = Path.GetInvalidFileNameChars();
        char[] characters = value.Trim().ToCharArray();
        for (int i = 0; i < characters.Length; i++)
        {
            if (invalidCharacters.Contains(characters[i]) || char.IsWhiteSpace(characters[i]))
            {
                characters[i] = '-';
            }
        }

        string sanitized = new string(characters).Trim('-');
        return string.IsNullOrWhiteSpace(sanitized) ? "participant" : sanitized;
    }

    private void LoadAutosave(CartSessionService session, CartAutosaveSummary autosave)
    {
        if (session == null || autosave == null)
        {
            return;
        }

        bool hasLiveCart = session.CartLines.Any(line => line != null && line.Quantity > 0);
        if (hasLiveCart)
        {
            bool confirmed = EditorUtility.DisplayDialog(
                "Replace Live Cart?",
                "Loading this autosave will replace the current live cart session.",
                "Load Autosave",
                "Cancel");

            if (!confirmed)
            {
                return;
            }
        }

        CartSessionSnapshot snapshot = CartAutosaveStore.Load(autosave.AutosaveId);
        if (snapshot == null)
        {
            SetStatus("The selected autosave could not be loaded.", MessageType.Error);
            return;
        }

        session.RestoreSessionSnapshot(snapshot);
        InvalidateAutosaveCache();
        SetStatus($"Loaded autosave from {TryFormatAutosaveTime(autosave.SavedAtUtc)}.", MessageType.Info);
    }

    private void DeleteAutosave(CartSessionService session, CartAutosaveSummary autosave)
    {
        if (autosave == null)
        {
            return;
        }

        bool confirmed = EditorUtility.DisplayDialog(
            "Delete Autosave?",
            "This will permanently remove the selected recoverable cart autosave.",
            "Delete",
            "Cancel");

        if (!confirmed)
        {
            return;
        }

        CartAutosaveStore.Delete(autosave.AutosaveId);
        if (session != null && string.Equals(session.CurrentAutosaveId, autosave.AutosaveId, StringComparison.Ordinal))
        {
            session.ClearCurrentAutosave();
        }

        SetStatus("Deleted the selected cart autosave.", MessageType.Info);
        InvalidateAutosaveCache();
    }

    private static string TryFormatAutosaveTime(string savedAtUtc)
    {
        return DateTime.TryParse(savedAtUtc, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime parsed)
            ? parsed.ToLocalTime().ToString("yyyy-MM-dd HH:mm:ss")
            : "Unknown save time";
    }

    private static void SetCartDisplaysVisible(CartDisplay[] displays, bool visible)
    {
        foreach (CartDisplay display in displays.Where(display => display != null))
        {
            display.SetVisible(visible);
        }
    }

    private static void ToggleCartDisplays(CartDisplay[] displays)
    {
        foreach (CartDisplay display in displays.Where(display => display != null))
        {
            display.ToggleVisible();
        }
    }

    private static void SnapCartDisplays(CartDisplay[] displays)
    {
        foreach (CartDisplay display in displays.Where(display => display != null))
        {
            display.SnapToViewer();
        }
    }

    private static void SetCartDisplaysCentered(CartDisplay[] displays, bool centered)
    {
        foreach (CartDisplay display in displays.Where(display => display != null))
        {
            display.SetCenteredInView(centered);
        }
    }
}
