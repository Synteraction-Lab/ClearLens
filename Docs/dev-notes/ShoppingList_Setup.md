# Shopping List Operator Flow

## Purpose

The shopping-list workflow presents a concise participant-facing task list in VR and lets the experimenter switch between `Pre List`, `List A`, and `List B` during play.

- Runtime state is owned by `ShoppingListSessionService`
- The in-game panel is `ShoppingListDisplay`
- The experimenter switches lists from `DarkPattern/Tools/Control Panel`

## Authoring

1. Add `ShoppingListSessionService` to a scene object if you want authored lists that persist in the scene.
2. Fill `Pre List`, `List A`, and `List B` with ordered entries.
3. For each entry:
   - enter the item name
   - set the amount label, such as `2`, `500 g`, or `1 pack`
   - optionally assign the target `Item` if you want a scene reference for future extensions

If no authored lists are present at runtime, the service can generate fallback lists from visible items so the panel is still testable.

## Play Mode Workflow

1. Enter Play mode
2. Open `DarkPattern/Tools/Control Panel`
3. Go to the `Shopping List` tab
4. Switch between `Pre List`, `List A`, and `List B`
5. Use `Show`, `Hide`, or `Snap To Viewer` as needed

The participant panel starts visible by default and can be toggled with the configured Quest controller button.

## Runtime Panel Behavior

- The panel is world-space and follows the viewer while visible
- The panel is intentionally concise and only shows item and amount
- The default Quest toggle is `X`
- `L` also toggles the panel in the editor/standalone player

## Validation Notes

- Each list entry should contain either an item name or an optional `Item` reference
- Each entry must have a non-empty amount label
- Keep lists short; more than 8 items is discouraged for the compact panel
