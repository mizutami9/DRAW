using System;
using UnityEngine;

namespace DrawBody.Prototype
{
    public enum OnlineConnectionState
    {
        Offline,
        LoggingIn,
        Online,
        Matching,
        InLobby,
        Playing,
        Error
    }

    public enum OnlineLobbyMode
    {
        None,
        Random,
        Room
    }

    [Serializable]
    public sealed class OnlinePlayerInfo
    {
        public string PlayerId;
        public string ConnectionId;
        public int LocalPlayerIndex;
        public string InputDevice;
        public string DisplayName;
        public bool IsHost;
        public bool IsReady;
        public int PlayerSlot = -1;
    }

    [Serializable]
    public sealed class OnlineLobbyInfo
    {
        public string LobbyId;
        public string RoomCode;
        public string RoomName;
        public string StageId = "1-1";
        public int StageRevision;
        public int RetryRevision;
        public int MaxPlayers = 4;
        public OnlineLobbyMode Mode;
        public OnlinePlayerInfo[] Players = Array.Empty<OnlinePlayerInfo>();
    }

    [Serializable]
    public sealed class OnlineBodyData
    {
        public string PlayerId;
        public string ConnectionId;
        public int LocalPlayerIndex;
        public string InputDevice;
        public string ContentFingerprint;
        public int Revision;
        public string BodyHash;
        public string Json;
    }

    [Serializable]
    public sealed class SerializableBodyDrawing
    {
        public string Species;
        public bool Mirrored;
        public int CoordinateVersion;
        public SerializableBodyPartDrawing[] Parts = Array.Empty<SerializableBodyPartDrawing>();
    }

    [Serializable]
    public sealed class SerializableBodyPartDrawing
    {
        public string Part;
        public Vector2[] Points = Array.Empty<Vector2>();
        public float[] StrokeWidths = Array.Empty<float>();
        public float Ink;
    }

    [Serializable]
    public sealed class OnlineInputData
    {
        public string PlayerId;
        public string ContentFingerprint;
        public string StageId;
        public int StageRevision;
        public int RetryRevision;
        public float MoveX;
        public bool JumpPressed;
        public bool DrawOpen;
        public double ClientTime;
    }

    [Serializable]
    public sealed class OnlinePlayerState
    {
        public string PlayerId;
        public string ConnectionId;
        public int LocalPlayerIndex;
        public string InputDevice;
        public string ContentFingerprint;
        public string StageId;
        public int StageRevision;
        public int RetryRevision;
        public string DisplayName;
        public int Sequence;
        public int PlayerSlot;
        public int BodyRevision;
        public string BodyHash;
        public string BodySpecies;
        public Vector2 Position;
        public Vector2 Velocity;
        public float Rotation;
        public int FacingDirection;
        public bool Redrawing;
        public bool Respawning;
        public bool Eliminated;
        public bool TurtleShelled;
        public bool Grounded;
        public bool WallSticking;
        public bool Gliding;
        public int JumpSequence;
        public int LandingSequence;
        public bool HardLanding;
        public bool AimingWeapon;
        public Vector2 AimDirection;
        public float SpeedBoostMultiplier;
        public float SpeedBoostRemaining;
        public float RespawnRemaining;
        public float RespawnGraceRemaining;
        public int EmoteId = -1;
        public int EmoteSequence;
        public float EmoteRemaining;
        public string SlimeAttachedToPlayerId;
        public string CarriedPlayerId;
        public string CarryAction;
        public Vector2 CarryOffset;
        public int CarryEventSequence;
        public bool HumanCarryStruggling;
        public string LastAppliedThrowCarrierId;
        public int LastAppliedThrowSequence;
    }

    public static class OnlinePlayerIdentity
    {
        private const string Separator = "#L";

        public static string Compose(string connectionId, int localPlayerIndex)
        {
            if (string.IsNullOrEmpty(connectionId)) connectionId = "local";
            return localPlayerIndex <= 0 ? connectionId : connectionId + Separator + localPlayerIndex;
        }

        public static bool IsOwnedByConnection(string playerId, string connectionId)
        {
            return TryGetLocalPlayerIndex(playerId, connectionId, out _);
        }

        public static bool TryGetLocalPlayerIndex(
            string playerId,
            string connectionId,
            out int localPlayerIndex)
        {
            localPlayerIndex = -1;
            if (string.IsNullOrEmpty(playerId) || string.IsNullOrEmpty(connectionId)) return false;
            if (playerId == connectionId)
            {
                localPlayerIndex = 0;
                return true;
            }

            string prefix = connectionId + Separator;
            if (!playerId.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string suffix = playerId.Substring(prefix.Length);
            if (!int.TryParse(suffix, out int parsed) || parsed < 1
                || parsed >= StageManager.MaxLocalPlayersPerConnection) return false;
            if (playerId != Compose(connectionId, parsed)) return false;
            localPlayerIndex = parsed;
            return true;
        }

        public static string ValidateOrPrimary(string claimedPlayerId, string connectionId)
        {
            return IsOwnedByConnection(claimedPlayerId, connectionId) ? claimedPlayerId : connectionId;
        }
    }

    [Serializable]
    public sealed class OnlineCarryData
    {
        public string CarrierPlayerId;
        public string ContentFingerprint;
        public string StageId;
        public int StageRevision;
        public int RetryRevision;
        public string TargetPlayerId;
        public string Action;
        public Vector2 ReleaseVelocity;
        public Vector2 ReleasePosition;
        public Vector2 LocalOffset;
        public int EventSequence;
    }

    [Serializable]
    public sealed class OnlineGimmickData
    {
        public string PlayerId;
        public string ContentFingerprint;
        public string StageId;
        public int StageRevision;
        public int RetryRevision;
        public string ObjectId;
        public string Kind;
        public string Json;
        public int Sequence;
    }

    [Serializable]
    public sealed class OnlineTransformGimmickState
    {
        public Vector2 Position;
        public Vector2 Velocity;
        public float Rotation;
        public float AngularVelocity;
        public bool Active;
    }

    [Serializable]
    public sealed class OnlineLinkGimmickState
    {
        public string TargetId;
        public string Action;
        public float Progress;
        public bool Active;
        public bool Pressed;
    }
}
