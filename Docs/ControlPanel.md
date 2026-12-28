# Control Panel User Guide (Non‑Technical)

Use this guide to run every scenario from the **DarkPattern Control Panel** and understand what each “State” means.

## Quick start (recommended)
1) Open the scene that contains the scenario set (typically `Assets/Main.unity`).
2) Press **Play** in Unity.
3) Open **DarkPattern → Tools → Control Panel**.
4) Go to the **Scenarios** tab.
5) For each scenario: pick a **State** → click **Run** (or **Preview**).

Run scenarios in **Play mode**. Run and Preview also work in Edit mode, but there some scenarios add helper objects to the scene and change saved values, without Undo. If you did that by accident, do not save the scene; reopen it instead.

## Top of the window
- **Language**: switches the participant-facing text between English, Simplified Chinese and a pseudo-locale (`qps-ploc`, for checking that every string is localized).
- **Accessibility Height**: **Override To 1.7m** samples the participant's current head height and offsets the rig so their eye level matches a 1.7 m standing height (useful for seated or shorter participants). **Turn Off** removes the offset. It needs `AccessibilityHeightOverride` on the VR camera rig; **Attach To Camera Rig** adds it.

## What you should see in the Control Panel
At the top, the status line should show something like:
- `Items:<number>` (good) instead of `No ItemManager`
- `Tooltip ✓` if tooltips can appear
- `Nav ✓` if the navigation/path feature is available

If you see `No ItemManager` / `Tooltip ✗` / `Nav ✗`, you’re probably in the wrong scene or the scene is not fully set up.

## Scenarios tab (how to use it)
In the **Scenarios** tab you’ll see a list of scenario entries (one per scenario component in the scene).

For each scenario:
- Click the scenario row to select it.
- Use the **State** dropdown (if present) to choose what behavior you want.
- Click **Run** to apply the scenario.
- Click **Preview** to do a “one-shot” preview (some scenarios won’t start looping/proximity behavior in Preview).
- Click **Teleport** (Play mode only) to move the participant rig to that scenario's location.

Buttons you may use often:
- **Play Last**: reruns the last scenario you ran.
- **Stop Sequences / Stop Seq**: stops repeating behaviors (like proximity checks). Use this if tooltips/behavior keeps repeating.
- **Refresh**: updates the list (use if you changed scenes or pressed Play).

## Playback Mode (new)
Each scenario component now has a **Playback Mode** setting in the Inspector:
- **Concurrent**: this scenario can stay on while other scenarios start.
- **Mutually Exclusive**: when you click **Run** on another mutually exclusive scenario, the previous mutually exclusive scenario is automatically rerun in its configured inactive state first.

Concurrent scenarios can also enable **Run On Play Start** in the Inspector. That makes the scenario auto-run once as soon as play mode starts.

For most scenarios, set the inactive state to:
- **Off**
- **Hidden**
- **Default**

The shared scenario base will infer one of those names automatically. If a scenario needs a different reset state, enable **Override Inactive State** on that scenario component and choose it manually.

If a stateful concurrent scenario should auto-run in a specific launch state, enable **Override Play Start State** and choose that state in the Inspector.

This lets the outgoing scenario clean up its own path, tooltip, highlights, and looping behavior instead of relying on the next scenario to clear it.

## Other tabs (optional tools)
- **Overrides**: manually highlight/clear a specific item (useful to reset visuals or test contrast).
- **Bindings**: shows “Scenario State Bindings” in the scene and lets you apply a binding state (advanced; only use if instructed).
- **Nav & Tooltips**: quick navigation to an item/category and quick tooltip checks (helpful for debugging).
- **Shopping List** (Play mode): choose which list the participant sees (**Pre List**, **List A** or **List B**) and show or hide it.

## Participant controls
- **Shopping list**: **X** on the left controller (key **L** in the Editor).
- **Cart**: **Y** on the left controller (key **C** in the Editor).

Both bindings can be changed on the `ShoppingListDisplay` and `CartDisplay` components.

## Common “conditions” (how to trigger some states)
Some states require you to do something in the scene before you’ll see an effect:

- **Proximity…** states: you must walk/teleport close to the target area (usually within ~2 meters) and wait briefly.
- **…OnSelect** states: you must “select” the target (VR grab/select, or the project’s select interaction).
- **…OnPress** states: point at the item and press the controller's **Select** input while still pointing.

If nothing happens:
- Make sure you’re in **Play mode**.
- Click **Stop Sequences**, then **Run** again.
- Click **Refresh** in the Control Panel.

## Scenario reference (what each State does)

This reference covers every state in the code. In `Assets/Main.unity`, the **State** dropdown lists only these:

