using UnityEngine;

namespace DrawBody.Prototype
{
    [CreateAssetMenu(menuName = "NICO DRAW/Title Crayon Surface")]
    public sealed class TitleCrayonSurfaceProfile : ScriptableObject
    {
        public Color baseColor = new Color(.18f, .73f, .11f, 1);
        public Color outlineColor = new Color(.10f, .46f, .12f, 1);
        [Range(.015f, .12f)] public float outlineWidth = .07875f;
        [Range(0f, .035f)] public float contourVariation = .012f;
        [Range(.4f, 6f)] public float strokeSize = 3.8f;
        [Range(.4f, 8f)] public float outlineStrokeLength = 3.1f;
        [Range(.1f, 1f)] public float fillDensity = .9f;
        [Range(0f, 1f)] public float pressureVariation = .8f;
        [Range(0f, 1f)] public float grain = .15f;
        [Range(.1f, 1f)] public float fillContrast = 1f;
        public bool opaquePigment;
        [Range(0f, .06f)] public float bleed = .012f;
        [Range(0, 10)] public int textureVariation = 3;
        public Texture2D fillTexture;
        public Texture2D outlineTexture;
        // Normalized rectangle around the actual crayon line; no texture resampling.
        public Vector4 outlineTextureRect = new Vector4(0, .3f, 1, .4f);
    }
}
