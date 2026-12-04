using System;
using UnityEngine;

namespace DrawBody.Prototype
{
    // Independent from stage-object JSON so camera tuning cannot alter links or
    // editor undo/copy data. Missing entries retain the shared follow settings.
    internal static class StageCameraFramingProfile
    {
        [Serializable] internal sealed class Entry
        {
            public string id;
            public float minimumSize;
            public float maximumSize;
            public bool limitRegion;
            public bool limitFloor;
            public float floorY;
            public float floorPadding = 1.4f;
            public float left, right, bottom, top;
        }
        [Serializable] private sealed class Settings
        {
            public float paddingX = 2.8f;
            public float paddingY = 2.4f;
            public Entry[] stages;
        }
        private static Settings settings;
        private static Settings Current
        {
            get
            {
                if (settings == null)
                {
                    TextAsset asset = Resources.Load<TextAsset>("StageCameraFraming");
                    settings = asset != null ? JsonUtility.FromJson<Settings>(asset.text) : new Settings();
                    settings ??= new Settings();
                }
                return settings;
            }
        }
        internal static Vector2 Padding => new Vector2(Current.paddingX, Current.paddingY);
        internal static Entry Find(string id)
        {
            if (id == null || Current.stages == null) return null;
            foreach (Entry entry in Current.stages)
                if (entry != null && entry.id == id) return entry;
            return null;
        }
    }
}
