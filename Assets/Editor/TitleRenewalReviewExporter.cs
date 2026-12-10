using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class TitleRenewalReviewExporter
    {
        private const string Pending = "PICO.TitleRenewalReview";
        static TitleRenewalReviewExporter()
        {
            EditorApplication.playModeStateChanged += state =>
            {
                if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
                SessionState.SetBool(Pending, false);
                new GameObject("Title renewal review").AddComponent<TitleRenewalReviewRunner>();
            };
        }
        public static void Run()
        {
            if (Environment.GetCommandLineArgs().Contains("-fresh-character-review"))
            { CameraFramingRegression.Run(); StageCameraPolishRegression.Run(); }
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true); EditorApplication.EnterPlaymode();
        }
    }
    public sealed partial class TitleRenewalReviewRunner : MonoBehaviour
    {
        [Serializable] private sealed class Shot { public string language, state, image; public int width, height; }
        [Serializable] private sealed class Report
        {
            public List<Shot> shots = new List<Shot>();
            public List<string> checks = new List<string>();
            public List<string> issues = new List<string>();
        }
        private Report report = new Report();
        private StageManager stage;
        private UIManager ui;
        private DrawManager draw;
        private Camera view;
        private RenderTexture render;
        private string output, language;
        private Gamepad padOne, padTwo, padThree;
        private Keyboard keyboard;
        private bool failed;
        private void OnEnable() => Application.logMessageReceived += Observe;
        private void OnDisable() => Application.logMessageReceived -= Observe;
        private void Observe(string message, string stack, LogType type)
        {
            if (type != LogType.Exception || failed) return;
            failed = true; report.issues.Add(message); Save();
            EditorApplication.delayCall += () => EditorApplication.Exit(1);
        }
        private IEnumerator Start()
        {
            output = Arg("-title-review-output") ?? "Artifacts/TitleRenewal";
            Directory.CreateDirectory(output);
            Application.runInBackground = true; QualitySettings.vSyncCount = 0;
            // Synthetic keyboards otherwise reset when a batch Editor has no focused GameView.
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Application.targetFrameRate = 120;
            yield return new WaitForSecondsRealtime(2);
            stage = Object.FindFirstObjectByType<StageManager>();
            ui = Object.FindFirstObjectByType<UIManager>();
            draw = Object.FindFirstObjectByType<DrawManager>(FindObjectsInactive.Include);
            view = Camera.main;
            SetRenderSize(1920, 1080);
            yield return null; yield return null;
            if(Arg("-special-terrain-review")=="1") { yield return ReviewSpecialTerrainArt(); Finish();yield break; }
            if(Arg("-theme-motion-review")=="1") { yield return ReviewThemeMotion(); Finish();yield break; }
            if(Arg("-crumbling-art-review")=="1") { yield return ReviewCrumblingArt(); Finish();yield break; }
            if(Arg("-stage-rollout-review")=="1") { yield return ReviewStageRollout(); Finish();yield break; }
            if(Arg("-stage-feedback-review")=="1") { yield return ReviewStageFeedback(); Finish();yield break; }
            if(Arg("-stage-art-review")=="1") { yield return ReviewStageArt(); Finish();yield break; }
            if (Arg("-stage-crayon-review") == "1" || Arg("-stage-meadow-review")=="1") { yield return ReviewStageCrayon(); Finish(); yield break; }
            if (Arg("-game-feel-review") == "1") { yield return ReviewGameFeel(); Finish(); yield break; }
            if (Arg("-stage-revisions-review") == "1") { yield return ReviewStageRevisions(); Finish(); yield break; }
            if (Arg("-weapon-fall-review") == "1") { yield return ReviewWeaponFallRecovery(); Finish(); yield break; }
            if (Arg("-stage32-midway-review") == "1") { yield return ReviewStage32Midway(); Finish(); yield break; }
            if (Arg("-fresh-character-review") == "1") { yield return ReviewFreshCharacter(); Finish(); yield break; }
            if (Arg("-ui-followup-review") == "1") { yield return ReviewUiInteractions(); yield return ReviewUiFollowup(); Finish(); yield break; }
            if (Arg("-ui-interaction-regression") == "1") { yield return ReviewUiInteractions(); Finish(); yield break; }
            if (Arg("-menu-ambient-release-review") == "1") { yield return ReviewMenuAmbientRelease(); Finish(); yield break; }
            if (Arg("-sketchbook-other-languages") == "1") { yield return ReviewOtherUiLanguages(); Finish(); yield break; }
            if (Arg("-sketchbook-ui-revision") == "1") { yield return ReviewUiRevision(); Finish(); yield break; }
            if (Arg("-sketchbook-stage-final-review") == "1") { yield return ReviewStagePilotFinal(); Finish(); yield break; }
            if (Arg("-sketchbook-legacy-local-review") == "1") { yield return ReviewLegacyLocalOnly(); Finish(); yield break; }
            if (Arg("-sketchbook-pilot-review") == "1") { yield return ReviewSketchbookPilot(); Finish(); yield break; }
            if (Arg("-ui-current-layout-review") == "1") { yield return ReviewCurrentLayoutConcepts(); Finish(); yield break; }
            if (Arg("-ui-design-title-review") == "1") yield return ReviewTitlePalette();
            stage.EnterTitle();
            language = "en"; LocalizationManager.SetLanguage(language);
            yield return new WaitForSecondsRealtime(2);
            yield return Capture("initial");
            TitleSketchbookController title = TitleSketchbookController.Active;
            Need(title != null, "new title controller is active");
            Need(stage.LocalPlayers.Count == 1, "attract actors are not local players");
            Need(Object.FindObjectsByType<TitleDemoActorMarker>(FindObjectsSortMode.None).Length == 3, "three independent real-body attract actors");
            foreach (var demo in Object.FindObjectsByType<TitleDemoActorMarker>(FindObjectsSortMode.None))
            {
                var ability = demo.GetComponent<PlayerAbilityController>();
                Need(ability != null && ability.CurrentProfile.TotalInk <= 800,
                    "demo drawing stays within real 800 INK limit: " + (ability != null ? ability.CurrentProfile.TotalInk : -1));
            }
            string originalDrawing = draw.ExportCurrentBodyJson();
            yield return new WaitForSecondsRealtime(4);
            Need(draw.ExportCurrentBodyJson() == originalDrawing, "idle demonstration preserves player's drawing");
            yield return Capture("idle");
            language = "ja"; LocalizationManager.SetLanguage(language);
            yield return Capture("initial");
            if (Arg("-title-floor-review") == "1") { yield return ReviewCrayonSurfaces(); Finish(); yield break; }
            if (Arg("-title-review-pilot") == "1") { Finish(); yield break; }
            if (Arg("-title-review-visual-only") != "1")
            {
            keyboard = InputSystem.AddDevice<Keyboard>();
            padOne = InputSystem.AddDevice<Gamepad>(); padTwo = InputSystem.AddDevice<Gamepad>();
            yield return null;
            Queue(padOne, new GamepadState().WithButton(GamepadButton.Start));
            yield return null; yield return null;
            Need(stage.LocalPlayers[0].InputBinding.GamepadDeviceId == padOne.deviceId, "START uses existing P1 pairing");
            Need(TitleSketchbookController.Active != null && !TitleSketchbookController.Active.MenuFocused, "title controller stays active and join press does not open the menu");
            Queue(padOne, new GamepadState()); yield return new WaitForSecondsRealtime(.4f);
            var primary = stage.LocalPlayers[0]; var body = primary.GetComponent<Rigidbody2D>();
            float fromX = body.position.x;
            Queue(padOne, new GamepadState { leftStick = Vector2.right });
            yield return new WaitForSecondsRealtime(.8f);
            Need(body.position.x > fromX + .25f, "paired controller moves the real character through gameplay input");
            Need(TitleSketchbookController.Active != null && !TitleSketchbookController.Active.MenuFocused, "title controller stays active and movement does not select the menu");
            Queue(padOne, new GamepadState()); yield return new WaitForSecondsRealtime(.3f);
            float fromY = body.position.y;
            Queue(padOne, new GamepadState().WithButton(GamepadButton.South));
            yield return new WaitForSecondsRealtime(.22f);
            Need(body.position.y > fromY + .08f, "real title character jumps");
            yield return Capture("playing");
            Queue(padOne, new GamepadState());
            Queue(padTwo, new GamepadState().WithButton(GamepadButton.Start));
            yield return null; yield return null;
            Queue(padTwo, new GamepadState()); yield return new WaitForSecondsRealtime(.5f);
            Need(stage.LocalPlayers.Count == 2, "P2 joins through existing device pairing");
            Need(Object.FindObjectsByType<TitleDemoActorMarker>(FindObjectsSortMode.None).Length == 2, "P2 participation hides an attract actor");
            var drawButton = ui.GetComponentsInChildren<Button>(true).First(b => b.name == "TitleDrawButton");
            Need(!drawButton.IsInteractable(), "unavailable shared DRAW has an explicit disabled state with two local players");
            yield return Capture("two-local-players");
            padThree = InputSystem.AddDevice<Gamepad>();
            Queue(padThree, new GamepadState().WithButton(GamepadButton.Start));
            yield return null; yield return null; Queue(padThree, new GamepadState());
            Need(stage.LocalPlayers.Count == 2, "local seat limit stays two, independent of online four-player limit");
            ui.HideGameplayNotice();
            yield return new WaitForSecondsRealtime(.4f);
            Queue(padOne, new GamepadState().WithButton(GamepadButton.Start));
            yield return null; yield return null; Queue(padOne, new GamepadState());
            Need(TitleSketchbookController.Active != null && TitleSketchbookController.Active.MenuFocused, "active title controller focuses menu on owned START");
            Need(!primary.ControlsEnabled, "menu focus suppresses character control");
            yield return Capture("menu-selected");
            Queue(padOne, new GamepadState().WithButton(GamepadButton.DpadDown));
            yield return null; yield return null; Queue(padOne, new GamepadState());
            yield return new WaitForSecondsRealtime(.1f);
            Queue(padOne, new GamepadState().WithButton(GamepadButton.South));
            yield return null; yield return null; Queue(padOne, new GamepadState());
            Need(ui.IsTitleSubmenuShowing, "controller navigation opens existing online menu");
            Need(!primary.ControlsEnabled, "online submenu stops title movement");
            yield return Capture("online-transition");
            stage.CloseTitleSubmenu(); yield return new WaitForSecondsRealtime(.4f);
            // Existing join manager uses a one-second B/Circle hold to leave.
            Queue(padTwo, new GamepadState().WithButton(GamepadButton.East));
            yield return new WaitForSecondsRealtime(1.25f); Queue(padTwo, new GamepadState());
            yield return new WaitForSecondsRealtime(.4f);
            Need(stage.LocalPlayers.Count == 1, "existing secondary-player hold-to-leave still works");
            yield return Click("TitleDrawButton");
            Need(stage.IsDrawingMode, "DRAW menu opens existing drawing screen");
            yield return Capture("draw-transition");
            stage.CancelDrawingMode(); yield return new WaitForSecondsRealtime(.3f);
            Need(draw.ExportCurrentBodyJson() == originalDrawing, "cancel DRAW preserves original drawing");
            yield return Click("TitleOptionButton");
            Need(ui.IsOptionShowing, "SETTINGS opens existing options");
            yield return Capture("settings-transition");
            OptionSettingsController settings = Object.FindFirstObjectByType<OptionSettingsController>();
            InputField playerName = settings != null
                ? settings.GetComponentsInChildren<InputField>(true).FirstOrDefault(field => field.name == "OptionPlayerNameInput")
                : null;
            Need(playerName != null, "active settings screen has player-name input");
            playerName.SetTextWithoutNotify("Title QA");
            ui.CloseOption(); yield return new WaitForSecondsRealtime(.3f);
            Need(!ui.IsOptionShowing, "valid player name allows settings screen to close");
            yield return Click("TitleExitButton");
            Need(ui.IsTitleExitConfirmationShowing, "EXIT retains confirmation dialog");
            yield return Capture("exit-confirmation");
            ui.TryHandleTitleGamepadBack(); yield return null;
            // Keyboard focus and confirm use the same title UI, not gameplay arrows.
            // Make the keyboard the existing P1 seat, so Enter is confirmation rather
            // than an unassigned keyboard's join command. Pairing was tested above.
            stage.LocalPlayers[0].InputBinding.BindKeyboardMouse(0);
            yield return new WaitForSecondsRealtime(.4f);
            Debug.Log("[TITLE KEYBOARD] before: active=" + (TitleSketchbookController.Active != null)
                + " focus=" + (TitleSketchbookController.Active != null && TitleSketchbookController.Active.MenuFocused)
                + " title=" + stage.IsTitleMode + " drawing=" + stage.IsDrawingMode + " option=" + ui.IsOptionShowing + " keyboardEnabled=" + keyboard.enabled + " current=" + (Keyboard.current == keyboard));
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Escape));
            yield return null; yield return null;
            InputSystem.QueueStateEvent(keyboard, new KeyboardState()); yield return new WaitForSecondsRealtime(.1f);
            Debug.Log("[TITLE KEYBOARD] after: active=" + (TitleSketchbookController.Active != null)
                + " focus=" + (TitleSketchbookController.Active != null && TitleSketchbookController.Active.MenuFocused));
            Need(TitleSketchbookController.Active != null && TitleSketchbookController.Active.MenuFocused, "active title controller focuses menu on keyboard Escape");
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(Key.Enter));
            yield return null; yield return null; InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            Need(!stage.IsTitleMode, "keyboard Enter activates LOCAL PLAY");
            yield return Capture("local-transition");
            stage.SelectStage("1-1"); yield return new WaitForSecondsRealtime(1);
            Need(Object.FindObjectsByType<TitleDemoActorMarker>(FindObjectsSortMode.None).Length == 0, "title actors are removed on stage transition");
            Need(Camera.main.rect == new Rect(0,0,1,1), "gameplay camera keeps full viewport");
            stage.EnterTitle(); yield return new WaitForSecondsRealtime(.6f);
            Need(Object.FindObjectsByType<TitlePlaygroundDirector>(FindObjectsSortMode.None).Length == 1, "returning to title creates exactly one attract director");
            Need(Object.FindObjectsByType<TitleDemoActorMarker>(FindObjectsSortMode.None).Length == 3, "returning to title recreates only three demo actors");
            yield return Capture("returned-to-title");
            }
            foreach (var pair in new[] { new Vector2Int(1920,1080),new Vector2Int(2560,1440),new Vector2Int(1280,720),new Vector2Int(1920,1200),new Vector2Int(2560,1080) })
            {
                SetRenderSize(pair.x, pair.y);
                foreach (string lang in new[] { "ja", "en", "de" })
                {
                    language = lang; LocalizationManager.SetLanguage(lang); yield return Capture("resolution");
                }
            }
            SetRenderSize(1920,1080);
            foreach (var locale in LocalizationManager.SupportedLanguages)
            {
                language = locale.code; LocalizationManager.SetLanguage(language);
                yield return Capture("language");
            }
            Finish();
        }
        private IEnumerator ReviewCrayonSurfaces()
        {
            var surfaces = Object.FindObjectsByType<TitleCrayonSurface>(FindObjectsSortMode.None);
            Need(surfaces.Length == 3, "only the three title platforms use the experimental material");
            Need(surfaces.All(s=>s.GetComponent<BoxCollider2D>()!=null), "original platform colliders remain attached");
            var profile=surfaces[0].Profile;
            Debug.Log("[TITLE CRAYON] old enabled renderers="+surfaces.Sum(s=>s.OriginalEnabledRendererCount)
                +" new renderers="+surfaces.Length+" texture resident bytes="
                +(UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(profile.fillTexture)
                +UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(profile.outlineTexture)));
            var colliders = surfaces.Select(s => s.GetComponent<BoxCollider2D>()).ToArray();
            var sizes = colliders.Select(c => c.size).ToArray();
            foreach (var s in surfaces) s.SetOriginalVisible(true);
            yield return Capture("floor-before");
            foreach (var s in surfaces) s.SetOriginalVisible(false);
            for (int variant=0;variant<3;variant++)
            {
                foreach (var s in surfaces) s.SetPreviewVariant(variant);
                yield return Capture("floor-variant-" + (variant+1));
            }
            foreach (var s in surfaces) s.SetPreviewVariant(1);
            for (int i=0;i<colliders.Length;i++) Need(colliders[i].size == sizes[i], "surface rendering preserves collider " + i);
            var ambient = TitleSketchbookController.Active.GetComponent<TitleSketchbookAmbient>();
            Need(ambient != null, "title ambient component is attached");
            // Force each real authored motif through the normal pooled animation for review.
            // Floor-only iterations retain the separate randomized ambient regression,
            // without making a floor capture depend on a particular swarm timestamp.
            for (int i=0;i<(Arg("-title-surface-only")=="1"?0:5);i++)
            {
                ambient.ReviewMotif(i);
                yield return Capture("ambient-" + i);
                Need(ambient.ActiveTravelerCount >= 8, "motif " + i + " uses a whole burst instead of one traveler");
                Need(ambient.PoolCapacity <= 48, "motif pool stays bounded at " + ambient.PoolCapacity);
                int visible = ambient.GetComponentsInChildren<Image>().Count(image => image.name.StartsWith("Passing paper doodle")
                    && image.gameObject.activeInHierarchy && image.color.a > .08f
                    && image.rectTransform.anchorMin.x > -.03f && image.rectTransform.anchorMin.x < 1.03f
                    && image.rectTransform.anchorMin.y > -.03f && image.rectTransform.anchorMin.y < 1.03f);
                Need(visible >= 8, "motif " + i + " has at least eight actually visible travelers: " + visible);
            }
            foreach (var pair in new[] { new Vector2Int(1280,720),new Vector2Int(2560,1440),new Vector2Int(1920,1200),new Vector2Int(2560,1080) })
            { SetRenderSize(pair.x,pair.y); yield return Capture("floor-resolution"); }
            SetRenderSize(1920,1080);
            var title = TitleSketchbookController.Active;
            title.enabled = false;
            var canvases = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c=>c.enabled).ToArray();
            foreach (var c in canvases) c.enabled=false;
            var position = view.transform.position; float ortho=view.orthographicSize;
            var samples = new List<TitleCrayonSurface>();
            for (int i=0;i<3;i++)
            {
                var go = new GameObject("Review-only crayon thickness sample");
                go.transform.position = new Vector3(0,24+(i-1)*2.1f);
                var item=go.AddComponent<StageEditorObject>(); item.type=StageObjectType.Platform;
                item.size=new Vector2(i==0?2:i==1?6:11,i==0?.25f:i==1?.8f:1.5f);
                samples.Add(TitleCrayonSurface.Attach(item));
            }
            view.transform.position=new Vector3(0,24,-10); view.orthographicSize=4.1f;
            for(int variant=0;variant<3;variant++)
            {
                foreach(var s in samples)s.SetPreviewVariant(variant);
                yield return Capture("floor-thickness-"+(variant+1));
            }
            foreach(var s in samples)Destroy(s.gameObject);
            view.transform.position=position;view.orthographicSize=ortho;
            foreach(var c in canvases)c.enabled=true;
            title.enabled=true;
            yield return null;
            Object.FindFirstObjectByType<StageLoader>().ShowFallbackStage(); yield return new WaitForSecondsRealtime(1);
            Need(Object.FindFirstObjectByType<StageLoader>().LoadedStageRoot.GetComponentsInChildren<TitleCrayonSurface>(true).Length==0,"title/fallback stage root has no world terrain rollout");
        }
        private IEnumerator ReviewStageCrayon()
        {
            language="ja"; LocalizationManager.SetLanguage(language);
            stage.SelectStage("1-1"); yield return new WaitForSecondsRealtime(1);
            var loader=Object.FindFirstObjectByType<StageLoader>();
            var surfaces=loader.LoadedStageRoot.GetComponentsInChildren<TitleCrayonSurface>(true);
            Need(surfaces.Length==18,"1-1 uses trial art on 15 platforms and 3 frame sides");
            string physics=StagePhysicsSignature(loader.LoadedStageRoot);
            var colliders=surfaces.Select(surface=>surface.GetComponent<BoxCollider2D>()).ToArray();
            string allBoxes=string.Join("|",colliders.Select(c=>c.GetInstanceID()+":"+c.size+c.offset+c.transform.position+c.transform.rotation+c.transform.localScale));
            bool meadow=Arg("-stage-meadow-review")=="1";
            var old=Resources.Load<TitleCrayonSurfaceProfile>(meadow?"UI/TitleRenewal/Stage11CrayonB":"UI/TitleRenewal/CrayonSurface");
            string prefix=meadow?"UI/TitleRenewal/Stage11Meadow":"UI/TitleRenewal/Stage11Crayon";
            var appearances=new[] { old,
                Resources.Load<TitleCrayonSurfaceProfile>(prefix+"A"),
                Resources.Load<TitleCrayonSurfaceProfile>(prefix+"B"),
                Resources.Load<TitleCrayonSurfaceProfile>(prefix+"C") };
            Need(appearances.All(p=>p!=null),"all three stage profiles and the previous profile load");
            Need(appearances.All(p=>(meadow || p.outlineColor==old.outlineColor) && p.outlineWidth==old.outlineWidth
                && p.outlineTexture==old.outlineTexture),"A/B/C preserve the same dark crayon outline");
            if(meadow)Need(appearances.Skip(1).All(p=>p.opaquePigment && p.fillDensity==old.fillDensity
                && p.fillContrast==old.fillContrast),"three meadow palettes share identical coverage, density and contrast");
            var follow=view.GetComponent<CameraFollow2D>();bool followEnabled=follow!=null && follow.enabled;
            if(follow!=null)follow.enabled=false;
            var limit=view.GetComponents<MonoBehaviour>().FirstOrDefault(c=>c.GetType().Name=="StageCameraBottomLimit");bool limitEnabled=limit!=null && limit.enabled;
            if(limit!=null)limit.enabled=false;
            var start=new Vector3(view.transform.position.x,view.transform.position.y,view.orthographicSize);
            foreach(var p in stage.LocalPlayers) p.SetControlsEnabled(false);
            for(int variant=0;variant<appearances.Length;variant++)
            {
                foreach(var surface in surfaces)
                {
                    surface.SetAppearance(appearances[variant]);
                    var owner=surface.GetComponentInParent<StageEditorObject>(true);
                    bool frame=owner!=null && owner.type==StageObjectType.StageBoundary;
                    surface.SetOriginalVisible(variant==0 && frame && !meadow);
                }
                string label=variant==0?"current":variant==1?"A":variant==2?"B":"C";
                foreach(var spot in new[] { start,new Vector3(25,13,21),new Vector3(7,22,8),new Vector3(44,15,9),new Vector3(25,29.3f,21) })
                {
                    view.transform.position=new Vector3(spot.x,spot.y,-10);view.orthographicSize=spot.z;
                    string area=spot==start?"start":spot.y>29?"frame":spot.z==21?"overview":spot.x==7?"upper":"right";
                    yield return Capture("1-1-"+label+"-"+area);
                }
            }
            Need(physics==StagePhysicsSignature(loader.LoadedStageRoot),"all comparisons preserve platform transforms and colliders");
            Need(allBoxes==string.Join("|",colliders.Select(c=>c.GetInstanceID()+":"+c.size+c.offset+c.transform.position+c.transform.rotation+c.transform.localScale)),"frame and all existing BoxCollider2D geometry remain unchanged");
            Need(surfaces.All(s=>s.GetComponent<BoxCollider2D>()!=null),"all original platform and frame colliders remain attached");
            if(follow!=null)follow.enabled=followEnabled;
            if(limit!=null)limit.enabled=limitEnabled;
            loader.ShowFallbackStage();yield return null;yield return null;
            Need(loader.LoadedStageRoot.GetComponentsInChildren<TitleCrayonSurface>(true).Length==0,"fallback stage root keeps its previous floor art");
        }
        private static string StagePhysicsSignature(Transform root)
        {
            return string.Join("|",root.GetComponentsInChildren<StageEditorObject>(true)
                .Where(i=>i.type==StageObjectType.Platform).OrderBy(i=>i.objectId).Select(i=>
                {
                    var box=i.GetComponent<BoxCollider2D>();
                    return i.objectId+":"+i.transform.position+":"+i.transform.localScale+":"+i.transform.rotation
                        +":"+(box!=null?box.size.ToString()+box.offset+box.isTrigger:"missing");
                }));
        }
        private IEnumerator ReviewStageFeedback()
        {
            language="ja";LocalizationManager.SetLanguage(language);PlayerNameSettings.TrySet("Art QA");ui.CloseOption();
            stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(1);
            var loader=Object.FindFirstObjectByType<StageLoader>();var root=loader.LoadedStageRoot;
            var director=root.GetComponentInChildren<Stage11ArtDirector>();
            var feedback=director.GetComponent<Stage11PlayFeedback>();var motion=director.GetComponent<global::Stage11QuietMotion>();
            Need(feedback!=null && motion!=null,"1-1 feedback and quiet motion installed");
            Need(Resources.Load<Sprite>("UI/Stage11Feedback/landing-puff")!=null,"transparent crayon puff imported as sprite");
            Need(motion.AnimatedCount>2 && motion.ButterflyCount==2,"plants and clouds animate with exactly two background butterflies");
            Need(director.GetComponentsInChildren<Collider2D>(true).Length==0 && director.GetComponentsInChildren<Rigidbody2D>(true).Length==0,"all feedback and motion objects are nonphysical");
            var follow=view.GetComponent<CameraFollow2D>();if(follow!=null)follow.enabled=false;
            var player=stage.LocalPlayers[0];var rb=player.GetComponent<Rigidbody2D>();
            SetRenderSize(1280,720);Time.captureFramerate=30;
            view.transform.position=new Vector3(-5,1,-10);view.orthographicSize=3.3f;
            string geometry=StagePhysicsSignature(root);int before=feedback.LandingCount;
            player.SetScriptedInput(0,true,true);
            yield return RecordFeedback("landing",90, i=>{if(i==9)player.SetScriptedInput(0,false);});
            Need(feedback.LandingCount>before,"real jump and physical landing trigger feedback");
            Need(geometry==StagePhysicsSignature(root),"landing effect leaves terrain and collider geometry unchanged");
            var box=root.GetComponentsInChildren<StageEditorObject>().First(o=>o.type==StageObjectType.WoodBox);
            var boxBody=box.GetComponent<Rigidbody2D>();boxBody.position=new Vector2(-3,.4f);boxBody.linearVelocity=Vector2.zero;
            yield return new WaitForSeconds(.3f);before=feedback.CrateCount;
            yield return RecordFeedback("crate",60,i=>{if(i<30)boxBody.linearVelocity=new Vector2(2.5f,boxBody.linearVelocity.y);});
            Need(feedback.CrateCount>before,"grounded moving real crate triggers throttled scrape puffs");
            // The authored pad is revealed later by an upper-floor switch. Set up
            // that committed puzzle state, then test its real trigger/launch physics.
            var pad=root.GetComponentsInChildren<JumpPad>(true)[0];
            var padItem=pad.GetComponentInParent<StageEditorObject>(true);
            var reveal=root.GetComponentsInChildren<StageEditorObject>(true).First(o=>o.linkTargetId==padItem.objectId);
            root.GetComponent<StageGimmickLinkController>().ActivateFromNetwork(reveal.objectId,false);
            yield return null;yield return null;
            PlaceReviewFeet(player,(Vector2)pad.transform.position+new Vector2(0,1.1f));
            view.transform.position=new Vector3(14,3,-10);view.orthographicSize=5;
            before=feedback.SpringCount;
            yield return RecordFeedback("spring",75,null);
            Need(feedback.SpringCount>before,"real spring launch triggers stars");
            var button=root.GetComponentsInChildren<StageEditorObject>().First(o=>o.type==StageObjectType.Button);
            PlaceReviewFeet(player,(Vector2)button.transform.position+new Vector2(0,1.5f));
            view.transform.position=new Vector3(10,1.5f,-10);view.orthographicSize=3.3f;before=feedback.SuccessCount;
            yield return RecordFeedback("switch",75,null);
            Need(feedback.SuccessCount>before,"physical switch activation triggers committed-link success stars");
            view.transform.position=new Vector3(48.5f,14,-10);view.orthographicSize=3;
            var plant=director.GetComponentsInChildren<SpriteRenderer>().First(s=>s.name=="Meadow grass");
            Vector3 old=plant.transform.position;Quaternion angle=plant.transform.rotation;
            bool moved=false;
            yield return RecordFeedback("quiet-meadow",180,i=>{if(Vector3.Distance(old,plant.transform.position)>.001f || Quaternion.Angle(angle,plant.transform.rotation)>.05f)moved=true;});
            Need(moved,"meadow plants visibly sway over time");
            // Exercise the same replicated landing-sequence read path without claiming a network session.
            int seq=player.VisualLandingEventSequence+10;
            player.ApplyRemoteActionState(true,false,false,0,seq,false,1,0,0);yield return null;before=feedback.LandingCount;
            player.ApplyRemoteActionState(true,false,false,0,seq+1,false,1,0,0);yield return null;yield return null;
            Need(feedback.LandingCount==before+1,"existing remote landing sequence emits one effect without new network data");
            director.SetImprovementsVisible(false);yield return null;
            Need(!motion.enabled && !feedback.enabled && !feedback.GetComponentsInChildren<SpriteRenderer>(true).Any(s=>s.name=="Crayon feedback (pooled)" && s.enabled),"comparison rollback stops animation and clears all effect sprites");
            director.SetImprovementsVisible(true);yield return null;yield return null;
            Need(feedback.PoolSize==32,"effect pool stays bounded at 32 sprites");
            Time.captureFramerate=0;SetRenderSize(1920,1080);
            view.transform.position=new Vector3(25,19,-10);view.orthographicSize=23;
            yield return Capture("feedback-overview");
            File.WriteAllText(Path.Combine(output,"feedback-counts.txt"),$"landing={feedback.LandingCount}\ncrate={feedback.CrateCount}\nspring={feedback.SpringCount}\nsuccess={feedback.SuccessCount}\nanimated={motion.AnimatedCount}\nbutterflies={motion.ButterflyCount}\npool={feedback.PoolSize}\n");
            loader.ShowFallbackStage();yield return null;yield return null;
            Need(director==null && Object.FindFirstObjectByType<Stage11PlayFeedback>()==null && Object.FindFirstObjectByType<global::Stage11QuietMotion>()==null,"leaving the stage destroys all rollout effects and motion; fallback unaffected");
        }
        private static void PlaceReviewFeet(PlayerController2D player,Vector2 target)
        {
            var rb=player.GetComponent<Rigidbody2D>();var builder=player.GetComponent<BodyBuilder>();
            Vector2 feet=builder.TryGetCameraDrawingBounds(out Bounds b)?new Vector2(b.center.x,b.min.y):rb.position;
            Vector2 next=rb.position+target-feet;
            player.transform.position=new Vector3(next.x,next.y,player.transform.position.z);
            rb.position=next;rb.linearVelocity=Vector2.zero;player.SetScriptedInput(0,false);Physics2D.SyncTransforms();
        }
        private IEnumerator RecordFeedback(string label,int frames,Action<int> action)
        {
            string directory=Path.Combine(output,label);Directory.CreateDirectory(directory);
            bool record=Arg("-feedback-checks-only")!="1" && (Arg("-feedback-record-puffs-only")!="1" || label=="landing" || label=="crate");
            var pixels=record?new Texture2D(render.width,render.height,TextureFormat.RGB24,false):null;
            for(int i=0;i<frames;i++)
            {
                action?.Invoke(i);yield return null;if(!record)continue;view.Render();
                var previous=RenderTexture.active;RenderTexture.active=render;
                pixels.ReadPixels(new Rect(0,0,render.width,render.height),0,0);pixels.Apply();
                File.WriteAllBytes(Path.Combine(directory,i.ToString("D4")+".png"),pixels.EncodeToPNG());RenderTexture.active=previous;
            }
            if(pixels!=null)Destroy(pixels);Debug.Log("[STAGE 1-1 FEEDBACK] "+(record?"recorded ":"checked ")+label+" frames="+frames);
        }
        private IEnumerator ReviewStageArt()
        {
            language="ja";LocalizationManager.SetLanguage(language);
            PlayerNameSettings.TrySet("Art QA");ui.CloseOption();
            if(Arg("-art-detail-only")=="1")CheckJoinGeometry();
            stage.SelectStage("1-1");yield return new WaitForSecondsRealtime(1);
            var loader=Object.FindFirstObjectByType<StageLoader>();
            var director=loader.LoadedStageRoot.GetComponentInChildren<Stage11ArtDirector>();
            Need(director!=null,"1-1 has a stage-owned art director");
            var terrain=loader.LoadedStageRoot.GetComponentsInChildren<TitleCrayonSurface>(true);
            string signature=StagePhysicsSignature(loader.LoadedStageRoot);
            int colliderCount=loader.LoadedStageRoot.GetComponentsInChildren<Collider2D>(true).Length;
            foreach(var player in stage.LocalPlayers){player.SetControlsEnabled(false);player.GetComponent<Rigidbody2D>().simulated=false;}
            var follow=view.GetComponent<CameraFollow2D>();if(follow!=null)follow.enabled=false;
            Vector3 start=new Vector3(view.transform.position.x,view.transform.position.y,view.orthographicSize);
            var spots=new[] {start,new Vector3(25,7.5f,9),new Vector3(49,15,9),new Vector3(10,0,3.5f),new Vector3(-7,-1,3.5f),new Vector3(25,19,23)};
            var areas=new[] {"start","middle","end","junction","decoration","overview"};
            if(Arg("-art-detail-only")=="1") {spots=new[]{new Vector3(56.5f,12.8f,2.5f)};areas=new[]{"decoration-detail"};}
            for(int pass=0;pass<3;pass++)
            {
                if(pass==2)director.AddDecorationLayer();
                director.SetImprovementsVisible(pass>0,pass==2);
                if(pass>0)Need(director.JoinIntervalCount>0,"connected static surfaces have shared edge intervals");
                for(int i=0;i<spots.Length;i++)
                {
                    view.transform.position=new Vector3(spots[i].x,spots[i].y,-10);view.orthographicSize=spots[i].z;
                    yield return Capture("art-"+(pass==0?"before":pass==1?"joins":"after")+"-"+areas[i]);
                }
                view.transform.position=new Vector3(start.x,start.y,-10);view.orthographicSize=start.z;
                yield return null;yield return null;
                if(Arg("-art-detail-only")!="1")MeasureArtRender(pass==0?"before":pass==1?"joins":"after");
            }
            Need(signature==StagePhysicsSignature(loader.LoadedStageRoot),"art phases preserve platform transforms and collider geometry");
            Need(colliderCount==loader.LoadedStageRoot.GetComponentsInChildren<Collider2D>(true).Length,"decoration adds no collider or trigger");
            Need(director.GetComponentsInChildren<Rigidbody2D>(true).Length==0,"art director adds no rigidbody");
            Need(director.GetComponentsInChildren<StageEditorObject>(true).Length==0,"decoration adds no gameplay or network object IDs");
            var second=stage.AddLocalCharacter(true);
            Need(second!=null && stage.LocalPlayers.Count==2,"existing local join can add a second real player");
            yield return null;
            second.SetControlsEnabled(false);second.GetComponent<Rigidbody2D>().simulated=false;
            view.transform.position=new Vector3(start.x,start.y,-10);view.orthographicSize=start.z;
            yield return Capture("art-after-two-local-players");
            Debug.Log("[STAGE 1-1 ART] joins="+director.JoinIntervalCount+" eligible="+director.StaticSurfaceCount
                +" terrain="+terrain.Length+" addedSprites="+director.GetComponentsInChildren<SpriteRenderer>(true).Length);
            loader.ShowFallbackStage();yield return null;yield return null;
            Need(loader.LoadedStageRoot.GetComponentInChildren<Stage11ArtDirector>()==null,"fallback root has no rollout art director");
            Need(loader.LoadedStageRoot.GetComponentsInChildren<TitleCrayonSurface>(true).Length==0,"fallback root has no rollout ground shader");
        }
        private void CheckJoinGeometry()
        {
            var root=new GameObject("Editor-only join geometry check");
            TitleCrayonSurface Make(string name,Vector2 position,Vector2 size)
            {
                var go=new GameObject(name);go.transform.SetParent(root.transform);go.transform.position=(Vector3)(position+new Vector2(200,200));
                var box=go.AddComponent<BoxCollider2D>();box.size=size;
                var item=go.AddComponent<StageEditorObject>();item.type=StageObjectType.Platform;item.size=size;
                return TitleCrayonSurface.Attach(item);
            }
            var floor=Make("floor",Vector2.zero,new Vector2(4,1));
            var wall=Make("wall",new Vector2(-1.5f,1.5f),new Vector2(1,2));
            var method=typeof(Stage11ArtDirector).GetMethod("AddSharedEdges",BindingFlags.NonPublic|BindingFlags.Static);
            var intervals=new List<Vector4>();Physics2D.SyncTransforms();method.Invoke(null,new object[]{floor,wall,intervals});
            Need(intervals.Count==1 && intervals[0].z==0 && Mathf.Abs(intervals[0].x+2)<.001f && Mathf.Abs(intervals[0].y+1)<.001f,"L junction removes only the touching part of the top edge");
            wall.transform.position=new Vector3(200,201.5f);Physics2D.SyncTransforms();intervals.Clear();method.Invoke(null,new object[]{floor,wall,intervals});
            Need(intervals.Count==1 && Mathf.Abs(intervals[0].x+.5f)<.001f && Mathf.Abs(intervals[0].y-.5f)<.001f,"T junction keeps both exposed top ledges");
            wall.transform.position+=Vector3.up*.1f;Physics2D.SyncTransforms();intervals.Clear();method.Invoke(null,new object[]{floor,wall,intervals});
            Need(intervals.Count==0,"a real gap preserves both separate outlines");
            Destroy(root);
        }
        private void MeasureArtRender(string phase)
        {
            var prior=RenderTexture.active;RenderTexture.active=render;
            var pixel=new Texture2D(1,1,TextureFormat.RGB24,false);
            for(int i=0;i<3;i++){view.Render();pixel.ReadPixels(new Rect(0,0,1,1),0,0);}
            var watch=System.Diagnostics.Stopwatch.StartNew();
            for(int i=0;i<15;i++){view.Render();pixel.ReadPixels(new Rect(0,0,1,1),0,0);}
            watch.Stop();
            string line=phase+": camera render + 1px GPU readback, mean "+(watch.Elapsed.TotalMilliseconds/15).ToString("F3")
                +" ms; UnityStats drawCalls="+UnityStats.drawCalls+" triangles="+UnityStats.triangles+Environment.NewLine;
            File.AppendAllText(Path.Combine(output,"render-comparison.txt"),line);
            Debug.Log("[STAGE 1-1 ART] "+line);
            Destroy(pixel);RenderTexture.active=prior;
        }
        private void SetRenderSize(int width, int height)
        {
            if (render != null) { view.targetTexture = null; render.Release(); Destroy(render); }
            render = new RenderTexture(width,height,24); render.Create();
            view.targetTexture = render; view.aspect = width / (float)height;
            foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = view; canvas.planeDistance = 1;
                    canvas.overrideSorting = true; canvas.sortingOrder = Mathf.Min(32700,25000 + canvas.sortingOrder);
                }
        }
        private IEnumerator Click(string name)
        {
            var rect = ui.GetComponentsInChildren<RectTransform>(true).FirstOrDefault(t => t.name == name);
            Button button = rect != null ? rect.GetComponent<Button>() : null;
            Need(rect != null && rect.gameObject.activeInHierarchy && button != null && button.IsInteractable(),
                "existing control is active and interactable: " + name);
            button.onClick.Invoke();
            yield return null; yield return new WaitForSecondsRealtime(.2f);
        }
        private static void ApplyReviewDrawingCamera(Camera camera)
        {
            // Manual camera rendering occurs before LateUpdate in this batch runner.
            // Reproduce the production render phase after the live DRAW focus applies.
            var focus=camera!=null?camera.GetComponent<StageDrawCameraFocus>():null;
            if(focus!=null&&focus.enabled){focus.SendMessage("Update");focus.SendMessage("LateUpdate");}
        }
        private IEnumerator Capture(string state)
        {
            yield return null; yield return null;
            yield return new WaitForSecondsRealtime(.15f);
            Canvas.ForceUpdateCanvases();
            foreach (CanvasScaler scaler in Object.FindObjectsByType<CanvasScaler>(FindObjectsSortMode.None))
                scaler.SendMessage("Update",SendMessageOptions.DontRequireReceiver);
            Canvas.ForceUpdateCanvases();
            Canvas[] hidden=hideRolloutUi?Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None):Array.Empty<Canvas>();
            bool[] canvasStates=new bool[hidden.Length];
            for(int i=0;i<hidden.Length;i++){canvasStates[i]=hidden[i].enabled;hidden[i].enabled=false;}
            ApplyRolloutShotCamera();ApplyReviewDrawingCamera(view);view.Render(); yield return null;ApplyRolloutShotCamera();ApplyReviewDrawingCamera(view);view.Render();
            string name = language + "-" + state + "-" + render.width + "x" + render.height + ".png";
            RenderTexture prior = RenderTexture.active; RenderTexture.active = render;
            var image = new Texture2D(render.width,render.height,TextureFormat.RGB24,false);
            image.ReadPixels(new Rect(0,0,render.width,render.height),0,0); image.Apply();
            File.WriteAllBytes(Path.Combine(output,name),image.EncodeToPNG()); Destroy(image); RenderTexture.active = prior;
            for(int i=0;i<hidden.Length;i++)if(hidden[i]!=null)hidden[i].enabled=canvasStates[i];
            foreach (var player in stage.LocalPlayers)
                Debug.Log("[TITLE POSE] " + state + " " + player.name + " position=" + player.transform.position
                    + " active=" + player.gameObject.activeInHierarchy + " controlled=" + player.ControlsEnabled);
            report.shots.Add(new Shot { language=language,state=state,image=name,width=render.width,height=render.height });
            if (TitleSketchbookController.Active != null) Audit(state);
            Save(); Debug.Log("[TITLE RENEWAL] capture " + name);
        }
        private void Audit(string state)
        {
            var title = TitleSketchbookController.Active;
            foreach (Text text in title.GetComponentsInChildren<Text>())
            {
                if (!text.isActiveAndEnabled || string.IsNullOrWhiteSpace(text.text)) continue;
                if (text.font == null) { report.issues.Add(language + "/" + state + "/" + text.name + ": missing font"); continue; }
                foreach (char c in text.text)
                    if (!char.IsWhiteSpace(c) && !char.IsControl(c) && !text.font.HasCharacter(c))
                    { report.issues.Add(language + "/" + state + "/" + text.name + ": missing glyph"); break; }
                var generation = text.GetGenerationSettings(text.rectTransform.rect.size);
                int fitted = text.cachedTextGenerator.fontSizeUsedForBestFit;
                if (text.resizeTextForBestFit && fitted > 0) { generation.fontSize = fitted; generation.resizeTextForBestFit = false; }
                var measure = new TextGenerator();
                float height = measure.GetPreferredHeight(text.text,generation) / Mathf.Max(.01f,text.pixelsPerUnit);
                if (height > text.rectTransform.rect.height + 3 && text.cachedTextGenerator.characterCountVisible >= 0
                    && text.cachedTextGenerator.characterCountVisible < text.text.TrimEnd().Length)
                    report.issues.Add(language + "/" + state + "/" + text.name + ": possible clipping");
                if (text.text.Contains("title_menu_") || text.text.Contains("title_play_")) report.issues.Add("localization ID visible");
            }
        }
        private static void Queue(Gamepad pad,GamepadState state) => InputSystem.QueueStateEvent(pad,state);
        private void Need(bool value,string message)
        {
            if (!value) { report.issues.Add(message); Save(); throw new Exception("Title renewal: " + message); }
            report.checks.Add(message); Debug.Log("[TITLE RENEWAL] PASS " + message);
        }
        private void Save() => File.WriteAllText(Path.Combine(output,"review.json"),JsonUtility.ToJson(report,true));
        private void Finish()
        {
            LocalizationManager.SetLanguage("en");
            Save(); Debug.Log("[TITLE RENEWAL] COMPLETE checks=" + report.checks.Count + " shots=" + report.shots.Count + " issues=" + report.issues.Count);
            EditorApplication.Exit(report.issues.Count == 0 ? 0 : 1);
        }
        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i=0;i<args.Length-1;i++) if(args[i]==name)return args[i+1];
            return null;
        }
    }
}
