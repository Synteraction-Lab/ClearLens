using UnityEngine;

[System.Serializable]
public class DestinationMarkerSettings
{
    public float markerScale = 0.35f;
    public Color lineColor = Color.white;
    public float lineWidth = 0.035f;
    [Range(8, 128)] public int ringSegments = 32;
    public DestinationMarker.MarkerShape shape = DestinationMarker.MarkerShape.Cube;
    public bool applyMarkerScale = true;
    public bool rotateInPlace = false;
    public float rotationSpeed = 45f;
}

public class DestinationMarker : MonoBehaviour
{
    public enum MarkerShape
    {
        SphereRings,
        Cone,
        Cube
    }

    [Header("Marker Settings")]
    [SerializeField] private float markerScale = 0.35f;
    [SerializeField] private Color lineColor = Color.white;
    [SerializeField] private float lineWidth = 0.035f;
    [SerializeField, Range(8, 128)] private int ringSegments = 32;
    [SerializeField] private MarkerShape shape = MarkerShape.Cube; // Use a cube outline by default
    [SerializeField] private bool applyMarkerScale = true;        // Allow prefab scale adjustment
    [SerializeField] private bool rotateInPlace = false;
    [SerializeField] private float rotationSpeed = 45f;           // Degrees per second

    [Header("Cleanup Settings")]
    [SerializeField] private float destroyDelay = 0.5f;

    private Vector3 baseScale;
    private Vector3 initialLocalScale;
    private Transform playerTransform;
    private Vector3 markerPosition;
    private float hideDistance;
    private bool shouldDestroy = false;
    private float destroyTimer = 0f;

    public void ApplySettings(DestinationMarkerSettings settings)
    {
        if (settings == null) return;
        markerScale = settings.markerScale;
        lineColor = settings.lineColor;
        lineWidth = settings.lineWidth;
        ringSegments = Mathf.Clamp(settings.ringSegments, 8, 128);
        shape = settings.shape;
        applyMarkerScale = settings.applyMarkerScale;
        rotateInPlace = settings.rotateInPlace;
        rotationSpeed = settings.rotationSpeed;
    }

    public void Initialize(Vector3 position, Transform player, float hideDistanceValue)
    {
        markerPosition = position;
        playerTransform = player;
        hideDistance = hideDistanceValue;
        transform.position = position;
        initialLocalScale = transform.localScale;
        baseScale = Vector3.one * markerScale;

        if (applyMarkerScale)
        {
            transform.localScale = Vector3.Scale(initialLocalScale, baseScale);
        }

        BuildWireframe();
    }

    private void Update()
    {
        // Optional idle spin to keep the marker noticeable
        if (rotateInPlace)
        {
            transform.Rotate(Vector3.up, rotationSpeed * Time.deltaTime, Space.Self);
        }

        // Check if player has left the area (after reaching)
        if (shouldDestroy && playerTransform != null)
        {
            float distance = Vector3.Distance(playerTransform.position, markerPosition);
            // 1.5x hideDistance for hysteresis - prevents rapid create/destroy
            if (distance > hideDistance * 1.5f)
            {
                destroyTimer += Time.deltaTime;
                if (destroyTimer >= destroyDelay)
                {
                    Destroy(gameObject);
                }
            }
            else
            {
                destroyTimer = 0f; // Reset if player comes back
            }
        }
    }

    public void OnDestinationReached()
    {
        shouldDestroy = true;
    }

    private void BuildWireframe()
    {
        // If the prefab already has renderers (other than LineRenderers), keep them and skip fallback geometry
        bool hasCustomVisuals = HasCustomVisuals();
        bool hasLineRenderers = GetComponentsInChildren<LineRenderer>().Length > 0;
        bool shouldBuildFallback = !hasCustomVisuals && !hasLineRenderers;

        if (shouldBuildFallback)
        {
            switch (shape)
            {
                case MarkerShape.SphereRings:
                    BuildSphereRings();
                    break;
                case MarkerShape.Cone:
                    BuildCone();
                    break;
                case MarkerShape.Cube:
                default:
                    BuildCube();
                    break;
            }
        }

        // Apply styling to any line renderers present (prefab or procedural)
        ApplyStyleToLineRenderers();
    }

    private void BuildSphereRings()
    {
        CreateRing(transform, Vector3.up, "Ring_XZ");
        CreateRing(transform, Vector3.right, "Ring_YZ");
        CreateRing(transform, Vector3.forward, "Ring_XY");
    }

