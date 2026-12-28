using System.Collections.Generic;
using System.Linq;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Central registry for ScenarioStateBinding components to simplify lookups and bulk operations.
    /// </summary>
    public static class ScenarioBindingRegistry
    {
        private static readonly List<ScenarioStateBinding> _bindings = new List<ScenarioStateBinding>();
        private static readonly Dictionary<string, ScenarioStateBinding> _byId = new Dictionary<string, ScenarioStateBinding>();

        public static IReadOnlyList<ScenarioStateBinding> All => _bindings;

        public static void Refresh()
        {
            _bindings.Clear();
            _byId.Clear();

            foreach (var binding in Object.FindObjectsByType<ScenarioStateBinding>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                Register(binding);
            }
        }

        public static ScenarioStateBinding Get(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            _byId.TryGetValue(id, out var binding);
            return binding;
        }

        public static bool ApplyState(string id, string stateName)
        {
            var binding = Get(id);
            return binding != null && binding.ApplyState(stateName);
        }

        public static int ApplyStateByTag(string tag, string stateName)
        {
            if (string.IsNullOrEmpty(tag)) return 0;

            int applied = 0;
            foreach (var b in _bindings)
            {
                if (b && b.Tags != null && b.Tags.Any(t => string.Equals(t, tag, System.StringComparison.OrdinalIgnoreCase)))
                {
                    if (b.ApplyState(stateName)) applied++;
                }
            }
            return applied;
        }

        public static void Register(ScenarioStateBinding binding)
        {
            if (!binding) return;
            if (_bindings.Contains(binding)) return;
            _bindings.Add(binding);

            if (!string.IsNullOrEmpty(binding.BindingId))
            {
                if (_byId.TryGetValue(binding.BindingId, out var existing) && existing && existing != binding)
                {
                    Debug.LogWarning($"ScenarioBindingRegistry: Duplicate binding id '{binding.BindingId}' between '{existing.name}' and '{binding.name}'. Using first occurrence.");
                    return;
                }

                _byId[binding.BindingId] = binding;
            }
        }

        public static void Unregister(ScenarioStateBinding binding)
        {
            if (!binding) return;
            _bindings.Remove(binding);
            if (!string.IsNullOrEmpty(binding.BindingId) && _byId.TryGetValue(binding.BindingId, out var existing) && existing == binding)
            {
                _byId.Remove(binding.BindingId);
            }
        }

        public static ScenarioStateBinding GetOrCreateBinding(GameObject target, bool createIfMissing = false)
        {
            if (!target) return null;

            var binding = target.GetComponent<ScenarioStateBinding>();
            if (!binding && createIfMissing)
            {
#if UNITY_EDITOR
                binding = Undo.AddComponent<ScenarioStateBinding>(target);
#else
                binding = target.AddComponent<ScenarioStateBinding>();
#endif
            }

            if (binding)
            {
                Register(binding);
            }

            return binding;
        }
    }
}
