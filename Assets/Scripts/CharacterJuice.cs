using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Vertex deformation only: drawn colliders, ink/ability calculations and
    // replicated transforms retain their original geometry and timing.
    [DisallowMultipleComponent, DefaultExecutionOrder(1900)]
    public sealed class CharacterJuice : MonoBehaviour
    {
        private sealed class Binding { public Renderer Renderer; public Material Original, Visual; }
        private readonly List<Binding> bindings = new List<Binding>();
        private readonly Dictionary<Material, Material> materials = new Dictionary<Material, Material>();
        private MaterialPropertyBlock properties;
        private PlayerController2D player;
        private BodyBuilder builder;
        private Vector3 previousPosition;
        private float refreshAt, nextEchoAt, landedAt = -10f;
        private int landing;
        private static int ScaleId, PivotId;
        public Vector2 VisualScale { get; private set; } = Vector2.one;
        public Vector2 VisualPivot { get; private set; }
        public int EchoCount { get; private set; }

        private void Awake()
        {
            properties = new MaterialPropertyBlock();
            ScaleId = Shader.PropertyToID("_JuiceScale"); PivotId = Shader.PropertyToID("_JuicePivot");
            player = GetComponent<PlayerController2D>(); builder = GetComponent<BodyBuilder>(); previousPosition = transform.position;
        }
        private void OnEnable() { refreshAt = 0; previousPosition = transform.position; landing = player != null ? player.VisualLandingEventSequence : 0; }
        private void Refresh()
        {
            refreshAt = Time.unscaledTime + .3f;
            bindings.RemoveAll(b => b.Renderer == null);
            Transform root = builder != null ? builder.CelebrationVisualRoot : null;
            if (root == null) return;
            Shader shader = Resources.Load<Shader>("Shaders/CharacterJuice");
            if (shader == null || !shader.isSupported) return;
            foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>())
            {
                if (!(renderer is LineRenderer) && !(renderer is SpriteRenderer)) continue;
                bool known = false;
                foreach (var entry in bindings) if (entry.Renderer == renderer) { known = true; renderer.sharedMaterial = entry.Visual; break; }
                if (known) continue;
                Material original = renderer.sharedMaterial;
                if (original == null || (original.shader.name != "Sprites/Default" && original.shader.name != "DrawBody/PlayerCrayonTint")) continue;
                if (!materials.TryGetValue(original, out Material visual))
                {
                    visual = new Material(shader) { name = "Character presentation (owned)" };
                    visual.CopyPropertiesFromMaterial(original);
                    visual.SetFloat("_PigmentTint", original.shader.name == "DrawBody/PlayerCrayonTint" ? 1 : 0);
                    materials.Add(original, visual);
                }
                renderer.sharedMaterial = visual; bindings.Add(new Binding { Renderer = renderer, Original = original, Visual = visual });
            }
        }
        private void LateUpdate()
        {
            if (player == null || builder == null) return;
            if (Time.unscaledTime >= refreshAt) Refresh();
            float dt = Mathf.Max(.001f, Time.unscaledDeltaTime);
            Vector2 velocity = (transform.position - previousPosition) / dt;
            previousPosition = transform.position;
            if (builder.TryGetCameraDrawingBounds(out Bounds bounds)) VisualPivot = new Vector2(bounds.center.x, bounds.min.y);
            else VisualPivot = transform.position;
            if (player.VisualLandingEventSequence != landing) { landing = player.VisualLandingEventSequence; landedAt = Time.unscaledTime; }
            Vector2 desired = Vector2.one; float shear = 0;
            if (player.CurrentSpecies == DrawManager.Species.Slime && !player.IsFriendCarried)
            {
                if (!player.IsGrounded && velocity.y > .6f) desired = new Vector2(.84f, 1.2f);
                else if (!player.IsGrounded && velocity.y < -.6f) desired = new Vector2(.93f, 1.09f);
                else
                {
                    float speed = Mathf.Clamp01(Mathf.Abs(velocity.x) / 6f);
                    float wobble = Mathf.Sin(Time.time * (8f + speed * 5f)) * speed;
                    desired = new Vector2(1f + .045f * wobble, 1f - .035f * wobble);
                    shear = -Mathf.Sign(velocity.x) * speed * .065f;
                }
                float age = Time.unscaledTime - landedAt;
                if (age < .28f)
                {
                    float bounce = Mathf.Exp(-age * 15f) * Mathf.Cos(age * 21f);
                    desired += new Vector2(.26f * bounce, -.26f * bounce);
                }
            }
            VisualScale = Vector2.Lerp(VisualScale, desired, 1f - Mathf.Exp(-35f * dt));
            foreach (var binding in bindings)
            {
                if (binding.Renderer == null) continue;
                binding.Renderer.GetPropertyBlock(properties);
                properties.SetVector(ScaleId, new Vector4(VisualScale.x, VisualScale.y, shear, 0));
                properties.SetVector(PivotId, new Vector4(VisualPivot.x, VisualPivot.y, 0, 0));
                binding.Renderer.SetPropertyBlock(properties);
            }
            if (player.CurrentSpecies == DrawManager.Species.Cat && velocity.sqrMagnitude > 36f && velocity.sqrMagnitude < 1600f
                && !player.IsFriendCarried && Time.timeScale > 0 && Time.unscaledTime >= nextEchoAt)
            {
                nextEchoAt = Time.unscaledTime + .11f;
                if (PresentationEchoPool.Capture(builder.CelebrationVisualRoot, .2f, .24f)) EchoCount++;
            }
        }
        private void OnDisable()
        {
            foreach (var binding in bindings) if (binding.Renderer != null)
            {
                binding.Renderer.sharedMaterial = binding.Original;
                binding.Renderer.GetPropertyBlock(properties); properties.SetVector(ScaleId, new Vector4(1,1,0,0)); binding.Renderer.SetPropertyBlock(properties);
            }
            bindings.Clear(); VisualScale = Vector2.one;
        }
        private void OnDestroy() { foreach (var material in materials.Values) if (material != null) Destroy(material); }
    }
}
