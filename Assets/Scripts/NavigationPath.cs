using UnityEngine;
using UnityEngine.AI;
using System.Collections.Generic;

public class NavigationPath : MonoBehaviour
{
    [Header("Path Rendering")]
    [SerializeField] private Material pathMaterial;
    [SerializeField] private float pathWidth = 0.1f;
    [SerializeField] private float pathHeightOffset = 0.05f; // Slight offset to prevent z-fighting
    [SerializeField] private int cornerVertices = 5;
    [SerializeField] private int capVertices = 5;

    [Header("Path Start Guidance")]
    [SerializeField] private bool pathStartsInFrontOfPlayer = false;
    [SerializeField] private float pathFrontStartDistance = 1.0f;
    [SerializeField] private float pathBehindTurnThresholdDegrees = 100f;
    [SerializeField] private float pathTurnCueDistance = 1.0f;

    [Header("Auto-Hide Settings")]
    [SerializeField] private float hideDistance = 2.0f;
    [SerializeField] private float fadeSpeed = 2.0f;

    private LineRenderer lineRenderer;
    private NavMeshPath navPath;
    private Vector3 currentDestination;
    private Transform playerTransform;
    private bool isPathActive;
    private const float BaseAlpha = 0.75f;
    private float currentAlpha = 0f;
    private MaterialPropertyBlock propertyBlock;
    private readonly List<Vector3> fixedStartGuidancePoints = new List<Vector3>();

    // Performance optimization
    private float lastPathUpdate = 0f;
    private const float PATH_UPDATE_INTERVAL = 0.1f; // Max 10 updates per second
    private const float START_SAMPLE_RADIUS = 2.0f;
    private const float DESTINATION_SAMPLE_RADIUS = 10.0f;
    private const float POINT_DUPLICATE_THRESHOLD_SQR = 0.0001f;
    private const int TURN_CUE_SEGMENTS = 3;

    // Events for destination arrival
    public event System.Action<Vector3> OnDestinationReached;
    public event System.Action<Vector3> OnDestinationApproaching;

    // Track whether we've triggered the reached event
    private bool hasTriggeredReachedEvent = false;

    // Shader property IDs for efficient access
    private static readonly int BaseColorID = Shader.PropertyToID("_BaseColor");

    private void Awake()
    {
        SetupLineRenderer();
        navPath = new NavMeshPath();
        propertyBlock = new MaterialPropertyBlock();
    }

    private void SetupLineRenderer()
    {
        lineRenderer = GetComponent<LineRenderer>();
        if (lineRenderer == null)
        {
            lineRenderer = gameObject.AddComponent<LineRenderer>();
        }

        lineRenderer.startWidth = pathWidth;
        lineRenderer.endWidth = pathWidth;
        lineRenderer.numCornerVertices = cornerVertices;
        lineRenderer.numCapVertices = capVertices;
        lineRenderer.alignment = LineAlignment.View;
        lineRenderer.useWorldSpace = true;

        if (pathMaterial != null)
        {
            lineRenderer.material = pathMaterial;
        }
        else if (lineRenderer.sharedMaterial != null)
        {
            pathMaterial = lineRenderer.sharedMaterial;
        }

        lineRenderer.enabled = false;
    }

    internal void ApplyPathMaterial(Material material)
    {
        pathMaterial = material;

        if (lineRenderer == null)
        {
            SetupLineRenderer();
        }

        if (lineRenderer != null && material != null)
        {
            lineRenderer.material = material;
        }
    }

    internal void SetPathHeightOffset(float offset)
    {
        pathHeightOffset = Mathf.Max(0f, offset);
    }

    internal void SetPathStartGuidance(bool startsInFrontOfPlayer, float frontStartDistance, float behindTurnThresholdDegrees, float turnCueDistance)
    {
        pathStartsInFrontOfPlayer = startsInFrontOfPlayer;
        pathFrontStartDistance = Mathf.Max(0f, frontStartDistance);
        pathBehindTurnThresholdDegrees = Mathf.Clamp(behindTurnThresholdDegrees, 0f, 180f);
        pathTurnCueDistance = Mathf.Max(0f, turnCueDistance);
    }

