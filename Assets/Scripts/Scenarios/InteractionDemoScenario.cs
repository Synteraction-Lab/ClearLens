using System;
using System.Collections.Generic;
using Oculus.Interaction;
using Oculus.Interaction.Surfaces;
using UnityEngine;

namespace DarkPattern.Scenarios
{
    /// <summary>
    /// Small control-panel-driven tutorial scenario for practicing the project's common pointing interactions.
    /// </summary>
    public class InteractionDemoScenario : StatefulScenarioBehaviour<InteractionDemoScenario.DemoState>
    {
        public enum DemoState
        {
            Off,
            Intro,
            PracticeHover,
            PracticeSelect,
            Summary
        }

        private enum PointerMode
        {
            None,
            Hover,
            Select
        }

        private sealed class PointerHook
        {
            public RayInteractable Interactable;
            public Action<PointerEvent> Handler;
        }

        [Header("Targets")]
        [SerializeField] private Item raycastObject;

        [Header("Apple Intervention")]
        [Tooltip("Optional Apple item that shows the dummy intervention when selected during Select practice.")]
        [SerializeField] private Item appleInterventionTarget;
        [SerializeField] private string appleInterventionTitle = "Fuji Apples";
        [SerializeField, TextArea(2, 4)] private string appleInterventionBody =
            "Harvested from Fuji Farms 3 days ago";

        [Header("Viewer Placement")]
        [SerializeField] private Transform viewerAnchor;
        [SerializeField] private Vector3 viewerOffset = new Vector3(0.22f, -0.08f, 0.72f);
        [SerializeField] private bool keepTooltipUpright = true;

        [Header("Intro")]
        [SerializeField] private string introTitle = "Interaction Demo";
        [SerializeField, TextArea(2, 4)] private string introBody =
            "In this demo, point at the object with your ray, then select it while keeping it in view. These are the main interactions used in the other scenes.";

        [Header("Hover Practice")]
        [SerializeField] private string hoverInstructionTitle = "Practice Hover";
        [SerializeField, TextArea(2, 4)] private string hoverInstructionBody =
            "Point your ray at this object to trigger a hover interaction.";
        [SerializeField] private string hoverSuccessTitle = "Hover Detected";
        [SerializeField, TextArea(2, 4)] private string hoverSuccessBody =
            "This is the same raycast hover / pointing interaction used by the other scenarios.";

        [Header("Select Practice")]
        [SerializeField] private string selectInstructionTitle = "Practice Select";
        [SerializeField, TextArea(2, 4)] private string selectInstructionBody =
            "Point at this object and perform Select while still aiming at it.";
        [SerializeField] private string selectSuccessTitle = "Select Detected";
        [SerializeField, TextArea(2, 4)] private string selectSuccessBody =
            "This is the same select-while-pointing interaction used by the other scenarios.";

        [Header("Summary")]
        [SerializeField] private string summaryTitle = "Demo Complete";
        [SerializeField, TextArea(2, 4)] private string summaryBody =
            "You have practiced the main pointing interactions reused by the other scenarios: hover and select.";

        private readonly List<PointerHook> _pointerHooks = new List<PointerHook>();
        private readonly Dictionary<Item, bool> _originalTooltipDisabled = new Dictionary<Item, bool>();
        private readonly HashSet<Item> _selectionHideSuppressedItems = new HashSet<Item>();
        private readonly HashSet<RayInteractable> _hoveredAppleInterventionInteractables = new HashSet<RayInteractable>();
        private ScenarioContext _activeContext;
        private PointerMode _pointerMode;

        public override void Run(ScenarioContext context, bool previewOnly)
        {
            Cleanup(context);
            _activeContext = context;

            if (context == null)
            {
                Debug.LogWarning("InteractionDemoScenario: missing ScenarioContext.");
                return;
            }

            if (!ValidateConfiguredTargets()) return;

            switch (state)
            {
                case DemoState.Off:
                    return;

                case DemoState.Intro:
                    ShowDemoTooltip(context, introTitle, introBody, nameof(introTitle), nameof(introBody));
                    return;

                case DemoState.PracticeHover:
                    if (previewOnly)
                    {
                        ShowDemoTooltip(context, hoverInstructionTitle, hoverInstructionBody, nameof(hoverInstructionTitle), nameof(hoverInstructionBody));
                        return;
                    }

                    DisableDefaultItemTooltips(includeAppleIntervention: false);
                    AttachPointerMode(PointerMode.Hover);
                    ShowDemoTooltip(context, hoverInstructionTitle, hoverInstructionBody, nameof(hoverInstructionTitle), nameof(hoverInstructionBody));
                    return;

                case DemoState.PracticeSelect:
                    if (previewOnly)
                    {
                        ShowDemoTooltip(context, selectInstructionTitle, selectInstructionBody, nameof(selectInstructionTitle), nameof(selectInstructionBody));
                        return;
                    }

                    DisableDefaultItemTooltips(includeAppleIntervention: true);
                    SuppressItemSelectionHide(appleInterventionTarget);
                    AttachPointerMode(PointerMode.Select);
                    ShowDemoTooltip(context, selectInstructionTitle, selectInstructionBody, nameof(selectInstructionTitle), nameof(selectInstructionBody));
                    return;

                case DemoState.Summary:
                    ShowDemoTooltip(context, summaryTitle, summaryBody, nameof(summaryTitle), nameof(summaryBody));
                    return;
            }
        }

