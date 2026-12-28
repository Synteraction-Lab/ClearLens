using System.Collections;
using DarkPattern.UI;
using UnityEngine;
using UnityEngine.AI;

namespace DarkPattern.Scenarios
{
    public enum ScenarioPlaybackMode
    {
        Concurrent,
        MutuallyExclusive
    }

    /// <summary>
    /// Base class for scene-based scenarios. Attach to a GameObject and call Run with a ScenarioContext.
    /// </summary>
    public abstract class ScenarioBehaviour : MonoBehaviour
    {
        [Header("Playback")]
        [Tooltip("Concurrent scenarios can run alongside others. Mutually Exclusive scenarios deactivate other active mutually exclusive scenarios when started from the control panel.")]
        [SerializeField] private ScenarioPlaybackMode playbackMode = ScenarioPlaybackMode.Concurrent;
        [Tooltip("Automatically run this scenario once when play mode starts. Only applies to Concurrent scenarios.")]
        [SerializeField] private bool runOnPlayStart = false;

        [Header("Teleport")]
        [Tooltip("Optional override anchor for editor-triggered teleport. Defaults to this scenario's transform.")]
        [SerializeField] private Transform teleportOverrideSpot;

        public ScenarioPlaybackMode PlaybackMode => playbackMode;
        public Transform TeleportAnchor => teleportOverrideSpot ? teleportOverrideSpot : transform;
        public virtual bool IsInactive => false;

        public abstract void Run(ScenarioContext context, bool previewOnly);

        public virtual void Deactivate(ScenarioContext context)
        {
        }

        protected string LocalizeScenarioText(string fieldName, string fallback, params object[] arguments)
        {
            return DarkPattern.Localization.DarkPatternLocalizationService.GetScenarioString(this, fieldName, fallback, arguments);
        }

        protected virtual void PrepareForPlayStartRun()
        {
        }

        private IEnumerator Start()
        {
            if (!Application.isPlaying || !runOnPlayStart || playbackMode != ScenarioPlaybackMode.Concurrent)
            {
                yield break;
            }

            yield return null;

            PrepareForPlayStartRun();
            Run(BuildRuntimeContext(), previewOnly: false);
        }

        private static ScenarioContext BuildRuntimeContext()
        {
            NavigationManager navigationManager = NavigationManager.Instance;
            return new ScenarioContext(
                ItemManager.Instance,
                TooltipManager.Instance,
                navigationManager,
                ResolveRuntimePlayerTransform(navigationManager));
        }

        private static Transform ResolveRuntimePlayerTransform(NavigationManager navigationManager)
        {
            if (navigationManager != null && navigationManager.PlayerTransform != null)
            {
                return navigationManager.PlayerTransform;
            }

            return Camera.main != null ? Camera.main.transform : null;
        }
    }

    public static class ScenarioTeleportUtility
    {
        private const float NavMeshSampleRadius = 2f;
        private const float GroundRaycastStartHeight = 5f;
        private const float GroundRaycastDistance = 25f;

        public static bool TryTeleportToScenario(ScenarioBehaviour scenario, ScenarioContext context, out string failureReason)
        {
            if (!scenario)
            {
                failureReason = "Scenario is missing.";
                return false;
            }

            Transform anchor = scenario.TeleportAnchor;
            if (!anchor)
            {
                failureReason = $"Scenario '{scenario.name}' has no teleport anchor.";
                return false;
            }

            if (!TryResolvePlayerHead(context, out Transform playerHead))
            {
                failureReason = $"Scenario '{scenario.name}' could not resolve the player head transform.";
                return false;
            }

            Transform rigRoot = ResolveRigRoot(playerHead);
            if (!rigRoot)
            {
                failureReason = $"Scenario '{scenario.name}' could not resolve a movable rig root.";
                return false;
            }

            if (!TryResolveStandingPoint(anchor.position, out Vector3 standingPoint))
            {
                failureReason = $"Scenario '{scenario.name}' could not project '{anchor.name}' to a valid ground position.";
                return false;
            }

            Quaternion targetRotation = ResolveTargetRotation(anchor, rigRoot);
            Vector3 localOffset = rigRoot.InverseTransformPoint(playerHead.position);
            Vector3 planarLocalOffset = new Vector3(localOffset.x, 0f, localOffset.z);
            Vector3 rotatedPlanarOffset = targetRotation * planarLocalOffset;

            Vector3 targetRigPosition = standingPoint - rotatedPlanarOffset;
            targetRigPosition.y = standingPoint.y;

            rigRoot.SetPositionAndRotation(targetRigPosition, targetRotation);
            failureReason = string.Empty;
            return true;
        }

        private static bool TryResolvePlayerHead(ScenarioContext context, out Transform playerHead)
        {
            playerHead = context?.PlayerTransform;
            if (playerHead != null)
            {
                return true;
            }

            playerHead = context?.NavigationManager?.PlayerTransform;
            if (playerHead != null)
            {
                return true;
            }

            playerHead = Camera.main != null ? Camera.main.transform : null;
            return playerHead != null;
        }

        private static Transform ResolveRigRoot(Transform playerHead)
        {
            Transform trackingSpace = FindAncestor(playerHead, "TrackingSpace");
            if (trackingSpace != null && trackingSpace.parent != null)
            {
                return trackingSpace.parent;
            }

            Transform current = playerHead;
            while (current != null && current.parent != null)
            {
                current = current.parent;
            }

            return current;
        }

        private static Transform FindAncestor(Transform start, string name)
        {
            for (Transform current = start; current != null; current = current.parent)
            {
                if (current.name == name)
                {
                    return current;
                }
            }

            return null;
        }

        private static bool TryResolveStandingPoint(Vector3 anchorPosition, out Vector3 standingPoint)
        {
            if (NavMesh.SamplePosition(anchorPosition, out NavMeshHit navHit, NavMeshSampleRadius, NavMesh.AllAreas))
            {
                standingPoint = navHit.position;
                return true;
            }

            Vector3 rayOrigin = anchorPosition + Vector3.up * GroundRaycastStartHeight;
            RaycastHit[] hits = Physics.RaycastAll(
                rayOrigin,
                Vector3.down,
                GroundRaycastDistance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            bool foundGround = false;
            RaycastHit selectedHit = default;
            foreach (RaycastHit hit in hits)
            {
                if (Vector3.Dot(hit.normal, Vector3.up) < 0.5f)
                {
                    continue;
                }

                if (!foundGround || hit.point.y < selectedHit.point.y)
                {
                    selectedHit = hit;
                    foundGround = true;
                }
            }

            if (foundGround)
            {
                standingPoint = selectedHit.point;
                return true;
            }

            standingPoint = default;
            return false;
        }

        private static Quaternion ResolveTargetRotation(Transform anchor, Transform rigRoot)
        {
            Vector3 targetForward = Vector3.ProjectOnPlane(anchor.forward, Vector3.up);
            if (targetForward.sqrMagnitude > 0.0001f)
            {
                return Quaternion.LookRotation(targetForward.normalized, Vector3.up);
            }

            Vector3 currentForward = Vector3.ProjectOnPlane(rigRoot.forward, Vector3.up);
            if (currentForward.sqrMagnitude > 0.0001f)
            {
                return Quaternion.LookRotation(currentForward.normalized, Vector3.up);
            }

            return Quaternion.identity;
        }
    }
}
