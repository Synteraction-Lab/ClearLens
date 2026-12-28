# TooltipCanvas Prefab Setup Guide

## Overview
This guide explains how to create the TooltipCanvas prefab in Unity Editor for the VR tooltip system.

## Benefits of Prefab-Based System
- **Scene Independence**: Works in any scene without manual setup
- **Easy Testing**: Can swap different tooltip designs by changing prefab reference
- **Clean Hierarchy**: Tooltip UI is created at runtime, not cluttering the scene
- **Reusability**: Same manager works across all scenes
- **Version Control**: Cleaner diffs with prefab references instead of scene UI

## Step-by-Step Creation

### 1. Create the Tooltip GameObject Structure

In Unity Editor:

1. **Create Empty GameObject**: `GameObject > Create Empty`
   - Name it: `TooltipCanvas`

2. **Add Canvas Component**:
   - Select `TooltipCanvas` GameObject
   - Add Component: `Canvas`
   - **Canvas Settings**:
     - Render Mode: `World Space`
     - Event Camera: Leave empty (will be set at runtime)

3. **Add Canvas Scaler Component**:
   - Add Component: `Canvas Scaler`
   - **Canvas Scaler Settings**:
     - UI Scale Mode: `World`
     - Dynamic Pixels Per Unit: `10`
     - Reference Pixels Per Unit: `100`

5. **Add Canvas Group**:
   - Add Component: `Canvas Group`
   - This will be used for fade in/out effects

6. **Set Canvas Transform**:
   - Position: `(0, 0, 0)`
   - Rotation: `(0, 0, 0)`
   - Scale: `(0.001, 0.001, 0.001)` - Critical for proper VR sizing

### 2. Create Background Panel

1. **Create Panel**: Right-click `TooltipCanvas` > `UI > Panel`
   - Name it: `BackgroundPanel`

2. **Configure RectTransform**:
   - Anchors: Middle Center (0.5, 0.5)
   - Pivot: (0.5, 0.5)
   - Width: `300`
   - Height: `150`
   - Position: `(0, 0, 0)`

