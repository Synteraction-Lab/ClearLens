using System;
using System.Collections.Generic;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Declarative sequence of timed steps for scenarios.
    /// </summary>
    public class ScenarioSequence
    {
        public class Step
        {
            public float delaySeconds;
            public Action<ScenarioContext> action;
        }

        private readonly List<Step> _steps = new List<Step>();
        public IReadOnlyList<Step> Steps => _steps;

        public ScenarioSequence Then(float delaySeconds, Action<ScenarioContext> action)
        {
            _steps.Add(new Step { delaySeconds = Mathf.Max(0f, delaySeconds), action = action });
            return this;
        }
    }
}
