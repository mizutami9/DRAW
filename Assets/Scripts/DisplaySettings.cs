using UnityEngine;

namespace DrawBody.Prototype
{
    internal static class DisplaySettings
    {
        private const string InitializedKey = "display_settings_initialized";
        private const string FullScreenKey = "display_fullscreen";
        private const string WidthKey = "display_width";
        private const string HeightKey = "display_height";

        internal static bool IsFullScreen { get; private set; }
        internal static int Width { get; private set; }
        internal static int Height { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Initialize()
        {
            ApplySavedSettings();
        }

        internal static void ApplySavedSettings()
        {
            Vector2Int desktop = GetDesktopSize();
            int desktopWidth = desktop.x;
            int desktopHeight = desktop.y;
            bool firstRun = PlayerPrefs.GetInt(InitializedKey, 0) == 0;
            IsFullScreen = firstRun || PlayerPrefs.GetInt(FullScreenKey, 1) != 0;
            Width = Mathf.Clamp(PlayerPrefs.GetInt(WidthKey, desktopWidth), 960, desktopWidth);
            Height = Mathf.Clamp(PlayerPrefs.GetInt(HeightKey, desktopHeight), 540, desktopHeight);
            Apply();
        }

        internal static void ToggleScreenMode()
        {
            IsFullScreen = !IsFullScreen;
            Apply();
        }

        internal static void CycleResolution()
        {
            Vector2Int[] choices = GetResolutionChoices();
            int current = FindClosestChoice(choices, Width, Height);
            Vector2Int next = choices[(current + 1) % choices.Length];
            Width = next.x;
            Height = next.y;
            Apply();
        }

        internal static void Save()
        {
            PlayerPrefs.SetInt(InitializedKey, 1);
            PlayerPrefs.SetInt(FullScreenKey, IsFullScreen ? 1 : 0);
            PlayerPrefs.SetInt(WidthKey, Width);
            PlayerPrefs.SetInt(HeightKey, Height);
            PlayerPrefs.Save();
        }

        private static void Apply()
        {
            FullScreenMode mode = IsFullScreen
                ? FullScreenMode.FullScreenWindow
                : FullScreenMode.Windowed;
            Screen.SetResolution(Width, Height, mode);
        }

        private static Vector2Int[] GetResolutionChoices()
        {
            Vector2Int desktop = GetDesktopSize();
            int desktopWidth = desktop.x;
            int desktopHeight = desktop.y;
            var choices = new System.Collections.Generic.List<Vector2Int>
            {
                new Vector2Int(Mathf.Min(1280, desktopWidth), Mathf.Min(720, desktopHeight)),
                new Vector2Int(Mathf.Min(1600, desktopWidth), Mathf.Min(900, desktopHeight)),
                new Vector2Int(Mathf.Min(1920, desktopWidth), Mathf.Min(1080, desktopHeight))
            };
            if (!choices.Contains(desktop)) choices.Add(desktop);
            for (int i = choices.Count - 1; i > 0; i--)
                if (choices[i] == choices[i - 1]) choices.RemoveAt(i);
            return choices.ToArray();
        }

        private static Vector2Int GetDesktopSize()
        {
            // In FullScreenWindow, currentResolution follows the selected render
            // size. Using it as a ceiling removes larger choices after a change.
            // DisplayInfo describes the monitor hosting this window instead.
            DisplayInfo display = Screen.mainWindowDisplayInfo;
            int width = display.width;
            int height = display.height;
            if (width <= 0 || height <= 0)
            {
                width = Display.main != null ? Display.main.systemWidth : 0;
                height = Display.main != null ? Display.main.systemHeight : 0;
            }
            // During startup the window/display can still be unavailable. Do not
            // fall back to currentResolution and reintroduce the render-size cap.
            return new Vector2Int(width > 0 ? width : 1280, height > 0 ? height : 720);
        }

        private static int FindClosestChoice(Vector2Int[] choices, int width, int height)
        {
            int best = 0;
            int bestDistance = int.MaxValue;
            for (int i = 0; i < choices.Length; i++)
            {
                int distance = Mathf.Abs(choices[i].x - width) + Mathf.Abs(choices[i].y - height);
                if (distance >= bestDistance) continue;
                best = i;
                bestDistance = distance;
            }
            return best;
        }
    }
}
