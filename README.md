# ClearLens

A Unity / Meta Quest 3 VR probe implementation on deceptive patterns (dark patterns) in physical retail. It recreates 12 deceptive patterns (fake discounts, misleading multi-buy offers, nagging, forced coupons, social proof, misdirection, etc.) together with AR-style perceptual interventions that help shoppers recognise them: tooltips, price annotations, highlighting, dimming, and navigation guidance.

This repository is the **replication package for our user study**. It contains all the code, the study scene, and our own assets.
The study used two commercial Asset Store packages that **are not included**. Modern Supermarket is required: you need to buy it and import it (see [Installation](#installation)). Easy Performant Outline is optional: without it, the project draws its own plain outlines.

- If you find any issues, please create GitHub [issues](https://github.com/Synteraction-Lab/ClearLens/issues).

## Publications
- ClearLens: A Perceptual Counter-Architecture for Supporting Informed Decision-Making, CHI'27 *(publication link and camera-ready PDF TODO)*
```bibtex
% TODO: add BibTeX entry once published
```

## Contact person
- Zirui *(TODO: personal website)*
- [Nuwan Janaka](https://synteraction.org/our-team) ([In](https://www.linkedin.com/in/nuwan-janaka/))

## Project links
- Lab: [Synteraction Lab](https://synteraction.org/)
- Documentation: [Docs/](Docs/)
- [Version info](VERSION.md)
- Project folder (private access): *(TODO: add link)*

## Requirements
| | Version |
|---|---|
| Unity Editor | **6000.2.12f1**, with the Android Build Support module |
| Headset | Meta Quest 3, either over Quest Link for in-Editor sessions or as an Android build |
| Render pipeline | URP 17.2.0 (installed through `Packages/manifest.json`) |
| Meta XR SDK | `com.meta.xr.sdk.all` **81.0.0 or 85.0.0**: both tested. `Packages/manifest.json` pins 85.0.0. To use 81.0.0, change the version there. |
| **Modern Supermarket** (Andragor Inc., Unity Asset Store) | **v1.1**: required, not included |

All other dependencies (XR Interaction Toolkit, OpenXR, AI Navigation, Localization, Input System, TextMesh Pro, ...) are Unity packages that the Package Manager resolves automatically.

## Installation

> The order matters. Until step 3 is done, Unity reports missing prefabs. That is expected.

1. **Clone and open** the project in Unity 6000.2.12f1.
   - Unity opens an empty, untitled scene. That is expected; you open the study scene in step 6.
   - The Meta SDK may ask to share usage data, and may show its Project Setup Tool. The project does not need the tool's **Fix All**, which can change project settings.
2. **Optional: import Easy Performant Outline v3.6.2** from *Window ▸ Package Management ▸ My Assets*. Import everything into its default folder, `Assets/Plugins/Easy performant outline/`. The project detects it, switches to it and adds its outline feature to the URP renderer automatically. If outlines do not appear, run *DarkPattern ▸ Setup ▸ Set Up Easy Performant Outline*.
   - The study used this package. The built-in outlines have the same colours and positions, but a harder edge, and they skip boxes that are hidden on the shelf.
   - Adding the feature changes `Assets/Settings/New Universal Render Pipeline Asset_Renderer.asset`. Do not commit that change: without the package, the empty entry logs an error and breaks player builds. If you remove the package later, revert this file.
   - Without the package, Unity logs two missing-script warnings. They are harmless.
3. **Import Modern Supermarket v1.1** from *Window ▸ Package Management ▸ My Assets*. Import everything into its default folder, `Assets/ModernSupermarket/`.
   - Do not move or rename the folder. The scene finds the store's prefabs through the asset IDs that ship with the package.
4. **Convert Modern Supermarket to URP:** double-click `Assets/ModernSupermarket/Settings/URP/URP.unitypackage` and import all of it. This is the vendor's own URP material set.
5. **Apply the study's material edits:** run *DarkPattern ▸ Setup ▸ Apply Modern Supermarket Patches*. It changes 4 materials: two wine-liquid colours and two label render queues. Check the result with *DarkPattern ▸ Setup ▸ Check Modern Supermarket Patches*.
6. **Open `Assets/Main.unity`** and bake lighting (*Window ▸ Rendering ▸ Lighting ▸ Generate Lighting*). Baked lightmaps are not shipped because they are derived from the commercial geometry. The NavMesh is shipped.
   - Baking also changes `Assets/Main.unity`, which then points to your local lighting data. Do not commit that change.
7. **Optional check:** run the EditMode tests (*Window ▸ General ▸ Test Runner*).

Why a fresh import works: we compared our project against the original `Modern Supermarket [1.1].unitypackage` file by file.
- No mesh, texture, prefab, shader or script in the pack was changed, and no asset was moved.
- Unity's automatic upgrade on import (URP 17, linear colour space) reproduces every other material difference.
- The only manual edits are the 4 values that step 5 re-applies, plus two copies of original wine materials. Those copies ship in `Assets/Materials/VendorOverrides/`.

## Application Execution

### Running a session (Editor + Quest Link)
1. Connect the Quest 3 with Quest Link, open `Assets/Main.unity` and press **Play**.
2. Open **DarkPattern ▸ Tools ▸ Control Panel** to start, switch and stop scenarios and their states. Each scenario can run with its intervention on or off. See [Docs/ControlPanel.md](Docs/ControlPanel.md).
3. Open **DarkPattern ▸ Tools ▸ Cart** to set the participant ID and export the participant's cart as JSON. See [Docs/Logging.md](Docs/Logging.md).

### Building for Quest
Optional: running a session over Quest Link does not need this. The build also needs Android SDK Platform 32.

*File ▸ Build Profiles ▸ Android* (`Assets/Main.unity` is already in the scene list), then **Build And Run**. The Control Panel and Cart window are Editor windows, so they cannot drive a standalone build; the study sessions themselves run in the Editor over Quest Link.

### Scenarios
The study's 12 scenarios are components on the `Main.unity` scene. Each one's states (shown in the Control Panel) choose between the "dark pattern only" condition and one or more intervention variants.

| Scenario component | Dark pattern | Intervention(s) |
|---|---|---|
| `DiscountTransparencyScenario` | Inflated "up to X% off" category discounts | Outline the items that really meet the claimed discount, or rank all items by true discount; optional summary tooltip |
| `EmotionalManipulationScenario` | Emotionally loaded UI prompt (canvas + two buttons) | Dim the canvas or the pushed button, equalise the button colours, highlight the declining option |
| `FlashSaleScenario` | Flash-sale urgency | Dim the sale banner canvas; proximity tooltip, or the price history on approach or select |
| `ForcedActionCouponScenario` | Shelf price that requires a digital coupon | Surface the fine print as a callout or tooltip, with optional verbal prompt |
| `MazeNavigationScenario` | Maze-like store layout that routes shoppers past other aisles | Floor path and guide card leading to the target shelf |
| `MisdirectionScenario` | Oversized packaging vs. actual contents | X-ray outline of the contents, warning tooltip |
| `MultiBuyTruthCheckScenario` | "2 for $6" when the unit price is already $3 | Warning tooltip, unit-price highlight |
| `NaggingInterventionScenario` | In-aisle nagging audio | Factual info (rating, calories) near the source |
| `ObstructionBogoDisclosureScenario` | "Buy one get one 50% off" (can be switched to "Buy two get one 50% off", see [Docs/ControlPanel.md](Docs/ControlPanel.md)) | Show the total for the offer and the effective discount |
| `OnlinePriceAnnotationScenario` | In-store prices above online prices | Point-and-press online price comparison |
| `SocialProofCorrectionScenario` | Misleading "favourite" tags | Corrective tooltip and highlight |
| `UnitPriceNormalizationScenario` | Jars of different weights (80 g vs 150 g) priced only per jar | Price normalised to a standard unit |

**Difference from the study build:** all intervention overlays here (cards, dimming and the guide path) use an opacity of 0.75, as reported in the paper. The build used in the study had 0.90 for cards and dimming, 0.80 for the dimmed button and 0.70 for the path.

Tutorial and experimenter utilities:
- `InteractionDemoScenario`: pointing/selection practice.
- `TeleportOnlyScenario` and `StartupScenarioTeleport`: start positions.

### Localization
English (the default) and Simplified Chinese (`zh-Hans`). Text with no translation is shown in English. The source strings are in `Assets/LocalizationExternal/*.json`; use *DarkPattern ▸ Localization ▸ …* to import or export them.

## References
- Hutchinson et al. 2003, *Technology probes: inspiring design for and with families*, CHI '03.
- Third-party components and licenses: [THIRD_PARTY_NOTICES.md](THIRD_PARTY_NOTICES.md).
