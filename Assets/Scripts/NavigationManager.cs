using UnityEngine;

public class NavigationManager : MonoBehaviour
{
    private static NavigationManager instance;
    public static NavigationManager Instance
    {
        get
        {
            if (instance == null)
            {
                instance = FindObjectOfType<NavigationManager>();
                if (instance == null)
                {
                    GameObject go = new GameObject("NavigationManager");
                    instance = go.AddComponent<NavigationManager>();
                }
            }
            return instance;
        }
    }

    [Header("Navigation Settings")]
    [SerializeField] private GameObject navigationPathPrefab;
    [SerializeField] private Material defaultPathMaterial;
    [Tooltip("Vertical offset in meters applied to the rendered navigation line above the NavMesh ground.")]
    [SerializeField, Min(0f)] private float pathHeightOffset = 0.05f;
    [Tooltip("If enabled, navigation lines begin at a fixed point in front of the player when triggered.")]
    [SerializeField] private bool pathStartsInFrontOfPlayer = false;
    [Tooltip("Forward distance in meters used when starting the navigation line in front of the player.")]
    [SerializeField, Min(0f)] private float pathFrontStartDistance = 1.0f;
    [Tooltip("Angle from the player's facing direction that counts as a behind-player destination.")]
    [SerializeField, Range(0f, 180f)] private float pathBehindTurnThresholdDegrees = 100f;
    [Tooltip("Radius in meters used for the fixed left/right turn cue before joining the NavMesh route.")]
    [SerializeField, Min(0f)] private float pathTurnCueDistance = 1.0f;

    [Header("Destination Marker")]
    [SerializeField] private GameObject destinationMarkerPrefab; // Optional prefab
    [SerializeField] private bool showDestinationMarker = true;
    [SerializeField] private float markerHeightOffset = 0.1f; // Minimal offset to avoid z-fighting
    [SerializeField] private DestinationMarkerSettings destinationMarkerSettings = new DestinationMarkerSettings();

    private NavigationPath currentPath;
    private Transform playerTransform;
    private GameObject currentMarker;

    public Transform PlayerTransform
    {
        get
        {
            if (playerTransform == null)
            {
                FindPlayerTransform();
            }

            return playerTransform;
        }
    }

    // Event relay for scenarios
    public event System.Action<Vector3> OnDestinationReached;

    private void Awake()
    {
        // Singleton pattern
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);

