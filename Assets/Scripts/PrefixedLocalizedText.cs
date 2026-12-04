using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    public sealed class PrefixedLocalizedText : MonoBehaviour
    {
        [SerializeField] private string key;
        [SerializeField] private string prefix;

        private Text uiText;
        private Font defaultFont;

        private void Awake()
        {
            uiText = GetComponent<Text>();
            defaultFont = uiText != null ? uiText.font : null;
            Refresh();
        }

        private void OnEnable()
        {
            LocalizationManager.LanguageChanged += Refresh;
            Refresh();
        }

        private void OnDisable()
        {
            LocalizationManager.LanguageChanged -= Refresh;
        }

        private void Refresh()
        {
            if (uiText != null && !string.IsNullOrEmpty(key))
            {
                uiText.text = prefix + LocalizationManager.T(key);
                uiText.font = LocalizationManager.LoadCurrentFont(defaultFont);
                LocalizedUiTextPresenter.Bind(uiText);
            }
        }
    }
}
