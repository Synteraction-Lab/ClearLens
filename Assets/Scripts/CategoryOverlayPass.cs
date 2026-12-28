using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

class CategoryOverlayPass : ScriptableRenderPass
{
    private readonly Material _fillMaterial;
    private readonly Material _outlineMaterial;
    private readonly List<Renderer> _renderers = new List<Renderer>();

    public CategoryOverlayPass(Material fillMaterial, Material outlineMaterial)
    {
        _fillMaterial   = fillMaterial;
        _outlineMaterial = outlineMaterial;
    }

    // Called by the feature each frame before RecordRenderGraph
    public void Setup(
        Dictionary<int, List<Item>> categories,
        IReadOnlyCollection<int> activeCategoryIds)
    {
        _renderers.Clear();
        if (categories == null || activeCategoryIds == null) return;

        foreach (var id in activeCategoryIds)
        {
            if (!categories.TryGetValue(id, out var items) || items == null)
                continue;

            foreach (var item in items)
            {
                if (!item) continue;
                var r = item.Renderer ? item.Renderer : item.GetComponent<Renderer>();
                if (!r) continue;

                _renderers.Add(r);
            }
        }
    }

    // ---------- RenderGraph plumbing ----------

    // Data we pass into the render graph
    private class PassData
    {
        public List<Renderer> renderers;
        public Material fillMaterial;
        public Material outlineMaterial;
    }

    // This runs inside the render graph, instead of Execute()
    private static void ExecutePass(PassData data, RasterGraphContext ctx)
    {
        if (data.renderers == null) return;
        if (data.fillMaterial == null && data.outlineMaterial == null) return;

        foreach (var r in data.renderers)
        {
            if (!r) continue;

            if (data.fillMaterial)
                ctx.cmd.DrawRenderer(r, data.fillMaterial);

            if (data.outlineMaterial)
                ctx.cmd.DrawRenderer(r, data.outlineMaterial);
        }
    }

    // New entry point for URP RenderGraph pipeline
    public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
    {
        // If nothing to draw, skip
        if (_renderers == null || _renderers.Count == 0) return;
        if (_fillMaterial == null && _outlineMaterial == null) return;

        const string passName = "CategoryOverlay";

        using (var builder = renderGraph.AddRasterRenderPass<PassData>(passName, out var passData))
        {
            // Provide camera textures so we draw into the right target
            var resourceData = frameData.Get<UniversalResourceData>();
            builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
            builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.Write);

            // Copy our current frame data into passData
            passData.renderers      = _renderers;        // list of renderers to draw
            passData.fillMaterial   = _fillMaterial;
            passData.outlineMaterial = _outlineMaterial;

            // Set the function that actually records draw calls
            builder.SetRenderFunc((PassData data, RasterGraphContext ctx) =>
                ExecutePass(data, ctx));
        }
    }
}
