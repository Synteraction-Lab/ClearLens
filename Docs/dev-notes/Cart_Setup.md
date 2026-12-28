# Cart Operator Flow

## Purpose

The cart workflow records a participant's final cart from visible, price-tagged products during Play mode.

- Live cart state is owned by `CartSessionService`
- The operator uses `DarkPattern/Tools/Cart`
- The in-game read-only display uses `CartDisplay`
- Final export writes a self-contained JSON snapshot with participant ID, line items, and totals

## Preflight

Before entering Play mode:

1. Open `DarkPattern/Tools/Cart`
2. Click `Repair Product Identities`
3. Confirm price-tagged items now have stable visible labels and machine-readable product IDs
4. If labels were edited manually, click `Refresh Visible Labels`

`Tools/Price Tags/Repair Item Identities` and `Tools/Price Tags/Repair Cart Product IDs` also run the same identity repair path directly.

## Play Mode Workflow

1. Enter Play mode
2. Open `DarkPattern/Tools/Cart`
3. Enter the participant ID at the top of the window
4. Use the catalog search to find products by the visible label shown in-scene, such as `Beer #1`
5. Adjust quantities with the `-`, numeric field, or `+` controls
6. Review the live cart summary and total in the right-hand panel
7. Click `Export JSON` when the session is final

The cart updates immediately. Export is only used to write the final snapshot.

## Runtime Display Setup

No scene setup is required for the default runtime display.

- Enter Play mode and the cart system creates a world-space `CartDisplay` automatically if none exists
- The panel follows the active viewer while visible
- You can still place `CartCanvas.prefab` or another `CartDisplay` manually if you want a custom-authored variant
- Leave the text bindings empty if you want `CartDisplay` to generate the default cart panel layout automatically

`CartDisplay` is read-only and refreshes automatically from `CartSessionService`.

Runtime display notes:

- The panel starts hidden by default, then appears automatically when the operator adds an item or increases a cart-line quantity
- Disable `Show When Items Added` on `CartDisplay` if a study flow should keep the panel hidden until manual toggle
- Once opened automatically, the panel stays visible until the participant toggle or editor controls hide it
- The default toggle binding is `Y` on the left Touch controller
- While visible, the panel stays in front of the viewer instead of remaining fixed in world space
- `C` also toggles the panel in the editor/standalone player
- The editor cart window can force the panel visible, hidden, toggled, or snapped in front of the viewer during play

## Export Notes

Export is blocked when:

- `Participant ID` is blank
- Any selected cart line is missing a machine-readable `productId`

The JSON snapshot includes:

- `participantId`
- `sceneName`
- `capturedAtUtc`
- `items[]`
- `total`

Each exported item stores:

- `productId`
- `displayName`
- `quantity`
- `unitPrice`
- `originalUnitPrice`
- `lineTotal`

## Manual Verification Checklist

Use this checklist in the Unity Editor:

1. Repair identities outside Play mode and confirm price tags still show the expected visible labels
2. Enter Play mode and open `DarkPattern/Tools/Cart`
3. Refresh the catalog and confirm only enabled, visible price-tagged products appear
4. Change quantities and confirm the window total updates immediately
5. Confirm the auto-created `CartDisplay` updates at the same time, or that any authored cart display stays in sync if you placed one deliberately
6. Add an item and confirm the VR panel appears automatically
7. Hide the VR panel, add another item or increase a quantity, and confirm the panel appears again
8. Disable `Show When Items Added` on the active `CartDisplay`, add another item, and confirm the panel stays hidden until manually shown
9. Press the bound controller toggle and confirm the VR panel shows and hides without affecting cart data
10. Use the Cart window runtime-panel controls and confirm Show/Hide/Toggle/Snap work immediately
11. Attempt export with a blank participant ID and confirm the window blocks export
12. Attempt export with a selected product missing `productId` and confirm the window blocks export
13. Export a valid cart and inspect the written JSON for participant ID, line items, and final total
