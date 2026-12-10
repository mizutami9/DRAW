using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    [RequireComponent(typeof(Button))]
    public sealed class GameplayButtonCommand : MonoBehaviour
    {
        public enum Command
        {
            Redraw,
            Retry,
            Menu,
            CloseDrawing,
            StageSelect,
            AddCharacter,
            DeleteCharacter,
            SwitchCharacter,
            Continue,
            Option,
            Title,
            Exit,
            LeaveSession
        }

        [SerializeField] private StageManager stageManager;
        [SerializeField] private UIManager uiManager;
        [SerializeField] private OnlineManager onlineManager;
        [SerializeField] private Command command;
        private Button button;
        private Vector3 initialScale;

        private void Awake()
        {
            if (stageManager == null)
            {
                stageManager = FindFirstObjectByType<StageManager>();
            }

            if (uiManager == null)
            {
                uiManager = FindFirstObjectByType<UIManager>();
            }

            if (onlineManager == null)
            {
                onlineManager = FindFirstObjectByType<OnlineManager>();
            }

            button = GetComponent<Button>();
            initialScale = transform.localScale;
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            button.onClick.AddListener(Execute);
            RefreshOnlineVisibility();
        }

        private void Update()
        {
            RefreshOnlineVisibility();
            RefreshRedrawState();
        }

        private void RefreshRedrawState()
        {
            if (command != Command.Redraw) return;

            bool available = stageManager != null && stageManager.CanEnterDrawingMode();
            CanvasGroup group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();

            group.alpha = available ? 1f : 0.42f;
            group.interactable = available;
            group.blocksRaycasts = available;

            if (button != null)
            {
                button.interactable = available;
            }
        }

        private void Execute()
        {
            if (IsCharacterManagementCommand()
                && stageManager != null
                && !CanUseCharacterCommand())
            {
                stageManager.ShowReadyRoomOnlyCharacterChangeNotice();
                EventSystem.current?.SetSelectedGameObject(null);
                return;
            }

            if (IsCharacterManagementCommand() && IsOnlineActive())
            {
                EventSystem.current?.SetSelectedGameObject(null);
                return;
            }

            switch (command)
            {
                case Command.Redraw:
                    stageManager?.EnterDrawingMode();
                    break;
                case Command.Retry:
                    if (uiManager != null) uiManager.ShowGameplayActionConfirm(Command.Retry);
                    else stageManager?.Retry();
                    break;
                case Command.Menu:
                    uiManager?.ToggleMenu();
                    break;
                case Command.Continue:
                    uiManager?.HideMenu();
                    break;
                case Command.Option:
                    uiManager?.HideMenu();
                    stageManager?.OpenOptionMenu();
                    break;
                case Command.Title:
                    uiManager?.HideMenu();
                    stageManager?.EnterTitle();
                    break;
                case Command.Exit:
                    uiManager?.HideMenu();
                    stageManager?.ExitGame();
                    break;
                case Command.LeaveSession:
                    stageManager?.RequestLeaveSession();
                    break;
                case Command.CloseDrawing:
                    stageManager?.RequestCancelDrawingMode();
                    break;
                case Command.StageSelect:
                    if (uiManager != null) uiManager.ShowGameplayActionConfirm(Command.StageSelect);
                    else if (stageManager != null && stageManager.IsOnlineStageActive)
                        stageManager.OpenStageSelectFromMultiLobby();
                    else stageManager?.OpenStageSelect();
                    break;
                case Command.AddCharacter:
                    int previousCount = stageManager != null ? stageManager.LocalPlayers.Count : 0;
                    stageManager?.AddCharacter();
                    if (stageManager != null && stageManager.LocalPlayers.Count > previousCount
                        && stageManager.ActivePlayerController?.InputBinding?.HasUsableGamepad == true)
                        uiManager?.CloseGameplayHudDrawer();
                    break;
                case Command.DeleteCharacter:
                    stageManager?.DeleteAddedCharacter();
                    break;
                case Command.SwitchCharacter:
                    stageManager?.SwitchCharacter();
                    break;
            }

            EventSystem.current?.SetSelectedGameObject(null);
        }

        public void Configure(Command nextCommand)
        {
            command = nextCommand;
        }

        private void RefreshOnlineVisibility()
        {
            if (!IsCharacterManagementCommand())
            {
                return;
            }

            bool visible = !IsOnlineActive();
            bool available = visible
                && CanUseCharacterCommand();
            CanvasGroup group = GetComponent<CanvasGroup>();
            if (group == null) group = gameObject.AddComponent<CanvasGroup>();
            group.alpha = visible ? available ? 1f : 0.42f : 0f;
            group.interactable = available;
            group.blocksRaycasts = available;
            transform.localScale = initialScale;
            if (button != null)
            {
                button.interactable = available;
            }
        }

        private bool IsCharacterManagementCommand()
        {
            return command == Command.AddCharacter
                || command == Command.DeleteCharacter
                || command == Command.SwitchCharacter;
        }

        private bool CanUseCharacterCommand()
        {
            if (stageManager == null) return true;
            switch (command)
            {
                case Command.AddCharacter:
                    return stageManager.CanAddGameplayCharacter;
                case Command.DeleteCharacter:
                    return stageManager.CanDeleteGameplayCharacter;
                case Command.SwitchCharacter:
                    return stageManager.CanSwitchGameplayCharacter;
                default:
                    return true;
            }
        }

        private bool IsOnlineActive()
        {
            if (onlineManager == null)
            {
                return false;
            }

            return onlineManager.State == OnlineConnectionState.InLobby
                || onlineManager.State == OnlineConnectionState.Playing
                || onlineManager.State == OnlineConnectionState.Matching;
        }
    }
}
