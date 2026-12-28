using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Base class for scenarios that expose named states (IScenarioStateful).
    /// Handles common state management boilerplate: enum parsing, state name lookup, etc.
    /// </summary>
    /// <typeparam name="TState">The enum type defining available states for this scenario.</typeparam>
    public abstract class StatefulScenarioBehaviour<TState> : ScenarioBehaviour, IScenarioStateful, IScenarioControlPanelStateFilter
        where TState : struct, Enum
    {
        private static readonly string[] StateNames = Enum.GetNames(typeof(TState));

        [Header("State")]
        [SerializeField] protected TState state;
        [Tooltip("Override the inferred inactive state used when this scenario is deactivated by a mutually exclusive switch.")]
        [SerializeField] private bool overrideInactiveState = false;
        [Tooltip("Used only when Override Inactive State is enabled.")]
        [SerializeField] private TState inactiveState = default;
        [Tooltip("Override the current state when this scenario auto-runs on play start.")]
        [SerializeField] private bool overridePlayStartState = false;
        [Tooltip("Used only when Override Play Start State is enabled.")]
        [SerializeField] private TState playStartState = default;
        [Header("Control Panel")]
        [Tooltip("States hidden from the DarkPattern control panel. Scripts can still use SetState with them.")]
        [SerializeField] private List<TState> hiddenControlPanelStates = new List<TState>();

        public string CurrentState => state.ToString();
        public IReadOnlyList<string> AvailableStates => StateNames;
        public IReadOnlyList<string> HiddenControlPanelStates => BuildHiddenControlPanelStateNames();
        public override bool IsInactive => EqualityComparer<TState>.Default.Equals(state, ResolveInactiveState());

        public virtual void SetState(string stateName)
        {
            if (string.IsNullOrEmpty(stateName)) return;
            if (Enum.TryParse<TState>(stateName, true, out var parsed))
            {
                state = parsed;
            }
            else
            {
                Debug.LogWarning($"{GetType().Name}: Unknown state '{stateName}'.");
            }
        }

        public override void Deactivate(ScenarioContext context)
        {
            state = ResolveInactiveState();
            Run(context, previewOnly: false);
        }

        protected override void PrepareForPlayStartRun()
        {
            if (overridePlayStartState)
            {
                state = playStartState;
            }
        }

        private TState ResolveInactiveState()
        {
            if (overrideInactiveState)
            {
                return inactiveState;
            }

            foreach (var candidate in new[] { "Off", "Hidden", "Default", "None", "Disabled" })
            {
                if (Enum.TryParse(candidate, true, out TState parsed))
                {
                    return parsed;
                }
            }

            return inactiveState;
        }

        private IReadOnlyList<string> BuildHiddenControlPanelStateNames()
        {
            if (hiddenControlPanelStates == null || hiddenControlPanelStates.Count == 0)
            {
                return Array.Empty<string>();
            }

            string[] names = new string[hiddenControlPanelStates.Count];
            for (int i = 0; i < hiddenControlPanelStates.Count; i++)
            {
                names[i] = hiddenControlPanelStates[i].ToString();
            }

            return names;
        }
    }
}
