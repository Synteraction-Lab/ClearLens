using DarkPattern.Outlines;
using UnityEngine;

namespace EPOOutline
{
    // Deliberately empty: lets "using EPOOutline" compile when Easy Performant Outline is not installed.
}

namespace DarkPattern
{
    // How the project picks an outline: a using inside a namespace is searched before the ones at the top of
    // the file. With Easy Performant Outline installed, Outlinable is the package's type; without it, the name
    // is not found here and falls through to the built-in one in DarkPattern.Outlines.
    using EPOOutline;

    /// <summary>
    /// Base for components that own an outline.
    /// </summary>
    public abstract class OutlinedBehaviour : MonoBehaviour
    {
        [HideInInspector] public Outlinable Outlinable;

        protected void SetUpOutline(Renderer target, Color color)
        {
            Outlinable = GetComponent<Outlinable>();
            if (Outlinable == null)
            {
                Outlinable = gameObject.AddComponent<Outlinable>();
            }

            Outlinable.RenderStyle = RenderStyle.Single;
            Outlinable.OutlineParameters.Color = color;
            Outlinable.enabled = false;

            if (target != null)
            {
                Outlinable.AddRenderer(target);
            }
        }
    }
}
