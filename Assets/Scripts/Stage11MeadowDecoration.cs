using System.Collections.Generic;
using UnityEngine;
using DrawBody.Prototype;

/// <summary>
/// Decorative sprite-only pass for the 1-1 meadow. Kept separate from stage data
/// so callers can toggle this complete visual layer without touching gameplay.
/// </summary>
public static class Stage11MeadowDecoration
{
    private const string ResourceRoot = "StageDecorations/CrayonSet/";

    public static Transform Build(Transform parent)
    {
        GameObject root = new GameObject("Stage 1-1 Meadow Decoration");
        Transform layer = root.transform;
        if (parent != null)
        {
            layer.SetParent(parent, false);
        }

        Transform stageRoot = parent != null && parent.parent != null ? parent.parent : parent;
        List<BoxCollider2D> safeFloors = FindSafeFloors(stageRoot);
        List<Bounds> protectedAreas = FindProtectedAreas(stageRoot);

        // Soft, distant scenery. The large gaps keep the paper sky open.
        Add(layer, "mountain", -4.7f, 3.1f, 9.0f, 3.5f, 0.09f, -10);
        Add(layer, "tree", 5.7f, 1.5f, 3.0f, 4.0f, 0.10f, -9);
        Add(layer, "cloud", 14.8f, 13.0f, 3.0f, 1.25f, 0.09f, -10);
        Add(layer, "mountain", 27.8f, 4.6f, 9.5f, 3.6f, 0.08f, -10);
        Add(layer, "tree", 38.4f, 10.0f, 3.1f, 4.2f, 0.09f, -9);
        Add(layer, "cloud", 48.5f, 20.0f, 3.4f, 1.4f, 0.09f, -10);
        Add(layer, "mountain", 58.0f, 17.0f, 9.0f, 3.4f, 0.08f, -10);

        // Small irregular clusters sit just above safe, broad floor sections.
        // Positions avoid the spawn, button, key route, jump pad and platform lips.
        Plant(layer, safeFloors, protectedAreas, "grass", 18.55f, 12.5f, 0.65f, 0.3f, 0.55f, 6);
        Plant(layer, safeFloors, protectedAreas, "four-leaf-clover", 19.15f, 12.5f, 0.28f, 0.27f, 0.62f, 6);
        Plant(layer, safeFloors, protectedAreas, "tulip", 24.45f, 12.5f, 0.28f, 0.42f, 0.58f, 6);
        Plant(layer, safeFloors, protectedAreas, "four-leaf-clover", 24.85f, 12.5f, 0.26f, 0.24f, 0.62f, 6);
        Plant(layer, safeFloors, protectedAreas, "grass", 8.55f, 28.5f, 0.65f, 0.3f, 0.55f, 6);
        Plant(layer, safeFloors, protectedAreas, "flower", 9.1f, 28.5f, 0.32f, 0.45f, 0.58f, 6);
        Plant(layer, safeFloors, protectedAreas, "four-leaf-clover", 9.45f, 28.5f, 0.25f, 0.24f, 0.6f, 6);
        Plant(layer, safeFloors, protectedAreas, "grass", 47.8f, 12.3f, 0.7f, 0.31f, 0.55f, 6);
        Plant(layer, safeFloors, protectedAreas, "flower", 48.2f, 12.3f, 0.3f, 0.43f, 0.59f, 6);
        Plant(layer, safeFloors, protectedAreas, "four-leaf-clover", 48.65f, 12.3f, 0.25f, 0.24f, 0.62f, 6);
        Plant(layer, safeFloors, protectedAreas, "mushroom", 49.05f, 12.3f, 0.25f, 0.22f, 0.56f, 6);
        Plant(layer, safeFloors, protectedAreas, "grass", 56.15f, 12.3f, 0.65f, 0.28f, 0.53f, 6);
        Plant(layer, safeFloors, protectedAreas, "four-leaf-clover", 56.65f, 12.3f, 0.25f, 0.24f, 0.6f, 6);
        Plant(layer, safeFloors, protectedAreas, "tulip", 57.15f, 12.3f, 0.27f, 0.4f, 0.57f, 6);
        Plant(layer, safeFloors, protectedAreas, "flower", 57.55f, 12.3f, 0.27f, 0.38f, 0.58f, 6);

        return layer;
    }

    private static void Plant(Transform parent, List<BoxCollider2D> floors, List<Bounds> protectedAreas, string name, float x, float requestedTop,
        float width, float height, float opacity, int sortingOrder)
    {
        foreach(var area in protectedAreas) if(area.Contains(new Vector3(x,requestedTop + .2f,0))) return;
        BoxCollider2D floor = FindFloor(floors, x, requestedTop);
        if (floor == null) return;
        Add(parent, name, x, floor.bounds.max.y, width, height, opacity, sortingOrder, true);
    }