3. **Configure Image Component**:
   - Color: Dark semi-transparent (e.g., RGBA: 30, 30, 30, 230)
   - Material: Leave as default or use UI/Default
   - Raycast Target: `False` (important - tooltips shouldn't block interactions)

### 3. Create Title Text

1. **Create TextMeshPro**: Right-click `BackgroundPanel` > `UI > Text - TextMeshPro`
   - Name it: `TitleText`
   - If prompted, import TMP Essentials

2. **Configure RectTransform**:
   - Anchors: Top Stretch (0, 1) to (1, 1)
   - Pivot: (0.5, 1)
   - Left: `10`
   - Right: `10`
   - Top: `10`
   - Height: `40`

3. **Configure TextMeshProUGUI**:
   - Text: "Tooltip Title"
   - Font Size: `28`
   - Font Style: `Bold`
   - Alignment: Center + Middle
   - Color: White or light color
   - Raycast Target: `False`

### 4. Create Description Text

1. **Create TextMeshPro**: Right-click `BackgroundPanel` > `UI > Text - TextMeshPro`
   - Name it: `DescriptionText`

2. **Configure RectTransform**:
   - Anchors: Stretch Stretch (0, 0) to (1, 1)
   - Pivot: (0.5, 0.5)
   - Left: `10`
   - Right: `10`
   - Top: `55`
   - Bottom: `10`

3. **Configure TextMeshProUGUI**:
   - Text: "Tooltip description goes here..."
   - Font Size: `20`
   - Font Style: `Normal`
   - Alignment: Center + Top
   - Color: Light gray (e.g., RGB: 200, 200, 200)
   - Overflow: Truncate or Wrap
   - Raycast Target: `False`

### 5. Configure Tooltip Prefab (No Manager Component Needed)

The TooltipCanvas prefab should NOT have the TooltipManager component attached.
The manager will instantiate this prefab at runtime.

**Important**: The prefab structure must have:
- Root GameObject with Canvas component
- CanvasGroup component on the root
- BackgroundPanel child GameObject
- TitleText child of BackgroundPanel (TextMeshProUGUI)
- DescriptionText child of BackgroundPanel (TextMeshProUGUI)

### 6. Create the Prefab

1. **Create Prefabs Folder** (if not exists):
   - In Project window: `Assets > Create > Folder`
   - Name it: `Prefabs`
   - Inside Prefabs, create subfolder: `UI`

2. **Save as Prefab**:
   - Drag `TooltipCanvas` from Hierarchy to `Assets/Prefabs/UI/` folder
   - This creates the prefab

### 7. Setup TooltipManager in Scene

1. **Create TooltipManager GameObject**:
   - In Hierarchy: `GameObject > Create Empty`
   - Name it: `TooltipManager`
   - Position at world origin: (0, 0, 0)

2. **Add TooltipManager Component**:
   - Select `TooltipManager` GameObject
   - Add Component: `TooltipManager` (from Scripts/UI folder)

3. **Assign Prefab Reference**:
   - In TooltipManager component, find `Tooltip Prefab` field
   - Drag the `TooltipCanvas` prefab from `Assets/Prefabs/UI/`
   - DO NOT place the prefab directly in the scene

4. **Configure Settings**:
   - **Basic Settings:**
     - Fade Speed: `8`
     - Vertical Offset: `0.3`
     - Follow Speed: `5`
     - Hide Delay: `0.2`
     - Use Stable Category Positioning: `true` (tooltips stay at first item's position)

   - **Positioning Mode (New):**
     - Use Optimal Positioning: `true` (recommended for VR)
     - Min Distance From Camera: `1.0` meters
     - Max Distance From Camera: `2.0` meters
     - Position Along Ray: `0.6` (60% toward object)

   - **Distance Scaling (Optional):**
     - Use Distance Scaling: `false` (enable for consistent perceived size)
     - Base Scale: `0.001`
     - Min Scale Multiplier: `0.5`

**Note**: The tooltip UI will be instantiated automatically when the scene starts. You don't need to manually place the tooltip prefab in the scene.

## Creating Tooltip Data Assets

1. **Create Tooltip Data Folder**:
   - In Project: `Assets > Create > Folder`
   - Name it: `Resources/Tooltips`

2. **Create Category Tooltip Data**:
   - Right-click in `Resources/Tooltips` folder
   - Select: `Create > DarkPattern > Tooltip Data`
   - Name it appropriately (e.g., `Grocery_Tooltip`)

3. **Configure Tooltip Data**:
   - Category ID: Match your category ID (e.g., `1`)
   - Title: "Grocery Items"
   - Description: "Fresh produce and food items"

4. **Assign to TooltipManager**:
   - Select `TooltipManager` GameObject in scene
   - In TooltipManager component, expand `Category Tooltips`
   - Add element and drag your Tooltip Data asset

## Testing the System

### Quick Test Setup:

1. **Ensure Meta Interaction Rig is Setup**:
   - Your scene should have the Meta **Interaction Rig** building block (e.g. `[BuildingBlock] OVRInteractionComprehensive`)
   - Controllers in that rig provide the ray-based interaction

2. **Test with an Item**:
   - Select any `Item` GameObject
   - Ensure it has a `Collider` component (Box/Mesh/etc.)
   - In Play Mode, Meta's ray controllers should highlight the item and show a tooltip on hover (driven by `RayInteractable` added at runtime)

3. **Test Proximity Trigger** (Optional):
   - Add `ProximityTooltipTrigger` component to an item
   - Set Trigger Radius: `2.5`
   - Walk near the item in VR
   - Tooltip should appear when in range

4. **Test with TooltipManagerTest Script**:
   - Create an empty GameObject
   - Add `TooltipManagerTest` component
   - Play the scene
   - Use keyboard shortcuts to test:
     - Press `T` to show tooltip
     - Press `H` to hide tooltip
     - Press `E` to toggle enabled state
   - Check console for debug messages

### Troubleshooting:

**Tooltip not appearing:**
- Check TooltipManager GameObject exists in scene
- Verify Tooltip Prefab is assigned in TooltipManager component
- Check console for errors about missing prefab or components
- Verify Canvas Render Mode is "World Space" in the prefab
- Check Canvas scale is 0.001 in the prefab
- Verify category IDs match between items and tooltip data

**Prefab instantiation errors:**
- Ensure prefab has correct hierarchy: Canvas > BackgroundPanel > TitleText/DescriptionText
- Verify all text components use TextMeshProUGUI, not legacy Text
- Check that Canvas and CanvasGroup components exist on root GameObject

**Text not readable:**
- Increase font size in TextMeshPro components
- Adjust Canvas scale if needed
- Check distance from camera (should be 1.5-2.5m)

**Tooltip blocking interactions:**
- Ensure all UI elements have Raycast Target = False

## Performance Optimization

- Keep text short (max 2-3 lines description)
- Use simple background (no complex materials)
- Single shared tooltip instance (no pooling needed)
- Canvas disabled when alpha = 0

## Positioning Modes

The TooltipManager supports two positioning modes:

### 1. **Classic Positioning** (Original behavior)
- Tooltip appears directly at the object's world position
- Vertical offset applied (default 0.3m)
- Can appear behind objects or too far to read
- Good for non-VR or when items are always in view

### 2. **Optimal Positioning** (Recommended for VR)
- Tooltip appears **between camera and object** at optimal distance
- Always at readable distance (1-2 meters from camera by default)
- Never behind objects - always between user and target
- Position calculated as percentage along ray from camera to object
- Settings:
  - `Min Distance From Camera`: Closest tooltip can appear (default 1.0m)
  - `Max Distance From Camera`: Furthest tooltip can appear (default 2.0m)
  - `Position Along Ray`: Where along the camera-to-object ray (0.6 = 60% toward object)

### Distance-Based Scaling
Optional feature to maintain consistent perceived tooltip size:
- When enabled, tooltip scales based on distance from camera
- Ensures readability regardless of actual distance
- Useful when tooltips can appear at varying distances

## Notes

- The system automatically handles:
  - Billboard rotation (always faces camera)
  - Smooth position following
  - Fade in/out animations
  - Category vs item priority
  - Multiple hover tracking
  - **Optimal positioning between camera and object (new)**
  - **Distance-based scaling for consistent size (new)**

- You can customize:
  - Colors and fonts in the prefab
  - Fade speeds in TooltipManager
  - Trigger distances in ProximityTooltipTrigger
  - Per-item custom tooltips in Item component
  - **Positioning mode (classic vs optimal)**
  - **Distance ranges for optimal positioning**
