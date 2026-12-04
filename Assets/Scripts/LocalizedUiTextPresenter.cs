using UnityEngine;
using UnityEngine.UI;

namespace DrawBody.Prototype
{
    // Event-driven presentation only. Do not reshape editable input/caret data.
    [DisallowMultipleComponent, RequireComponent(typeof(Text))]
    [DefaultExecutionOrder(30000)]
    public sealed class LocalizedUiTextPresenter : MonoBehaviour
    {
        private Text source;
        private Font originalFont;
        private InputField parentInput;
        private string logicalText, displayedText;
        private bool dirty = true, applying;
        private string lastLanguage;
        private Font appliedFont;
        private Vector2 lastRect;
        private int lastSize;
        private FontStyle lastStyle;
        private float lastSpacing, lastPixelsPerUnit;

        internal static void Bind(Text text)
        {
            if (text == null) return;
            if (text.GetComponent<LocalizedUiTextPresenter>() == null)
                text.gameObject.AddComponent<LocalizedUiTextPresenter>();
        }

        private void Awake()
        {
            source = GetComponent<Text>(); originalFont = source.font; parentInput = source.GetComponentInParent<InputField>();
        }
        private void OnEnable()
        {
            if (source == null) { source = GetComponent<Text>(); originalFont = source.font; parentInput = source.GetComponentInParent<InputField>(); }
            source.RegisterDirtyVerticesCallback(MarkDirty);
            LocalizationManager.LanguageChanged += OnLanguageChanged;
            dirty = true;
        }
        private void OnTransformParentChanged()
        {
            if (source != null) parentInput = source.GetComponentInParent<InputField>();
            dirty = true;
        }
        private void OnDisable()
        {
            if (source != null) source.UnregisterDirtyVerticesCallback(MarkDirty);
            LocalizationManager.LanguageChanged -= OnLanguageChanged;
        }
        private void MarkDirty() { if (!applying) dirty = true; }
        private void OnLanguageChanged() { dirty = true; }
        private void LateUpdate() => RefreshNow();

        public void RefreshNow()
        {
            if (!dirty || source == null) return;
            applying = true;
            try
            {
                bool sameLayout = lastLanguage == LocalizationManager.CurrentLanguageCode && source.font == appliedFont
                    && source.rectTransform.rect.size == lastRect && source.fontSize == lastSize && source.fontStyle == lastStyle
                    && Mathf.Approximately(source.lineSpacing, lastSpacing) && Mathf.Approximately(source.pixelsPerUnit, lastPixelsPerUnit);
                if (sameLayout && (source.text == logicalText || source.text == displayedText))
                {
                    if (source.text != displayedText) source.text = displayedText;
                    dirty = false;
                    return;
                }
                if (source.text != displayedText) logicalText = source.text;
                logicalText ??= source.text;
                Font font = LocalizationManager.LoadFontForText(logicalText, LocalizationManager.LoadCurrentFont(originalFont != null ? originalFont : source.font));
                if (font != null && source.font != font) source.font = font;
                displayedText = parentInput != null && parentInput.textComponent == source
                    ? logicalText : LocalizedDisplayText.PrepareUi(source, logicalText);
                if (source.text != displayedText) source.text = displayedText;
                lastLanguage = LocalizationManager.CurrentLanguageCode; appliedFont = source.font;
                lastRect = source.rectTransform.rect.size; lastSize = source.fontSize; lastStyle = source.fontStyle;
                lastSpacing = source.lineSpacing; lastPixelsPerUnit = source.pixelsPerUnit;
                dirty = false;
            }
            finally { applying = false; }
        }
    }
}
