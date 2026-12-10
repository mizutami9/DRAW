using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private static readonly BindingFlags RevisionFlags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static object RevGet(object obj, string name) => obj.GetType().GetField(name, RevisionFlags).GetValue(obj);
        private static void RevSet(object obj, string name, object value) => obj.GetType().GetField(name, RevisionFlags).SetValue(obj, value);
        private static object RevCall(object obj, string name, params object[] values) => obj.GetType().GetMethod(name, RevisionFlags).Invoke(obj, values);
        private IEnumerator ReviewStageRevisions()
        {
            language = "ja"; LocalizationManager.SetLanguage(language);
            ReviewOrdinaryBoxes();
            ReviewLobbyInputBinding();
            foreach (string id in new[] { "8-1", "8-3", "11-3", "12-1", "12-2", "12-3", "13-2", "13-3", "14-1", "14-3" })
            {
                stage.EnterTitle(); stage.SelectStage(id); yield return new WaitForSecondsRealtime(.4f);
                var readyRoom = Object.FindFirstObjectByType<StageChallengeReadyRoomController>();
                if (readyRoom != null) { RevCall(readyRoom, "Launch"); yield return new WaitForSecondsRealtime(.4f); }
                var root = Object.FindFirstObjectByType<StageLoader>().LoadedStageRoot;
                Need(stage.CurrentStageId == id && root != null, "stage loads: " + id);
                if (id == "8-1")
                {
                    var controller = root.GetComponent<StagePillarSurvivalController>(); controller.enabled = false;
                    ReviewPillarWaves(controller);
                }
                if (id == "8-3") ReviewTiltSlots(root.GetComponent<StageTiltBoardController>());
                if (id == "11-3")
                {
                    Need(root.GetComponentsInChildren<StageGun>().Length == 2, "11-3 has two guns");
                    var lights = root.GetComponentsInChildren<StageFlashlight>();
                    Need(lights.Length == 2, "11-3 has two flashlights");
                    var sync = root.GetComponent<StageGimmickSyncManager>();
                    var ids = new HashSet<string>();
                    foreach (var light in lights)
                    {
                        object[] args = { light.transform, null }; bool valid = (bool)RevCall(sync, "TryGetSyncId", args);
                        Need(valid && ids.Add(args[1] as string), "flashlight has independent registered network ID");
                    }
                    var darkness = root.GetComponentInChildren<Stage11DarknessController>();
                    RevCall(darkness, "Update");
                    var material = (Material)RevGet(darkness, "darknessMaterial");
                    Need(material.GetInt("_ConeCount") == 2, "both flashlights illuminate the darkness shader");
                    Need(root.GetComponentsInChildren<StageEditorObject>().Any(x => x.objectId == "11-3_upper_turn_right_arrow"), "upper route has right arrow");
                }
                if (id == "12-1") ReviewCrateRequests(root.GetComponent<StageValueCoinChallengeController>());
                if (id == "12-2" || id == "12-3") ReviewCoinScaling(Object.FindFirstObjectByType<StageLoader>().CurrentStageData);
                if (id == "13-2")
                {
                    var mask = StageSpeciesRules.GetAllowedForStage(id);
                    Need((mask & StageSpeciesMask.Slime) == 0 && (mask & StageSpeciesMask.Human) != 0, "13-2 excludes only slime");
                    var defense = root.GetComponent<StageTowerDefenseController>(); defense.enabled = false;
                    RevSet(defense, "enemySequence", 2); RevCall(defense, "SpawnEnemy", false, 1, 0);
                    Need(root.GetComponentsInChildren<StageBombingEnemy>().Length > 0, "13-2 flyer pattern creates a bomb-dropping enemy");
                    RevCall(defense, "SpawnWavePair");
                    Need((float)RevGet(defense, "nextSpawnAt") - Time.time >= 4.7f, "13-2 initial waves have a lower frequency");
                }
                if (id == "13-3")
                {
                    var controller = root.GetComponent<StageRicochetEnemyChallengeController>(); controller.enabled = false;
                    for (int round = 1; round <= 3; round++)
                    {
                        RevCall(controller, "BeginRound", round);
                        yield return null;
                        var targets = root.GetComponentsInChildren<StageRicochetEnemyTarget>();
                        Need(targets.Length == round * 10, "13-3 round " + round + " enemy population");
                        Need(targets.All(t => t.Hp == 1), "13-3 enemies require one hit");
                        Need(targets.All(t => !(bool)RevGet(RevCall(t, "CreateState"), "Boss")), "13-3 ordinary enemies have no boss badges");
                        RevSet(controller, "phase", Enum.Parse(controller.GetType().GetNestedType("Phase", BindingFlags.NonPublic), "Playing"));
                        int needed = round == 1 ? 5 : round == 2 ? 10 : 20;
                        for (int i = 0; i < needed - 1; i++) RevCall(targets[i], "ApplyBallHit", (Vector2)targets[i].transform.position);
                        Need((int)RevGet(controller, "defeated") == needed - 1, "13-3 counts defeats before threshold");
                        RevCall(targets[needed - 1], "ApplyBallHit", (Vector2)targets[needed - 1].transform.position);
                        Need((int)RevGet(controller, "defeated") == needed, "13-3 reaches requested defeat threshold");
                        yield return Capture("13-3-round-" + round);
                        RevCall(controller, "Update");
                        Need(RevGet(controller, "phase").ToString() == (round == 3 ? "Clear" : "Intermission"), "13-3 correct round transition");
                        yield return null;
                    }
                }
                if (id == "14-1")
                {
                    var controller = root.GetComponent<StageLaserRelayController>();
                    RevSet(controller, "roundReadyAt", Time.unscaledTime - 1);
                    RevSet(controller, "remaining", 0f); RevCall(controller, "Update");
                    Need(RevGet(controller, "phase").ToString() == "Active", "14-1 does not fail at zero time");
                }
                if (id == "14-3")
                {
                    var data = Object.FindFirstObjectByType<StageLoader>().CurrentStageData;
                    var goal = data.objects.First(o => o.type == StageObjectType.Goal);
                    Need(goal.position.x == 86.5f && goal.size.x == 2.4f && Mathf.Abs(goal.position.y - goal.size.y / 2 + 3.1f) < .01f, "14-3 smaller door stays on floor at the right");
                    var follow = view.GetComponent<CameraFollow2D>(); bool wasEnabled = follow != null && follow.enabled;
                    if (follow != null) follow.enabled = false;
                    view.transform.position = new Vector3(84, 0, -10); view.orthographicSize = 6;
                    yield return Capture("14-3-goal-detail");
                    if (follow != null) follow.enabled = wasEnabled;
                }
                if (id != "13-3") yield return Capture("revised-" + id);
            }
            stage.EnterTitle();
        }

        private void ReviewOrdinaryBoxes()
        {
            stage.EnterTitle(); var factory = Object.FindFirstObjectByType<StageObjectFactory>();
            var fixture = new GameObject("Ordinary slime box coverage"); int count = 0;
            var supported = new[] { StageObjectType.WoodBox, StageObjectType.IronBox, StageObjectType.TriangleBox, StageObjectType.FloatingBox, StageObjectType.RubberBox };
            foreach (var kind in supported)
            {
                var data = StageObjectFactory.CreateDefaultData(kind, new Vector2(200, 200)); data.objectId = "revision-box-" + kind;
                var box = factory.Create(data, fixture.transform);
                RevCall(stage, "RequestSlimeBoxBreak", box.transform, new Vector2(200, 200));
                Need(!box.activeSelf, "slime breaks ordinary " + kind); Object.DestroyImmediate(box);
            }
            for (int w = 1; w <= 15; w++) for (int n = 1; n <= 3; n++)
            {
                var data = JsonUtility.FromJson<StageData>(Resources.Load<TextAsset>("Stages/" + w + "-" + n).text);
                Need(data.objects.Select(o => o.objectId).Distinct().Count() == data.objects.Length, "unique object IDs: " + data.id);
                count += data.objects.Count(o => supported.Contains(o.type));
            }
            Need(count > 100, "all 45 stage files audited for ordinary breakable boxes"); Object.DestroyImmediate(fixture);
        }

        [Serializable] private sealed class RevisionWave { public int[] Lanes; }
        private void ReviewLobbyInputBinding()
        {
            var fixture = new GameObject("Lobby keyboard/controller input fixture");
            var binding = fixture.AddComponent<LocalPlayerInputBinding>();
            var oldKeyboard = Keyboard.current; var keyboard = InputSystem.AddDevice<Keyboard>();
            var pad = InputSystem.AddDevice<Gamepad>();
            var primaryBinding = stage.LocalPlayers[0].InputBinding;
            var savedBinding = new Dictionary<string, object>();
            foreach (string field in new[] { "deviceKind", "gamepadDeviceId", "gamepadIdentity", "legacyJoystickNumber", "localPlayerIndex" }) savedBinding[field] = RevGet(primaryBinding, field);
            primaryBinding.BindGamepad(0, pad);
            try
            {
                RevCall(binding, "SetKeyboardGameplayOnly", true);
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.QueueStateEvent(pad, new GamepadState { leftStick = Vector2.up }.WithButton(GamepadButton.South));
                InputSystem.Update();
                Need(binding.ReadMove() == Vector2.zero, "lobby gamepad stick does not move character");
                Need(!binding.JumpHeld(), "lobby gamepad confirm does not jump character");
                Need(binding.ReadUiCursor(false).y > .9f && binding.ConfirmPressed(), "lobby gamepad cursor and confirm remain available");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.D)); InputSystem.Update();
                Need(binding.ReadMoveX() > .9f, "lobby keyboard moves character with a connected gamepad");
                InputSystem.QueueStateEvent(keyboard, new KeyboardState()); InputSystem.Update();
                RevCall(binding, "SetKeyboardGameplayOnly", false);
                Need(binding.ReadMove().y > .9f && binding.JumpHeld(), "stage gamepad movement and jump resume after lobby");
            }
            finally
            {
                foreach (var pair in savedBinding) RevSet(primaryBinding, pair.Key, pair.Value);
                InputSystem.RemoveDevice(keyboard); InputSystem.RemoveDevice(pad);
                if (oldKeyboard != null && oldKeyboard.added) oldKeyboard.MakeCurrent();
                Object.DestroyImmediate(fixture);
            }
        }
        private void ReviewPillarWaves(StagePillarSurvivalController controller)
        {
            object original = RevGet(controller, "onlineManager"), originalStageOnline = RevGet(stage, "onlineManager");
            var fixture = new GameObject("Inactive pillar transport"); fixture.SetActive(false);
            var online = fixture.AddComponent<OnlineManager>();
            var backend = new RainGoalRegression.TestBackend { LocalPlayerId = "host", CurrentLobby = new OnlineLobbyInfo {
                LobbyId = "pillar", Players = new[] { new OnlinePlayerInfo { PlayerId = "host", IsHost = true } } } };
            RevSet(online, "backend", backend); RevSet(controller, "onlineManager", online); RevSet(stage, "onlineManager", online);
            try
            {
                RevisionWave wave = null; backend.Deliver = data => { if (data.Kind == "pillar_survival_wave") wave = JsonUtility.FromJson<RevisionWave>(data.Json); };
                foreach (float fraction in new[] { 0f, .25f, .5f, .75f, 1f })
                {
                    RevSet(controller, "elapsedSeconds", fraction * 60); RevCall(controller, "SpawnNextWave");
                    int expected = 4 + Mathf.FloorToInt(fraction * 4.99f);
                    Need(wave != null && wave.Lanes.Length == expected, "8-1 falling pillar count reduced by one at " + fraction);
                    Need(wave.Lanes.Distinct().Count() == expected && wave.Lanes.All(n => n >= 0 && n < 10), "8-1 host sends unique valid pillar lanes");
                }
            }
            finally { RevSet(controller, "onlineManager", original); RevSet(stage, "onlineManager", originalStageOnline); Object.DestroyImmediate(fixture); }
        }

        private void ReviewCoinScaling(StageData data)
        {
            object original = RevGet(stage, "onlineManager");
            var fixture = new GameObject("Inactive coin count transport"); fixture.SetActive(false);
            var online = fixture.AddComponent<OnlineManager>();
            var backend = new RainGoalRegression.TestBackend { LocalPlayerId = "host", CurrentLobby = new OnlineLobbyInfo { LobbyId = "coin" } };
            RevSet(online, "backend", backend); RevSet(stage, "onlineManager", online);
            try
            {
                for (int count = 1; count <= 4; count++)
                {
                    backend.CurrentLobby.Players = Enumerable.Range(0, count).Select(i => new OnlinePlayerInfo { PlayerId = i == 0 ? "host" : "guest-" + i, IsHost = i == 0 }).ToArray();
                    RevCall(stage, "ConfigureStageRule", data);
                    Need(stage.ChallengeRequiredCollectionCount == (data.id == "12-2" ? 600 + count * 150 : 100 + count * 50), "coin target for " + data.id + " / " + count + " players");
                }
            }
            finally { RevSet(stage, "onlineManager", original); RevCall(stage, "ConfigureStageRule", data); Object.DestroyImmediate(fixture); }
        }

        private void ReviewTiltSlots(StageTiltBoardController controller)
        {
            controller.enabled = false;
            object originalStageOnline = RevGet(stage, "onlineManager"), originalOnline = RevGet(controller, "onlineManager");
            var fixture = new GameObject("Inactive revision transport"); fixture.SetActive(false);
            var online = fixture.AddComponent<OnlineManager>();
            var backend = new RainGoalRegression.TestBackend { CurrentLobby = new OnlineLobbyInfo { LobbyId = "revision", Players = new[] {
                new OnlinePlayerInfo { PlayerId = "host", IsHost = true }, new OnlinePlayerInfo { PlayerId = "guest" } } }, LocalPlayerId = "guest" };
            RevSet(online, "backend", backend); RevSet(stage, "onlineManager", online); RevSet(controller, "onlineManager", online);
            try
            {
                for (int round = 1; round <= 3; round++)
                {
                    RevCall(controller, "BeginRound", round, 0);
                    int slot = (int)RevCall(controller, "ResolvePlayerSlot", stage.LocalPlayers[0], 0, 1);
                    Need(slot == 1, "8-3 round " + round + " P2 retains lobby slot with only one generated body");
                    Need((int)RevCall(controller, "GetAssignedEdge", 0) != (int)RevCall(controller, "GetAssignedEdge", slot), "8-3 P1/P2 use separate edges");
                }
                string key = "stage_progress_clear_v1_8-3"; int previous = PlayerPrefs.GetInt(key, 0);
                PlayerPrefs.SetInt(key, 0); RevCall(stage, "RecordStageClearProgress", "8-3");
                Need(StageProgressStore.IsCleared("8-3"), "guest clear is saved locally");
                PlayerPrefs.SetInt(key, previous); PlayerPrefs.Save();
                backend.State = OnlineConnectionState.InLobby; RevSet(stage, "titleMode", true);
                Need((bool)typeof(StageManager).GetProperty("AllowsKeyboardLobbyPlay", RevisionFlags).GetValue(stage), "mouse/keyboard lobby playground is available");
                stage.SetTitleTextInputActive(true);
                Need(!(bool)typeof(StageManager).GetProperty("AllowsKeyboardLobbyPlay", RevisionFlags).GetValue(stage), "typing a room code blocks character movement");
                stage.SetTitleTextInputActive(false); RevSet(stage, "titleMode", false);
            }
            finally { RevSet(stage, "onlineManager", originalStageOnline); RevSet(controller, "onlineManager", originalOnline); Object.DestroyImmediate(fixture); }
        }

        private void ReviewCrateRequests(StageValueCoinChallengeController controller)
        {
            controller.enabled = false; RevSet(controller, "phase", 0);
            var crates = controller.GetComponentsInChildren<StageValueCrate>();
            var crate = crates.First();
            var attacker = stage.LocalPlayers[0]; var carry = attacker.GetComponent<PlayerCarryController>();
            object[] geometry = { Vector2.right, new Bounds(), Vector2.zero, Vector2.zero, Vector2.zero, 0f };
            RevCall(carry, "GetSlimeSpikeGeometry", geometry);
            var attackPoint = (Vector2)geometry[3];
            crate.transform.position = attackPoint;
            crate.GetComponent<Rigidbody2D>().position = attackPoint;
            Physics2D.SyncTransforms(); RevCall(carry, "HitEnemiesWithSlimeSpike", Vector2.right);
            Need(crate.IsBroken, "12-1 local attack breaks a value crate");
            Need(crates.Length > 100, "12-1 crate field remains intact");
            var candidate = crates.First(c => !c.IsBroken); candidate.transform.position = attackPoint;
            candidate.GetComponent<Rigidbody2D>().position = attackPoint; Physics2D.SyncTransforms();
            object oldOnline = RevGet(stage, "onlineManager"), oldControllerOnline = RevGet(controller, "onlineManager");
            var fixture = new GameObject("Inactive crate transport"); fixture.SetActive(false);
            var online = fixture.AddComponent<OnlineManager>();
            var backend = new RainGoalRegression.TestBackend { LocalPlayerId = "guest", CurrentLobby = new OnlineLobbyInfo {
                LobbyId = "crate-review", Players = new[] { new OnlinePlayerInfo { PlayerId = "host", IsHost = true }, new OnlinePlayerInfo { PlayerId = "guest" } } } };
            RevSet(online, "backend", backend); RevSet(stage, "onlineManager", online); RevSet(controller, "onlineManager", online);
            var remote = (Dictionary<string, PlayerController2D>)RevGet(stage, "onlineRemotePlayers");
            object oldSpecies = RevGet(attacker, "currentSpecies");
            try
            {
                RevSet(attacker, "currentSpecies", DrawManager.Species.Slime);
                OnlineGimmickData request = null; backend.Deliver = packet => request = packet;
                candidate.Hit(attackPoint, attacker);
                Need(request != null && request.Kind == "value_crate_break_request", "participant sends slime crate hit to host");
                Need(!candidate.IsBroken, "participant waits for host confirmation");
                backend.LocalPlayerId = "host"; remote["guest"] = attacker;
                RevCall(controller, "HandleNetworkData", request);
                Need(candidate.IsBroken, "host validates and confirms participant slime hit");
                var far = crates.First(c => !c.IsBroken); far.transform.position = attackPoint + Vector2.right * 100;
                far.GetComponent<Rigidbody2D>().position = far.transform.position; Physics2D.SyncTransforms();
                var forged = new OnlineGimmickData { Kind = "value_crate_break_request", ObjectId = far.CrateId, PlayerId = "guest",
                    Json = "{\"Id\":\"" + far.CrateId + "\",\"CollectorId\":\"guest\"}" };
                RevCall(controller, "HandleNetworkData", forged);
                Need(!far.IsBroken, "host rejects a distant crate hit");
                forged.PlayerId = "stranger"; RevCall(controller, "HandleNetworkData", forged);
                Need(!far.IsBroken, "host rejects unregistered player hit");
            }
            finally
            {
                remote.Remove("guest"); RevSet(attacker, "currentSpecies", oldSpecies);
                RevSet(stage, "onlineManager", oldOnline); RevSet(controller, "onlineManager", oldControllerOnline); Object.DestroyImmediate(fixture);
            }
        }
    }
}
