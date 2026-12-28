using System.Linq;
using System.Text;
using DarkPattern;
using DarkPattern.Cart;
using DarkPattern.Localization;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DarkPattern.UI
{
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    [RequireComponent(typeof(CanvasGroup))]
    public class CartDisplay : MonoBehaviour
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

        private const string GeneratedRootName = "GeneratedCartPanel";
        private const string RuntimeObjectName = "[Cart Display]";
        private static readonly Vector3 DefaultRuntimeScale = new Vector3(0.0012f, 0.0012f, 0.0012f);

        [Header("Bindings")]
        [SerializeField] private Canvas canvas;
        [SerializeField] private CanvasGroup canvasGroup;
        [SerializeField] private RectTransform panelRoot;
        [SerializeField] private TMP_Text titleText;
        [SerializeField] private TMP_Text participantIdText;
        [SerializeField] private TMP_Text leftColumnText;
        [SerializeField] private TMP_Text rightColumnText;
        [SerializeField] private TMP_Text totalText;
        [SerializeField] private TMP_Text toggleHintText;

        [Header("Layout")]
        [SerializeField] private bool autoBuildDefaultLayout = true;
        [SerializeField] private Vector2 panelSize = new Vector2(680f, 420f);
        [SerializeField, Range(2, 10)] private int maxVisibleLines = 6;

        [Header("Visibility")]
        [SerializeField] private bool startVisible;
        [SerializeField] private bool showWhenItemsAdded = true;
        [SerializeField] private bool snapToViewerOnShow = true;
        [SerializeField] private bool followViewerWhileVisible = true;
        [SerializeField] private bool faceViewerWhileVisible = true;
        [SerializeField] private bool keepPanelUpright = true;
        [SerializeField] private Transform viewerAnchor;
        [SerializeField] private bool centerInView = true;
        [SerializeField] private Vector3 viewerOffset = new Vector3(0.22f, -0.08f, 0.68f);

        [Header("Toggle Input")]
        [SerializeField] private bool allowControllerToggle = true;
        [SerializeField] private ToggleButton toggleButton = ToggleButton.Y;
        [SerializeField] private KeyCode editorKeyboardToggleKey = KeyCode.C;

        [Header("Labels")]
        [SerializeField] private string titleLabel = "Your Cart";
        [SerializeField] private string participantPrefix = "Participant";
        [SerializeField] private string pendingParticipantLabel = "Participant pending";
        [SerializeField] private string emptyCartLabel = "Cart is empty.";
        [SerializeField] private string emptyCartHelpLabel = "The operator can add items from the Cart tool.";
        [SerializeField] private string totalPrefix = "Total";

        private CartSessionService _session;
        private SpatialUIVisibilityController _visibilityController;
        private bool _isVisible;
        private bool _initialized;
        private bool _visibilityInitialized;
        private RectTransform _scrollContent;

        public bool IsVisible => _isVisible;
        public bool IsCenteredInView => centerInView;

        public static CartDisplay EnsureRuntimeDisplay()
        {
            CartDisplay existingDisplay = UnityEngine.Object.FindObjectsByType<CartDisplay>(FindObjectsInactive.Include, FindObjectsSortMode.None)
                .FirstOrDefault();
            if (existingDisplay != null)
            {
                return existingDisplay;
            }

            if (!Application.isPlaying)
            {
                return null;
            }

            var runtimeObject = new GameObject(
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

            return runtimeObject.AddComponent<CartDisplay>();
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnEnable()
        {
            EnsureInitialized();
            _session = CartSessionService.GetOrCreateRuntimeInstance();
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
            maxVisibleLines = Mathf.Clamp(maxVisibleLines, 2, 10);
            panelSize.x = Mathf.Max(420f, panelSize.x);
            panelSize.y = Mathf.Max(260f, panelSize.y);
            participantPrefix = SanitizeLabel(participantPrefix, "Participant");
            pendingParticipantLabel = SanitizeLabel(pendingParticipantLabel, "Participant pending");
            emptyCartLabel = SanitizeLabel(emptyCartLabel, "Cart is empty.");
            emptyCartHelpLabel = SanitizeLabel(emptyCartHelpLabel, "The operator can add items from the Cart tool.");
            totalPrefix = SanitizeLabel(totalPrefix, "Total");
            titleLabel = SanitizeLabel(titleLabel, "Your Cart");
        }

        public void ToggleVisible()
        {
            SetVisible(!_isVisible);
        }

        public void SetVisible(bool visible)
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

            RefreshToggleHint();
            ApplyVisibility();
            _initialized = true;
        }

        private void ResolveBindings()
        {
            if (canvas == null)
            {
                canvas = GetComponent<Canvas>();
            }

            if (canvasGroup == null)
            {
                canvasGroup = GetComponent<CanvasGroup>();
            }

            if (panelRoot == null)
            {
                panelRoot = transform.Find(GeneratedRootName) as RectTransform;
            }

            if (panelRoot != null)
            {
                titleText ??= panelRoot.Find("Header/TitleText")?.GetComponent<TMP_Text>();
                participantIdText ??= panelRoot.Find("Header/ParticipantBadge/ParticipantText")?.GetComponent<TMP_Text>();
                leftColumnText ??= panelRoot.Find("ScrollViewport/ScrollContent/LeftColumn")?.GetComponent<TMP_Text>();
                rightColumnText ??= panelRoot.Find("ScrollViewport/ScrollContent/RightColumn")?.GetComponent<TMP_Text>();
                totalText ??= panelRoot.Find("Footer/TotalText")?.GetComponent<TMP_Text>();
                toggleHintText ??= panelRoot.Find("Footer/ToggleHintText")?.GetComponent<TMP_Text>();
                _scrollContent = panelRoot.Find("ScrollViewport/ScrollContent") as RectTransform;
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

            if (titleText != null && participantIdText != null && leftColumnText != null && rightColumnText != null && totalText != null && toggleHintText != null)
            {
                return;
            }

            if (panelRoot == null)
            {
                panelRoot = CreateRectTransform(GeneratedRootName, transform);
            }

            ConfigureStretch(panelRoot, Vector2.zero, Vector2.zero);
            ClearChildren(panelRoot);

            RectTransform accentBar = CreateRectTransform("AccentBar", panelRoot);
            ConfigureAnchors(accentBar, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -22f), new Vector2(0f, 0f));
            Image accentImage = accentBar.gameObject.AddComponent<Image>();
            accentImage.color = new Color32(246, 190, 82, 255);
            accentImage.raycastTarget = false;

            Shadow accentGlow = accentBar.gameObject.AddComponent<Shadow>();
            accentGlow.effectColor = new Color32(246, 190, 82, 120);
            accentGlow.effectDistance = new Vector2(0f, 3f);
            accentGlow.useGraphicAlpha = true;

            Image background = GetOrAddComponent<Image>(panelRoot.gameObject);
            background.color = new Color32(12, 16, 24, 245);
            background.raycastTarget = false;

            Outline outline = GetOrAddComponent<Outline>(panelRoot.gameObject);
            outline.effectColor = new Color32(246, 190, 82, 45);
            outline.effectDistance = new Vector2(1f, -1f);
            outline.useGraphicAlpha = true;

            Shadow innerShadow = GetOrAddComponent<Shadow>(panelRoot.gameObject);
            innerShadow.effectColor = new Color32(0, 0, 0, 60);
            innerShadow.effectDistance = new Vector2(0f, 2f);
            innerShadow.useGraphicAlpha = true;

            RectTransform header = CreateRectTransform("Header", panelRoot);
            ConfigureAnchors(header, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(28f, -96f), new Vector2(-28f, -20f));

            Image headerImage = header.gameObject.AddComponent<Image>();
            headerImage.color = new Color32(24, 32, 44, 232);
            headerImage.raycastTarget = false;

            Shadow headerShadow = header.gameObject.AddComponent<Shadow>();
            headerShadow.effectColor = new Color32(0, 0, 0, 48);
            headerShadow.effectDistance = new Vector2(0f, 1f);
            headerShadow.useGraphicAlpha = true;

            titleText = CreateText(
                "TitleText",
                header,
                32f,
                true,
                TextAlignmentOptions.MidlineLeft,
                new Color32(245, 248, 252, 255));
            ConfigureAnchors((RectTransform)titleText.transform, new Vector2(0f, 0f), new Vector2(0.58f, 1f), new Vector2(18f, 10f), new Vector2(-10f, -10f));

            Outline titleOutline = titleText.gameObject.AddComponent<Outline>();
            titleOutline.effectColor = new Color32(0, 0, 0, 80);
            titleOutline.effectDistance = new Vector2(1.5f, -1.5f);
            titleOutline.useGraphicAlpha = true;

            RectTransform participantBadge = CreateRectTransform("ParticipantBadge", header);
            ConfigureAnchors(participantBadge, new Vector2(0.58f, 0.18f), new Vector2(1f, 0.92f), Vector2.zero, Vector2.zero);
            Image badgeImage = participantBadge.gameObject.AddComponent<Image>();
            badgeImage.color = new Color32(38, 50, 68, 255);
            badgeImage.raycastTarget = false;

            Outline badgeBorder = participantBadge.gameObject.AddComponent<Outline>();
            badgeBorder.effectColor = new Color32(246, 190, 82, 100);
            badgeBorder.effectDistance = new Vector2(1f, -1f);
            badgeBorder.useGraphicAlpha = true;

            Shadow badgeShadow = participantBadge.gameObject.AddComponent<Shadow>();
            badgeShadow.effectColor = new Color32(0, 0, 0, 60);
            badgeShadow.effectDistance = new Vector2(2f, -2f);
            badgeShadow.useGraphicAlpha = true;

            participantIdText = CreateText(
                "ParticipantText",
                participantBadge,
                18f,
                true,
                TextAlignmentOptions.Center,
                new Color32(215, 225, 237, 255));
            ConfigureStretch((RectTransform)participantIdText.transform, new Vector2(14f, 10f), new Vector2(-14f, -10f));

            RectTransform divider = CreateRectTransform("SectionDivider", panelRoot);
            ConfigureAnchors(divider, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(28f, -154f), new Vector2(-28f, -155f));
            Image dividerImage = divider.gameObject.AddComponent<Image>();
            dividerImage.color = new Color32(246, 190, 82, 60);
            dividerImage.raycastTarget = false;

            RectTransform scrollViewport = CreateRectTransform("ScrollViewport", panelRoot);
            ConfigureAnchors(scrollViewport, new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(32f, 30f), new Vector2(-32f, 0f));
            Image viewportMask = scrollViewport.gameObject.AddComponent<Image>();
            viewportMask.color = Color.clear;
            viewportMask.raycastTarget = false;
            RectMask2D rectMask = scrollViewport.gameObject.AddComponent<RectMask2D>();

            RectTransform scrollContent = CreateRectTransform("ScrollContent", scrollViewport);
            ConfigureAnchors(scrollContent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, -300f), new Vector2(0f, 0f));
            scrollContent.sizeDelta = new Vector2(0f, 300f);

            ScrollRect scrollRect = panelRoot.gameObject.AddComponent<ScrollRect>();
            scrollRect.content = scrollContent;
            scrollRect.viewport = scrollViewport;
            scrollRect.horizontal = false;
            scrollRect.vertical = true;
            scrollRect.movementType = ScrollRect.MovementType.Clamped;
            scrollRect.scrollSensitivity = 30f;

            RectTransform leftColumn = CreateRectTransform("LeftColumn", scrollContent);
            ConfigureAnchors(leftColumn, new Vector2(0f, 1f), new Vector2(0.48f, 1f), new Vector2(8f, 0f), new Vector2(0f, 0f));
            leftColumnText = leftColumn.gameObject.AddComponent<TextMeshProUGUI>();
            leftColumnText.fontSize = 21f;
            leftColumnText.alignment = TextAlignmentOptions.TopLeft;
            leftColumnText.enableWordWrapping = true;
            leftColumnText.overflowMode = TextOverflowModes.Overflow;
            leftColumnText.richText = true;

            RectTransform rightColumn = CreateRectTransform("RightColumn", scrollContent);
            ConfigureAnchors(rightColumn, new Vector2(0.52f, 1f), new Vector2(1f, 1f), new Vector2(0f, 0f), new Vector2(-8f, 0f));
            rightColumnText = rightColumn.gameObject.AddComponent<TextMeshProUGUI>();
            rightColumnText.fontSize = 21f;
            rightColumnText.alignment = TextAlignmentOptions.TopLeft;
            rightColumnText.enableWordWrapping = true;
            rightColumnText.overflowMode = TextOverflowModes.Overflow;
            rightColumnText.richText = true;

            RectTransform footer = CreateRectTransform("Footer", panelRoot);
            ConfigureAnchors(footer, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(28f, 24f), new Vector2(-28f, 72f));
            Image footerImage = footer.gameObject.AddComponent<Image>();
            footerImage.color = new Color32(22, 30, 42, 255);
            footerImage.raycastTarget = false;

            RectTransform footerBorder = CreateRectTransform("FooterBorder", footer);
            ConfigureAnchors(footerBorder, new Vector2(0f, 1f), new Vector2(1f, 1f),
                new Vector2(0f, -1f), new Vector2(0f, 0f));
            Image borderImage = footerBorder.gameObject.AddComponent<Image>();
            borderImage.color = new Color32(246, 190, 82, 80);
            borderImage.raycastTarget = false;

            Shadow footerShadow = footer.gameObject.AddComponent<Shadow>();
            footerShadow.effectColor = new Color32(0, 0, 0, 40);
            footerShadow.effectDistance = new Vector2(0f, 1f);
            footerShadow.useGraphicAlpha = true;

            totalText = CreateText(
                "TotalText",
                footer,
                24f,
                true,
                TextAlignmentOptions.Left,
                new Color32(245, 248, 252, 255));
            ConfigureAnchors((RectTransform)totalText.transform, new Vector2(0f, 0f), new Vector2(0.52f, 1f), new Vector2(18f, 8f), new Vector2(-8f, -8f));

            Outline totalGlow = totalText.gameObject.AddComponent<Outline>();
            totalGlow.effectColor = new Color32(246, 190, 82, 40);
            totalGlow.effectDistance = new Vector2(0f, 0f);
            totalGlow.useGraphicAlpha = true;

            toggleHintText = CreateText(
                "ToggleHintText",
                footer,
                16f,
                false,
                TextAlignmentOptions.Right,
                new Color32(180, 194, 208, 255));
            toggleHintText.enableWordWrapping = true;
            ConfigureAnchors((RectTransform)toggleHintText.transform, new Vector2(0.45f, 0f), new Vector2(1f, 1f), new Vector2(8f, 8f), new Vector2(-18f, -8f));

            titleText.text = SystemLabel(DarkPatternLocalizationKeys.System.CartTitle, titleLabel);
        }

        private void Subscribe()
        {
            if (_session == null)
            {
                return;
            }

            _session.Changed -= RefreshDisplay;
            _session.Changed += RefreshDisplay;
            _session.ChangedWithReason -= HandleSessionChangedWithReason;
            _session.ChangedWithReason += HandleSessionChangedWithReason;
        }

        private void Unsubscribe()
        {
            if (_session == null)
            {
                return;
            }

            _session.Changed -= RefreshDisplay;
            _session.ChangedWithReason -= HandleSessionChangedWithReason;
        }

        private void HandleSessionChangedWithReason(CartSessionChangeReason reason)
        {
            if (!showWhenItemsAdded || reason != CartSessionChangeReason.QuantityIncreased)
            {
                return;
            }

            SetVisible(true);
        }

        private void RefreshDisplay()
        {
            EnsureInitialized();

            if (titleText != null)
            {
                titleText.text = SystemLabel(DarkPatternLocalizationKeys.System.CartTitle, titleLabel);
            }

            if (_session == null)
            {
                SetText(participantIdText, SystemLabel(DarkPatternLocalizationKeys.System.CartParticipantPending, pendingParticipantLabel));
                SetText(leftColumnText, BuildEmptyCartMessage());
                SetText(rightColumnText, "");
                SetText(totalText, $"{SystemLabel(DarkPatternLocalizationKeys.System.CartTotalPrefix, totalPrefix)}  $0.00");
                RefreshToggleHint();
                return;
            }

            string localizedParticipantPrefix = SystemLabel(DarkPatternLocalizationKeys.System.CartParticipantPrefix, participantPrefix);
            string localizedPendingParticipant = SystemLabel(DarkPatternLocalizationKeys.System.CartParticipantPending, pendingParticipantLabel);
            SetText(
                participantIdText,
                string.IsNullOrWhiteSpace(_session.ParticipantId)
                    ? localizedPendingParticipant
                    : $"{localizedParticipantPrefix} {EscapeRichText(_session.ParticipantId)}");

            var nonEmptyLines = _session.CartLines
                .Where(line => line != null && line.Quantity > 0)
                .ToArray();

            if (nonEmptyLines.Length == 0)
            {
                SetText(leftColumnText, BuildEmptyCartMessage());
                SetText(rightColumnText, "");
                UpdateScrollContentHeight(1);
            }
            else
            {
                BuildCartLinesIntoColumns(nonEmptyLines);
                UpdateScrollContentHeight(GetRenderedRowCount(nonEmptyLines.Length));
            }

            SetText(totalText, $"{SystemLabel(DarkPatternLocalizationKeys.System.CartTotalPrefix, totalPrefix)}  ${_session.Total:0.00}");
            RefreshToggleHint();
        }

        private void UpdateScrollContentHeight(int rowCount)
        {
            if (_scrollContent == null) return;

            const float perItemHeight = 72f;
            float contentHeight = Mathf.Max(1, rowCount) * perItemHeight + 20f;
            _scrollContent.sizeDelta = new Vector2(0f, contentHeight);
        }

        private static int GetRenderedRowCount(int itemCount)
        {
            return Mathf.Max(1, (itemCount + 1) / 2);
        }

        private void BuildCartLinesIntoColumns(CartLineSnapshot[] lines)
        {
            var leftBuilder = new StringBuilder();
            var rightBuilder = new StringBuilder();
            string quantityLabel = SystemLabel(DarkPatternLocalizationKeys.System.CartQuantityShort, "Qty");
            string unitAtLabel = SystemLabel(DarkPatternLocalizationKeys.System.CartUnitAt, "@");

            for (int i = 0; i < lines.Length; i++)
            {
                CartLineSnapshot line = lines[i];
                var builder = i % 2 == 0 ? leftBuilder : rightBuilder;

                if (builder.Length > 0)
                {
                    builder.AppendLine();
                    builder.Append("<color=#3A4A5E>────────────────</color>");
                    builder.AppendLine();
                }

                builder.Append("<b>");
                builder.Append(EscapeRichText(TrimDisplayName(line.DisplayName, 24)));
                builder.AppendLine("</b>");
                builder.Append("<size=80%><color=#A9B8C8>");
                builder.Append(EscapeRichText(quantityLabel));
                builder.Append(' ');
                builder.Append(line.Quantity);
                builder.Append("  ");
                builder.Append(EscapeRichText(unitAtLabel));
                builder.Append(" $");
                builder.Append(line.UnitPrice.ToString("0.00"));
                builder.Append("</color></size>");
                builder.Append("    <b>$");
                builder.Append(line.LineTotal.ToString("0.00"));
                builder.Append("</b>");
            }

            SetText(leftColumnText, leftBuilder.ToString());
            SetText(rightColumnText, rightBuilder.ToString());
        }

        private string BuildEmptyCartMessage()
        {
            string emptyLabel = SystemLabel(DarkPatternLocalizationKeys.System.CartEmpty, emptyCartLabel);
            string emptyHelp = SystemLabel(DarkPatternLocalizationKeys.System.CartEmptyHelp, emptyCartHelpLabel);
            return $"<b>{EscapeRichText(emptyLabel)}</b>\n<size=78%><color=#A9B8C8>{EscapeRichText(emptyHelp)}</color></size>";
        }

        private void RefreshToggleHint()
        {
            if (toggleHintText == null)
            {
                return;
            }

            if (!allowControllerToggle || toggleButton == ToggleButton.None)
            {
                toggleHintText.text = SystemLabel(DarkPatternLocalizationKeys.System.CartVisibilityControlled, "Visibility controlled from the Cart window.");
                return;
            }

            var builder = new StringBuilder();
            string listKeyHint = SystemLabel(DarkPatternLocalizationKeys.System.CartShoppingListKeyHint, "X key for shopping “List”");
            string cartKeyHint = SystemLabel(DarkPatternLocalizationKeys.System.CartShoppingCartKeyHint, "Y key for shopping “Cart”");
            builder.Append(listKeyHint);
            builder.Append('\n');
            builder.Append(cartKeyHint);

            toggleHintText.text = builder.ToString();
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

        private static void SetText(TMP_Text textTarget, string value)
        {
            if (textTarget == null)
            {
                return;
            }

            textTarget.text = value ?? string.Empty;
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
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                DestroyImmediate(parent.GetChild(i).gameObject);
            }
        }

        private static RectTransform CreateRectTransform(string objectName, Transform parent)
        {
            var child = new GameObject(objectName, typeof(RectTransform));
            child.layer = parent.gameObject.layer;
            child.transform.SetParent(parent, false);
            return child.GetComponent<RectTransform>();
        }

        private static TMP_Text CreateText(
            string objectName,
            Transform parent,
            float fontSize,
            bool useBoldStyle,
            TextAlignmentOptions alignment,
            Color color)
        {
            RectTransform rectTransform = CreateRectTransform(objectName, parent);
            var text = rectTransform.gameObject.AddComponent<TextMeshProUGUI>();
            AssignDefaultFont(text);
            text.fontSize = fontSize;
            text.fontStyle = useBoldStyle ? FontStyles.Bold : FontStyles.Normal;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.enableAutoSizing = false;
            text.richText = true;
            return text;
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