    public void SetDestination(Vector3 destination, Transform player = null)
    {
        hasTriggeredReachedEvent = false; // Reset for new destination
        fixedStartGuidancePoints.Clear();

        if (DarkPattern.Scenarios.ScenarioPlaybackClock.ScaledTime - lastPathUpdate < PATH_UPDATE_INTERVAL)
            return;

        lastPathUpdate = DarkPattern.Scenarios.ScenarioPlaybackClock.ScaledTime;

        if (player)
        {
            playerTransform = player;
        }

        if (!playerTransform)
        {
            // Try to find OVR camera rig first (for VR)
            GameObject ovrRig = GameObject.Find("OVRCameraRig");
            if (ovrRig)
            {
                Transform centerEye = ovrRig.transform.Find("TrackingSpace/CenterEyeAnchor");
                playerTransform = centerEye != null ? centerEye : ovrRig.transform;
            }
            else
            {
                // Fallback to main camera
                Camera mainCam = Camera.main;
                if (mainCam)
                {
                    playerTransform = mainCam.transform;
                    Debug.LogWarning("Navigation Path: Falling back to main camera");
                }
            }
        }

        // Calculate path from player position to destination
        if (!playerTransform)
        {
            Debug.LogWarning("NavigationPath: No player transform found. Cannot calculate path.");
            return;
        }

        Vector3 startPosition = playerTransform.position;
        Vector3 playerForward = playerTransform.forward;

        // Store original destination for distance checking (keeps elevated position)
        currentDestination = destination;

        // Project both start and destination onto NavMesh
        NavMeshHit navHit;
        Vector3 walkableDestination = destination;

        // Project destination (larger radius for elevated items like shelf items)
        if (NavMesh.SamplePosition(destination, out navHit, DESTINATION_SAMPLE_RADIUS, NavMesh.AllAreas))
        {
            walkableDestination = navHit.position;
            Debug.Log($"NavigationPath: Projected {destination} to ground at {walkableDestination}");
        }
        else
        {
            Debug.LogWarning($"NavigationPath: No NavMesh found within 10 units of {destination}");
            HidePath();
            return;
        }

        Vector3 walkableStart = ResolveWalkableStart(startPosition, playerForward, walkableDestination);

        // Calculate path using projected positions
        if (NavMesh.CalculatePath(walkableStart, walkableDestination, NavMesh.AllAreas, navPath))
        {
            if (navPath.status == NavMeshPathStatus.PathComplete)
            {
                UpdateLineRenderer();
                isPathActive = true;
                lineRenderer.enabled = true;
            }
            else if (navPath.status == NavMeshPathStatus.PathPartial)
            {
                // Still show partial path
                UpdateLineRenderer();
                isPathActive = true;
                lineRenderer.enabled = true;
                Debug.LogWarning("NavigationPath: Only partial path found to destination.");
            }
            else
            {
                Debug.LogWarning("NavigationPath: No valid path found to destination.");
                HidePath();
            }
        }
        else
        {
            Debug.LogWarning("NavigationPath: Failed to calculate path.");
            HidePath();
        }
    }

