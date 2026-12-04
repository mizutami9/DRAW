using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    [RequireComponent(typeof(Button))]
    public sealed class StageSelectButtonCommand : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
    {
        [SerializeField] private StageManager stageManager;
        [SerializeField] private string stageId = "1-0";

        public string StageId => stageId;

        private void Awake()
        {
            if (stageManager == null)
            {
                stageManager = FindFirstObjectByType<StageManager>();
            }

            Button button = GetComponent<Button>();
            Navigation navigation = button.navigation;
            navigation.mode = Navigation.Mode.None;
            button.navigation = navigation;
            button.onClick.AddListener(SelectStage);
            if (DemoAccessPolicy.IsDemoBuild)
            {
                button.interactable = DemoAccessPolicy.IsStageAllowed(stageId);
                if (stageId == "1-0") gameObject.SetActive(false);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            GetComponentInParent<StageSelectVisualPolisher>()?.ShowUnlockRequirements(this);
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            GetComponentInParent<StageSelectVisualPolisher>()?.HideUnlockRequirements(this);
        }

        private void OnDisable() => OnPointerExit(null);

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || GetComponent<Button>().IsInteractable()) return;
            GameSfx.Play(SfxId.UiStageLocked);
            GetComponentInParent<StageSelectVisualPolisher>()?.ShowUnlockRequirements(this);
        }

        private void SelectStage()
        {
            if (stageManager == null || !stageManager.CanChooseStage(stageId)) return;
            stageManager?.SelectStage(stageId);
            EventSystem.current?.SetSelectedGameObject(null);
        }
    }
}