    private static List<Bounds> FindProtectedAreas(Transform stageRoot)
    {
        var result=new List<Bounds>();
        foreach(var item in stageRoot.GetComponentsInChildren<StageEditorObject>(true))
        {
            string kind=item.type.ToString();
            bool important=item.type==StageObjectType.RedrawZone || item.type==StageObjectType.Spawn
                || item.type==StageObjectType.Button || item.type==StageObjectType.JumpPad
                || item.type==StageObjectType.Key || item.type==StageObjectType.Keyhole || item.type==StageObjectType.Goal
                || kind.Contains("Arrow") || kind.Contains("BackgroundStart") || kind.Contains("BackgroundPush") || kind.Contains("BackgroundJump");
            if(!important)continue;
            var collider=item.GetComponent<Collider2D>();
            var bounds=collider!=null?collider.bounds:new Bounds(item.transform.position,new Vector3(item.size.x,item.size.y,2));
            bounds.Expand(new Vector3(.8f,.6f,2));result.Add(bounds);
        }
        return result;
    }
    private static List<BoxCollider2D> FindSafeFloors(Transform stageRoot)
    {
        List<BoxCollider2D> floors = new List<BoxCollider2D>();
        if (stageRoot == null) return floors;
        StageEditorObject[] markers = stageRoot.GetComponentsInChildren<StageEditorObject>(true);
        HashSet<string> linkedTargets = new HashSet<string>();
        for (int i = 0; i < markers.Length; i++)
            if (markers[i] != null && !string.IsNullOrEmpty(markers[i].linkTargetId)) linkedTargets.Add(markers[i].linkTargetId);
        for (int i = 0; i < markers.Length; i++)
        {
            StageEditorObject marker = markers[i];
            if (marker == null || marker.type == StageObjectType.StageBoundary ||
                linkedTargets.Contains(marker.objectId) ||
                (marker.type != StageObjectType.Platform && marker.type != StageObjectType.HalfPlatform &&
                 marker.type != StageObjectType.OneWayPlatform && marker.type != StageObjectType.IceFloor &&
                 marker.type != StageObjectType.BreakableFloor)) continue;
            BoxCollider2D collider = marker.GetComponent<BoxCollider2D>();
            if (collider != null && !collider.isTrigger) floors.Add(collider);
        }
        return floors;
    }

    private static BoxCollider2D FindFloor(List<BoxCollider2D> floors, float x, float requestedTop)
    {
        BoxCollider2D best = null;
        float bestDelta = 0.15f;
        for (int i = 0; i < floors.Count; i++)
        {
            BoxCollider2D floor = floors[i];
            if (floor == null) continue;
            Bounds bounds = floor.bounds;
            if (x < bounds.min.x + 0.3f || x > bounds.max.x - 0.3f) continue;
            float delta = Mathf.Abs(bounds.max.y - requestedTop);
            if (delta < bestDelta) { bestDelta = delta; best = floor; }
        }
        return best;
    }

    private static void Add(Transform parent, string name, float x, float y,
        float width, float height, float opacity, int sortingOrder, bool bottomAnchor = false)
    {
        Sprite sprite = Resources.Load<Sprite>(ResourceRoot + name);
        if(sprite==null)sprite=Resources.Load<Sprite>("StageDecorations/"+name+"-doodle");
        if (sprite == null)
        {
            return;
        }

        Vector2 bounds = sprite.bounds.size;
        float scale = Mathf.Min(width / Mathf.Max(bounds.x, 0.01f), height / Mathf.Max(bounds.y, 0.01f));
        GameObject item = new GameObject("Meadow " + name);
        item.transform.SetParent(parent, false);
        float worldY = y;
        if (bottomAnchor)
        {
            Vector2[] vertices=sprite.vertices;
            float low=sprite.bounds.min.y;
            if(vertices.Length>0){low=vertices[0].y;foreach(var vertex in vertices)low=Mathf.Min(low,vertex.y);}
            worldY += -low * scale;
        }
        item.transform.localPosition = parent.InverseTransformPoint(new Vector3(x, worldY, 0f));
        item.transform.localScale = new Vector3(
            scale / Mathf.Max(Mathf.Abs(parent.lossyScale.x), 0.0001f),
            scale / Mathf.Max(Mathf.Abs(parent.lossyScale.y), 0.0001f), 1f);
        SpriteRenderer renderer = item.AddComponent<SpriteRenderer>();
        renderer.sprite = sprite;
        renderer.color = new Color(1f, 1f, 1f, opacity);
        renderer.sortingOrder = sortingOrder;
    }
}