    private void UpdateLineRenderer()
    {
        if (navPath == null || navPath.corners.Length == 0)
        {
            return;
        }

        var pathPoints = new List<Vector3>();

        foreach (var guidancePoint in fixedStartGuidancePoints)
        {
            AddProjectedRenderPoint(pathPoints, guidancePoint);
        }

        foreach (var corner in navPath.corners)
        {
            AddProjectedRenderPoint(pathPoints, corner);
        }

        if (pathPoints.Count == 0)
        {
            return;
        }

        lineRenderer.positionCount = pathPoints.Count;
        lineRenderer.SetPositions(pathPoints.ToArray());

        // Set up UV mapping for shader animation
        // This ensures the highlight flows from start to end
        float totalLength = CalculatePathLength(pathPoints);
        float currentLength = 0f;

        if (pathPoints.Count > 1 && totalLength > Mathf.Epsilon)
        {
            AnimationCurve curve = new AnimationCurve();
            for (int i = 0; i < pathPoints.Count; i++)
            {
                if (i > 0)
                {
                    currentLength += Vector3.Distance(pathPoints[i - 1], pathPoints[i]);
                }
                float t = currentLength / totalLength;
                curve.AddKey(new Keyframe(i / (float)(pathPoints.Count - 1), t));
            }
        }
        lineRenderer.textureMode = LineTextureMode.DistributePerSegment;

        // Simplify path if too many points
        if (lineRenderer.positionCount > 40)
        {
            lineRenderer.Simplify(0.1f);
            Debug.Log($"NavigationPath: Simplified path from {pathPoints.Count} to {lineRenderer.positionCount} points");
        }
    }

    private Vector3 ResolveWalkableStart(Vector3 startPosition, Vector3 playerForward, Vector3 walkableDestination)
    {
        if (!pathStartsInFrontOfPlayer || pathFrontStartDistance <= 0f)
        {
            return ProjectStartPosition(startPosition);
        }

        Vector3 planarForward = FlattenPlanar(playerForward);
        if (planarForward.sqrMagnitude < Mathf.Epsilon)
        {
            planarForward = FlattenPlanar(walkableDestination - startPosition);
        }

        if (planarForward.sqrMagnitude < Mathf.Epsilon)
        {
            planarForward = Vector3.forward;
        }
        else
        {
            planarForward.Normalize();
        }

        Vector3 rawFrontStart = startPosition + planarForward * pathFrontStartDistance;
        float frontSampleRadius = Mathf.Max(START_SAMPLE_RADIUS, pathFrontStartDistance + 1f);

        if (!TrySampleNavMesh(rawFrontStart, frontSampleRadius, out Vector3 walkableStart))
        {
            fixedStartGuidancePoints.Clear();
            return ProjectStartPosition(startPosition);
        }

        fixedStartGuidancePoints.Add(walkableStart);
        AddTurnCuePoints(startPosition, planarForward, walkableDestination, ref walkableStart);
        return walkableStart;
    }

    private Vector3 ProjectStartPosition(Vector3 startPosition)
    {
        return TrySampleNavMesh(startPosition, START_SAMPLE_RADIUS, out Vector3 walkableStart)
            ? walkableStart
            : startPosition;
    }

    private void AddTurnCuePoints(Vector3 startPosition, Vector3 planarForward, Vector3 walkableDestination, ref Vector3 routeStart)
    {
        if (pathTurnCueDistance <= 0f)
        {
            return;
        }

        Vector3 destinationDirection = FlattenPlanar(walkableDestination - startPosition);
        if (destinationDirection.sqrMagnitude < Mathf.Epsilon)
        {
            return;
        }

        destinationDirection.Normalize();
        float angleToDestination = Vector3.Angle(planarForward, destinationDirection);
        if (angleToDestination <= pathBehindTurnThresholdDegrees)
        {
            return;
        }

        float signedAngle = Vector3.SignedAngle(planarForward, destinationDirection, Vector3.up);
        float turnDirection = signedAngle < 0f ? -1f : 1f;
        float cueRadius = Mathf.Max(pathFrontStartDistance, pathTurnCueDistance);
        float cueSampleRadius = Mathf.Max(START_SAMPLE_RADIUS, cueRadius + 1f);

        for (int i = 1; i <= TURN_CUE_SEGMENTS; i++)
        {
            float t = i / (float)TURN_CUE_SEGMENTS;
            float cueAngle = angleToDestination * t * turnDirection;
            Vector3 cueDirection = Quaternion.AngleAxis(cueAngle, Vector3.up) * planarForward;
            Vector3 rawCuePoint = startPosition + cueDirection.normalized * cueRadius;

            if (TrySampleNavMesh(rawCuePoint, cueSampleRadius, out Vector3 walkableCuePoint))
            {
                fixedStartGuidancePoints.Add(walkableCuePoint);
                routeStart = walkableCuePoint;
            }
        }
    }