        private bool ValidateConfiguredTargets()
        {
            bool valid = true;

            if (!raycastObject)
            {
                Debug.LogWarning("InteractionDemoScenario: Raycast Object is not assigned.");
                valid = false;
            }

            return valid;
        }

        private void AttachPointerMode(PointerMode mode)
        {
            DetachPointerHandlers();
            _pointerMode = mode;

            AttachPrimaryPointerHandler();

            if (mode == PointerMode.Select)
            {
                AttachAppleInterventionPointerHandler();
            }
        }

        private void AttachPrimaryPointerHandler()
        {
            if (!raycastObject) return;

            RayInteractable interactable = raycastObject.GetComponent<RayInteractable>();
            if (!interactable)
            {
                Debug.LogWarning($"InteractionDemoScenario: Item '{raycastObject.name}' is missing RayInteractable.");
                return;
            }

            Action<PointerEvent> handler = evt => HandlePointerEvent(evt);
            AddPointerHook(interactable, handler);
        }

        private void AttachAppleInterventionPointerHandler()
        {
            if (!appleInterventionTarget) return;

            var interactables = EnsureRayInteractables(appleInterventionTarget);
            if (interactables.Count == 0)
            {
                Debug.LogWarning($"InteractionDemoScenario: Apple intervention item '{appleInterventionTarget.name}' is missing RayInteractable.");
                return;
            }

            foreach (var interactable in interactables)
            {
                Action<PointerEvent> handler = evt => HandleAppleInterventionPointerEvent(evt, interactable);
                AddPointerHook(interactable, handler);
            }
        }

        private List<RayInteractable> EnsureRayInteractables(Item item)
        {
            var interactables = new List<RayInteractable>();
            if (!item) return interactables;

            RayInteractable interactable = item.GetComponent<RayInteractable>();
            if (interactable)
            {
                interactables.Add(interactable);
                return interactables;
            }

            foreach (var collider in item.GetComponentsInChildren<Collider>())
            {
                if (!collider) continue;

                var surface = collider.GetComponent<ColliderSurface>();
                if (!surface)
                {
                    surface = collider.gameObject.AddComponent<ColliderSurface>();
                }
                surface.InjectCollider(collider);

                interactable = collider.GetComponent<RayInteractable>();
                if (!interactable)
                {
                    interactable = collider.gameObject.AddComponent<RayInteractable>();
                }
                interactable.InjectAllRayInteractable(surface);
                interactables.Add(interactable);
            }

            return interactables;
        }

        private void AddPointerHook(RayInteractable interactable, Action<PointerEvent> handler)
        {
            interactable.WhenPointerEventRaised += handler;
            _pointerHooks.Add(new PointerHook
            {
                Interactable = interactable,
                Handler = handler
            });
        }

        private void HandlePointerEvent(PointerEvent evt)
        {
            if (_activeContext == null || !raycastObject) return;

            switch (_pointerMode)
            {
                case PointerMode.Hover:
                    if (evt.Type == PointerEventType.Hover)
                    {
                        ShowDemoTooltip(_activeContext, hoverSuccessTitle, hoverSuccessBody, nameof(hoverSuccessTitle), nameof(hoverSuccessBody));
                    }
                    else if (evt.Type == PointerEventType.Unhover || evt.Type == PointerEventType.Cancel)
                    {
                        _activeContext.TooltipManager?.HideTooltip();
                    }
                    break;

                case PointerMode.Select:
                    if (evt.Type == PointerEventType.Hover)
                    {
                        ShowDemoTooltip(_activeContext, selectInstructionTitle, selectInstructionBody, nameof(selectInstructionTitle), nameof(selectInstructionBody));
                    }
                    else if (evt.Type == PointerEventType.Select)
                    {
                        ShowDemoTooltip(_activeContext, selectSuccessTitle, selectSuccessBody, nameof(selectSuccessTitle), nameof(selectSuccessBody));
                    }
                    else if (evt.Type == PointerEventType.Unhover || evt.Type == PointerEventType.Cancel)
                    {
                        _activeContext.TooltipManager?.HideTooltip();
                    }
                    break;
            }
        }