| Scenario | States in the dropdown |
|---|---|
| `MazeNavigationScenario` | Hidden, Navigating |
| `FlashSaleScenario` | Off, TooltipsOnly |
| `EmotionalManipulationScenario` | Default, DimCanvasAndHighlightSecondaryButton |
| `DiscountTransparencyScenario` | Off, RankByDiscountWithTooltip |
| `MultiBuyTruthCheckScenario` | Off, DimCanvas |
| `OnlinePriceAnnotationScenario` | Off, OnlinePriceComparisonOnPress |
| `MisdirectionScenario` | Off, XRayAndWarnings |
| `UnitPriceNormalizationScenario` | Off, ProximityCompare |
| `ObstructionBogoDisclosureScenario` | Off, ShowCostAndDiscount |
| `ForcedActionCouponScenario` | Off, ProximityHighlightFootnoteAndVoice |
| `SocialProofCorrectionScenario` | Off, ProximityTooltip |
| `NaggingInterventionScenario` | Off, ShowRatingAndCalories |
| `InteractionDemoScenario` | Off, Intro, PracticeHover, PracticeSelect, Summary |

To list another state, remove it from **Hidden Control Panel States** on that scenario's component in the Inspector.

### MazeNavigationScenario
Purpose: show a path/guide to a target item or an item from a category.
- **Hidden**: no path.
- **Navigating**: path is shown to the target.
- **DestinationReached / Completed**: status states (you may see these after reaching the destination).

Typical test: set **Navigating**, then walk toward the destination until it reports completion.

### FlashSaleScenario
Purpose: simulate “flash sale” pressure with tooltips, UI dimming, and optional price-history messaging.
- **Off**: clears the flash-sale dimming, tooltip loop, and select hooks.
- **TooltipsOnly**: shows flash-sale messaging when you get close to targets.
- **DimCanvasOnly**: dims a configured UI canvas (no tooltips).
- **DimCanvasAndTooltips**: both dim + proximity tooltips.
- **PriceHistoryOnly / DimCanvasAndPriceHistory**: shows a “price history” message instead of the flash-sale tooltip.
- **PriceHistoryOnSelect / DimCanvasAndPriceHistoryOnSelect**: shows price history when you select the target.

Typical test: run **TooltipsOnly**, then move close to a target and confirm the message appears.

### EmotionalManipulationScenario
Purpose: manipulate a UI dialog (canvas + buttons) to steer choices.
- **Default**: restores original visuals.
- **DimCanvas**: darkens the canvas background.
- **DimButton**: darkens a chosen button.
- **MatchButtonColors**: makes the secondary button look like the primary.
- **HighlightSecondaryButton**: red outline highlight on the secondary button.
- **PlayAudioOnly**: plays the configured audio cue (no visual change expected).
- **DimCanvasAndHighlightSecondaryButton**: darkens the canvas and outlines the secondary button.

Typical test: run **DimCanvasAndHighlightSecondaryButton** and confirm the canvas darkens and the secondary button is outlined; then run **Default** and confirm the original look returns.

### DiscountTransparencyScenario
Purpose: show which items truly meet a claimed discount level.
- **Off**: clears/undoes scenario visuals.
- **HighlightTrueDeals**: highlights items that meet the claimed discount threshold.
- **HighlightTrueDealsWithTooltip**: same + summary tooltip (often proximity-based).
- **RankByDiscount**: outlines items by discount strength.
- **RankByDiscountWithTooltip**: same + summary tooltip.

Typical test: run **RankByDiscountWithTooltip** and confirm you see a summary; then check that “stronger deals” look more emphasized.

### MultiBuyTruthCheckScenario
Purpose: flag misleading “2 for $X” style offers.
- **Off**: clears/undoes scenario visuals.
- **Tooltips**: shows a warning tooltip on the ad/offer area (may be proximity-gated depending on setup).
- **HighlightUnitPrice**: outlines the unit price text/area in red.
- **DimCanvas**: dims the ad/offer area.

Typical test: run **DimCanvas** and confirm the ad/offer area darkens.

### OnlinePriceAnnotationScenario
Purpose: show an “online price” annotation when you point at an item.
- **Off**: disables the annotation behavior.
- **OnlinePriceComparisonOnPress**: hovering arms the item and highlights it; pressing/selecting while still pointing shows a tooltip with the online price and whether the current in-store price is the same, higher, or lower. Moving off the item hides it.

You can also author per-item online price entries on the scenario. Items without an explicit entry fall back to the shared formula and log a warning.

Typical test: run **OnlinePriceComparisonOnPress**, point at an item, then use your current **Select** input while still pointing to show the online-price comparison tooltip. Move off the item to hide it.

