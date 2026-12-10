using System.Collections;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public sealed partial class TitleRenewalReviewRunner
    {
        private GameObject UiPanel(string field) => (GameObject)typeof(UIManager).GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ui);
        private IEnumerator ReviewCurrentLayoutConcepts()
        {
            stage.EnterTitle(); yield return new WaitForSecondsRealtime(.7f);
            foreach (var lang in LocalizationManager.SupportedLanguages)
            {
                LocalizationManager.SetLanguage(lang.code);
                Need(LocalizationManager.T("title_menu_local") == "LOCAL PLAY" && LocalizationManager.T("title_menu_online") == "ONLINE PLAY"
                    && LocalizationManager.T("title_menu_draw") == "DRAW CHARACTER" && LocalizationManager.T("title_menu_settings") == "SETTINGS"
                    && LocalizationManager.T("title_menu_exit") == "EXIT", "title menu remains English: " + lang.code);
            }
            foreach (var lang in new[] { "ja", "en", "ar" })
            { language=lang; LocalizationManager.SetLanguage(lang); yield return Capture("title-english"); }
            language="ja"; LocalizationManager.SetLanguage(language);
            yield return Click("TitleSingleButton"); yield return new WaitForSecondsRealtime(.5f);
            yield return CompareCurrentLayout("01-stage-select", UiPanel("stageSelectPanel"));
            ui.SetStageSelect(false); stage.EnterTitle(); yield return null;
            yield return Click("TitleOptionButton"); ui.HideGameplayNotice(); yield return new WaitForSecondsRealtime(.4f);
            yield return CompareCurrentLayout("02-options", UiPanel("optionPanel"));
            ui.CloseOption(); stage.EnterTitle(); yield return null;
            yield return Click("TitleMultiButton"); yield return new WaitForSecondsRealtime(.4f);
            var multi=Object.FindFirstObjectByType<MultiMenuController>();
            yield return CompareCurrentLayout("03-online",UiPanel("multiPanel"));
            multi.ShowRoom(); yield return null;
            yield return CompareCurrentLayout("04-room",UiPanel("multiPanel"));
            multi.ShowCreateRoom(); yield return null;
            yield return CompareCurrentLayout("05-create-room",UiPanel("multiPanel"));
            multi.ShowJoinRoom(); yield return null;
            yield return CompareCurrentLayout("06-join-room",UiPanel("multiPanel"));
            multi.ShowLobby(); yield return null;
            yield return CompareCurrentLayout("07-lobby",UiPanel("multiPanel"));
            stage.CloseTitleSubmenu(); stage.EnterTitle(); yield return null;
            yield return Click("TitleDrawButton"); yield return new WaitForSecondsRealtime(.4f);
            yield return CompareCurrentLayout("08-draw", (GameObject)typeof(DrawManager).GetField("drawPanel",BindingFlags.Instance|BindingFlags.NonPublic).GetValue(draw));
            stage.CancelDrawingMode(); stage.EnterTitle(); yield return null;
            ui.ShowTitleExitConfirmation(); yield return null;
            yield return CompareCurrentLayout("09-confirm",UiPanel("titleExitConfirmationPanel"));
        }
        private IEnumerator CompareCurrentLayout(string key, GameObject root)
        {
            Need(root!=null && root.activeInHierarchy,"existing screen active: "+key);
            Canvas.ForceUpdateCanvases();
            System.IO.File.WriteAllLines(System.IO.Path.Combine(output,key+"-elements.txt"),root.GetComponentsInChildren<Image>(true).Select(i=>i.name+" / "+i.rectTransform.rect.size+" / "+i.gameObject.activeInHierarchy));
            // Animated ink fills and preview strokes change naturally; compare controls and layout containers.
            var rects=root.GetComponentsInChildren<RectTransform>().Where(r=>r.gameObject.activeInHierarchy &&
                (r.GetComponent<Selectable>()!=null||r.name.StartsWith("World")&&r.name.EndsWith("Card")||r.name=="DrawArea")).ToArray();
            var positions=rects.Select(r=>r.anchoredPosition).ToArray();
            var sizes=rects.Select(r=>r.sizeDelta).ToArray();
            yield return Capture(key+"-before");
            var skin=new GameObject("EDITOR ONLY appearance proposal").AddComponent<CurrentLayoutProposalSkin>();
            skin.Root=root; skin.Apply();
            yield return Capture(key+"-proposal");
            System.IO.File.WriteAllLines(System.IO.Path.Combine(output,key+"-layout-differences.txt"),rects.Select((r,i)=>
                r!=null&&r.gameObject.activeInHierarchy&&(r.anchoredPosition!=positions[i]||r.sizeDelta!=sizes[i])
                ?r.name+" position "+positions[i].ToString("F6")+" -> "+r.anchoredPosition.ToString("F6")+" size "+sizes[i].ToString("F6")+" -> "+r.sizeDelta.ToString("F6"):null).Where(s=>s!=null));
            Need(rects.Select((r,i)=>r==null||!r.gameObject.activeInHierarchy||r.anchoredPosition==positions[i]&&r.sizeDelta==sizes[i]).All(x=>x),"existing positions and dimensions preserved: "+key);
            skin.Restore(); Destroy(skin.gameObject); yield return null;
        }
    }

    // Editor-only preview: replace visual assets and colors while preserving all controls and layout.
    [DefaultExecutionOrder(32000)]
    public sealed class CurrentLayoutProposalSkin : MonoBehaviour
    {
        public GameObject Root;
        private sealed class Original { public Image image; public Sprite sprite; public Material material; public Color color; public Image.Type type; public bool enabled; }
        private readonly System.Collections.Generic.List<Original> original=new System.Collections.Generic.List<Original>();
        private readonly System.Collections.Generic.List<GameObject> hidden=new System.Collections.Generic.List<GameObject>();
        private readonly System.Collections.Generic.List<Behaviour> layoutDrivers=new System.Collections.Generic.List<Behaviour>();
        private GameObject paper;
        private bool initialized;
        private static readonly System.Type AssetType=typeof(TitleSketchbookController).Assembly.GetType("DrawBody.Prototype.TitleSketchbookAssets");
        private static Sprite ButtonSprite => (Sprite)AssetType.GetProperty("Button", BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        private static Material ButtonMaterial => (Material)AssetType.GetProperty("ButtonMaterial", BindingFlags.Static|BindingFlags.NonPublic).GetValue(null);
        private Color ink=new Color(.18f,.24f,.21f);
        private Color neutral=new Color(.985f,.975f,.93f);
        public void Apply()
        {
            if(Root==null)return;
            if(!initialized)
            {
                initialized=true;
                // Preserve the computed layout when a replacement sprite has different preferred dimensions.
                foreach(var driver in Root.GetComponentsInChildren<Behaviour>(true))
                    if(driver.enabled&&(driver is LayoutGroup||driver is ContentSizeFitter||driver is AspectRatioFitter))
                    {layoutDrivers.Add(driver);driver.enabled=false;}
                foreach(var image in Root.GetComponentsInChildren<Image>(true))
                    original.Add(new Original{image=image,sprite=image.sprite,material=image.material,color=image.color,type=image.type,enabled=image.enabled});
                foreach(var t in Root.GetComponentsInChildren<Transform>(true))
                    if(t.gameObject.activeSelf&&(t.name.Contains("ScrapbookDecorations")||t.name.EndsWith("Backdrop")||t.name.Contains("MarkerHighlight")||t.name.EndsWith("HeadingStroke")||t.name=="CrayonFill"))
                    {hidden.Add(t.gameObject);t.gameObject.SetActive(false);}
                if(Root.name.Contains("StageSelect")||Root.name.Contains("Option")||Root.name.Contains("Draw"))
                {
                    paper=new GameObject("EDITOR ONLY notebook paper",typeof(RectTransform),typeof(Image));
                    var r=paper.GetComponent<RectTransform>();r.SetParent(Root.transform,false);r.anchorMin=Vector2.zero;r.anchorMax=Vector2.one;r.offsetMin=r.offsetMax=Vector2.zero;r.SetAsFirstSibling();
                    paper.GetComponent<Image>().color=new Color32(251,248,237,255);paper.GetComponent<Image>().raycastTarget=false;
                    for(int i=0;i<24;i++)
                    {
                        var rule=new GameObject("Rule",typeof(RectTransform),typeof(Image));var rr=rule.GetComponent<RectTransform>();rr.SetParent(r,false);
                        rr.anchorMin=new Vector2(0,i/24f);rr.anchorMax=new Vector2(1,i/24f);rr.sizeDelta=new Vector2(0,.6f);rr.anchoredPosition=Vector2.zero;rule.GetComponent<Image>().color=new Color(.48f,.64f,.64f,.16f);
                    }
                }
            }
            foreach(var state in original)
            {
                var image=state.image;if(image==null||!image.gameObject.activeInHierarchy)continue;
                var n=image.name; var button=image.GetComponent<Button>();
                bool card=n.StartsWith("World")&&n.EndsWith("Card");
                bool sheet=n.EndsWith("Note")||n.Contains("RowBackground")||n.Contains("SettingRow")||n.StartsWith("OptionRow");
                if(button!=null||card||sheet)
                {
                    image.sprite=ButtonSprite;image.type=Image.Type.Sliced;image.material=ButtonMaterial;
                    image.preserveAspect=false;image.pixelsPerUnitMultiplier=2.5f;
                    image.color=card?CardColor(n):sheet?neutral:ButtonColor(n,button);
                    image.canvasRenderer.SetColor(Color.white);
                }
                if(n.Contains("MarkerHighlight")||n.EndsWith("HeadingStroke")||n.Contains("ScrapbookFrame")||n=="Puddle"||n.StartsWith("Lobe")||n.StartsWith("Drop")||n=="Streak")image.enabled=false;
            }
        }
        private Color CardColor(string name)
        {
            if(name.StartsWith("World2")||name.StartsWith("World5"))return new Color(.86f,.94f,.8f);
            if(name.StartsWith("World3"))return new Color(.83f,.92f,.98f);
            return new Color(.99f,.96f,.8f);
        }
        private Color ButtonColor(string name,Button button)
        {
            if(button!=null&&!button.interactable)return new Color(.79f,.80f,.75f);
            string n=name.ToLowerInvariant();
            if(n.Contains("reset")||n.Contains("delete"))return new Color(.96f,.86f,.81f);
            if(n.Contains("back")||n.Contains("cancel")||n.Contains("minus")||n.Contains("plus"))return neutral;
            if(n.Contains("draw")||n.Contains("visibility"))return new Color(1,.96f,.74f);
            if(n.Contains("join")||n.Contains("language")||n.Contains("resolution"))return new Color(.77f,.9f,1);
            return new Color(.81f,.94f,.74f);
        }
        private void LateUpdate()=>Apply();
        public void Restore()
        {
            enabled=false;
            foreach(var state in original)if(state.image!=null){state.image.sprite=state.sprite;state.image.material=state.material;state.image.color=state.color;state.image.type=state.type;state.image.enabled=state.enabled;}
            foreach(var go in hidden)if(go!=null)go.SetActive(true);
            foreach(var driver in layoutDrivers)if(driver!=null)driver.enabled=true;
            if(paper!=null)Destroy(paper);
        }
    }
}
