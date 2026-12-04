using System;
using System.Globalization;
using UnityEngine;
#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
using Steamworks;
#endif

namespace DrawBody.Prototype
{
    // API identifiers correspond to the definitions saved in Steamworks.
    internal enum SteamAchievement
    {
        FIRST_CLEAR, WORLD_CLEAR, CLEAR_05, CLEAR_10, CLEAR_15, CLEAR_30,
        STAGE_15_3, CLEAR_45, COOP_CLEAR, FIRST_DRAW, CUSTOM_CLEAR, CAT_CLEAR,
        MIRROR_CLEAR, ONE_STROKE_CLEAR, LOW_INK_CLEAR, HIGH_INK_CLEAR,
        RAINBOW_COIN, TEAM_RICOCHET, THROW_TEAMMATE_10, COOP_SCALE
    }

    internal static class SteamAchievements
    {
        internal static bool Enabled
        {
            get
            {
#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN) && !UNITY_EDITOR
                return SteamPlatformAuth.IsAvailable
                    && SteamUtils.GetAppID().m_AppId == SteamDistributionIds.ProductAppId
                    && SteamUser.GetSteamID().IsValid();
#else
                return false;
#endif
            }
        }

        private static string AccountKey(string suffix)
        {
#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
            return "steam_achievement_v1_" + SteamPlatformAuth.SteamId + "_" + suffix;
#else
            return string.Empty;
#endif
        }

        internal static void Earn(SteamAchievement achievement)
        {
            if (Enabled) AddEarned(1 << (int)achievement);
        }

        private static void AddEarned(int flags, bool otherProgressChanged = false)
        {
            string key = AccountKey("earned");
            int existing = PlayerPrefs.GetInt(key);
            if ((existing | flags) != existing || otherProgressChanged)
                Persist(key, existing | flags);
        }

        internal static void RecordStageClear(string stageId, bool cooperative)
        {
            if (!Enabled || !StageProgressStore.TryParse(stageId, out int world, out int variant)) return;
            string key = AccountKey("clears");
            ulong.TryParse(PlayerPrefs.GetString(key), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong previous);
            ulong mask = (previous | 1UL << ((world - 1) * 3 + variant - 1)) & StageProgressStore.ValidMask;
            if (mask != previous)
            {
                PlayerPrefs.SetString(key, mask.ToString("X", CultureInfo.InvariantCulture));
            }
            AddEarned(StageClearFlags(mask, cooperative), mask != previous);
        }

        internal static int StageClearFlags(ulong mask, bool cooperative)
        {
            int count = StageProgressStore.Count(mask);
            int flags = 0;
            if (count >= 1) flags |= 1 << (int)SteamAchievement.FIRST_CLEAR;
            if (count >= 5) flags |= 1 << (int)SteamAchievement.CLEAR_05;
            if (count >= 10) flags |= 1 << (int)SteamAchievement.CLEAR_10;
            if (count >= 15) flags |= 1 << (int)SteamAchievement.CLEAR_15;
            if (count >= 30) flags |= 1 << (int)SteamAchievement.CLEAR_30;
            if (count == StageProgressStore.StageCount) flags |= 1 << (int)SteamAchievement.CLEAR_45;
            if (StageProgressStore.IsCleared(mask, "15-3")) flags |= 1 << (int)SteamAchievement.STAGE_15_3;
            for (int offset = 0; offset < StageProgressStore.StageCount; offset += 3)
            {
                if ((mask & (7UL << offset)) != (7UL << offset)) continue;
                flags |= 1 << (int)SteamAchievement.WORLD_CLEAR;
                break;
            }
            if (cooperative && count > 0) flags |= 1 << (int)SteamAchievement.COOP_CLEAR;
            return flags;
        }

        internal static void RecordDrawingClear(PlayerAbilityController ability)
        {
            if (!Enabled || ability == null || !ability.HasCustomAchievementDrawing) return;
            int flags = 1 << (int)SteamAchievement.CUSTOM_CLEAR;
            if (ability.CurrentProfile.Species == DrawManager.Species.Cat) flags |= 1 << (int)SteamAchievement.CAT_CLEAR;
            if (ability.AchievementDrawingMirrored) flags |= 1 << (int)SteamAchievement.MIRROR_CLEAR;
            if (ability.AchievementDrawingHasSingleStroke) flags |= 1 << (int)SteamAchievement.ONE_STROKE_CLEAR;
            if (ability.CurrentProfile.TotalInk <= 200f) flags |= 1 << (int)SteamAchievement.LOW_INK_CLEAR;
            if (ability.CurrentProfile.TotalInk >= 750f) flags |= 1 << (int)SteamAchievement.HIGH_INK_CLEAR;
            AddEarned(flags);
        }

        internal static void RecordTeammateThrow()
        {
            if (!Enabled) return;
            string key = AccountKey("teammate_throws");
            int count = Mathf.Clamp(PlayerPrefs.GetInt(key), 0, 10);
            if (count < 10) Persist(key, ++count);
            if (count >= 10) Earn(SteamAchievement.THROW_TEAMMATE_10);
        }

        private static void Persist(string key, int value)
        {
            try
            {
                PlayerPrefs.SetInt(key, value);
                PlayerPrefs.Save();
            }
            catch (PlayerPrefsException exception)
            {
                Debug.LogWarning("[NICO DRAW Steam] Could not save achievement progress: " + exception.Message);
            }
        }

#if NICO_DRAW_STEAM && !DISABLESTEAMWORKS && (UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN)
        private static readonly SteamAchievement[] Achievements = (SteamAchievement[])Enum.GetValues(typeof(SteamAchievement));
        private static Callback<UserStatsStored_t> callback;
        private static int submitted;
        private static string submittedAccount;
        private static float nextAttempt;

        internal static void Tick()
        {
            if (!Enabled || !SteamUser.BLoggedOn() || Time.unscaledTime < nextAttempt) return;
            nextAttempt = Time.unscaledTime + 5f;
            callback ??= Callback<UserStatsStored_t>.Create(OnStatsStored);
            string account = SteamPlatformAuth.SteamId;
            int pending = PlayerPrefs.GetInt(AccountKey("earned")) & ~PlayerPrefs.GetInt(AccountKey("uploaded"));
            if (pending == 0) return;

            int ready = 0;
            foreach (SteamAchievement achievement in Achievements)
            {
                int bit = 1 << (int)achievement;
                if ((pending & bit) == 0) continue;
                string apiName = "ACH_" + achievement;
                if (SteamUserStats.GetAchievement(apiName, out bool unlocked)
                    && (unlocked || SteamUserStats.SetAchievement(apiName)))
                    ready |= bit;
            }

            if (ready == 0 || !SteamUserStats.StoreStats()) return;
            submitted = ready;
            submittedAccount = account;
            nextAttempt = Time.unscaledTime + 15f;
        }

        private static void OnStatsStored(UserStatsStored_t result)
        {
            if (result.m_nGameID != SteamDistributionIds.ProductAppId
                || submitted == 0 || submittedAccount != SteamPlatformAuth.SteamId)
                return;
            if (result.m_eResult == EResult.k_EResultOK)
            {
                string key = AccountKey("uploaded");
                Persist(key, PlayerPrefs.GetInt(key) | submitted);
            }
            submitted = 0;
            submittedAccount = null;
        }

        internal static void Shutdown()
        {
            callback?.Dispose();
            callback = null;
            submitted = 0;
            submittedAccount = null;
            nextAttempt = 0f;
        }
#endif
    }
}
