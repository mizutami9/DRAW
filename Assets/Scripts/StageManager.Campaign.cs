using System;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;

namespace DrawBody.Prototype
{
    public sealed partial class StageManager
    {
        private const string ProgressMessage = "campaign_progress";
        private const string AchievementMessage = "steam_achievement";
        private ulong hostCampaignProgress;
        private bool hasHostCampaignProgress;
        private float nextCampaignProgressSend;
        private StageEndingSequence stageEnding;

        internal event Action CampaignProgressChanged;
        internal bool UsesHostCampaignProgress => onlineManager?.CurrentLobby != null
            && !IsLocalOnlineHost(onlineManager.CurrentLobby);
        internal bool HasCampaignProgress => !UsesHostCampaignProgress || hasHostCampaignProgress;
        internal string CampaignProgressScope => UsesHostCampaignProgress ? onlineManager.CurrentLobby.LobbyId : string.Empty;
        internal ulong CampaignProgress => UsesHostCampaignProgress ? hostCampaignProgress : StageProgressStore.ReadMask();
        internal bool IsTestingEditedStage => testingEditedStage;
        internal bool CanRecordStageAchievement => stageStarted && !testingEditedStage
            && StageProgressStore.TryParse(currentStageId, out _, out _);

        private void RecordClearAchievements()
        {
            if (!CanRecordStageAchievement || !SteamAchievements.Enabled) return;
            SteamAchievements.RecordStageClear(currentStageId, GetInkBudgetPlayerCount() >= 2);
            foreach (PlayerController2D local in localPlayers)
            {
                if (local != null && local.isActiveAndEnabled)
                    SteamAchievements.RecordDrawingClear(local.GetComponent<PlayerAbilityController>());
            }
        }

        internal void AwardStageAchievement(SteamAchievement achievement, PlayerController2D recipient)
        {
            if (!CanRecordStageAchievement || recipient == null) return;
            if (localPlayers.Contains(recipient)) SteamAchievements.Earn(achievement);
            else if (IsOnlineStageHost)
            {
                string recipientId = GetOnlinePlayerId(recipient);
                if (string.IsNullOrEmpty(recipientId)) return;
                onlineManager.SendGimmickData(new OnlineGimmickData
                {
                    ObjectId = recipientId,
                    Kind = AchievementMessage,
                    Json = achievement.ToString()
                });
            }
        }

        private void ApplyStageAchievement(OnlineGimmickData data)
        {
            if (!CanRecordStageAchievement || !UsesHostCampaignProgress || !IsOnlineHostPlayer(data.PlayerId)
                || !OnlinePlayerIdentity.IsOwnedByConnection(data.ObjectId, onlineManager.LocalPlayerId))
                return;
            switch (data.Json)
            {
                case nameof(SteamAchievement.RAINBOW_COIN):
                    SteamAchievements.Earn(SteamAchievement.RAINBOW_COIN);
                    break;
                case nameof(SteamAchievement.TEAM_RICOCHET) when currentStageId == "10-3":
                    SteamAchievements.Earn(SteamAchievement.TEAM_RICOCHET);
                    break;
                case nameof(SteamAchievement.COOP_SCALE):
                    SteamAchievements.Earn(SteamAchievement.COOP_SCALE);
                    break;
            }
        }

        internal bool CanChooseStage(string stageId) => DemoAccessPolicy.IsStageAllowed(stageId)
            && !stageSelectRemoteWaiting && IsCampaignStageUnlocked(stageId);

        private bool IsCampaignStageUnlocked(string stageId) => DemoAccessPolicy.IsDemoBuild
            || StageSelectEditMode || StageProgressStore.IsUnlocked(CampaignProgress, stageId);

        private void ResetHostCampaignProgress()
        {
            hostCampaignProgress = 0;
            hasHostCampaignProgress = false;
            nextCampaignProgressSend = 0f;
            CampaignProgressChanged?.Invoke();
        }

        private void BroadcastCampaignProgress(bool force = false)
        {
            OnlineLobbyInfo lobby = onlineManager?.CurrentLobby;
            if (lobby == null || !IsLocalOnlineHost(lobby) || onlineSessionEnding) return;
            if (!force && Time.unscaledTime < nextCampaignProgressSend) return;
            nextCampaignProgressSend = Time.unscaledTime + 3f;
            onlineManager.SendGimmickData(new OnlineGimmickData
            {
                Kind = ProgressMessage,
                ObjectId = lobby.LobbyId,
                Json = StageProgressStore.ReadMask().ToString("X", CultureInfo.InvariantCulture)
            });
        }

        private void ApplyHostCampaignProgress(string value)
        {
            if (!ulong.TryParse(value, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ulong mask)
                || (mask & ~StageProgressStore.ValidMask) != 0) return;
            if (hasHostCampaignProgress && hostCampaignProgress == mask) return;
            hostCampaignProgress = mask;
            hasHostCampaignProgress = true;
            CampaignProgressChanged?.Invoke();
        }

        private void StopStageEnding()
        {
            if (stageEnding == null) return;
            stageEnding.gameObject.SetActive(false);
            Destroy(stageEnding.gameObject);
            stageEnding = null;
        }

        private void FinishStageEnding()
        {
            // Guests stay on the last shot until the host opens stage select.
            if (UsesHostCampaignProgress) return;
            if (onlineManager?.CurrentLobby != null && IsLocalOnlineHost(onlineManager.CurrentLobby))
                OpenStageSelectFromMultiLobby();
            else OpenStageSelect();
        }

        internal void GetEndingPlayers(List<PlayerController2D> players)
        {
            GetClearCelebrationPlayers(players);
            if (players.Count == 0) players.Add(ActivePlayerController != null ? ActivePlayerController : primaryPlayer);

            // A late peer can still be rebuilding an avatar when the clear
            // arrives. Reserve a walker for every roster slot in that case.
            int expected = IsOnlineInStage() ? onlineManager.GetInkBudgetPlayerCount() : players.Count;
            while (players.Count < expected) players.Add(null);
        }

    }
}