    private void BuildCube()
    {
        float half = 0.5f;

        Vector3[] corners =
        {
            new Vector3(-half, -half, -half),
            new Vector3( half, -half, -half),
            new Vector3( half, -half,  half),
            new Vector3(-half, -half,  half),
            new Vector3(-half,  half, -half),
            new Vector3( half,  half, -half),
            new Vector3( half,  half,  half),
            new Vector3(-half,  half,  half)
        };

        int[,] edges =
        {
            {0,1},{1,2},{2,3},{3,0}, // bottom
            {4,5},{5,6},{6,7},{7,4}, // top
            {0,4},{1,5},{2,6},{3,7}  // verticals
        };

        for (int i = 0; i < edges.GetLength(0); i++)
        {
            Vector3 start = corners[edges[i,0]];
            Vector3 end   = corners[edges[i,1]];
            CreateStrut(transform, start, end, $"Edge_{i}");
        }
    }

    private void BuildCone()
    {
        // Base ring on the ground plane
        CreateRing(transform, Vector3.up, "ConeBase");

        // Four struts to an apex to create a pointed outline
        Vector3 apex = new Vector3(0f, 0.75f, 0f);
        float baseRadius = 0.5f;
        Vector3[] basePoints =
        {
            new Vector3( baseRadius, 0f, 0f),
            new Vector3(-baseRadius, 0f, 0f),
            new Vector3(0f, 0f,  baseRadius),
            new Vector3(0f, 0f, -baseRadius)
        };

        for (int i = 0; i < basePoints.Length; i++)
        {
            CreateStrut(transform, basePoints[i], apex, $"Strut_{i}");
        }

        // Small top ring to reinforce the apex visually
        GameObject topRing = new GameObject("ConeTop");
        topRing.transform.SetParent(transform, false);
        topRing.transform.localPosition = apex;
        topRing.transform.localRotation = Quaternion.identity;

        var lr = topRing.AddComponent<LineRenderer>();
        ConfigureLineRenderer(lr, loop: true);
        lr.positionCount = ringSegments + 1;
        float topRadius = 0.1f;
        for (int i = 0; i <= ringSegments; i++)
        {
            float t = (float)i / ringSegments;
            float angle = t * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(angle) * topRadius, 0f, Mathf.Sin(angle) * topRadius));
        }
    }

    private LineRenderer CreateRing(Transform parent, Vector3 axis, string name)
    {
        GameObject ring = new GameObject(name);
        ring.transform.SetParent(parent, false);

        LineRenderer lr = ring.AddComponent<LineRenderer>();
        ConfigureLineRenderer(lr, loop: true);
        lr.positionCount = ringSegments + 1;

        // Build a unit circle on XZ then rotate into place
        for (int i = 0; i <= ringSegments; i++)
        {
            float t = (float)i / ringSegments;
            float angle = t * Mathf.PI * 2f;
            lr.SetPosition(i, new Vector3(Mathf.Cos(angle) * 0.5f, 0f, Mathf.Sin(angle) * 0.5f));
        }

        if (axis == Vector3.right)
        {
            ring.transform.localRotation = Quaternion.Euler(0f, 0f, 90f); // Rotate onto YZ
        }
        else if (axis == Vector3.forward)
        {
            ring.transform.localRotation = Quaternion.Euler(90f, 0f, 0f); // Rotate onto XY
        }

        return lr;
    }

    private void CreateStrut(Transform parent, Vector3 start, Vector3 end, string name)
    {
        GameObject strut = new GameObject(name);
        strut.transform.SetParent(parent, false);

        LineRenderer lr = strut.AddComponent<LineRenderer>();
        ConfigureLineRenderer(lr, loop: false);
        lr.positionCount = 2;
        lr.SetPosition(0, start);
        lr.SetPosition(1, end);
    }

    private void ConfigureLineRenderer(LineRenderer lr, bool loop)
    {
        lr.loop = loop;
        ApplyLineStyle(lr);
        lr.material = lr.material != null ? lr.material : new Material(Shader.Find("Sprites/Default"));
    }

    private void ApplyLineStyle(LineRenderer lr)
    {
        lr.useWorldSpace = false;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.startColor = lineColor;
        lr.endColor = lineColor;
        lr.startWidth = lineWidth;
        lr.endWidth = lineWidth;
    }

    private void ApplyStyleToLineRenderers()
    {
        var lines = GetComponentsInChildren<LineRenderer>();
        foreach (var lr in lines)
        {
            if (lr == null) continue;
            ApplyLineStyle(lr);
        }
    }

    private bool HasCustomVisuals()
    {
        var renderers = GetComponentsInChildren<Renderer>(true);
        foreach (var r in renderers)
        {
            if (r != null && !(r is LineRenderer))
            {
                return true;
            }
        }
        return false;
    }

    // Factory method for creating wireframe marker (default shape follows serialized setting)
    public static GameObject CreateSimpleSphereMarker()
    {
        GameObject marker = new GameObject("DestinationMarker");
        marker.AddComponent<DestinationMarker>();
        return marker;
    }
}
