using System.Collections;
using DarkPattern.UI;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    [DisallowMultipleComponent]
    public sealed class StartupScenarioTeleport : MonoBehaviour
    {
        private const int DefaultStartupDelayFrames = 2;
        private const int DefaultMaxRetryFrames = 30;

        [Header("Startup Teleport")]
        [SerializeField] private ScenarioBehaviour targetScenario;
        [SerializeField, Min(0)] private int startupDelayFrames = DefaultStartupDelayFrames;
        [SerializeField, Min(0)] private int maxRetryFrames = DefaultMaxRetryFrames;

        private IEnumerator Start()
        {
            if (targetScenario == null)
            {
                Debug.LogWarning("StartupScenarioTeleport: Target scenario is not assigned.", this);
                yield break;
            }

            for (int i = 0; i < startupDelayFrames; i++)
            {
                yield return null;
            }

            ScenarioContext context = BuildContext();
            for (int attempt = 0; attempt <= maxRetryFrames; attempt++)
            {
                if (ScenarioTeleportUtility.TryTeleportToScenario(targetScenario, context, out string failureReason))
                {
                    yield break;
                }

                if (attempt == maxRetryFrames)
                {
                    Debug.LogWarning($"StartupScenarioTeleport: {failureReason}", this);
                    yield break;
                }

                yield return null;
                context = BuildContext();
            }
        }

        private static ScenarioContext BuildContext()
        {
            NavigationManager navigationManager = NavigationManager.Instance;
            Transform playerTransform = null;
            if (navigationManager != null && navigationManager.PlayerTransform != null)
            {
                playerTransform = navigationManager.PlayerTransform;
            }
            else if (Camera.main != null)
            {
                playerTransform = Camera.main.transform;
            }

            return new ScenarioContext(
                ItemManager.Instance,
                TooltipManager.Instance,
                navigationManager,
                playerTransform);
        }
    }
}
