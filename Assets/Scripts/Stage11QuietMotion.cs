using System.Collections.Generic;
using UnityEngine;

/// <summary>Subtle, decoration-only motion for stage 1-1.</summary>
public sealed class Stage11QuietMotion : MonoBehaviour
{
    private sealed class PlantMotion
    {
        public Transform transform;
        public Vector3 position;
        public Quaternion rotation;
        public Vector3 bottomOffset;
        public float phase;
    }

    private sealed class CloudMotion
    {
        public Transform transform;
        public Vector3 position;
        public float phase;
    }

    private readonly List<PlantMotion> plants = new List<PlantMotion>();
    private readonly List<CloudMotion> clouds = new List<CloudMotion>();
    private readonly List<Transform> butterflies = new List<Transform>();
    private readonly List<Vector3> butterflyPositions = new List<Vector3>();
    private Transform stageRoot;
    private Transform decorationRoot;
    private Sprite butterflySprite;
    private bool configured;
    private Vector3 butterflyScale=Vector3.one;
    private bool allowButterflies=true;

    public int AnimatedCount => plants.Count + clouds.Count;
    public int ButterflyCount => butterflies.Count;

    public void Configure(Transform root, Transform decorRoot,bool addButterflies=true)
    {
        if (configured) RestorePoses();
        stageRoot = root;
        allowButterflies=addButterflies;
        decorationRoot = decorRoot;
        plants.Clear();
        clouds.Clear();
        configured = true;
        if (decorationRoot == null) return;

        int plantIndex = 0;
        int cloudIndex = 0;
        foreach (Transform child in decorationRoot.GetComponentsInChildren<Transform>(true))
        {
            if (child == decorationRoot || child.GetComponent<Collider2D>() != null) continue;
            SpriteRenderer renderer = child.GetComponent<SpriteRenderer>();
            if (renderer == null || renderer.sprite == null) continue;
            if (child.name.StartsWith("Meadow ") && IsPlant(child.name))
            {
                float low = renderer.sprite.bounds.min.y;
                Vector2[] vertices = renderer.sprite.vertices;
                if (vertices != null && vertices.Length > 0)
                {
                    low = vertices[0].y;
                    for (int i = 1; i < vertices.Length; i++) low = Mathf.Min(low, vertices[i].y);
                }
                plants.Add(new PlantMotion
                {
                    transform = child,
                    position = child.position,
                    rotation = child.rotation,
                    bottomOffset = new Vector3(0f, low * child.lossyScale.y, 0f),
                    phase = plantIndex++ * 1.71f
                });
            }
            else if (child.name == "Meadow cloud")
            {
                clouds.Add(new CloudMotion { transform = child, position = child.position, phase = cloudIndex++ * 2.3f });
            }
        }

        CreateButterflies();
    }

    private static bool IsPlant(string name)
    {
        return name == "Meadow grass" || name == "Meadow four-leaf-clover" || name == "Meadow tulip"
            || name == "Meadow flower" || name == "Meadow mushroom" || name=="Meadow moss";
    }

    private void CreateButterflies()
    {
        if (!allowButterflies || decorationRoot == null || butterflies.Count > 0) return;
        butterflySprite = Resources.Load<Sprite>("StageDecorations/CrayonSet/butterfly");
        if (butterflySprite == null) return;
        float scale=.48f/Mathf.Max(.001f,butterflySprite.bounds.size.x);
        butterflyScale=new Vector3(scale,scale,1f);
        var anchors=new List<Transform>();
        foreach(Transform item in decorationRoot.GetComponentsInChildren<Transform>())if(item.name=="Meadow butterfly anchor")anchors.Add(item);
        AddButterfly(anchors.Count>0?anchors[0].position:new Vector3(7f, 3f, 0f), 0.4f);
        AddButterfly(anchors.Count>1?anchors[1].position:new Vector3(48f, 16f, 0f), 2.1f);
    }

    private void AddButterfly(Vector3 position, float phase)
    {
        GameObject go = new GameObject("Meadow butterfly");
        go.transform.SetParent(decorationRoot, true);
        go.transform.position = position;
        go.transform.localScale=butterflyScale;
        SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
        renderer.sprite = butterflySprite;
        renderer.sortingOrder = -6;
        renderer.color = new Color(1f, 1f, 1f, 0.22f);
        butterflies.Add(go.transform);
        butterflyPositions.Add(new Vector3(position.x, position.y, phase));
    }

    private void Update()
    {
        if (!configured || !enabled) return;
        float time = Time.time;
        for (int i = 0; i < plants.Count; i++)
        {
            PlantMotion item = plants[i];
            if (item.transform == null) continue;
            float angle = Mathf.Sin(time * (2f * Mathf.PI / 6f) + item.phase) * 1.3f;
            Quaternion rotation = item.rotation * Quaternion.Euler(0f, 0f, angle);
            Vector3 bottom = item.position + item.rotation * item.bottomOffset;
            item.transform.rotation = rotation;
            item.transform.position = bottom - rotation * item.bottomOffset;
        }
        for (int i = 0; i < clouds.Count; i++)
        {
            CloudMotion item = clouds[i];
            if (item.transform != null)
                item.transform.position = item.position + Vector3.right * (0.25f * Mathf.Sin(time * (2f * Mathf.PI / 40f) + item.phase));
        }
        for (int i = 0; i < butterflies.Count; i++)
        {
            Transform item = butterflies[i];
            if (item == null) continue;
            Vector3 data = butterflyPositions[i];
            float phase = data.z;
            item.position = new Vector3(data.x + 0.3f * Mathf.Sin(time * 0.22f + phase), data.y + 0.22f * Mathf.Sin(time * 0.31f + phase), 0f);
            float pulse = 1f + 0.08f * Mathf.Sin(time * 5f + phase);
            item.localScale = new Vector3(butterflyScale.x*pulse, butterflyScale.y*(0.82f + 0.12f * Mathf.Sin(time * 5f + phase)), 1f);
        }
    }

    private void OnDisable() => RestorePoses();

    private void RestorePoses()
    {
        foreach (PlantMotion item in plants)
            if (item.transform != null) { item.transform.position = item.position; item.transform.rotation = item.rotation; }
        foreach (CloudMotion item in clouds)
            if (item.transform != null) item.transform.position = item.position;
        for (int i = 0; i < butterflies.Count; i++)
        {
            if (butterflies[i] == null) continue;
            Vector3 data = butterflyPositions[i];
            butterflies[i].position = new Vector3(data.x, data.y, 0f);
            butterflies[i].localScale = butterflyScale;
        }
    }
}
