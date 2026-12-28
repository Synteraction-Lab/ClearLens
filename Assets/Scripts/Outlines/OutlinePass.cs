using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace DarkPattern.Outlines
{
    /// <summary>
    /// Draws the outline of every enabled <see cref="Outlinable"/> after the transparent objects.
    /// The objects are first marked in the stencil buffer, then drawn again shifted in eight directions
    /// wherever the mark is missing, which leaves only the line around them.
    /// </summary>
    internal sealed class OutlinePass : ScriptableRenderPass
    {
        private const string ShaderResource = "SimpleOutline";
        private const int MaskPass = 0;
        private const int LinePass = 1;
        private const int Directions = 8;

        // Line width as a fraction of the view height, so it looks the same at any resolution.
        private const float MinWidth = 0.0015f;
        private const float MaxWidth = 0.004f;

        private static readonly int ColorId = Shader.PropertyToID("_SimpleOutlineColor");
        private static readonly int OffsetId = Shader.PropertyToID("_SimpleOutlineOffset");
        private static readonly List<Outlinable> Active = new List<Outlinable>();
        private static OutlinePass _instance;

        private readonly List<Draw> _draws = new List<Draw>();
        private Material _material;

        private struct Draw
        {
            public Renderer Renderer;
            public int SubmeshCount;
            public Color Color;
            public float Width;
        }

        private class PassData
        {
            public List<Draw> Draws;
            public Material Material;
            public float HeightOverWidth;
        }

        private OutlinePass()
        {
            renderPassEvent = RenderPassEvent.AfterRenderingTransparents;
        }

        internal static void Register(Outlinable outlinable)
        {
            if (Active.Contains(outlinable)) return;
            if (Active.Count == 0) RenderPipelineManager.beginCameraRendering += Enqueue;
            Active.Add(outlinable);
        }

        internal static void Unregister(Outlinable outlinable)
        {
            if (Active.Remove(outlinable) && Active.Count == 0)
            {
                RenderPipelineManager.beginCameraRendering -= Enqueue;
            }
        }

        private static void Enqueue(ScriptableRenderContext context, Camera camera)
        {
            if (camera.cameraType != CameraType.Game && camera.cameraType != CameraType.SceneView) return;

            _instance ??= new OutlinePass();
            if (!_instance.Prepare()) return;

            var renderer = camera.TryGetComponent<UniversalAdditionalCameraData>(out var cameraData)
                ? cameraData.scriptableRenderer
                : UniversalRenderPipeline.asset.scriptableRenderer;
            renderer.EnqueuePass(_instance);
        }

        private bool Prepare()
        {
            _draws.Clear();
            foreach (var outlinable in Active)
            {
                var properties = outlinable.OutlineParameters;
                if (!properties.Enabled) continue;

                foreach (var target in outlinable.OutlineTargets)
                {
                    var renderer = target.Renderer;
                    if (!renderer || !renderer.enabled || !renderer.gameObject.activeInHierarchy) continue;

                    _draws.Add(new Draw
                    {
                        Renderer = renderer,
                        SubmeshCount = renderer.sharedMaterials.Length,
                        Color = properties.Color,
                        Width = Mathf.Lerp(MinWidth, MaxWidth, properties.DilateShift)
                    });
                }
            }

            if (_draws.Count == 0) return false;
            if (!_material) _material = CoreUtils.CreateEngineMaterial(Resources.Load<Shader>(ShaderResource));
            return _material;
        }

        public override void RecordRenderGraph(RenderGraph renderGraph, ContextContainer frameData)
        {
            var resourceData = frameData.Get<UniversalResourceData>();
            var target = frameData.Get<UniversalCameraData>().cameraTargetDescriptor;
            if (!resourceData.activeDepthTexture.IsValid()) return;

            using (var builder = renderGraph.AddRasterRenderPass<PassData>("Simple Outline", out var passData))
            {
                passData.Draws = _draws;
                passData.Material = _material;
                passData.HeightOverWidth = (float)target.height / target.width;

                builder.SetRenderAttachment(resourceData.activeColorTexture, 0);
                builder.SetRenderAttachmentDepth(resourceData.activeDepthTexture, AccessFlags.ReadWrite);
                builder.AllowGlobalStateModification(true); // colour and offset are set between draws
                builder.SetRenderFunc(static (PassData data, RasterGraphContext context) => Execute(data, context.cmd));
            }
        }

        private static void Execute(PassData data, RasterCommandBuffer cmd)
        {
            cmd.SetGlobalVector(OffsetId, Vector4.zero);
            foreach (var draw in data.Draws)
            {
                DrawAllSubmeshes(cmd, draw, data.Material, MaskPass);
            }

            foreach (var draw in data.Draws)
            {
                cmd.SetGlobalColor(ColorId, draw.Color);
                for (int i = 0; i < Directions; i++)
                {
                    float angle = i * 2f * Mathf.PI / Directions;
                    // Clip space is two units high, hence the factor of two.
                    cmd.SetGlobalVector(OffsetId, new Vector4(
                        2f * draw.Width * Mathf.Cos(angle) * data.HeightOverWidth,
                        2f * draw.Width * Mathf.Sin(angle)));
                    DrawAllSubmeshes(cmd, draw, data.Material, LinePass);
                }
            }
        }

        private static void DrawAllSubmeshes(RasterCommandBuffer cmd, Draw draw, Material material, int pass)
        {
            if (!draw.Renderer) return;
            for (int submesh = 0; submesh < draw.SubmeshCount; submesh++)
            {
                cmd.DrawRenderer(draw.Renderer, material, submesh, pass);
            }
        }
    }
}