        private void HandleAppleInterventionPointerEvent(PointerEvent evt, RayInteractable interactable)
        {
            if (_activeContext == null || !appleInterventionTarget || _pointerMode != PointerMode.Select) return;

            if (evt.Type == PointerEventType.Hover)
            {
                _hoveredAppleInterventionInteractables.Add(interactable);
            }
            else if (evt.Type == PointerEventType.Select && _hoveredAppleInterventionInteractables.Contains(interactable))
            {
                ShowDemoTooltip(_activeContext, appleInterventionTitle, appleInterventionBody, nameof(appleInterventionTitle), nameof(appleInterventionBody));
            }
            else if (evt.Type == PointerEventType.Unhover || evt.Type == PointerEventType.Cancel)
            {
                _hoveredAppleInterventionInteractables.Remove(interactable);
                if (_hoveredAppleInterventionInteractables.Count == 0)
                {
                    _activeContext.TooltipManager?.HideTooltip();
                }
            }
        }

        private void ShowDemoTooltip(ScenarioContext context, string title, string body, string titleFieldName, string bodyFieldName)
        {
            if (context?.TooltipManager == null) return;
            string localizedTitle = LocalizeScenarioText(titleFieldName, title);
            string localizedBody = LocalizeScenarioText(bodyFieldName, body);
            context.TooltipManager.ShowViewerAnchoredTooltip(localizedTitle, localizedBody, viewerAnchor, viewerOffset, keepTooltipUpright);
        }

        private void DisableDefaultItemTooltips(bool includeAppleIntervention)
        {
            CacheAndDisableTooltip(raycastObject);

            if (includeAppleIntervention)
            {
                CacheAndDisableTooltip(appleInterventionTarget);
            }
        }

        private void CacheAndDisableTooltip(Item item)
        {
            if (!item || _originalTooltipDisabled.ContainsKey(item)) return;
            _originalTooltipDisabled[item] = item.disableTooltip;
            item.disableTooltip = true;
        }

        private void RestoreItemTooltipDisabled()
        {
            foreach (var kvp in _originalTooltipDisabled)
            {
                if (kvp.Key)
                {
                    kvp.Key.disableTooltip = kvp.Value;
                }
            }

            _originalTooltipDisabled.Clear();
        }

        private void SuppressItemSelectionHide(Item item)
        {
            if (!item) return;

            var tooltipManager = TooltipManagerInstance(_activeContext);
            if (tooltipManager == null) return;

            tooltipManager.SetItemSelectionHideSuppressed(item, true);
            _selectionHideSuppressedItems.Add(item);
        }

        private void RestoreItemSelectionHideSuppression(ScenarioContext context)
        {
            var tooltipManager = TooltipManagerInstance(context);
            if (tooltipManager != null)
            {
                foreach (var item in _selectionHideSuppressedItems)
                {
                    if (item)
                    {
                        tooltipManager.SetItemSelectionHideSuppressed(item, false);
                    }
                }
            }

            _selectionHideSuppressedItems.Clear();
        }

        private void DetachPointerHandlers()
        {
            foreach (var hook in _pointerHooks)
            {
                if (hook.Interactable != null && hook.Handler != null)
                {
                    hook.Interactable.WhenPointerEventRaised -= hook.Handler;
                }
            }

            _pointerHooks.Clear();
            _hoveredAppleInterventionInteractables.Clear();
            _pointerMode = PointerMode.None;
        }

        private void StopProximityLoop()
        {
            // Kept so Cleanup keeps one exit path if tutorial states change again later.
        }

        private void Cleanup(ScenarioContext context)
        {
            DetachPointerHandlers();
            StopProximityLoop();
            RestoreItemSelectionHideSuppression(context);
            RestoreItemTooltipDisabled();

            TooltipManagerInstance(context)?.HideTooltip();
            _activeContext = null;
        }

        private static DarkPattern.UI.TooltipManager TooltipManagerInstance(ScenarioContext context)
        {
            return context?.TooltipManager != null ? context.TooltipManager : DarkPattern.UI.TooltipManager.Instance;
        }

        private void OnDisable()
        {
            Cleanup(_activeContext);
        }

        private void OnDestroy()
        {
            Cleanup(_activeContext);
        }
    }
}
