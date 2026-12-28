using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace DarkPattern.UI
{
    public enum SpatialUIVisibilityClass
    {
        WorldSignage,
        ContextualAssistance,
        UtilityPanel
    }

    [DisallowMultipleComponent]
    [RequireComponent(typeof(Canvas))]
    public class SpatialUIVisibilityController : MonoBehaviour
    {
        private const string OverlayUiShaderName = "UI/Default_OverlayNoZTest";
        private const string OverlayTmpShaderName = "TextMeshPro/Distance Field Overlay";
        private const string OverlayTmpMobileShaderName = "TextMeshPro/Mobile/Distance Field Overlay";

        [SerializeField] private SpatialUIVisibilityClass visibilityClass = SpatialUIVisibilityClass.WorldSignage;
        [SerializeField] private bool priorityRendering;
        [SerializeField] private int prioritySortingOrder = 500;
        [SerializeField] private bool includeInactiveChildren = true;

        private Canvas _canvas;
        private bool _canvasStateCached;
        private bool _originalOverrideSorting;
        private int _originalSortingOrder;
        private Material _overlayGraphicMaterial;

        private readonly Dictionary<Graphic, Material> _originalGraphicMaterials = new Dictionary<Graphic, Material>();
        private readonly Dictionary<TMP_Text, Material> _originalTextMaterials = new Dictionary<TMP_Text, Material>();
        private readonly Dictionary<TMP_Text, Material> _overlayTextMaterials = new Dictionary<TMP_Text, Material>();

        public SpatialUIVisibilityClass VisibilityClass => visibilityClass;
        public bool PriorityRendering => priorityRendering;

        private void Awake()
        {
            CacheCanvasState();
            RefreshBindings();
            ApplyMode();
        }

        private void OnEnable()
        {
            CacheCanvasState();
            RefreshBindings();
            ApplyMode();
        }

        private void OnDisable()
        {
            RestoreOriginalMaterials();
            RestoreCanvasState();
        }

        private void OnDestroy()
        {
            DestroyOverlayMaterials();
        }

        public void Configure(SpatialUIVisibilityClass newVisibilityClass, bool usePriorityRendering)
        {
            visibilityClass = newVisibilityClass;
            priorityRendering = usePriorityRendering;

            CacheCanvasState();
            RefreshBindings();
            ApplyMode();
        }

        public void SetPriorityRendering(bool enabled)
        {
            priorityRendering = enabled;
            CacheCanvasState();
            RefreshBindings();
            ApplyMode();
        }

        public void RefreshBindings()
        {
            RegisterGraphics();
            RegisterTexts();
        }

        private void CacheCanvasState()
        {
            if (_canvas == null)
            {
                _canvas = GetComponent<Canvas>();
            }

            if (_canvas == null || _canvasStateCached)
            {
                return;
            }

            _originalOverrideSorting = _canvas.overrideSorting;
            _originalSortingOrder = _canvas.sortingOrder;
            _canvasStateCached = true;
        }

        private void ApplyMode()
        {
            if (_canvas == null)
            {
                _canvas = GetComponent<Canvas>();
            }

            if (_canvas == null)
            {
                return;
            }

            if (priorityRendering)
            {
                ApplyPriorityCanvasState();
                ApplyPriorityMaterials();
                return;
            }

            RestoreOriginalMaterials();
            RestoreCanvasState();
        }

        private void ApplyPriorityCanvasState()
        {
            _canvas.overrideSorting = true;
            _canvas.sortingOrder = Mathf.Max(prioritySortingOrder, _originalSortingOrder);
        }

        private void RestoreCanvasState()
        {
            if (_canvas == null || !_canvasStateCached)
            {
                return;
            }

            _canvas.overrideSorting = _originalOverrideSorting;
            _canvas.sortingOrder = _originalSortingOrder;
        }

        private void ApplyPriorityMaterials()
        {
            Material overlayGraphicMaterial = GetOrCreateOverlayGraphicMaterial();
            foreach (KeyValuePair<Graphic, Material> pair in _originalGraphicMaterials)
            {
                Graphic graphic = pair.Key;
                if (graphic == null)
                {
                    continue;
                }

                graphic.material = overlayGraphicMaterial;
            }

            foreach (KeyValuePair<TMP_Text, Material> pair in _originalTextMaterials)
            {
                TMP_Text text = pair.Key;
                if (text == null)
                {
                    continue;
                }

                Material overlayMaterial = GetOrCreateOverlayTextMaterial(text, pair.Value);
                if (overlayMaterial == null)
                {
                    continue;
                }

                text.fontSharedMaterial = overlayMaterial;
                text.SetMaterialDirty();
            }
        }

        private void RestoreOriginalMaterials()
        {
            foreach (KeyValuePair<Graphic, Material> pair in _originalGraphicMaterials)
            {
                if (pair.Key == null)
                {
                    continue;
                }

                pair.Key.material = pair.Value;
            }

            foreach (KeyValuePair<TMP_Text, Material> pair in _originalTextMaterials)
            {
                TMP_Text text = pair.Key;
                if (text == null)
                {
                    continue;
                }

                text.fontSharedMaterial = pair.Value;
                text.SetMaterialDirty();
            }
        }

        private void RegisterGraphics()
        {
            Graphic[] graphics = GetComponentsInChildren<Graphic>(includeInactiveChildren);
            HashSet<Graphic> liveGraphics = new HashSet<Graphic>();

            foreach (Graphic graphic in graphics)
            {
                if (graphic == null || graphic is TMP_Text)
                {
                    continue;
                }

                liveGraphics.Add(graphic);
                if (!_originalGraphicMaterials.ContainsKey(graphic))
                {
                    _originalGraphicMaterials.Add(graphic, graphic.material);
                }
            }

            List<Graphic> removedGraphics = new List<Graphic>();
            foreach (Graphic graphic in _originalGraphicMaterials.Keys)
            {
                if (!liveGraphics.Contains(graphic))
                {
                    removedGraphics.Add(graphic);
                }
            }

            foreach (Graphic graphic in removedGraphics)
            {
                _originalGraphicMaterials.Remove(graphic);
            }
        }

        private void RegisterTexts()
        {
            TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(includeInactiveChildren);
            HashSet<TMP_Text> liveTexts = new HashSet<TMP_Text>();

            foreach (TMP_Text text in texts)
            {
                if (text == null)
                {
                    continue;
                }

                liveTexts.Add(text);
                if (!_originalTextMaterials.ContainsKey(text))
                {
                    _originalTextMaterials.Add(text, text.fontSharedMaterial);
                }
            }

            List<TMP_Text> removedTexts = new List<TMP_Text>();
            foreach (TMP_Text text in _originalTextMaterials.Keys)
            {
                if (!liveTexts.Contains(text))
                {
                    removedTexts.Add(text);
                }
            }

            foreach (TMP_Text text in removedTexts)
            {
                _originalTextMaterials.Remove(text);
                if (_overlayTextMaterials.TryGetValue(text, out Material overlayMaterial))
                {
                    SafeDestroyMaterial(overlayMaterial);
                    _overlayTextMaterials.Remove(text);
                }
            }
        }

        private Material GetOrCreateOverlayGraphicMaterial()
        {
            if (_overlayGraphicMaterial != null)
            {
                return _overlayGraphicMaterial;
            }

            Shader overlayShader = Shader.Find(OverlayUiShaderName);
            if (overlayShader == null)
            {
                return null;
            }

            _overlayGraphicMaterial = new Material(overlayShader)
            {
                name = $"{name}_OverlayGraphicMaterial",
                hideFlags = HideFlags.HideAndDontSave
            };
            return _overlayGraphicMaterial;
        }

        private Material GetOrCreateOverlayTextMaterial(TMP_Text text, Material originalMaterial)
        {
            if (text == null || originalMaterial == null)
            {
                return null;
            }

            if (_overlayTextMaterials.TryGetValue(text, out Material overlayMaterial) && overlayMaterial != null)
            {
                return overlayMaterial;
            }

            Shader overlayShader = ResolveOverlayTextShader(originalMaterial.shader);
            if (overlayShader == null)
            {
                return null;
            }

            overlayMaterial = new Material(originalMaterial)
            {
                shader = overlayShader,
                name = $"{originalMaterial.name}_Overlay",
                hideFlags = HideFlags.HideAndDontSave
            };

            if (_overlayTextMaterials.ContainsKey(text))
            {
                SafeDestroyMaterial(_overlayTextMaterials[text]);
                _overlayTextMaterials[text] = overlayMaterial;
            }
            else
            {
                _overlayTextMaterials.Add(text, overlayMaterial);
            }

            return overlayMaterial;
        }

        private static Shader ResolveOverlayTextShader(Shader sourceShader)
        {
            string shaderName = sourceShader != null ? sourceShader.name : string.Empty;
            if (!string.IsNullOrEmpty(shaderName) && shaderName.Contains("Mobile"))
            {
                return Shader.Find(OverlayTmpMobileShaderName) ?? Shader.Find(OverlayTmpShaderName);
            }

            return Shader.Find(OverlayTmpShaderName) ?? Shader.Find(OverlayTmpMobileShaderName);
        }

        private void DestroyOverlayMaterials()
        {
            SafeDestroyMaterial(_overlayGraphicMaterial);
            _overlayGraphicMaterial = null;

            foreach (Material material in _overlayTextMaterials.Values)
            {
                SafeDestroyMaterial(material);
            }

            _overlayTextMaterials.Clear();
        }

        private static void SafeDestroyMaterial(Material material)
        {
            if (material == null)
            {
                return;
            }

            if (Application.isPlaying)
            {
                Destroy(material);
            }
            else
            {
                DestroyImmediate(material);
            }
        }
    }
}
