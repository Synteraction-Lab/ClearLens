using UnityEngine;
using UnityEngine.Rendering.Universal;

/// <summary>
/// ScriptableRendererFeature that draws a solid overlay (fill) for items
/// in active categories. This is separate from the outline/x-ray feature.
/// </summary>
public class CategoryDimFeature : ScriptableRendererFeature
{
    [System.Serializable]
    public class DimSettings
    {
        public Material overlayFillMaterial;
        public RenderPassEvent renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
    }

    public DimSettings settings = new DimSettings();
    private CategoryOverlayPass _fillPass;

    public override void Create()
    {
        _fillPass = new CategoryOverlayPass(settings.overlayFillMaterial, null)
        {
            renderPassEvent = settings.renderPassEvent
        };
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        // In edit mode the ItemManager may not exist yet; skip to avoid log spam while the editor loads.
        if (!Application.isPlaying) return;

        var mgr = ItemManager.Instance;
        if (!mgr) return;

        var activeIds = mgr.ActiveCategoryIds;
        if (activeIds == null || activeIds.Count == 0) return;
        if (!settings.overlayFillMaterial || _fillPass == null) return;

        _fillPass.Setup(mgr.Categories, activeIds);
        renderer.EnqueuePass(_fillPass);
    }
}
