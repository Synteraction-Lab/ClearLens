NAVIGATION PATH SYSTEM - SETUP INSTRUCTIONS
============================================

## Quick Setup (5 steps)

1. CREATE THE PATH MATERIAL:
   - In Unity, right-click in Project window > Create > Material
   - Name it "PathFlowMaterial"
   - Set Shader to: Custom/URP/GroundPathFlow
   - Configure colors:
     * Base Color: Light blue with 50% alpha (0.5, 0.7, 1.0, 0.5)
     * Highlight Color: Bright white with 90% alpha (1.0, 1.0, 1.0, 0.9)
   - Set Flow Speed: 0.5
   - Set Highlight Width: 0.15

2. ADD NAVIGATION MANAGER:
   - Create empty GameObject in scene
   - Name it "NavigationManager"
   - Add NavigationManager script component
   - Assign the PathFlowMaterial to "Default Path Material" field

3. CONFIGURE LINE RENDERER SETTINGS (Optional):
   - If you want to adjust path appearance, modify these in NavigationPath script:
     * Path Width: 0.1 (10cm wide line)
     * Path Height Offset: 0.02 (2cm above ground)
     * Hide Distance: 2.0 (hides when within 2 meters)

4. ENSURE NAVMESH IS BAKED:
   - Your scene already has NavMesh baked (NavMesh-Floor.asset)
   - If you modify the scene, rebake: Window > AI > Navigation

5. TEST THE SYSTEM:
   - In Play Mode, open Console
   - Test commands in Console or script:

## Usage Examples

// Navigate to a specific item
Item targetItem = GameObject.Find("Milk_Item").GetComponent<Item>();
NavigationManager.Instance.ShowPathToItem(targetItem);

// Navigate to a position
Vector3 targetPos = new Vector3(10, 0, 15);
NavigationManager.Instance.ShowPathToPosition(targetPos);

// Navigate to item by name (searches scene)
NavigationManager.Instance.ShowPathToItemByName("bread");

// Navigate to random item in category
NavigationManager.Instance.ShowPathToCategoryItem(1); // Category ID 1

// Hide current path
NavigationManager.Instance.HidePath();

// Check if path is active
bool isActive = NavigationManager.Instance.IsPathActive();

## Integration with Item System

The navigation system automatically integrates with your existing ItemManager:

// Example: Navigate to highlighted category
ItemManager.Instance.SetActiveCategory(2); // Highlight category 2
NavigationManager.Instance.ShowPathToCategoryItem(2); // Navigate to item in category

## VR-Specific Notes

The system automatically detects and uses the OVRCameraRig for VR:
- Player position is tracked from CenterEyeAnchor
- Path starts from player's current position
- Auto-hides when player walks close to destination

## Customization Options

SHADER PROPERTIES (in material):
- Base Color: The main path color
- Highlight Color: The animated highlight color
- Flow Speed: How fast the highlight moves (0.5 = 2 seconds per cycle)
- Highlight Width: Width of the moving highlight (0.05 to 0.5)

PATH BEHAVIOR (NavigationPath component):
- Path Width: Line thickness in meters
- Path Height Offset: Height above ground (prevent z-fighting)
- Hide Distance: Distance to destination when path auto-hides
- Fade Speed: How quickly path fades in/out

## Troubleshooting

ISSUE: Path not showing
- Check Console for errors
- Ensure NavMesh is baked (Window > AI > Navigation)
- Verify material is assigned to NavigationManager
- Check that player transform is found (see Console logs)

ISSUE: Path appears but no animation
- Ensure shader is set to Custom/URP/GroundPathFlow
- Check Flow Speed is not 0
- Verify material has both Base and Highlight colors set

ISSUE: Path floating above ground
- Reduce Path Height Offset in NavigationPath (try 0.01)
- Ensure NavMesh is properly baked to ground level

ISSUE: Can't find player in VR
- Ensure OVRCameraRig GameObject is named exactly "OVRCameraRig"
- Or manually set player: NavigationManager.Instance.SetPlayerTransform(yourTransform)

## Testing in Editor

Use the Navigation Test tool from the menu:
1. Open from menu: DarkPattern > Tests > Navigation Test
2. The tool provides comprehensive testing capabilities:
   - Quick navigation tests (random item, clear path)
   - Item selection with dropdown
   - Category-based navigation
   - Custom position navigation
   - Path visualization in Scene view
   - Test scenarios (farthest/nearest item, category tour)
   - System diagnostics

For quick testing without VR:
1. Add a standard Camera to scene if not present
2. The system will use Camera.main as player position
3. Move camera in Scene view during Play Mode to test auto-hide

## Performance Notes

- Single LineRenderer instance (no pooling needed)
- Path calculated once (static, no per-frame updates)
- Shader-based animation (zero CPU cost)
- Automatic cleanup when reaching destination
- Suitable for mobile VR (Quest optimization)