using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

/// <summary>
/// Quick utilities to batch-assign NavMesh areas and auto-fit modifier volumes on selected objects.
/// Adds RoadSide helpers plus a cleanup/reset option.
/// </summary>
public static class NavMeshAreaTools
{
    private const string RoadSideAreaName = "RoadSide";
    private const string DefaultAreaName = "Walkable";
    private const float DefaultPadding = 0f;
    private const float MinVolumeHeight = 2f; // ensure volumes have enough vertical thickness to affect the NavMesh
    private const float DefaultOverlap = 0.5f; // extra padding outward from render bounds

    [MenuItem("Tools/NavMesh/Set Selection Area/RoadSide")]
    public static void SetAreaRoadSide() => SetAreaForSelection(RoadSideAreaName);

    [MenuItem("Tools/NavMesh/Add RoadSide Volume To Selection")]
    public static void AddRoadSideVolume() => AddVolumeForSelection(RoadSideAreaName, DefaultPadding);

    [MenuItem("Tools/NavMesh/Add RoadSide Volume To Selection (Overlap)")]
    public static void AddRoadSideVolumeWithOverlap() => AddVolumeForSelection(RoadSideAreaName, DefaultOverlap);

    [MenuItem("Tools/NavMesh/Cleanup/Reset Areas And Remove RoadSide Volumes")]
    public static void ResetSelectionAreas() => ResetAreasAndVolumes(DefaultAreaName, RoadSideAreaName);

    private static void SetAreaForSelection(string areaName)
    {
        if (!TryGetArea(areaName, out var area)) return;
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("No objects selected to set NavMesh area.");
            return;
        }

        foreach (var obj in Selection.gameObjects)
        {
            var flags = GameObjectUtility.GetStaticEditorFlags(obj);
            if ((flags & StaticEditorFlags.NavigationStatic) != 0)
            {
                Undo.RecordObject(obj, "Set NavMesh Area");
                GameObjectUtility.SetNavMeshArea(obj, area);
            }

            foreach (var modifier in obj.GetComponentsInChildren<NavMeshModifier>(true))
            {
                Undo.RecordObject(modifier, "Set NavMesh Area");
                modifier.area = area;
            }

            foreach (var volume in obj.GetComponentsInChildren<NavMeshModifierVolume>(true))
            {
                Undo.RecordObject(volume, "Set NavMesh Area");
                volume.area = area;
            }
        }

        Debug.Log($"Set NavMesh area '{areaName}' on {Selection.gameObjects.Length} object(s). Re-bake to apply.");
    }

    private static void AddVolumeForSelection(string areaName, float padding)
    {
        if (!TryGetArea(areaName, out var area)) return;
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("No objects selected to add NavMeshModifierVolume.");
            return;
        }

        int added = 0;
        int updated = 0;
        int skipped = 0;

        foreach (var root in Selection.gameObjects)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var obj = t.gameObject;
                var bounds = CalculateSelfBounds(obj);
                if (!bounds.HasValue)
                {
                    skipped++;
                    continue;
                }

                var volume = obj.GetComponent<NavMeshModifierVolume>();
                if (volume == null)
                {
                    Undo.AddComponent<NavMeshModifierVolume>(obj);
                    volume = obj.GetComponent<NavMeshModifierVolume>();
                    added++;
                }
                else
                {
                    Undo.RecordObject(volume, "Update NavMeshModifierVolume");
                    updated++;
                }

                volume.area = area;
                volume.center = obj.transform.InverseTransformPoint(bounds.Value.center);
                var size = bounds.Value.size + Vector3.one * padding;
                size.y = Mathf.Max(size.y, MinVolumeHeight);
                volume.size = size;
            }
        }

        Debug.Log($"Added {added} and updated {updated} NavMeshModifierVolume(s) with area '{areaName}'. Skipped {skipped} object(s) without renderers/colliders. Re-bake to apply.");
    }

    private static void ResetAreasAndVolumes(string defaultAreaName, string targetAreaName)
    {
        if (Selection.gameObjects.Length == 0)
        {
            Debug.LogWarning("No objects selected to reset.");
            return;
        }

        if (!TryGetArea(defaultAreaName, out var defaultArea))
        {
            Debug.LogWarning("Falling back to area index 0 for reset.");
            defaultArea = 0;
        }

        bool hasTargetArea = TryGetArea(targetAreaName, out var targetArea);

        int resetCount = 0;
        int removedVolumes = 0;

        foreach (var obj in Selection.gameObjects)
        {
            var flags = GameObjectUtility.GetStaticEditorFlags(obj);
            if ((flags & StaticEditorFlags.NavigationStatic) != 0)
            {
                Undo.RecordObject(obj, "Reset NavMesh Area");
                GameObjectUtility.SetNavMeshArea(obj, defaultArea);
                resetCount++;
            }

            foreach (var modifier in obj.GetComponentsInChildren<NavMeshModifier>(true))
            {
                Undo.RecordObject(modifier, "Reset NavMeshModifier Area");
                modifier.area = defaultArea;
                resetCount++;
            }

            foreach (var volume in obj.GetComponentsInChildren<NavMeshModifierVolume>(true))
            {
                if (hasTargetArea && volume.area == targetArea)
                {
                    Undo.DestroyObjectImmediate(volume);
                    removedVolumes++;
                }
            }
        }

        Debug.Log($"Reset areas to '{defaultAreaName}' on {resetCount} item(s) and removed {removedVolumes} '{targetAreaName}' volume(s). Re-bake to apply.");
    }

    private static bool TryGetArea(string areaName, out int area)
    {
        area = NavMesh.GetAreaFromName(areaName);
        if (area < 0)
        {
            Debug.LogError($"NavMesh area '{areaName}' not defined. Create it in Window > AI > Navigation > Areas.");
            return false;
        }

        return true;
    }

    private static Bounds? CalculateSelfBounds(GameObject obj)
    {
        var renderers = obj.GetComponents<Renderer>();
        var colliders = obj.GetComponents<Collider>();

        if (renderers.Length == 0 && colliders.Length == 0) return null;

        Bounds bounds;
        if (renderers.Length > 0)
        {
            bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
        }
        else
        {
            bounds = colliders[0].bounds;
        }

        foreach (var col in colliders)
        {
            bounds.Encapsulate(col.bounds);
        }

        return bounds;
    }
}
