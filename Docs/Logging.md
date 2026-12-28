# Study data logging

The study records each participant's shopping basket. Logging happens in the Editor, through the **Cart** window.

## Workflow
1. Press Play in `Assets/Main.unity` and open **DarkPattern ▸ Tools ▸ Cart**.
2. Enter the participant ID.
3. During the session, the cart is autosaved to
   `Application.persistentDataPath/CartAutosaves/<autosaveId>.json` about 0.75 s after each change.
   After a crash, restore it from the Cart window's autosave list.
4. At the end, click **Export JSON**. The dialog opens in `<project>/ParticipantData/` and suggests
   `<participantId>-cart-<yyyyMMdd-HHmmss>.json`. Exporting deletes that session's autosave.

`ParticipantData/` is git-ignored, and so is any `*-cart-*.json` elsewhere. If you save inside `Assets/`, the Cart window warns you, because a renamed file there could be committed.

### Autosave limits
- Only the 10 newest autosaves per scene are kept, across all participants. Export each participant's cart before running many more sessions, or the oldest un-exported autosave is deleted.
- Changes made in the last ~0.75 s before Unity crashes or quits may not be saved.
- Autosaves are written to a temporary file and then swapped in, so a crash during a write leaves the previous autosave intact. Unreadable autosave files are skipped with a warning instead of breaking the list.

## Export format (`CartExportSnapshot`)

The values below are made up to show the format. They are not from a study session.

```json
{
  "participantId": "DEMO",
  "sceneName": "Main",
  "capturedAtUtc": "2026-01-01T12:00:00.0000000Z",
  "localeCode": "en",
  "total": 11.98,
  "totalQuantity": 3,
  "items": [
    {
      "productId": "example-001",
      "displayName": "Example #1",
      "localizedDisplayName": "Example #1",
      "canonicalDisplayName": "Example #1",
      "quantity": 1,
      "unitPrice": 6.0,
      "originalUnitPrice": 7.5,
      "lineTotal": 6.0
    },
    {
      "productId": "example-002",
      "displayName": "Example #2",
      "localizedDisplayName": "Example #2",
      "canonicalDisplayName": "Example #2",
      "quantity": 2,
      "unitPrice": 2.99,
      "originalUnitPrice": 2.99,
      "lineTotal": 5.98
    }
  ]
}
```

| Field | Meaning |
|---|---|
| `participantId` | Value typed into the Cart window |
| `localeCode` | Active locale (`en`, `zh-Hans`) |
| `total`, `totalQuantity` | Basket total after promotions, and the number of items |
| `items[].productId` | Stable product ID of the `Item` in the scene (also used for price tags) |
| `items[].unitPrice` / `originalUnitPrice` | Price paid per unit / shelf price before the discount |
| `items[].lineTotal` | Line total after multi-buy and other promotion rules (`CartPromotionRule`) |

Source: `Assets/Scripts/CartSessionService.cs` and `Assets/Editor/CartWindow.cs`.