    private void AddProjectedRenderPoint(List<Vector3> pathPoints, Vector3 point)
    {
        NavMeshHit hit;
        Vector3 renderPoint = NavMesh.SamplePosition(point, out hit, 1.0f, NavMesh.AllAreas)
            ? hit.position
            : point;

        renderPoint += Vector3.up * pathHeightOffset;

        if (pathPoints.Count > 0 && (pathPoints[pathPoints.Count - 1] - renderPoint).sqrMagnitude <= POINT_DUPLICATE_THRESHOLD_SQR)
        {
            return;
        }

        pathPoints.Add(renderPoint);
    }

    private static bool TrySampleNavMesh(Vector3 position, float radius, out Vector3 walkablePosition)
    {
        NavMeshHit hit;
        if (NavMesh.SamplePosition(position, out hit, radius, NavMesh.AllAreas))
        {
            walkablePosition = hit.position;
            return true;
        }

        walkablePosition = position;
        return false;
    }

    private static Vector3 FlattenPlanar(Vector3 vector)
    {
        vector.y = 0f;
        return vector;
    }

    private float CalculatePathLength(List<Vector3> points)
    {
        float length = 0f;
        for (int i = 1; i < points.Count; i++)
        {
            length += Vector3.Distance(points[i - 1], points[i]);
        }
        return length;
    }

    private void Update()
    {
        if (!isPathActive)
        {
            return;
        }

        // Check distance to destination for auto-hide
        if (!playerTransform) return;
        var distanceToDestination = Vector3.Distance(playerTransform.position, currentDestination);

        if (distanceToDestination <= hideDistance)
        {
            // Trigger approaching event once
            if (!hasTriggeredReachedEvent)
            {
                OnDestinationApproaching?.Invoke(currentDestination);
            }

            // Start fading out
            currentAlpha = Mathf.Lerp(currentAlpha, 0f, fadeSpeed * DarkPattern.Scenarios.ScenarioPlaybackClock.Delta);

            // Update material alpha using PropertyBlock (no memory allocation)
            if (propertyBlock != null && pathMaterial != null)
            {
                lineRenderer.GetPropertyBlock(propertyBlock);
                Color color = pathMaterial.GetColor(BaseColorID);
                color.a = currentAlpha * BaseAlpha;
                propertyBlock.SetColor(BaseColorID, color);
                lineRenderer.SetPropertyBlock(propertyBlock);
            }

            // Trigger reached event when fully faded
            if (currentAlpha < 0.01f && !hasTriggeredReachedEvent)
            {
                hasTriggeredReachedEvent = true;
                OnDestinationReached?.Invoke(currentDestination);
            }

            // Hide completely when faded
            if (currentAlpha < 0.01f)
            {
                HidePath();
            }
        }
        else
        {
            // Fade in when far from destination
            currentAlpha = Mathf.Lerp(currentAlpha, 1f, fadeSpeed * DarkPattern.Scenarios.ScenarioPlaybackClock.Delta);

            // Update material alpha using PropertyBlock (no memory allocation)
            if (propertyBlock != null && pathMaterial != null)
            {
                lineRenderer.GetPropertyBlock(propertyBlock);
                Color color = pathMaterial.GetColor(BaseColorID);
                color.a = currentAlpha * BaseAlpha;
                propertyBlock.SetColor(BaseColorID, color);
                lineRenderer.SetPropertyBlock(propertyBlock);
            }
        }
    }

    public void HidePath()
    {
        isPathActive = false;
        lineRenderer.enabled = false;
        currentAlpha = 0f;
        hasTriggeredReachedEvent = false; // Reset for next navigation
    }

    public bool IsActive()
    {
        return isPathActive;
    }

    public Vector3 GetDestination()
    {
        return currentDestination;
    }
}
