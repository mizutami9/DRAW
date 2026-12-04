using System;
using UnityEngine;

namespace DrawBody.Prototype
{
    public static class StageProgressStore
    {
        private const string ClearKeyPrefix = "stage_progress_clear_v1_";
        private const int MaximumWorld = 15;
        private const int VariantsPerWorld = 3;
        public const int StageCount = MaximumWorld * VariantsPerWorld;
        public const ulong ValidMask = (1UL << StageCount) - 1;

        public static event Action Changed;

        public static ulong ReadMask()
        {
            ulong mask = 0;
            for (int world = 1; world <= MaximumWorld; world++)
                for (int variant = 1; variant <= VariantsPerWorld; variant++)
                    if (IsCleared($"{world}-{variant}")) mask |= 1UL << Index(world, variant);
            return mask;
        }

        public static int Count(ulong mask)
        {
            int count = 0;
            for (mask &= ValidMask; mask != 0; mask &= mask - 1) count++;
            return count;
        }

        public static bool IsCleared(ulong mask, string id) => TryParse(id, out int world, out int variant)
            && (mask & (1UL << Index(world, variant))) != 0;

        public static bool IsUnlocked(ulong mask, string id)
        {
            GetRequirements(id, out int required, out string previous);
            return (required == 0 || Count(mask) >= required)
                && (previous == null || IsCleared(mask, previous));
        }

        public static void GetRequirements(string id, out int required, out string previous)
        {
            required = 0;
            previous = null;
            if (!TryParse(id, out int world, out int variant)) return;
            required = world == 15 ? 15 : world >= 11 ? 10 : world >= 6 ? 5 : 0;
            if (variant > 1) previous = $"{world}-{variant - 1}";
        }

        private static int Index(int world, int variant) => (world - 1) * VariantsPerWorld + variant - 1;

        public static bool IsCleared(string stageId)
        {
            return IsRegularStageId(stageId) && PlayerPrefs.GetInt(ClearKeyPrefix + GetContentStageId(stageId), 0) != 0;
        }

        public static void MarkCleared(string stageId)
        {
            if (!IsRegularStageId(stageId) || IsCleared(stageId)) return;
            try
            {
                PlayerPrefs.SetInt(ClearKeyPrefix + GetContentStageId(stageId), 1);
                PlayerPrefs.Save();
                Changed?.Invoke();
            }
            catch (PlayerPrefsException exception)
            {
                // Progress persistence must never prevent the actual clear flow
                // (clear UI, parade, controls) from completing. This can happen
                // when several local online test clients write the shared Windows
                // preference store at exactly the same time.
                Debug.LogWarning($"[STAGE PROGRESS] Could not persist clear for {stageId}: {exception.Message}");
            }
        }

#if UNITY_EDITOR || NICO_DRAW_STEAM_DEMO_APP
        internal static bool MarkAllClearedForTesting()
        {
            try
            {
                for (int world = 1; world <= MaximumWorld; world++)
                    for (int variant = 1; variant <= VariantsPerWorld; variant++)
                        PlayerPrefs.SetInt($"{ClearKeyPrefix}{world}-{variant}", 1);
                PlayerPrefs.Save();
                Changed?.Invoke();
                return true;
            }
            catch (PlayerPrefsException exception)
            {
                Debug.LogWarning($"[STAGE PROGRESS] Could not persist test clears: {exception.Message}");
                return false;
            }
        }
#endif

        public static void ResetClearRecords()
        {
            for (int world = 1; world <= MaximumWorld; world++)
            {
                for (int variant = 1; variant <= VariantsPerWorld; variant++)
                {
                    PlayerPrefs.DeleteKey(ClearKeyPrefix + world + "-" + variant);
                }
            }
            PlayerPrefs.Save();
            Changed?.Invoke();
        }

        private static bool IsRegularStageId(string stageId) => TryParse(stageId, out _, out _);

        // The original stage numbers are save keys for the corresponding level content.
        // The selection order may change without moving or overwriting existing PlayerPrefs.
        internal static string GetContentStageId(string stageId) => stageId switch
        {
            "5-2" => "5-3",
            "5-3" => "5-2",
            "6-1" => "6-3",
            "6-3" => "6-1",
            "7-1" => "7-2",
            "7-2" => "7-1",
            "9-1" => "9-3",
            "9-3" => "9-1",
            "11-1" => "11-3",
            "11-3" => "11-1",
            "13-1" => "13-3",
            "13-2" => "13-1",
            "13-3" => "13-2",
            "14-1" => "14-3",
            "14-2" => "14-1",
            "14-3" => "14-2",
            _ => stageId
        };

        internal static bool TryParse(string stageId, out int world, out int variant)
        {
            world = variant = 0;
            if (string.IsNullOrEmpty(stageId)) return false;
            string[] parts = stageId.Split('-');
            return parts.Length == 2
                && int.TryParse(parts[0], out world)
                && int.TryParse(parts[1], out variant)
                && world >= 1 && world <= MaximumWorld
                && variant >= 1 && variant <= VariantsPerWorld;
        }
    }
}
