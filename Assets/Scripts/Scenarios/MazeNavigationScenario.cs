using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Simple maze navigation scenario: choose an item or category target and either hide or show a path to it.
    /// Only two states are supported: Hidden (no path) and Navigating (path visible).
    /// </summary>
    public class MazeNavigationScenario : StatefulScenarioBehaviour<MazeNavigationScenario.NavigationState>
    {
        private enum TargetSelection
        {
            Item,
            Category,
            OverrideDestination
        }

        public enum NavigationState
        {
            Hidden,
            Navigating,
            DestinationReached,  // Player reached destination
            Completed            // Navigation fully completed
        }

        [Header("Target Selection")]
        [SerializeField] private TargetSelection target = TargetSelection.Item;
        [Tooltip("Substring match against item names when selecting an item target.")]
        [SerializeField] private string itemNameContains = "";
        [Tooltip("Category ID to pull an item from when targeting a category.")]
        [SerializeField] private int categoryId = 0;

        [Header("Override Destination")]
        [Tooltip("Direct scene object to navigate to when target is set to OverrideDestination.")]
        [SerializeField] private GameObject overrideDestination;

        [Header("Navigation Path")]
        [Tooltip("Vertical offset in meters applied to the rendered navigation line above the NavMesh ground.")]
        [SerializeField, Min(0f)] private float pathHeightOffset = 0.05f;
        [Tooltip("Start the rendered navigation line from a fixed point in front of the player when navigation is triggered.")]
        [SerializeField] private bool pathStartsInFrontOfPlayer = true;
        [Tooltip("Forward distance in meters used for the fixed first path point in front of the player.")]
        [SerializeField, Min(0f)] private float pathFrontStartDistance = 1.0f;
        [Tooltip("Angle from the player's facing direction that counts as a behind-player destination and enables turn-cue points.")]
        [SerializeField, Range(0f, 180f)] private float pathBehindTurnThresholdDegrees = 100f;
        [Tooltip("Radius in meters used for the fixed left/right turn cue before the line joins the NavMesh route.")]
        [SerializeField, Min(0f)] private float pathTurnCueDistance = 1.0f;

        [Header("Path Guide Popup")]
        [Tooltip("Show a viewer-anchored popup explaining the blue navigation path when navigation starts.")]
        [SerializeField] private bool showPathGuidePopup = true;
        [SerializeField] private string pathGuidePopupTitle = "Path Guide";
        [SerializeField, TextArea(2, 4)] private string pathGuidePopupContent = "A blue path guides you to the cheapest item.";
        [Tooltip("Viewer-relative popup offset while the guide is still following the player.")]
        [SerializeField] private Vector3 pathGuideViewerOffset = new Vector3(0.10f, -0.05f, 0.58f);
        [Tooltip("Keep the popup upright while it is positioned relative to the viewer.")]
        [SerializeField] private bool keepPathGuidePopupUpright = true;
        [Tooltip("Time in seconds before the popup auto-hides after navigation starts. 0 keeps it visible until the scenario hides it.")]
        [SerializeField, Min(0f)] private float pathGuideVisibleSeconds = 7f;

        [Header("Player (optional)")]
        [Tooltip("Override player transform; otherwise NavigationManager tries to auto-detect.")]
        [SerializeField] private Transform playerTransform;

        private bool isSubscribedToEvents = false;
        private Coroutine pathGuideHideCoroutine;
        private ScenarioContext activeContext;
        private bool pathGuidePopupVisible;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            activeContext = context;

            if (context == null || context.NavigationManager == null)
            {
                Debug.LogWarning("MazeNavigationScenario: missing ScenarioContext or NavigationManager.");
                return;
            }

            if (playerTransform) context.SetPlayerTransform(playerTransform);

            // Subscribe to destination reached events (once)
            if (!isSubscribedToEvents && !previewOnly)
            {
                context.NavigationManager.OnDestinationReached += HandleDestinationReached;
                isSubscribedToEvents = true;
            }

            if (state == NavigationState.Hidden)
            {
                context.NavigationManager.HidePath();
                HidePathGuidePopup(context);
                return;
            }

            // Handle completion states
            if (state == NavigationState.DestinationReached || state == NavigationState.Completed)
            {
                Debug.Log($"MazeNavigationScenario: Already in {state} state");
                return;
            }

            var destination = ResolveTarget(context);

            if (!destination)
            {
                Debug.LogWarning("MazeNavigationScenario: No valid destination found for navigation.");
                context.NavigationManager.HidePath();
                HidePathGuidePopup(context);
                return;
            }

            context.NavigationManager.SetPathHeightOffset(pathHeightOffset);
            context.NavigationManager.SetPathStartGuidance(
                pathStartsInFrontOfPlayer,
                pathFrontStartDistance,
                pathBehindTurnThresholdDegrees,
                pathTurnCueDistance);
            context.NavigationManager.ShowPathToGameObject(destination);
            ShowPathGuidePopup(context);

            if (previewOnly)
            {
                Debug.Log($"MazeNavigationScenario (preview): showing path to {destination.name}.");
            }
        }

        private GameObject ResolveTarget(ScenarioContext context)
        {
            if (overrideDestination != null)
            {
                return overrideDestination;
            }

            switch (target)
            {
                case TargetSelection.Category:
                    return PickFromCategory(context)?.gameObject;
                case TargetSelection.OverrideDestination:
                    return overrideDestination;
                case TargetSelection.Item:
                default:
                    return PickByName(context)?.gameObject;
            }
        }

        private Item PickByName(ScenarioContext context)
        {
            var all = context.Utils.GetAllItems();
            if (!string.IsNullOrEmpty(itemNameContains))
            {
                var match = all.FirstOrDefault(i => i && i.name.IndexOf(itemNameContains, StringComparison.OrdinalIgnoreCase) >= 0);
                if (match) return match;
            }

            return null;
        }

        private Item PickFromCategory(ScenarioContext context)
        {
            var items = context.Utils.ItemsInCategory(categoryId);
            if (items != null && items.Count > 0)
            {
                return context.Utils.RandomItem(items);
            }

            return null;
        }

        private void HandleDestinationReached(Vector3 destination)
        {
            Debug.Log($"MazeNavigationScenario: Destination reached at {destination}");

            // Transition to DestinationReached state
            state = NavigationState.DestinationReached;

            // Optional: trigger additional actions here
            // - Show completion UI
            // - Play sound effect
            // - Award points/achievements

            // After a delay, transition to Completed
            StartCoroutine(TransitionToCompleted());
        }

        private System.Collections.IEnumerator TransitionToCompleted()
        {
            yield return ScenarioPlaybackClock.WaitForSeconds(2f); // Grace period

            if (state == NavigationState.DestinationReached)
            {
                state = NavigationState.Completed;
                Debug.Log("MazeNavigationScenario: Navigation completed");
            }
        }

        private void ShowPathGuidePopup(ScenarioContext context)
        {
            if (!showPathGuidePopup || context?.TooltipManager == null)
            {
                return;
            }

            Transform viewerAnchor = ResolvePathGuideViewerAnchor(context);
            if (!viewerAnchor)
            {
                Debug.LogWarning("MazeNavigationScenario: Cannot show path guide popup because no viewer anchor was found.");
                return;
            }

            string title = LocalizeScenarioText(nameof(pathGuidePopupTitle), pathGuidePopupTitle);
            string content = LocalizeScenarioText(nameof(pathGuidePopupContent), pathGuidePopupContent);
            context.TooltipManager.ShowViewerAnchoredTooltip(title, content, viewerAnchor, pathGuideViewerOffset, keepPathGuidePopupUpright);

            pathGuidePopupVisible = true;
            RestartPathGuideHideCoroutine(context);
        }

        private Transform ResolvePathGuideViewerAnchor(ScenarioContext context)
        {
            if (playerTransform) return playerTransform;
            if (context?.PlayerTransform) return context.PlayerTransform;
            if (context?.NavigationManager != null && context.NavigationManager.PlayerTransform) return context.NavigationManager.PlayerTransform;
            return Camera.main ? Camera.main.transform : null;
        }

        private void HidePathGuidePopup(ScenarioContext context)
        {
            if (!pathGuidePopupVisible)
            {
                StopPathGuideHideCoroutine();
                return;
            }

            HidePathGuidePopupImmediately(context);
        }

        private void RestartPathGuideHideCoroutine(ScenarioContext context)
        {
            StopPathGuideHideCoroutine();

            if (!Application.isPlaying || pathGuideVisibleSeconds <= 0f)
            {
                return;
            }

            pathGuideHideCoroutine = StartCoroutine(HidePathGuideAfterVisibleTime(context, pathGuideVisibleSeconds));
        }

        private System.Collections.IEnumerator HidePathGuideAfterVisibleTime(ScenarioContext context, float seconds)
        {
            yield return ScenarioPlaybackClock.WaitForSecondsRealtime(seconds);

            pathGuideHideCoroutine = null;

            if (pathGuidePopupVisible)
            {
                HidePathGuidePopupImmediately(context);
            }
        }

        private void HidePathGuidePopupImmediately(ScenarioContext context)
        {
            StopPathGuideHideCoroutine();
            pathGuidePopupVisible = false;
            context?.TooltipManager?.HideTooltip();
        }

        private void StopPathGuideHideCoroutine()
        {
            if (pathGuideHideCoroutine != null)
            {
                StopCoroutine(pathGuideHideCoroutine);
                pathGuideHideCoroutine = null;
            }
        }

        private void OnDestroy()
        {
            HidePathGuidePopup(activeContext);

            // Unsubscribe from events to prevent memory leaks
            if (isSubscribedToEvents)
            {
                if (NavigationManager.Instance != null)
                {
                    NavigationManager.Instance.OnDestinationReached -= HandleDestinationReached;
                }
                isSubscribedToEvents = false;
            }
        }
    }
}
