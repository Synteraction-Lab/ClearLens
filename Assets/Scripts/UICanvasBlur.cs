using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(Canvas))]
public class UICanvasBlur : MonoBehaviour
{
    [Header("Blur Settings")]
    [SerializeField, Range(0f, 10f)] private float blurIntensity = 3f;
    [SerializeField] private bool enableBlur = false;
    [SerializeField] private Material blurMaterial;

    [Header("Performance")]
    [SerializeField, Range(0.1f, 1f)] private float renderScale = 0.5f; // Downscale for performance

    private Canvas canvas;
    private RawImage blurImage;
    private RenderTexture blurRenderTexture;
    private Camera blurCamera;
    private GameObject blurOverlayObject;

    private void Awake()
    {
        canvas = GetComponent<Canvas>();
    }

    public void SetBlurEnabled(bool enabled, float intensity = -1f)
    {
        enableBlur = enabled;
        if (intensity >= 0f) blurIntensity = intensity;

        if (enabled)
        {
            SetupBlurSystem();
        }
        else
        {
            CleanupBlurSystem();
        }
    }

    private void SetupBlurSystem()
    {
        if (blurOverlayObject != null) return; // Already setup

        // Create blur overlay GameObject
        blurOverlayObject = new GameObject("BlurOverlay");
        blurOverlayObject.transform.SetParent(canvas.transform, false);
        blurOverlayObject.transform.SetAsFirstSibling(); // Render behind other UI

        // Setup RectTransform (fullscreen)
        var rt = blurOverlayObject.AddComponent<RectTransform>();
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = Vector2.zero;
        rt.offsetMax = Vector2.zero;

        // Add RawImage to display blurred texture
        blurImage = blurOverlayObject.AddComponent<RawImage>();
        blurImage.raycastTarget = false;

        // Create RenderTexture for blur
        int width = Mathf.RoundToInt(Screen.width * renderScale);
        int height = Mathf.RoundToInt(Screen.height * renderScale);
        blurRenderTexture = new RenderTexture(width, height, 0, RenderTextureFormat.ARGB32);
        blurRenderTexture.filterMode = FilterMode.Bilinear;

        // Setup blur material
        if (blurMaterial != null)
        {
            var materialInstance = new Material(blurMaterial);
            materialInstance.SetFloat("_BlurRadius", blurIntensity);
            blurImage.material = materialInstance;
        }

        blurImage.texture = blurRenderTexture;

        // Create camera to capture canvas
        var camObj = new GameObject("BlurCamera");
        camObj.transform.SetParent(transform);
        blurCamera = camObj.AddComponent<Camera>();
        blurCamera.CopyFrom(Camera.main);
        blurCamera.targetTexture = blurRenderTexture;
        blurCamera.cullingMask = 1 << canvas.gameObject.layer; // Only render canvas layer
        blurCamera.clearFlags = CameraClearFlags.SolidColor;
        blurCamera.backgroundColor = Color.clear;
        blurCamera.depth = Camera.main.depth - 1; // Render before main camera
        blurCamera.enabled = true;
    }

    private void CleanupBlurSystem()
    {
        if (blurOverlayObject != null)
        {
            if (Application.isPlaying)
                Destroy(blurOverlayObject);
            else
                DestroyImmediate(blurOverlayObject);
            blurOverlayObject = null;
        }

        if (blurCamera != null)
        {
            if (Application.isPlaying)
                Destroy(blurCamera.gameObject);
            else
                DestroyImmediate(blurCamera.gameObject);
            blurCamera = null;
        }

        if (blurRenderTexture != null)
        {
            blurRenderTexture.Release();
            if (Application.isPlaying)
                Destroy(blurRenderTexture);
            else
                DestroyImmediate(blurRenderTexture);
            blurRenderTexture = null;
        }

        if (blurImage != null && blurImage.material != null)
        {
            if (Application.isPlaying)
                Destroy(blurImage.material);
            else
                DestroyImmediate(blurImage.material);
        }

        blurImage = null;
    }

    private void OnDestroy()
    {
        CleanupBlurSystem();
    }

    public bool IsBlurEnabled => enableBlur;
    public float BlurIntensity
    {
        get => blurIntensity;
        set
        {
            blurIntensity = value;
            if (blurImage != null && blurImage.material != null)
            {
                blurImage.material.SetFloat("_BlurRadius", blurIntensity);
            }
        }
    }
}
