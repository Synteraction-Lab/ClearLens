using UnityEngine;

[DisallowMultipleComponent]
public class VisualEffectState : MonoBehaviour
{
    private Renderer _renderer;
    private MaterialPropertyBlock _block;

    private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");
    private static readonly int ColorID     = Shader.PropertyToID("_Color");

    private int _colorPropertyID = -1;
    private Color _originalColor;
    private bool _initialized;

    // Debug: Log only the first item to avoid flooding
    private static bool _hasLoggedSample = false;
    public static void ResetSampleLog() => _hasLoggedSample = false;

    [Range(0f, 1f)] public float dim;
    [Range(0f, 1f)] public float highlight;
    public Color highlightColor = Color.cyan;

    void Awake()
    {
        _renderer = GetComponent<Renderer>();
        if (!_renderer)
        {
            Debug.LogWarning($"VisualEffectState on '{gameObject.name}': No Renderer found, disabling");
            enabled = false;
            return;
        }

        _block = new MaterialPropertyBlock();
        var mat = _renderer.sharedMaterial;
        if (!mat)
        {
            Debug.LogWarning($"VisualEffectState on '{gameObject.name}': No material found, disabling");
            enabled = false;
            return;
        }

        if (mat.HasProperty(BaseColorID)) _colorPropertyID = BaseColorID;
        else if (mat.HasProperty(ColorID)) _colorPropertyID = ColorID;

        if (_colorPropertyID == -1)
        {
            Debug.LogWarning($"VisualEffectState on '{gameObject.name}': Material '{mat.name}' has no _BaseColor or _Color property, disabling");
            enabled = false;
            return;
        }

        _originalColor = mat.GetColor(_colorPropertyID);
        _initialized = true;

        Apply();
    }

    public void SetState(float dimAmount, float highlightAmount)
    {
        dim       = Mathf.Clamp01(dimAmount);
        highlight = Mathf.Clamp01(highlightAmount);

        // Reset sample logging for each new batch of operations
        if (!_hasLoggedSample) ResetSampleLog();

        Apply();
    }

    private void Apply()
    {
        if (!_initialized) return;

        _renderer.GetPropertyBlock(_block);

        Color color = _originalColor;
        Color beforeColor = color;

        // Dim toward dark
        if (dim > 0f)
            color = Color.Lerp(color, Color.black, dim);

        // Slight tint for highlight
        if (highlight > 0f)
            color = Color.Lerp(color, highlightColor, highlight * 0.6f);

        _block.SetColor(_colorPropertyID, color);
        _renderer.SetPropertyBlock(_block);

        // Log only the first item as a sample to avoid flooding
        if (!_hasLoggedSample)
        {
            _hasLoggedSample = true;
            string propName = _colorPropertyID == BaseColorID ? "_BaseColor" : "_Color";
            Debug.Log($"[SAMPLE] VisualEffectState on '{gameObject.name}': dim={dim:F2}, highlight={highlight:F2}, " +
                      $"color {beforeColor} → {color} (using {propName})");
        }
    }
}