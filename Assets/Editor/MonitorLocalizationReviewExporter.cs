using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using DrawBody.Prototype;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    [InitializeOnLoad]
    public static class MonitorLocalizationReviewExporter
    {
        private const string Pending = "PICO.MonitorLocalizationReview.Pending";
        static MonitorLocalizationReviewExporter() => EditorApplication.playModeStateChanged += OnPlayMode;
        public static void Run()
        {
            StageCameraPolishRegression.RunAll();
            EditorSceneManager.OpenScene("Assets/Scenes/GameScene.unity");
            SessionState.SetBool(Pending, true);
            EditorApplication.EnterPlaymode();
        }
        private static void OnPlayMode(PlayModeStateChange state)
        {
            if (state != PlayModeStateChange.EnteredPlayMode || !SessionState.GetBool(Pending, false)) return;
            SessionState.SetBool(Pending, false);
            new GameObject("Monitor language review").AddComponent<MonitorLocalizationReviewRunner>();
        }
    }

    public sealed class MonitorLocalizationReviewRunner : MonoBehaviour
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly string[] RefreshMethods = { "RefreshPresentation", "RefreshMonitor", "RefreshMonitors",
            "RefreshDisplay", "RefreshHud", "RefreshStatus", "RefreshLabel", "RefreshRoundLabel", "RefreshSideTimers", "UpdateWaitingStatus" };
        [Serializable] private sealed class LabelRecord
        {
            public string name, text, renderedText, font, issues;
            public float detailPixels, characterSize;
            public Vector2 minimum, maximum;
        }
        [Serializable] private sealed class CaptureRecord
        {
            public string stage, phase, language, monitor, image;
            public int duplicateCount;
            public LabelRecord[] labels;
        }
        [Serializable] private sealed class ContextRecord
        {
            public string stage, phase, language, image;
        }
        [Serializable] private sealed class Report
        {
            public string[] languages;
            public List<CaptureRecord> captures = new List<CaptureRecord>();
            public List<ContextRecord> contexts = new List<ContextRecord>();
            public List<string> emptyStages = new List<string>();
        }
        private readonly Report report = new Report();
        private string output;
        private StageLoader loader;
        private StageManager manager;
        private Camera view;
        private string[] languages;

        private IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            output = Arg("-monitor-review-output") ?? "Artifacts/MonitorLocalizationReview";
            Directory.CreateDirectory(output);
            languages = (Arg("-monitor-review-languages") ?? string.Join(",", LocalizationManager.SupportedLanguages.Select(l => l.code)))
                .Split(',').Select(code => code.Trim().ToLowerInvariant()).Distinct().ToArray();
            report.languages = languages;
            string requested = Arg("-monitor-review-stage");
            string selectedList=Arg("-monitor-review-stages");
            string[] selected=selectedList?.Split(',');
            bool partialLanguages=languages.Length<LocalizationManager.SupportedLanguages.Count();
            if((selected!=null||requested!=null||partialLanguages)&&File.Exists(Path.Combine(output,"monitor-review.json")))
            {
                var prior=JsonUtility.FromJson<Report>(File.ReadAllText(Path.Combine(output,"monitor-review.json")));
                Func<string,bool> selectedStage=s=>(selected==null||selected.Contains(s))&&(requested==null||requested==s);
                report.languages=prior.languages.Union(languages,StringComparer.OrdinalIgnoreCase).ToArray();
                report.captures.AddRange(prior.captures.Where(c=>!selectedStage(c.stage)||!languages.Contains(c.language,StringComparer.OrdinalIgnoreCase)));
                report.contexts.AddRange(prior.contexts.Where(c=>!selectedStage(c.stage)||!languages.Contains(c.language,StringComparer.OrdinalIgnoreCase)));
                report.emptyStages.AddRange(prior.emptyStages.Where(s=>!selectedStage(s)));
            }
            for (int world = 1; world <= 15; world++)
            for (int number = 1; number <= 3; number++)
            {
                string id = world + "-" + number;
                if (requested != null && requested != id) continue;
                if (selected != null && !selected.Contains(id)) continue;
                LocalizationManager.SetLanguage("en");
                SceneManager.LoadScene("GameScene", LoadSceneMode.Single);
                yield return null;
                yield return null;
                try
                {
                    manager = Object.FindFirstObjectByType<StageManager>(); loader = Object.FindFirstObjectByType<StageLoader>();
                    view = Camera.main; view.aspect = 16f / 9f;
                    var primary = (PlayerController2D)Get(manager, "primaryPlayer");
                    for (int i = 1; i < 4; i++)
                    {
                        var added = manager.AddLocalCharacter(true);
                        if (added == null)
                        {
                            added = Instantiate(primary.gameObject, primary.transform.parent).GetComponent<PlayerController2D>();
                            ((List<PlayerController2D>)Get(manager, "localPlayers")).Add(added);
                        }
                    }
                    Physics2D.simulationMode = SimulationMode2D.Script; Time.timeScale = 0f;
                    manager.SelectStage(id);
                }
                catch (Exception e) { Fail(e); yield break; }
                yield return null;
                yield return null;
                yield return null;
                StageChallengeReadyRoomController ready = null;
                int before = report.captures.Count;
                try
                {
                    ready = Object.FindFirstObjectByType<StageChallengeReadyRoomController>();
                    if (ready != null)
                    {
                        ready.enabled = false; manager.enabled = false;
                        foreach (MonoBehaviour component in ready.GetComponentsInChildren<MonoBehaviour>())
                            if (component.GetType().Name != "DoodleMonitorTextReadability") component.enabled = false;
                        foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;
                        CapturePhase(id, "ready", new[] { (MonoBehaviour)ready });
                        ready.Abort();
                    }
                }
                catch (Exception e) { Fail(e); yield break; }
                yield return null;
                yield return null;
                try
                {
                    loader.LoadedStageRoot.gameObject.SetActive(true);
                    manager.CancelDrawingMode(); manager.StopAllCoroutines(); manager.enabled = false;
                    foreach (Canvas canvas in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) canvas.enabled = false;
                    Set(manager, "challengeStarting", false); Set(manager, "challengeStartCountdownRemaining", 0f);
                    MonoBehaviour[] components = loader.LoadedStageRoot.GetComponentsInChildren<MonoBehaviour>(true);
                    Vector3 stageCameraPosition = view.transform.position;
                    float stageCameraSize = view.orthographicSize;
                    foreach (MonoBehaviour component in components)
                        if (component.GetType().Name != "DoodleMonitorTextReadability" && !(component is LocalizedText)) component.enabled = false;
                    view.transform.position = stageCameraPosition; view.orthographicSize = stageCameraSize;
                    foreach (PlayerController2D player in Object.FindObjectsByType<PlayerController2D>(FindObjectsSortMode.None))
                        foreach (MonoBehaviour component in player.GetComponentsInChildren<MonoBehaviour>()) component.enabled = false;
                    CapturePhase(id, "stage", components);
                    // These monitors intentionally stay blank during the intro.
                    // Also capture their real timer, failure and clear presenters.
                    foreach (MonoBehaviour controller in components)
                    {
                        string type = controller.GetType().Name;
                        if (type == "StageEscortController")
                        {
                            FieldInfo clearedField = controller.GetType().GetField("cleared", F);
                            object previousCleared = clearedField.GetValue(controller);
                            clearedField.SetValue(controller, true);
                            CapturePhase(id, "finished", components);
                            clearedField.SetValue(controller, previousCleared);
                            continue;
                        }
                        string[] states;
                        if (type == "StageJumpRopeController" || type == "StagePillarSurvivalController")
                            states = new[] { "Playing", "Failed", "Finished" };
                        else if (type == "StageBlockBreakerController" || type == "StageRicochetBreakerController")
                            states = new[] { "Clear" };
                        else if (type == "StageSlimeMissileSurvivalController")
                            states = new[] { "Finished" };
                        else continue;
                        FieldInfo field = controller.GetType().GetField("phase", F);
                        object previous = field.GetValue(controller);
                        foreach (string state in states)
                        {
                            field.SetValue(controller, Enum.Parse(field.FieldType, state));
                            CapturePhase(id, state.ToLowerInvariant(), components);
                        }
                        field.SetValue(controller, previous);
                    }
                    if (report.captures.Count == before) report.emptyStages.Add(id);
                    Save();
                    Debug.Log("[MONITOR LANGUAGES] " + id + " complete / total captures=" + report.captures.Count);
                }
                catch (Exception e) { Fail(e); yield break; }
                yield return null;
            }
            Save();
            Debug.Log("[MONITOR LANGUAGES] COMPLETE languages=" + languages.Length + " captures=" + report.captures.Count);
            EditorApplication.Exit(0);
        }

        private void CapturePhase(string stage, string phase, MonoBehaviour[] controllers)
        {
            MonoBehaviour[] monitors = Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None)
                .Where(c => c.GetType().Name == "DoodleMonitorTextReadability" && c.gameObject.activeInHierarchy).ToArray();
            if (monitors.Length == 0) return;
            Vector3 previousPosition = view.transform.position;
            float previousSize = view.orthographicSize, previousAspect = view.aspect;
            foreach (string language in languages)
            {
                if (!LocalizationManager.SetLanguage(language)) throw new Exception("Unknown language " + language);
                foreach (MonoBehaviour controller in controllers)
                {
                    if (controller == null || !controller.gameObject.activeInHierarchy) continue;
                    FieldInfo refreshAt = controller.GetType().GetField("nextMonitorRefreshAt", F);
                    refreshAt?.SetValue(controller, 0f);
                    foreach (string name in RefreshMethods)
                    {
                        MethodInfo method = controller.GetType().GetMethod(name, F, null, Type.EmptyTypes, null);
                        if (method != null && method.ReturnType == typeof(void)) method.Invoke(controller, null);
                    }
                    if (controller is StageChallengeClock)
                        controller.GetType().GetMethod("Update", F)?.Invoke(controller, null);
                }
                // Refresh inactive cached fonts too, exactly as OnEnable/language changes do at runtime.
                foreach (MonoBehaviour monitor in monitors)
                {
                    monitor.GetType().GetMethod("HandleLanguageChanged", F).Invoke(monitor, null);
                    monitor.GetType().GetMethod("LateUpdate", F).Invoke(monitor, null);
                }
                var groups = new Dictionary<string, List<MonoBehaviour>>();
                foreach (MonoBehaviour monitor in monitors)
                {
                    Vector2 size = (Vector2)Get(monitor, "monitorSize");
                    string signature = size + ":" + string.Join("|", monitor.GetComponentsInChildren<TextMesh>()
                        .Where(t => t.gameObject.activeInHierarchy).Select(t => t.name + ":" + t.text + ":" + t.transform.localPosition));
                    if (!groups.TryGetValue(signature, out var group)) groups[signature] = group = new List<MonoBehaviour>();
                    group.Add(monitor);
                }
                view.transform.position = previousPosition; view.orthographicSize = previousSize; view.aspect = 16f / 9f;
                string contextImage = stage + "/" + phase + "/" + language + "/context.png";
                string contextPath = Path.Combine(output, contextImage); Directory.CreateDirectory(Path.GetDirectoryName(contextPath));
                Capture(contextPath, 1280, 720);
                report.contexts.Add(new ContextRecord { stage = stage, phase = phase, language = language, image = contextImage });
                int index = 0;
                foreach (List<MonoBehaviour> group in groups.Values)
                {
                    MonoBehaviour monitor = group[0];
                    Vector2 size = (Vector2)Get(monitor, "monitorSize");
                    Bounds bounds = new Bounds(monitor.transform.position, Vector3.zero);
                    foreach (SpriteRenderer sprite in monitor.GetComponentsInChildren<SpriteRenderer>())
                        if (sprite.name == "Blue Pencil Monitor") bounds = sprite.bounds;
                    float aspect = Mathf.Clamp(bounds.size.x / Mathf.Max(.01f, bounds.size.y), .7f, 10f);
                    int width = 1280, height = Mathf.Clamp(Mathf.RoundToInt(width / aspect), 256, 1000);
                    width = Mathf.Min(1280, Mathf.RoundToInt(height * aspect));
                    view.aspect = width / (float)height;
                    view.orthographicSize = Mathf.Max(bounds.extents.y * 1.12f, bounds.extents.x * 1.12f / view.aspect);
                    view.transform.position = new Vector3(bounds.center.x, bounds.center.y, -10f);
                    string image = stage + "/" + phase + "/" + language + "/" + (++index).ToString("00") + ".png";
                    string path = Path.Combine(output, image); Directory.CreateDirectory(Path.GetDirectoryName(path));
                    Capture(path, width, height);
                    LabelRecord[] labels = Audit(monitor, size, height);
                    report.captures.Add(new CaptureRecord { stage = stage, phase = phase, language = language,
                        monitor = monitor.name, image = image, duplicateCount = group.Count, labels = labels });
                }
            }
            view.transform.position = previousPosition; view.orthographicSize = previousSize; view.aspect = previousAspect;
        }

        private LabelRecord[] Audit(MonoBehaviour monitor, Vector2 size, int height)
        {
            var labels = new List<LabelRecord>();
            foreach (TextMesh text in monitor.GetComponentsInChildren<TextMesh>())
            {
                MeshRenderer source = text.GetComponent<MeshRenderer>();
                if (!text.gameObject.activeInHierarchy || !source.enabled || string.IsNullOrWhiteSpace(text.text)) continue;
                MeshRenderer actual = source.forceRenderingOff
                    ? text.transform.Find("LED Dot Text")?.GetComponent<MeshRenderer>() : source;
                if (actual == null || !actual.enabled) continue;
                Bounds bounds = actual.bounds;
                Vector3 min = monitor.transform.InverseTransformPoint(bounds.min), max = monitor.transform.InverseTransformPoint(bounds.max);
                var issues = new List<string>();
                Rect content = (Rect)typeof(StageManager).Assembly.GetType("DrawBody.Prototype.DoodleMonitorVisuals")
                    .GetMethod("GetContentRect", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, new object[] { size });
                if (min.x < content.xMin - .015f || max.x > content.xMax + .015f
                    || min.y < content.yMin - .015f || max.y > content.yMax + .015f) issues.Add("overflow");
                if (!source.forceRenderingOff && text.font != null)
                {
                    text.font.RequestCharactersInTexture(text.text, text.fontSize, text.fontStyle);
                    var missing = new HashSet<char>();
                    foreach (char c in text.text)
                        if (!char.IsWhiteSpace(c) && !char.IsControl(c) && !text.font.HasCharacter(c)) missing.Add(c);
                    if (missing.Count > 0) issues.Add("missing-glyph:" + string.Join("", missing));
                }
                float pixels = bounds.size.y / (2f * view.orthographicSize) * height / Mathf.Max(1, text.text.Split('\n').Length);
                if (pixels < 12f) issues.Add("small-detail-text");
                if (text.text.Contains("_monitor") || text.text.Contains("ready_room_") || text.text.Contains("_hint")) issues.Add("possible-id");
                string logical = text.text;
                foreach (object label in (IEnumerable)Get(monitor, "labels"))
                    if ((TextMesh)label.GetType().GetProperty("Source", F).GetValue(label) == text)
                        logical = (string)Get(label, "lastValue") ?? text.text;
                labels.Add(new LabelRecord { name = text.name, text = logical, renderedText = text.text, font = text.font != null ? text.font.name : "",
                    minimum = min, maximum = max, issues = string.Join(",", issues), detailPixels = pixels, characterSize = text.characterSize });
            }
            return labels.ToArray();
        }
        private void Capture(string path, int width, int height)
        {
            // Pure audit reruns may reuse captures when runtime monitor code and
            // translations have not changed; new state images are still rendered.
            if (Arg("-monitor-review-reuse-images") == "1" && File.Exists(path)) return;
            RenderTexture previous = RenderTexture.active, previousTarget = view.targetTexture;
            RenderTexture target = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32);
            view.targetTexture = target; view.Render(); RenderTexture.active = target;
            var texture = new Texture2D(width, height, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, width, height), 0, 0); texture.Apply();
            File.WriteAllBytes(path, texture.EncodeToPNG()); Object.Destroy(texture);
            view.targetTexture = previousTarget; RenderTexture.active = previous; RenderTexture.ReleaseTemporary(target);
        }
        private void Save() => File.WriteAllText(Path.Combine(output, "monitor-review.json"), JsonUtility.ToJson(report, true), Encoding.UTF8);
        private static object Get(object target, string name) => target.GetType().GetField(name, F).GetValue(target);
        private static void Set(object target, string name, object value) => target.GetType().GetField(name, F).SetValue(target, value);
        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++) if (args[i] == name) return args[i + 1];
            return null;
        }
        private static void Fail(Exception exception) { Debug.LogException(exception); EditorApplication.Exit(1); }
    }
}
