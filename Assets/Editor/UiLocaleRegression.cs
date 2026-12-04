using System;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class UiLocaleRegression
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic;
        private static void Need(bool condition, string message) { if (!condition) throw new Exception("UI locale: " + message); }
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            string previous = LocalizationManager.CurrentLanguageCode;
            var root = new GameObject("UI locale regression", typeof(RectTransform), typeof(Canvas));
            try
            {
                Font baseline = AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/Yomogi-Regular.ttf");
                var labelObject = new GameObject("Localized label", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                labelObject.transform.SetParent(root.transform, false);
                var label = labelObject.GetComponent<Text>(); label.font = baseline; label.fontSize = 24;
                label.rectTransform.sizeDelta = new Vector2(1000f, 180f);
                var presenter = labelObject.AddComponent<LocalizedUiTextPresenter>();
                presenter.GetType().GetMethod("Awake", F).Invoke(presenter, null);
                Action refresh = () =>
                {
                    presenter.GetType().GetMethod("OnLanguageChanged", F).Invoke(presenter, null);
                    presenter.RefreshNow();
                };
                LocalizationManager.SetLanguage("fr"); label.text = "Fran\u00e7ais"; refresh();
                Font french = label.font; Need(french != baseline, "French did not receive locale font");
                LocalizationManager.SetLanguage("ja"); label.text = "\u65e5\u672c\u8a9e"; refresh();
                Need(label.font == baseline, "French font persisted when returning to Japanese");
                Need(LocalizationManager.LoadCurrentFont(french) == baseline, "Late-created label retained foreign font fallback");
                LocalizationManager.SetLanguage("en"); label.text = "\u0644\u0627\u0639\u0628 3 / 4"; refresh();
                Need(label.font != baseline, "Arabic player name in English locale lacks font fallback");
                Need(label.text.Contains("3 / 4") && !label.text.Contains("ZzMonitor"), "Arabic player-name fraction damaged");
                string shaped = label.text; presenter.RefreshNow(); Need(label.text == shaped, "Presentation was applied twice");
                LocalizationManager.SetLanguage("ar"); label.supportRichText = true;
                label.text = "<color=#00FFFF><b>\u062c\u0627\u0647\u0632 3 / 4</b></color>"; refresh();
                Need(label.text.Contains("<color=#00FFFF><b>") && label.text.Contains("</b></color>"), "RTL damaged formatting tags");
                var inputObject = new GameObject("Editable name", typeof(RectTransform), typeof(InputField));
                inputObject.transform.SetParent(root.transform, false);
                var inputTextObject = new GameObject("Text", typeof(RectTransform), typeof(CanvasRenderer), typeof(Text));
                inputTextObject.transform.SetParent(inputObject.transform, false);
                var input = inputObject.GetComponent<InputField>(); var inputText = inputTextObject.GetComponent<Text>();
                inputText.font = baseline; inputText.fontSize = 24; input.textComponent = inputText;
                string logical = "\u0644\u0627\u0639\u0628"; input.text = logical;
                var inputPresenter = inputTextObject.AddComponent<LocalizedUiTextPresenter>();
                inputPresenter.GetType().GetMethod("Awake", F).Invoke(inputPresenter, null); inputPresenter.RefreshNow();
                Need(input.text == logical && inputText.text == logical, "Editable input/caret data was reshaped");
                Need(inputText.font != baseline, "Editable multilingual name lacks readable font");
                var debug = new GameObject("TitleDebugClearButton", typeof(RectTransform), typeof(Button)); debug.transform.SetParent(root.transform, false);
                var normal = new GameObject("TitleSingleButton", typeof(RectTransform), typeof(Button)); normal.transform.SetParent(root.transform, false);
                ReleaseDebugUiStripper.Strip(root.transform);
                Need(debug == null && normal != null, "Release debug stripping removed a normal control or retained debug UI");
                Debug.Log("[UI LOCALE REGRESSION] PASS / font round trip, cross-script names, Arabic, rich tags, editable input, debug UI stripping");
            }
            finally { Object.DestroyImmediate(root); LocalizationManager.SetLanguage(previous); }
        }
    }
}
