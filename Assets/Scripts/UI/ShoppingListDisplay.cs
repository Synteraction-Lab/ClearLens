using System.Linq;
using DarkPattern;
using DarkPattern.Localization;
using DarkPattern.Shopping;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DarkPattern.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    [RequireComponent(typeof(CanvasGroup))]
    public class ShoppingListDisplay : MonoBehaviour
    {
        private enum ToggleButton
        {
            None,
            X,
            Y,
            A,
            B,
            Start,
            LeftThumbstick,
            RightThumbstick
        }

        private const string GeneratedRootName = "GeneratedShoppingListPanel";
        private const string RuntimeObjectName = "[Shopping List Display]";
        private static readonly Vector3 DefaultRuntimeScale = new Vector3(0.0012f, 0.0012f, 0.0012f);
        private const float MinPanelWidth = 420f;
        private const float ItemColumnWidthRatio = 0.82f;
        private const float RowHeight = 27f;
        private const int MaxItemNameLength = 40;

        [Header("Bindings")]
        [SerializeField] private Canvas canvas;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform panelRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private RectTransform rowsRoot;
        [SerializeField] private TMP_Text emptyListText;

        [Header("Layout")]
        [SerializeField] private bool autoBuildDefaultLayout = true;
        [SerializeField] private Vector2 panelSize = new Vector2(520f, 260f);

        [Header("Visibility")]
        [SerializeField] private bool startVisible = true;
        [SerializeField] private bool snapToViewerOnShow = true;
        [SerializeField] private bool followViewerWhileVisible = true;
        [SerializeField] private bool faceViewerWhileVisible = true;
        [SerializeField] private bool keepPanelUpright = true;
        [SerializeField] private Transform viewerAnchor;
        [SerializeField] private bool centerInView = true;
        [SerializeField] private Vector3 viewerOffset = new Vector3(-0.44f, -0.02f, 0.68f);

        [Header("Toggle Input")]
        [SerializeField] private bool allowControllerToggle = true;
        [SerializeField] private ToggleButton toggleButton = ToggleButton.X;
        [SerializeField] private KeyCode editorKeyboardToggleKey = KeyCode.L;

        [Header("Labels")]
        [SerializeField] private string titleLabel = "Shopping List";
        [SerializeField] private string emptyListLabel = "No items configured.";

        private ShoppingListSessionService _session;
        private SpatialUIVisibilityController _visibilityController;
        private bool _isVisible;
        private bool _initialized;
        private bool _visibilityInitialized;

        public bool IsVisible => _isVisible;
        public bool IsCenteredInView => centerInView;

        public static ShoppingListDisplay EnsureRuntimeDisplay()
        {
            ShoppingListDisplay existingDisplay = UnityEngine.Object.FindObjectsByType<ShoppingListDisplay>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault();
            if (existingDisplay != null)
            {
                return existingDisplay;
            }

            if (!Application.isPlaying)
            {
                return null;
            }

            GameObject runtimeObject = new GameObject(
                RuntimeObjectName,
                typeof(RectTransform),
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(CanvasGroup));
            runtimeObject.layer = 5;
            DontDestroyOnLoad(runtimeObject);

            RectTransform rectTransform = runtimeObject.GetComponent<RectTransform>();
            rectTransform.localScale = DefaultRuntimeScale;

            CanvasScaler scaler = runtimeObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.referencePixelsPerUnit = 100f;
            scaler.dynamicPixelsPerUnit = 10f;

            return runtimeObject.AddComponent<ShoppingListDisplay>();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            _session = ShoppingListSessionService.GetOrCreateRuntimeInstance();
            Subscribe();
            DarkPatternLocalizationService.LocaleChanged += RefreshDisplay;
            RefreshDisplay();
        }

        private void OnDisable()
        {
            DarkPatternLocalizationService.LocaleChanged -= RefreshDisplay;
            Unsubscribe();
        }

        private void LateUpdate()
        {
            EnsureInitialized();
            RefreshWorldCamera();

            if (allowControllerToggle && IsToggleRequested())
            {
                ToggleVisible();
            }

            if (_isVisible)
            {
                UpdateVisiblePose(followViewerWhileVisible);
            }
        }

        private void OnValidate()
        {
            panelSize.x = Mathf.Max(MinPanelWidth, panelSize.x);
            panelSize.y = Mathf.Max(180f, panelSize.y);
            titleLabel = SanitizeLabel(titleLabel, "Shopping List");
            emptyListLabel = SanitizeLabel(emptyListLabel, "No items configured.");
        }

        public void ToggleVisible()
        {
            if (_session != null)
            {
                _session.ToggleVisible();
                return;
            }

            SetVisibleLocal(!_isVisible);
        }

        public void SetVisible(bool visible)
        {
            if (_session != null)
            {
                _session.SetVisible(visible);
                return;
            }

            SetVisibleLocal(visible);
        }

        public void SnapToViewer()
        {
            EnsureInitialized();
            UpdateVisiblePose(true);
        }

        public void SetCenteredInView(bool centered, bool snapNow = true)
        {
            centerInView = centered;

            if (!snapNow)
            {
                return;
            }

            EnsureInitialized();
            UpdateVisiblePose(true);
        }

        private void EnsureInitialized()
        {
            if (_initialized)
            {
                return;
            }

            ResolveBindings();
            EnsureCanvasConfigured();
            EnsureGeneratedLayout();
            EnsureVisibilityController();

            if (!_visibilityInitialized)
            {
                _isVisible = startVisible;
                _visibilityInitialized = true;
            }

            ApplyVisibility();
            _initialized = true;
        }

        private void ResolveBindings()
        {
            canvas ??= GetComponent<Canvas>();
            canvasGroup ??= GetComponent<CanvasGroup>();

            if (panelRoot == null)
            {
                panelRoot = transform.Find(GeneratedRootName) as RectTransform;
            }

            if (panelRoot != null)
            {
                titleText ??= panelRoot.Find("Header/TitleText")?.GetComponent<TMP_Text>();
                rowsRoot ??= panelRoot.Find("Content/Rows") as RectTransform;
                emptyListText ??= panelRoot.Find("Content/EmptyMessage")?.GetComponent<TMP_Text>();
            }
        }

        private void EnsureCanvasConfigured()
        {
            if (canvas == null)
            {
                return;
            }

            if (canvas.renderMode != RenderMode.WorldSpace)
            {
                canvas.renderMode = RenderMode.WorldSpace;
            }

            RefreshWorldCamera();

            if (transform is RectTransform rectTransform)
            {
                rectTransform.sizeDelta = panelSize;
            }
        }

        private void EnsureVisibilityController()
        {
            if (_visibilityController == null)
            {
                _visibilityController = GetComponent<SpatialUIVisibilityController>();
                if (_visibilityController == null)
                {
                    _visibilityController = gameObject.AddComponent<SpatialUIVisibilityController>();
                }
            }

            _visibilityController.Configure(SpatialUIVisibilityClass.UtilityPanel, usePriorityRendering: true);
        }

        private void EnsureGeneratedLayout()
        {
            if (!autoBuildDefaultLayout)
            {
                return;
            }

            if (titleText != null && rowsRoot != null && emptyListText != null)
            {
                return;
            }

            if (panelRoot == null)
            {
                panelRoot = CreateRectTransform(GeneratedRootName, transform);
            }

            ConfigureStretch(panelRoot, Vector2.zero, Vector2.zero);
            ClearChildren(panelRoot);

            Image background = GetOrAddComponent<Image>(panelRoot.gameObject);
            background.color = new Color32(16, 20, 29, 236);
            background.raycastTarget = false;

            Outline outline = GetOrAddComponent<Outline>(panelRoot.gameObject);
            outline.effectColor = new Color32(220, 224, 230, 28);
            outline.effectDistance = new Vector2(1f, -1f);
            outline.useGraphicAlpha = true;

            Shadow innerShadow = GetOrAddComponent<Shadow>(panelRoot.gameObject);
            innerShadow.effectColor = new Color32(0, 0, 0, 48);
            innerShadow.effectDistance = new Vector2(0f, 2f);
            innerShadow.useGraphicAlpha = true;

            RectTransform accentBar = CreateRectTransform("AccentBar", panelRoot);
            ConfigureAnchors(accentBar, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -18f), Vector2.zero);
            Image accentImage = accentBar.gameObject.AddComponent<Image>();
            accentImage.color = new Color32(236, 194, 92, 255);
            accentImage.raycastTarget = false;

            RectTransform header = CreateRectTransform("Header", panelRoot);
            ConfigureAnchors(header, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(16f, -68f), new Vector2(-16f, -12f));

            Image headerImage = header.gameObject.AddComponent<Image>();
            headerImage.color = new Color32(32, 40, 56, 228);
            headerImage.raycastTarget = false;

            Shadow headerShadow = header.gameObject.AddComponent<Shadow>();
            headerShadow.effectColor = new Color32(0, 0, 0, 45);
            headerShadow.effectDistance = new Vector2(0f, 1f);
            headerShadow.useGraphicAlpha = true;

            RectTransform title = CreateRectTransform("TitleText", header);
            ConfigureStretch(title, new Vector2(18f, 8f), new Vector2(-18f, -8f));
            titleText = title.gameObject.AddComponent<TextMeshProUGUI>();
            ConfigureTitleText(titleText);

            RectTransform content = CreateRectTransform("Content", panelRoot);
            ConfigureStretch(content, new Vector2(16f, 16f), new Vector2(-16f, -80f));

            rowsRoot = CreateRectTransform("Rows", content);
            ConfigureStretch(rowsRoot, Vector2.zero, Vector2.zero);

            RectTransform emptyMessage = CreateRectTransform("EmptyMessage", content);
            ConfigureStretch(emptyMessage, Vector2.zero, Vector2.zero);
            emptyListText = emptyMessage.gameObject.AddComponent<TextMeshProUGUI>();
            ConfigureColumnText(emptyListText, TextAlignmentOptions.TopLeft, allowWrapping: false);
        }

        private void Subscribe()
        {
            if (_session == null)
            {
                return;
            }

            _session.Changed -= RefreshDisplay;
            _session.Changed += RefreshDisplay;
        }

        private void Unsubscribe()
        {
            if (_session == null)
            {
                return;
            }

            _session.Changed -= RefreshDisplay;
        }

        private void RefreshDisplay()
        {
            EnsureInitialized();

            SetText(titleText, SystemLabel(DarkPatternLocalizationKeys.System.ShoppingListTitle, titleLabel));

            if (_session == null)
            {
                ShowEmptyListMessage();
                ApplyVisibility();
                return;
            }

            ShoppingListDefinition activeList = _session.ActiveList;
            ShoppingListEntry[] entries = activeList != null
                ? activeList.GetRenderableEntries().ToArray()
                : System.Array.Empty<ShoppingListEntry>();

            if (entries.Length == 0)
            {
                ShowEmptyListMessage();
            }
            else
            {
                BuildRows(entries);
            }

            SetVisibleLocal(_session.IsPanelVisible);
        }

        private void ShowEmptyListMessage()
        {
            SetText(emptyListText, SystemLabel(DarkPatternLocalizationKeys.System.ShoppingListEmpty, emptyListLabel));
            SetActive(emptyListText, true);
            SetRowsActive(0);
            RefreshVisibilityControllerBindings();
        }

        private void BuildRows(ShoppingListEntry[] entries)
        {
            SetText(emptyListText, string.Empty);
            SetActive(emptyListText, false);

            for (int index = 0; index < entries.Length; index++)
            {
                ShoppingListEntry entry = entries[index];
                RectTransform row = GetOrCreateRow(index);
                if (row == null)
                {
                    continue;
                }

                ConfigureRowPosition(row, index);
                row.gameObject.SetActive(true);

                TMP_Text itemText = row.Find("ItemText")?.GetComponent<TMP_Text>();
                TMP_Text amountText = row.Find("AmountText")?.GetComponent<TMP_Text>();

                SetText(itemText, EscapeRichText(TrimDisplayName(entry.ResolveDisplayLabel(), MaxItemNameLength)));
                SetText(amountText, EscapeRichText(entry.AmountLabel));
            }

            SetRowsActive(entries.Length);
            RefreshVisibilityControllerBindings();
        }

        private void RefreshVisibilityControllerBindings()
        {
            if (_visibilityController == null)
            {
                return;
            }

            _visibilityController.Configure(SpatialUIVisibilityClass.UtilityPanel, usePriorityRendering: true);
            RefreshAllTextGeometry();
        }

        private RectTransform GetOrCreateRow(int index)
        {
            if (rowsRoot == null)
            {
                return null;
            }

            string rowName = $"Row{index + 1:00}";
            RectTransform row = rowsRoot.Find(rowName) as RectTransform;
            if (row != null)
            {
                return row;
            }

            row = CreateRectTransform(rowName, rowsRoot);
            ConfigureRowPosition(row, index);

            RectTransform itemTextTransform = CreateRectTransform("ItemText", row);
            ConfigureAnchors(itemTextTransform, new Vector2(0f, 0f), new Vector2(ItemColumnWidthRatio, 1f), Vector2.zero, new Vector2(-8f, 0f));
            TMP_Text itemText = itemTextTransform.gameObject.AddComponent<TextMeshProUGUI>();
            ConfigureColumnText(itemText, TextAlignmentOptions.MidlineLeft, allowWrapping: false);

            RectTransform amountTextTransform = CreateRectTransform("AmountText", row);
            ConfigureAnchors(amountTextTransform, new Vector2(ItemColumnWidthRatio, 0f), new Vector2(1f, 1f), new Vector2(8f, 0f), Vector2.zero);
            TMP_Text amountText = amountTextTransform.gameObject.AddComponent<TextMeshProUGUI>();
            ConfigureColumnText(amountText, TextAlignmentOptions.MidlineRight, allowWrapping: false);

            return row;
        }

        private static void ConfigureRowPosition(RectTransform row, int index)
        {
            if (row == null)
            {
                return;
            }

            row.anchorMin = new Vector2(0f, 1f);
            row.anchorMax = new Vector2(1f, 1f);
            row.pivot = new Vector2(0.5f, 1f);
            row.localScale = Vector3.one;
            row.localRotation = Quaternion.identity;
            row.sizeDelta = new Vector2(0f, RowHeight);
            row.anchoredPosition3D = new Vector3(0f, -RowHeight * index, 0f);
        }

        private void SetRowsActive(int activeCount)
        {
            if (rowsRoot == null)
            {
                return;
            }

            for (int index = 0; index < rowsRoot.childCount; index++)
            {
                rowsRoot.GetChild(index).gameObject.SetActive(index < activeCount);
            }
        }

        private static void SetActive(TMP_Text textTarget, bool active)
        {
            if (textTarget == null)
            {
                return;
            }

            textTarget.gameObject.SetActive(active);
        }

        private void SetVisibleLocal(bool visible)
        {
            EnsureInitialized();

            bool becameVisible = !_visibilityInitialized || (!_isVisible && visible);
            _isVisible = visible;
            _visibilityInitialized = true;

            if (_isVisible && (becameVisible || snapToViewerOnShow || followViewerWhileVisible))
            {
                UpdateVisiblePose(true);
            }

            ApplyVisibility();
        }

        private void ApplyVisibility()
        {
            if (canvasGroup == null)
            {
                return;
            }

            canvasGroup.alpha = _isVisible ? 1f : 0f;
            canvasGroup.interactable = _isVisible;
            canvasGroup.blocksRaycasts = _isVisible;

            if (canvas != null)
            {
                canvas.enabled = true;
            }
        }

        private void UpdateVisiblePose(bool refreshPosition)
        {
            Transform viewer = ResolveViewer();
            if (viewer == null)
            {
                return;
            }

            if (refreshPosition)
            {
                transform.position = ResolveViewerPosition(viewer);
            }

            if (!faceViewerWhileVisible)
            {
                return;
            }

            Vector3 toViewer = viewer.position - transform.position;
            Vector3 up = viewer.up;

            if (ShouldKeepPanelUpright())
            {
                toViewer = Vector3.ProjectOnPlane(toViewer, Vector3.up);
                if (toViewer.sqrMagnitude <= 0.0001f)
                {
                    toViewer = Vector3.ProjectOnPlane(-viewer.forward, Vector3.up);
                }

                up = Vector3.up;
            }

            if (toViewer.sqrMagnitude <= 0.0001f)
            {
                return;
            }

            transform.rotation = Quaternion.LookRotation(toViewer.normalized, up) * Quaternion.Euler(0f, 180f, 0f);
        }

        private Transform ResolveViewer()
        {
            if (viewerAnchor != null)
            {
                return viewerAnchor;
            }

            return Camera.main != null ? Camera.main.transform : null;
        }

        private Vector3 ResolveViewerPosition(Transform viewer)
        {
            if (!ShouldKeepPanelUpright())
            {
                return viewer.TransformPoint(viewerOffset);
            }

            Vector3 forward = Vector3.ProjectOnPlane(viewer.forward, Vector3.up);
            if (forward.sqrMagnitude <= 0.0001f)
            {
                forward = Vector3.forward;
            }
            else
            {
                forward.Normalize();
            }

            Vector3 right = Vector3.Cross(Vector3.up, forward).normalized;
            float horizontalOffset = centerInView ? 0f : viewerOffset.x;
            return viewer.position + (right * horizontalOffset) + (Vector3.up * viewerOffset.y) + (forward * viewerOffset.z);
        }

        private bool ShouldKeepPanelUpright()
        {
            return keepPanelUpright || centerInView;
        }

        private bool IsToggleRequested()
        {
#if UNITY_EDITOR || UNITY_STANDALONE
            if (RuntimeInputCompatibility.GetKeyDown(editorKeyboardToggleKey))
            {
                return true;
            }
#endif

            if (!allowControllerToggle)
            {
                return false;
            }

            if (!TryResolveToggleBinding(out OVRInput.Button button, out OVRInput.Controller controller))
            {
                return false;
            }

            return OVRInput.GetDown(button, controller);
        }

        private bool TryResolveToggleBinding(out OVRInput.Button button, out OVRInput.Controller controller)
        {
            button = default;
            controller = default;

            switch (toggleButton)
            {
                case ToggleButton.X:
                    button = OVRInput.Button.One;
                    controller = OVRInput.Controller.LTouch;
                    return true;
                case ToggleButton.Y:
                    button = OVRInput.Button.Two;
                    controller = OVRInput.Controller.LTouch;
                    return true;
                case ToggleButton.A:
                    button = OVRInput.Button.One;
                    controller = OVRInput.Controller.RTouch;
                    return true;
                case ToggleButton.B:
                    button = OVRInput.Button.Two;
                    controller = OVRInput.Controller.RTouch;
                    return true;
                case ToggleButton.Start:
                    button = OVRInput.Button.Start;
                    controller = OVRInput.Controller.LTouch;
                    return true;
                case ToggleButton.LeftThumbstick:
                    button = OVRInput.Button.PrimaryThumbstick;
                    controller = OVRInput.Controller.LTouch;
                    return true;
                case ToggleButton.RightThumbstick:
                    button = OVRInput.Button.SecondaryThumbstick;
                    controller = OVRInput.Controller.RTouch;
                    return true;
                default:
                    return false;
            }
        }

        private void RefreshWorldCamera()
        {
            if (canvas == null || canvas.worldCamera != null || Camera.main == null)
            {
                return;
            }

            canvas.worldCamera = Camera.main;
        }

        private static void ConfigureColumnText(TMP_Text text, TextAlignmentOptions alignment, bool allowWrapping)
        {
            AssignDefaultFont(text);
            text.fontSize = 26f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = alignment;
            text.color = new Color32(244, 246, 250, 255);
            text.textWrappingMode = allowWrapping ? TextWrappingModes.Normal : TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
            text.richText = true;
            text.raycastTarget = false;
            text.lineSpacing = -8f;
        }

        private static void ConfigureTitleText(TMP_Text text)
        {
            AssignDefaultFont(text);
            text.fontSize = 22f;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.MidlineLeft;
            text.color = new Color32(244, 246, 250, 255);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Ellipsis;
            text.richText = false;
            text.raycastTarget = false;
        }

        private static void SetText(TMP_Text textTarget, string value)
        {
            if (textTarget == null)
            {
                return;
            }

            textTarget.text = value ?? string.Empty;
            RefreshTextGeometry(textTarget);
        }

        private void RefreshAllTextGeometry()
        {
            TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
            foreach (TMP_Text text in texts)
            {
                RefreshTextGeometry(text);
            }
        }

        private static void RefreshTextGeometry(TMP_Text textTarget)
        {
            if (textTarget == null)
            {
                return;
            }

            textTarget.SetAllDirty();
            textTarget.ForceMeshUpdate(ignoreActiveState: true, forceTextReparsing: true);
        }

        private static string SystemLabel(string key, string fallback)
        {
            return DarkPatternLocalizationService.GetSystemString(key, fallback);
        }

        private static string EscapeRichText(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return string.Empty;
            }

            return value.Replace("<", "&lt;").Replace(">", "&gt;");
        }

        private static string TrimDisplayName(string value, int maxLength)
        {
            string trimmed = string.IsNullOrWhiteSpace(value) ? "Item" : value.Trim();
            if (trimmed.Length <= maxLength)
            {
                return trimmed;
            }

            return $"{trimmed.Substring(0, maxLength - 1).TrimEnd()}...";
        }

        private static string SanitizeLabel(string value, string fallback)
        {
            return string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        }

        private static void ClearChildren(Transform parent)
        {
            for (int index = parent.childCount - 1; index >= 0; index--)
            {
                DestroyImmediate(parent.GetChild(index).gameObject);
            }
        }

        private static RectTransform CreateRectTransform(string objectName, Transform parent)
        {
            GameObject child = new GameObject(objectName, typeof(RectTransform));
            child.layer = parent.gameObject.layer;
            child.transform.SetParent(parent, false);
            return child.GetComponent<RectTransform>();
        }

        private static void AssignDefaultFont(TMP_Text text)
        {
            TMP_FontAsset defaultFont = ResolveDefaultFont();
            if (text == null || defaultFont == null)
            {
                return;
            }

            var concreteFontAssetProperty = text.GetType().GetProperty("fontAsset");
            if (concreteFontAssetProperty != null && concreteFontAssetProperty.CanWrite)
            {
                concreteFontAssetProperty.SetValue(text, defaultFont, null);
                return;
            }

            var sharedFontProperty = typeof(TMP_Text).GetProperty("font");
            if (sharedFontProperty != null && sharedFontProperty.CanWrite)
            {
                sharedFontProperty.SetValue(text, defaultFont, null);
            }
        }

        private static TMP_FontAsset ResolveDefaultFont()
        {
            if (TMP_Settings.defaultFontAsset != null)
            {
                return TMP_Settings.defaultFontAsset;
            }

            return Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
        }

        private static void ConfigureStretch(RectTransform rectTransform, Vector2 offsetMin, Vector2 offsetMax)
        {
            ConfigureAnchors(rectTransform, new Vector2(0f, 0f), new Vector2(1f, 1f), offsetMin, offsetMax);
        }

        private static void ConfigureAnchors(
            RectTransform rectTransform,
            Vector2 anchorMin,
            Vector2 anchorMax,
            Vector2 offsetMin,
            Vector2 offsetMax)
        {
            rectTransform.anchorMin = anchorMin;
            rectTransform.anchorMax = anchorMax;
            rectTransform.offsetMin = offsetMin;
            rectTransform.offsetMax = offsetMax;
            rectTransform.localScale = Vector3.one;
            rectTransform.localRotation = Quaternion.identity;
            rectTransform.anchoredPosition3D = Vector3.zero;
        }

        private static T GetOrAddComponent<T>(GameObject target) where T : Component
        {
            if (!target.TryGetComponent(out T component))
            {
                component = target.AddComponent<T>();
            }

            return component;
        }

    }
}