        // Find player transform
        FindPlayerTransform();
    }

    private void FindPlayerTransform()
    {
        // Try to find OVR camera rig first (for VR)
        GameObject ovrRig = GameObject.Find("OVRCameraRig");
        if (ovrRig != null)
        {
            Transform centerEye = ovrRig.transform.Find("TrackingSpace/CenterEyeAnchor");
            playerTransform = centerEye != null ? centerEye : ovrRig.transform;
            Debug.Log("NavigationManager: Found VR player at " + playerTransform.name);
        }
        else
        {
            // Fallback to main camera
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                playerTransform = mainCam.transform;
                Debug.Log("NavigationManager: Using main camera as player transform");
            }
            else
            {
                Debug.LogWarning("NavigationManager: No player transform found");
            }
        }
    }

    private NavigationPath GetOrCreatePath()
    {
        if (currentPath == null)
        {
            // Create from prefab if available
            if (navigationPathPrefab != null)
            {
                GameObject pathObj = Instantiate(navigationPathPrefab);
                pathObj.name = "NavigationPath";
                currentPath = pathObj.GetComponent<NavigationPath>();
            }
            else
            {
                // Create new GameObject with NavigationPath component
                GameObject pathObj = new GameObject("NavigationPath");
                currentPath = pathObj.AddComponent<NavigationPath>();

                // Set default material if available
                if (defaultPathMaterial != null)
                {
                    currentPath.ApplyPathMaterial(defaultPathMaterial);
                }
            }

            // Subscribe to path events
            currentPath.OnDestinationReached += HandleDestinationReached;
            currentPath.OnDestinationApproaching += HandleDestinationApproaching;
        }

        if (currentPath != null)
        {
            currentPath.SetPathHeightOffset(pathHeightOffset);
            currentPath.SetPathStartGuidance(
                pathStartsInFrontOfPlayer,
                pathFrontStartDistance,
                pathBehindTurnThresholdDegrees,
                pathTurnCueDistance);
        }

        return currentPath;
    }

    /// <summary>
    /// Shows a navigation path to a specific item in the scene
    /// </summary>
    public void ShowPathToItem(Item targetItem)
    {
        if (targetItem == null)
        {
            Debug.LogWarning("NavigationManager: Cannot navigate to null item");
            return;
        }

        // Get the item's position
        Vector3 targetPosition = targetItem.transform.position;

        // Show path to this position
        ShowPathToPosition(targetPosition);

        Debug.Log($"NavigationManager: Showing path to item at {targetPosition}");
    }

    /// <summary>
    /// Shows a navigation path to a specific world position
    /// </summary>
    public void ShowPathToPosition(Vector3 position)
    {
        // Ensure we have a player transform
        if (playerTransform == null)
        {
            FindPlayerTransform();
            if (playerTransform == null)
            {
                Debug.LogError("NavigationManager: Cannot show path - no player transform found");
                return;
            }
        }

        // Get or create the navigation path
        NavigationPath path = GetOrCreatePath();

        // Set the destination
        path.SetDestination(position, playerTransform);

        // Create destination marker
        CreateDestinationMarker(position);

        Debug.Log($"NavigationManager: Navigation path set to position {position}");
    }

    /// <summary>
    /// Shows a navigation path to a specific transform
    /// </summary>
    public void ShowPathToTransform(Transform target)
    {
        if (target == null)
        {
            Debug.LogWarning("NavigationManager: Cannot navigate to null transform");
            return;
        }

        ShowPathToPosition(target.position);
    }

    /// <summary>
    /// Shows a navigation path to a specific scene object.
    /// </summary>
    public void ShowPathToGameObject(GameObject target)
    {
        if (target == null)
        {
            Debug.LogWarning("NavigationManager: Cannot navigate to null GameObject");
            return;
        }

        ShowPathToTransform(target.transform);
    }

    /// <summary>
    /// Hides the current navigation path
    /// </summary>
    public void HidePath()
    {
        if (currentPath != null)
        {
            currentPath.HidePath();
            Debug.Log("NavigationManager: Path hidden");
        }

        // Cleanup marker if navigation is manually cancelled
        if (currentMarker != null)
        {
            Destroy(currentMarker);
            currentMarker = null;
        }
    }

    /// <summary>
    /// Returns whether a navigation path is currently active
    /// </summary>
    public bool IsPathActive()
    {
        return currentPath != null && currentPath.IsActive();
    }

    /// <summary>
    /// Gets the current destination of the active path
    /// </summary>
    public Vector3? GetCurrentDestination()
    {
        if (currentPath != null && currentPath.IsActive())
        {
            return currentPath.GetDestination();
        }
        return null;
    }

    /// <summary>
    /// Updates the player transform (useful if the player object changes)
    /// </summary>
    public void SetPlayerTransform(Transform player)
    {
        playerTransform = player;
        Debug.Log($"NavigationManager: Player transform updated to {player.name}");
    }

    public void SetPathHeightOffset(float offset)
    {
        pathHeightOffset = Mathf.Max(0f, offset);

        if (currentPath != null)
        {
            currentPath.SetPathHeightOffset(pathHeightOffset);
        }
    }

    public void SetPathStartGuidance(bool startsInFrontOfPlayer, float frontStartDistance, float behindTurnThresholdDegrees, float turnCueDistance)
    {
        pathStartsInFrontOfPlayer = startsInFrontOfPlayer;
        pathFrontStartDistance = Mathf.Max(0f, frontStartDistance);
        pathBehindTurnThresholdDegrees = Mathf.Clamp(behindTurnThresholdDegrees, 0f, 180f);
        pathTurnCueDistance = Mathf.Max(0f, turnCueDistance);

        if (currentPath != null)
        {
            currentPath.SetPathStartGuidance(
                pathStartsInFrontOfPlayer,
                pathFrontStartDistance,
                pathBehindTurnThresholdDegrees,
                pathTurnCueDistance);
        }
    }

    /// <summary>
    /// Convenience method to navigate to a specific item by finding it in the scene
    /// </summary>
    public void ShowPathToItemByName(string itemName)
    {
        Item[] allItems = FindObjectsOfType<Item>();
        foreach (Item item in allItems)
        {
            if (item.gameObject.name.ToLower().Contains(itemName.ToLower()))
            {
                ShowPathToItem(item);
                return;
            }
        }

        Debug.LogWarning($"NavigationManager: No item found with name containing '{itemName}'");
    }

    /// <summary>
    /// Shows path to a random item in a specific category
    /// </summary>
    public void ShowPathToCategoryItem(int categoryId)
    {
        // Integration with ItemManager
        if (ItemManager.Instance != null)
        {
            var categoryItems = ItemManager.Instance.GetItemsByCategory(categoryId);
            if (categoryItems != null && categoryItems.Count > 0)
            {
                // Pick a random item from the category
                int randomIndex = Random.Range(0, categoryItems.Count);
                ShowPathToItem(categoryItems[randomIndex]);
            }
            else
            {
                Debug.LogWarning($"NavigationManager: No items found in category {categoryId}");
            }
        }
        else
        {
            Debug.LogWarning("NavigationManager: ItemManager not found");
        }
    }


    private void OnDestroy()
    {
        if (currentPath != null)
        {
            // Unsubscribe from events
            currentPath.OnDestinationReached -= HandleDestinationReached;
            currentPath.OnDestinationApproaching -= HandleDestinationApproaching;

            Destroy(currentPath.gameObject);
        }

        // Cleanup marker
        if (currentMarker != null)
        {
            Destroy(currentMarker);
        }
    }

    private void HandleDestinationApproaching(Vector3 destination)
    {
        Debug.Log($"NavigationManager: Player approaching destination at {destination}");
    }

    private void HandleDestinationReached(Vector3 destination)
    {
        Debug.Log($"NavigationManager: Player reached destination at {destination}");

        // Relay event to external listeners (scenarios)
        OnDestinationReached?.Invoke(destination);

        // Mark current marker for destruction
        if (currentMarker != null)
        {
            var markerComponent = currentMarker.GetComponent<DestinationMarker>();
            if (markerComponent != null)
            {
                markerComponent.OnDestinationReached();
            }
        }
    }

    private void CreateDestinationMarker(Vector3 position)
    {
        // Cleanup existing marker
        if (currentMarker != null)
        {
            Destroy(currentMarker);
        }

        if (!showDestinationMarker) return;

        // IMPORTANT: Project position onto NavMesh to get ground-level position where line actually ends
        UnityEngine.AI.NavMeshHit navHit;
        Vector3 groundPosition = position;
        if (UnityEngine.AI.NavMesh.SamplePosition(position, out navHit, 10.0f, UnityEngine.AI.NavMesh.AllAreas))
        {
            groundPosition = navHit.position;
            Debug.Log($"NavigationManager: Projected marker from {position} to ground at {groundPosition}");
        }
        else
        {
            Debug.LogWarning($"NavigationManager: Could not project marker position to NavMesh, using original position");
        }

        // Create marker (prefab or procedural)
        if (destinationMarkerPrefab != null)
        {
            currentMarker = Instantiate(destinationMarkerPrefab);
        }
        else
        {
            currentMarker = DestinationMarker.CreateSimpleSphereMarker();
        }

        // Add and initialize DestinationMarker component
        DestinationMarker marker = currentMarker.GetComponent<DestinationMarker>();
        if (marker == null)
        {
            marker = currentMarker.AddComponent<DestinationMarker>();
        }

        // Apply settings from the manager so prefab visuals/scale/animation are honored
        marker.ApplySettings(destinationMarkerSettings);

        // Position marker at ground level where the navigation line ends
        // Use minimal offset to ensure it's visually on the ground
        Vector3 markerPosition = groundPosition + Vector3.up * markerHeightOffset; // Small offset to avoid z-fighting
        marker.Initialize(markerPosition, playerTransform, 2.0f); // Use hideDistance value

        Debug.Log($"NavigationManager: Created destination marker at ground position {groundPosition} with final position {markerPosition}");
    }
}
