# Scenario Behaviours (Scene-Based Scenarios)

This project now uses **scene components** for scenarios instead of ScriptableObject assets. Each scenario is a `MonoBehaviour` that you add to a GameObject in your scene and run from the control panel or your own code.

For a non-technical walkthrough of the editor tool, see `CONTROL_PANEL_USER_GUIDE.md`.

## Core types
- `ScenarioBehaviour` (abstract): base class for all scene scenarios. Implements `Run(ScenarioContext context, bool previewOnly)`.
- `ScenarioContext`: handed to `Run`, contains references to `ItemManager`, `TooltipManager`, `NavigationManager`, `ScenarioUtils` (`context.Utils`), and an optional `PlayerTransform` for proximity-driven scenarios.
- `IScenarioStateful` (optional): implement to expose named states for the control panel dropdown.

## Built-in scenarios
- `MazeNavigationScenario`: show/hide navigation to an item/category (states: Hidden, Navigating, DestinationReached, Completed).
- `FlashSaleScenario`: shows proximity tooltips and/or price-history messaging for configured targets; can optionally dim a UI canvas using alpha or a dark overlay (and optional blur). States: Off, TooltipsOnly, DimCanvasOnly, DimCanvasAndTooltips, PriceHistoryOnly, DimCanvasAndPriceHistory, PriceHistoryOnSelect, DimCanvasAndPriceHistoryOnSelect.
- `EmotionalManipulationScenario`: manipulates a UI canvas + buttons (dim canvas via overlay, dim a chosen button, match button colors, outline the secondary button, optional audio-only state). States: Default, DimCanvas, DimButton, MatchButtonColors, HighlightSecondaryButton, PlayAudioOnly, DimCanvasAndHighlightSecondaryButton.
- `DiscountTransparencyScenario`: audits a category’s discounts against a claimed threshold; highlights true deals or ranks items by actual discount using outline strength/color. States: Off, HighlightTrueDeals, HighlightTrueDealsWithTooltip, RankByDiscount, RankByDiscountWithTooltip.
- `MultiBuyTruthCheckScenario`: flags misleading multi-buy offers (e.g., “2 for $6” when unit price already matches). States: Off, Tooltips, HighlightUnitPrice, DimCanvas.
- `OnlinePriceAnnotationScenario`: arms an item while the user points at it, and pressing/selecting while still pointing shows a tooltip comparing the authored online price against the current in-store price until the user stops pointing at that item. Supports per-item online price overrides with fallback to the shared pricing formula. States: Off, OnlinePriceComparisonOnPress.
- `ObstructionBogoDisclosureScenario`: discloses the effective cost/discount for “Buy one get one 50% off”. Its `offer` field switches the sign, tooltip and cart rule to “Buy two get one 50% off”. States: Off, ShowCostAndDiscount, ProximityCostAndDiscount.
- `ForcedActionCouponScenario`: counters “Digital Coupon Only”/forced-action tags with a highlighted footnote or a tooltip explaining that the discount requires a digital coupon, plus the existing optional voice cue for highlight states. States: Off, HighlightFootnote, HighlightFootnoteAndVoice, TooltipOnly, ProximityHighlightFootnote, ProximityHighlightFootnoteAndVoice, ProximityTooltipOnly.
- `SocialProofCorrectionScenario`: counters misleading “favorite” tags with a corrective tooltip and optional highlighting. States: Off, AlwaysOnTooltip, ProximityTooltip, HighlightOnly.
- `NaggingInterventionScenario`: counters in-aisle nagging audio with factual info (online rating and/or calorie warning), always-on or proximity-gated. States: Off, ShowRating, ShowCalories, ShowRatingAndCalories, ProximityRating, ProximityCalories, ProximityRatingAndCalories.

## Binding lifecycle
Bindings are still supported but mostly behind the scenes:
- `ScenarioStateBinding` auto-registers on enable/disable and caches its target type (Item/Category/Transform).
- `ScenarioBindingRegistry.Refresh()` now includes inactive objects; duplicate IDs log warnings.
- Use `ScenarioBindingRegistry.GetOrCreateBinding(target, createIfMissing: true)` to auto-add a binding to an object when you assign it.
Most scenarios accept direct `ScenarioStateBinding`, `Item`, or `ItemCategory` references and will auto-create bindings when needed.

## Control panel (Editor)
- Open `DarkPattern/Tools/Control Panel` → “Scenarios” tab.
- Lists all `ScenarioBehaviour` components in the active scene (including inactive).
- Select a scenario, choose a state (if `IScenarioStateful`), then Run or Preview. “Play Last” reruns the last scenario; “Stop Seq” stops any active `ScenarioSequenceRunner` loops.

## Playback mode
Every `ScenarioBehaviour` now exposes a **Playback Mode** field in the Inspector:
- `Concurrent`: running this scenario does not affect other active scenarios.
- `MutuallyExclusive`: when started from the control panel, this scenario deactivates other active mutually exclusive scenarios first.

Concurrent scenarios can also enable **Run On Play Start** to auto-run once when play mode starts.

For stateful scenarios, the shared base infers an inactive state from common names such as `Off`, `Hidden`, or `Default`. If a scenario needs something different, enable **Override Inactive State** in the Inspector and choose the state explicitly. When a mutually exclusive switch happens, the outgoing scenario is rerun in that inactive state so it can clean up its own tooltip hooks, paths, dimming, and other runtime effects.

Stateful scenarios can also enable **Override Play Start State** to choose a dedicated launch state for auto-run instead of using the current serialized state.

For non-stateful scenarios, implement `Deactivate(ScenarioContext context)` in the scenario script so the control panel can turn it off cleanly.

## Tooltip auto-hide (global override)
Scenario-driven tooltips can be globally auto-hidden via `TooltipManager`:
- In the scene, select the `TooltipManager` GameObject and find **Scenario Auto-Hide (Global)**.
- `Scenario Tooltip Auto Hide Seconds`:
  - `> 0`: forces scenario tooltips to auto-hide after this many seconds (overrides per-scenario duration fields).
  - `0`: disables the global override; scenarios fall back to their own duration settings.
- Scenarios that need persistent tooltips can opt out via `Disable Tooltip Auto Hide` on the scenario component.

## Running in code
```csharp
var context = new ScenarioContext(ItemManager.Instance, TooltipManager.Instance, NavigationManager.Instance, playerTransform: null);
myScenario.Run(context, previewOnly: false);
```
If you need states, cast to `IScenarioStateful` and call `SetState(...)` before `Run`.

## Guidance for authoring new scenarios
1) Create a new `MonoBehaviour` deriving from `ScenarioBehaviour`.
2) Add serialized fields for your targets (prefer direct `Item`/`ItemCategory`/`ScenarioStateBinding` references). If using bindings, auto-create them with `ScenarioBindingRegistry.GetOrCreateBinding(target, createIfMissing: true)`.
3) Implement `Run(ScenarioContext ctx, bool previewOnly)` using `ScenarioUtils` for item queries, tooltips, navigation, and proximity helpers.
4) (Optional) Implement `IScenarioStateful` to expose state names for the control panel.
