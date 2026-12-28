using System.Collections.Generic;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Optional interface for scenarios that expose named states controllable by tools like the control panel.
    /// </summary>
    public interface IScenarioStateful
    {
        string CurrentState { get; }
        IReadOnlyList<string> AvailableStates { get; }
        void SetState(string stateName);
    }

    /// <summary>
    /// Optional interface for scenarios that want to hide runtime-valid states from the editor control panel.
    /// Hidden states remain usable through scripts and SetState.
    /// </summary>
    public interface IScenarioControlPanelStateFilter
    {
        IReadOnlyList<string> HiddenControlPanelStates { get; }
    }
}
