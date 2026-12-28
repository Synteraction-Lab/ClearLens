using System;
using System.Collections.Generic;
using DarkPattern.Localization;
using UnityEngine;
using DarkPattern.UI;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Attach to any GameObject to expose named states that scenarios can trigger.
    /// Authored in the Inspector; scenario logic or control panel can call ApplyState.
    /// </summary>
    [DisallowMultipleComponent]
    public class ScenarioStateBinding : MonoBehaviour
    {
        public enum BindingTargetType
        {
            Unknown,
            Item,
            Category,
            Transform
        }

        [SerializeField] private string bindingId = "";
        [SerializeField] private List<string> tags = new List<string>();
        [SerializeField] private List<StateConfig> states = new List<StateConfig>();

        public string BindingId => bindingId;
        public IReadOnlyList<string> Tags => tags;
        public IReadOnlyList<StateConfig> States => states;
        public BindingTargetType TargetType { get; private set; } = BindingTargetType.Unknown;

        private Item _item;

        private void Awake()
        {
            _item = GetComponent<Item>();
        }

        private void OnEnable()
        {
            if (_item == null) _item = GetComponent<Item>();
            EnsureId();
            CacheTargetType();
            ScenarioBindingRegistry.Register(this);
        }

        private void OnDisable()
        {
            ScenarioBindingRegistry.Unregister(this);
        }

        private void OnValidate()
        {
            EnsureId();
            CacheTargetType();
        }

        public bool ApplyState(string stateName)
        {
            var config = states.Find(s => string.Equals(s.stateName, stateName, StringComparison.OrdinalIgnoreCase));
            if (config == null)
            {
                Debug.LogWarning($"ScenarioStateBinding '{name}' missing state '{stateName}'");
                return false;
            }

            ApplyVisual(config);
            ApplyTooltip(config);
            ApplyNavigation(config);
            return true;
        }

        private void ApplyVisual(StateConfig config)
        {
            if (!_item || ItemManager.Instance == null) return;
            ItemManager.Instance.SetItemOverride(_item, config.visualState);
        }

        private void ApplyTooltip(StateConfig config)
        {
            if (!config.showTooltip) return;
            if (TooltipManager.Instance == null) return;

            string fallbackTitle = string.IsNullOrEmpty(config.tooltipTitle)
                ? _item ? _item.GetTooltipDisplayName(preferCustomTitle: false) : name
                : config.tooltipTitle;
            string title = LocalizeBindingText(config, "tooltipTitle", fallbackTitle);
            string description = LocalizeBindingText(config, "tooltipDescription", config.tooltipDescription);
            TooltipManager.Instance.ShowTooltip(title, description, transform.position);
        }

        private string LocalizeBindingText(StateConfig config, string fieldName, string fallback)
        {
            string bindingToken = !string.IsNullOrWhiteSpace(BindingId) ? BindingId : name;
            string stateToken = config != null && !string.IsNullOrWhiteSpace(config.stateName) ? config.stateName : "default";
            string key = $"binding.{DarkPatternLocalizationService.NormalizeKeyToken(bindingToken)}.{DarkPatternLocalizationService.NormalizeKeyToken(stateToken)}.{DarkPatternLocalizationService.NormalizeKeyToken(fieldName)}";
            return DarkPatternLocalizationService.GetString(
                DarkPatternLocalizationService.ScenariosTableName,
                key,
                fallback);
        }

        private void ApplyNavigation(StateConfig config)
        {
            if (!config.navigateToThis) return;
            if (NavigationManager.Instance == null) return;

            NavigationManager.Instance.ShowPathToTransform(transform);
        }

        private void EnsureId()
        {
            if (string.IsNullOrEmpty(bindingId))
            {
                bindingId = Guid.NewGuid().ToString("N");
            }
        }

        private void CacheTargetType()
        {
            if (_item == null) _item = GetComponent<Item>();
            if (_item) TargetType = BindingTargetType.Item;
            else if (GetComponent<ItemCategory>()) TargetType = BindingTargetType.Category;
            else TargetType = BindingTargetType.Transform;
        }

        [Serializable]
        public class StateConfig
        {
            public string stateName = "default";
            public ItemManager.ItemVisualState visualState = ItemManager.ItemVisualState.None;

            [Header("Tooltip (optional)")]
            public bool showTooltip = false;
            public string tooltipTitle = "";
            [TextArea(2, 4)] public string tooltipDescription = "";

            [Header("Navigation (optional)")]
            public bool navigateToThis = false;
        }
    }
}
