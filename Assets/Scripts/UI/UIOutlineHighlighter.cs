using UnityEngine;
using UnityEngine.UI;

namespace DarkPattern.UI
{
    /// <summary>
    /// Utility that applies and restores a colored outline on a UI Graphic so multiple components can share consistent highlighting.
    /// </summary>
    public class UIOutlineHighlighter
    {
        private Outline _outline;
        private Color _defaultColor = Color.white;
        private Vector2 _defaultDistance = Vector2.zero;
        private bool _defaultUseGraphicAlpha = true;
        private bool _defaultEnabled;
        private bool _defaultsCached;

        public bool Apply(Component target, Color borderColor, float thickness)
        {
            var graphic = ResolveGraphic(target);
            if (!graphic) return false;

            if (_outline && _outline.gameObject != graphic.gameObject)
            {
                Restore();
                _defaultsCached = false;
            }

            _outline = graphic.GetComponent<Outline>();
            if (!_outline)
            {
                _outline = graphic.gameObject.AddComponent<Outline>();
            }

            if (!_defaultsCached)
            {
                _defaultColor = _outline.effectColor;
                _defaultDistance = _outline.effectDistance;
                _defaultUseGraphicAlpha = _outline.useGraphicAlpha;
                _defaultEnabled = _outline.enabled;
                _defaultsCached = true;
            }

            float clamped = Mathf.Max(0f, thickness);
            _outline.effectColor = borderColor;
            _outline.effectDistance = new Vector2(clamped, clamped);
            _outline.useGraphicAlpha = false;
            _outline.enabled = true;
            return true;
        }

        public void Restore()
        {
            if (_outline == null) return;

            if (_defaultsCached)
            {
                _outline.effectColor = _defaultColor;
                _outline.effectDistance = _defaultDistance;
                _outline.useGraphicAlpha = _defaultUseGraphicAlpha;
                _outline.enabled = _defaultEnabled;
            }
            else
            {
                _outline.enabled = false;
            }
        }

        private static Graphic ResolveGraphic(Component target)
        {
            if (!target) return null;

            if (target is Graphic graphicTarget) return graphicTarget;

            var graphic = target.GetComponent<Graphic>();
            if (graphic) return graphic;

            return target.GetComponentInChildren<Graphic>(true);
        }
    }
}