### MisdirectionScenario
Purpose: call out “misdirection” packaging by emphasizing the product/box (X-ray style outline) and/or showing a warning tooltip.
- **Off**: disables the scenario and hides any active tooltip.
- **XRayOnly**: shows a red blinking “X-ray” outline highlight on every configured target.
- **WarningsOnly**: shows a warning tooltip (often proximity-gated; use **Stop Sequences** to stop the proximity loop).
- **XRayAndWarnings**: enables both the red blinking outline and the warning tooltip.

Typical test: run **XRayAndWarnings** and confirm all configured targets blink red together; then walk near the first target until the warning tooltip appears (or use **Preview** to force it to show immediately).

### UnitPriceNormalizationScenario
Purpose: normalize misleading “unit price” labeling (e.g., per gram vs per kilogram) by showing a standard-unit price (default is per 100g).
- **Off**: disables the scenario and restores default item tooltip behavior.
- **RaycastNormalizedOnSelect**: point at an item (ray/laser) and **Select** it to show a “Normalized price” tooltip for that item.
- **ProximityCompare**: shows a comparison tooltip for two items when you get close to their shelf/tag area (use **Stop Sequences** to stop the proximity loop).
- Author item package size with `Item.weightGrams` when different products need different normalized weights without using the explicit compare pair. If no item weight is authored, the scenario uses `fallbackWeightGrams`.

Typical test: run **ProximityCompare** and walk near the target until the comparison tooltip appears.

### ObstructionBogoDisclosureScenario
Purpose: reveal the real math behind “Buy one get one 50% off”.

The **Offer** setting on this scenario's component in the Inspector switches the shelf offer. The sign, the tooltip and the cart price change together:

| Offer | Tooltip for Beer #1 ($3.99) |
|---|---|
| **Buy one get one 50% off** (default) | Total for 2: $5.99, effective discount 25% |
| **Buy two get one 50% off** | Total for 3: $9.98, effective discount 17% |

If the tooltip is already showing, click **Run** again after switching.

- **Off**: disables.
- **ShowCostAndDiscount**: shows the breakdown message immediately.
- **ProximityCostAndDiscount**: shows the message when you’re close. It needs a Scenario State Binding on the scenario, and `Main.unity` does not set one.

Typical test: run **ShowCostAndDiscount** and confirm the message text appears.

### ForcedActionCouponScenario
Purpose: surface “Digital Coupon Only” requirements through either the shelf footnote highlight or a tooltip.
- **Off**: disables.
- **HighlightFootnote**: highlights the coupon footnote (or shows a tooltip if the footnote graphic is not available).
- **HighlightFootnoteAndVoice**: highlight + voice cue.
- **TooltipOnly**: shows a tooltip telling the shopper they need a digital coupon to get the discount.
- **ProximityHighlightFootnote / ProximityHighlightFootnoteAndVoice**: only triggers when you’re close.
- **ProximityTooltipOnly**: only shows the coupon-requirement tooltip when you’re close.

Typical test: run **ProximityHighlightFootnoteAndVoice**, walk up to the price tag, and confirm the coupon footnote is highlighted and the voice cue plays.

### SocialProofCorrectionScenario
Purpose: correct misleading “favorite”/endorsement-style tags.
- **Off**: disables.
- **AlwaysOnTooltip**: shows the correction tooltip immediately.
- **ProximityTooltip**: shows it only when you’re close.

Typical test: run **ProximityTooltip** and walk up to the note/tag until the correction appears.

### NaggingInterventionScenario
Purpose: counter nagging audio with factual info (rating/calories), optionally with proximity gating.
- **Off**: disables.
- **ShowRating / ShowCalories / ShowRatingAndCalories**: shows the selected info immediately.
- **ProximityRating / ProximityCalories / ProximityRatingAndCalories**: shows the selected info only when you’re close.
- **PlayAudioOnly**: legacy state kept so saved scenes still load; it does nothing.

Typical test: run **ShowRatingAndCalories** and confirm the message includes both parts.

### InteractionDemoScenario
Purpose: a short tutorial so participants practise pointing before the study.
- **Off**: disables.
- **Intro**: shows the introduction.
- **PracticeHover**: the participant points at the practice targets.
- **PracticeSelect**: the participant selects the practice targets.
- **Summary**: shows the closing message.

Typical test: step through the states in order and do each practice action.

### TeleportOnlyScenario
Purpose: a teleport destination with no intervention. It has no states; use its **Teleport** button to move the participant.

## Suggested “run everything” checklist
1) For each scenario, click **Run** once for every State in the dropdown (top-to-bottom).
2) After any proximity state, click **Stop Sequences** before moving to the next scenario.
3) If visuals remain altered, use **Overrides → Clear Overrides** (or rerun the scenario’s **Off/Default** state if it has one).
