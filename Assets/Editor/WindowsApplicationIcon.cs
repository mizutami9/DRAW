using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace DrawBody.EditorTools
{
    public static class WindowsApplicationIcon
    {
        private const string IconPath = "Assets/Art/UI/NicoDrawAppIcon.png";

        [InitializeOnLoadMethod]
        private static void ScheduleConfiguration()
        {
            EditorApplication.delayCall += ConfigureWhenIdle;
        }

        private static void ConfigureWhenIdle()
        {
            if (!EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling)
                Apply();
        }

        [MenuItem("PICO/Apply Windows Application Icon")]
        public static void Apply()
        {
            var importer = AssetImporter.GetAtPath(IconPath) as TextureImporter;
            if (importer == null) throw new BuildFailedException("NICO DRAW application icon is missing: " + IconPath);
            if (importer.textureType != TextureImporterType.Default || importer.textureShape != TextureImporterShape.Texture2D || importer.mipmapEnabled
                || !importer.alphaIsTransparency || importer.textureCompression != TextureImporterCompression.Uncompressed)
            {
                importer.textureType = TextureImporterType.Default;
                importer.textureShape = TextureImporterShape.Texture2D;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.textureCompression = TextureImporterCompression.Uncompressed;
                importer.maxTextureSize = 1024;
                importer.SaveAndReimport();
            }
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
            if (texture == null) throw new BuildFailedException("NICO DRAW application icon could not be loaded.");
            // Windows uses the default icon unless standalone overrides exist.
            // Unity 6 can report no standalone slots, so configure the default
            // first rather than leaving the player with Unity's fallback icon.
            int[] defaultSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Unknown, IconKind.Any);
            if (defaultSizes.Length == 0) throw new BuildFailedException("Application icon slots are unavailable.");
            bool changed = Assign(NamedBuildTarget.Unknown, defaultSizes, texture);
            int[] standaloneSizes = PlayerSettings.GetIconSizes(NamedBuildTarget.Standalone, IconKind.Any);
            if (standaloneSizes.Length > 0) changed |= Assign(NamedBuildTarget.Standalone, standaloneSizes, texture);
            if (changed) AssetDatabase.SaveAssets();
        }

        private static bool Assign(NamedBuildTarget target, int[] sizes, Texture2D texture)
        {
            Texture2D[] current = PlayerSettings.GetIcons(target, IconKind.Any);
            bool changed = current.Length != sizes.Length;
            var icons = new Texture2D[sizes.Length];
            for (int i = 0; i < icons.Length; i++)
            {
                icons[i] = texture;
                changed |= i >= current.Length || current[i] != texture;
            }
            if (changed)
            {
                PlayerSettings.SetIcons(target, icons, IconKind.Any);
            }
            return changed;
        }
    }
}
