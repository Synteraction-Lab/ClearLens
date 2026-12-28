// Built-in replacement for the parts of Easy Performant Outline (EPO) that this project uses.
// It is used only when EPO is not installed; see OutlinedBehaviour for how the choice is made.
using System.Collections.Generic;
using UnityEngine;

namespace DarkPattern.Outlines
{
    public enum RenderStyle
    {
        Single
    }

    public enum RenderersAddingMode
    {
        All
    }

    public sealed class OutlineTarget
    {
        public Renderer Renderer { get; }

        public OutlineTarget(Renderer renderer)
        {
            Renderer = renderer;
        }
    }

    public sealed class OutlineProperties
    {
        public bool Enabled { get; set; } = true;
        public Color Color { get; set; } = Color.white;

        /// <summary>Line width, from 0 (thinnest) to 1 (thickest).</summary>
        public float DilateShift { get; set; } = 1f;

        /// <summary>Stored so scenarios can set and restore it. The built-in outline is always a solid line.</summary>
        public float BlurShift { get; set; } = 1f;
    }

    /// <summary>
    /// Draws a solid outline around its renderers while enabled, on top of anything in front of them.
    /// </summary>
    [DisallowMultipleComponent]
    public class Outlinable : MonoBehaviour
    {
        private readonly List<OutlineTarget> _targets = new List<OutlineTarget>();

        public RenderStyle RenderStyle { get; set; } = RenderStyle.Single;
        public OutlineProperties OutlineParameters { get; } = new OutlineProperties();
        public IReadOnlyList<OutlineTarget> OutlineTargets => _targets;

        public void AddRenderer(Renderer rendererToAdd)
        {
            if (!rendererToAdd || _targets.Exists(t => t.Renderer == rendererToAdd)) return;
            _targets.Add(new OutlineTarget(rendererToAdd));
        }

        public void AddAllChildRenderersToRenderingList(RenderersAddingMode mode = RenderersAddingMode.All)
        {
            _targets.Clear();
            foreach (var childRenderer in GetComponentsInChildren<Renderer>(true))
            {
                AddRenderer(childRenderer);
            }
        }

        private void OnEnable() => OutlinePass.Register(this);
        private void OnDisable() => OutlinePass.Unregister(this);
    }
}
