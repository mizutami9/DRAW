using System;
using System.Collections;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using Object = UnityEngine.Object;
namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class TitleInputRegression
    {
        const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        const string Pending = "PICO.TitleInputRegression";
        static IEnumerator routine;
        static int checks;
        static TitleInputRegression() { EditorApplication.playModeStateChanged += Changed; }
        public static void Run()
        {
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        static void Changed(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false); routine = Checks(); EditorApplication.update += Tick;
        }
        static void Tick()
        {
            try { if (routine.MoveNext()) return; Debug.Log("[TITLE INPUT] PASS " + checks + " checks"); EditorApplication.update -= Tick; EditorApplication.Exit(0); }
            catch (Exception e) { Debug.LogException(e); EditorApplication.update -= Tick; EditorApplication.Exit(1); }
        }
        static IEnumerator Checks()
        {
            float until = Time.realtimeSinceStartup + 2f;
            while (Time.realtimeSinceStartup < until) yield return null;
            var stage = Object.FindFirstObjectByType<StageManager>();
            stage.EnterTitle();
            yield return null;
            var coop = stage.GetComponent<LocalCoopSessionManager>();
            var binding = stage.LocalPlayers[0].InputBinding;
            binding.BindAutoPrimary();
            var pad = InputSystem.AddDevice<Gamepad>();
            yield return null;
            Check(!binding.HasUsableGamepad, "USB detection alone does not pair P1");
            Check(!binding.GameplayInputSuppressed, "idle controller does not suppress title keyboard movement");
            Check(binding.DeviceDisplayName == LocalizationManager.T("input_device_keyboard_mouse"), "unpaired roster shows keyboard/mouse");
            InputState.Change(pad.leftStick, Vector2.right);
            Check(binding.ReadMoveX() == 0, "unjoined stick cannot control P1");
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(GamepadButton.Start));
            InputSystem.Update();
            yield return null; yield return null;
            Check(binding.Kind == LocalPlayerInputBinding.DeviceKind.Gamepad, "START pairs P1 through real join handler");
            Check(binding.GamepadDeviceId == pad.deviceId, "START pairs the correct device");
            Check(binding.GameplayInputSuppressed, "paired title pad reserves input for menu cursor");
            var cursor = (Canvas)Get(coop, "controllerCursorCanvas");
            Check(cursor != null && cursor.gameObject.activeSelf, "paired pad can operate title UI cursor");
            InputSystem.QueueStateEvent(pad, new GamepadState()); InputSystem.Update();
            stage.SelectStage("1-1");
            until = Time.realtimeSinceStartup + 1f;
            while (Time.realtimeSinceStartup < until) yield return null;
            InputState.Change(pad.leftStick, Vector2.right);
            Debug.Log("[TITLE INPUT] gameplay active=" + stage.IsGameplayActive + " suppressed=" + binding.GameplayInputSuppressed + " kind=" + binding.Kind + " move=" + binding.ReadMoveX() + " pad=" + pad.leftStick.ReadValue());
            Check(!binding.GameplayInputSuppressed && binding.ReadMoveX() > .9f, "paired pad moves in gameplay");
            InputState.Change(pad, new GamepadState().WithButton(GamepadButton.South));
            Check(binding.JumpHeld(), "paired pad reads jump in gameplay");
            binding.BindAutoPrimary(); InputSystem.RemoveDevice(pad);
            var ui = Object.FindFirstObjectByType<UIManager>(); ui.HideGameplayNotice();
            Call(stage, "SetSpectatedPlayer", stage.LocalPlayers[0], true);
            var notice = (GameObject)Get(ui, "gameplayNotice");
            Check(notice == null || !notice.activeSelf, "offline spectator changes show no notice");
            stage.EnterTitle(); stage.OpenMultiMenu(); yield return null;
            var multi = Object.FindFirstObjectByType<MultiMenuController>();
            Check(!Find(multi.transform, "MultiRandomButton").gameObject.activeSelf, "random matchmaking entry hidden");
            multi.ShowCreateRoom(); yield return null;
            Check(Find(multi.transform, "MultiCreateVisibilityButton").gameObject.activeSelf, "room proof visibility setting retained");
            stage.OpenStageSelect(); yield return null;
            Check(!Find(ui.transform, "StageSelectEditModeButton").gameObject.activeSelf, "stage editing button hidden");
            stage.EnterTitle(); stage.OpenOptionMenu(); yield return null;
            var arrow = Find(ui.transform, "DropdownArrow");
            Check(arrow == null || !arrow.gameObject.activeSelf, "popup language selector has no dropdown arrow");
            foreach (string name in new[] { "TitleFeedbackButton", "TitleWishlistButton", "ClearFeedbackButton", "ClearWishlistButton" })
            { var button = Find(ui.transform, name); Check(button == null || !button.gameObject.activeSelf, name + " removed"); }
        }
        static Transform Find(Transform root, string name)
        { foreach (var t in root.GetComponentsInChildren<Transform>(true)) if(t.name == name) return t; return null; }
        static object Get(object o,string n) => o.GetType().GetField(n,F).GetValue(o);
        static void Call(object o,string n,params object[] args) => o.GetType().GetMethod(n,F).Invoke(o,args);
        static void Check(bool ok,string message) { if(!ok) throw new Exception(message); checks++; Debug.Log("[TITLE INPUT] " + message); }
    }
}





