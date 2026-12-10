using System;
using System.Collections.Generic;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class MonitorAndCoinRegression
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static void Need(bool ok, string message) { if (!ok) throw new Exception(message); }
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var root = new GameObject("Monitor and coin regression");
            try
            {
                var manager = root.AddComponent<StageManager>();
                var roster = (List<PlayerController2D>)typeof(StageManager).GetField("localPlayers", F).GetValue(manager);
                int[][] goals = { new[] { 750, 900, 1050, 1200 }, new[] { 150, 200, 250, 300 } };
                float[][] times = { new[] { 120f, 120f, 90f, 60f }, new[] { 90f, 75f, 60f, 50f } };
                for (int count = 1; count <= 4; count++)
                {
                    var actor = new GameObject("Participant " + count); actor.transform.SetParent(root.transform);
                    actor.AddComponent<Rigidbody2D>(); actor.AddComponent<BoxCollider2D>();
                    roster.Add(actor.AddComponent<PlayerController2D>());
                    for (int stage = 0; stage < 2; stage++)
                    {
                        var data = new StageData { id = "12-" + (stage + 2), ruleMode = StageRuleMode.TimedCollection,
                            collectionTarget = StageObjectType.CollectibleCoin, requiredCollectionCount = 1000 };
                        typeof(StageManager).GetField("currentStageId", F).SetValue(manager, data.id);
                        typeof(StageManager).GetMethod("ConfigureStageRule", F).Invoke(manager, new object[] { data });
                        Need(manager.ChallengeRequiredCollectionCount == goals[stage][count - 1], "Wrong coin goal: " + data.id + "/" + count);
                        Need((float)typeof(StageManager).GetField("challengeRemaining", F).GetValue(manager) == times[stage][count - 1], "Changed time budget");
                    }
                }
                var board = new GameObject("A monitor"); board.transform.SetParent(root.transform);
                Type visuals = typeof(StageManager).Assembly.GetType("DrawBody.Prototype.DoodleMonitorVisuals");
                visuals.GetMethod("Build", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null,
                    new object[] { board.transform, new Vector2(12f, 3f), 1 });
                var label = new GameObject("Clock Digits"); label.transform.SetParent(board.transform, false);
                var text = label.AddComponent<TextMesh>();
                text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                text.GetComponent<MeshRenderer>().sharedMaterial = text.font.material;
                text.anchor = TextAnchor.MiddleCenter; text.fontSize = 64; text.characterSize = .1f;
                var readability = board.GetComponent("DoodleMonitorTextReadability");
                Action refresh = () => readability.GetType().GetMethod("LateUpdate", F).Invoke(readability, null);
                text.text = "COIN 541/1100"; refresh();
                var source = text.GetComponent<MeshRenderer>();
                var led = text.transform.Find("LED Dot Text").GetComponent<MeshFilter>();
                Need(source.forceRenderingOff && led.sharedMesh.vertexCount > 0, "ASCII monitor did not use LED dots");
                Mesh original = led.sharedMesh; refresh();
                Need(led.sharedMesh == original, "Unchanged monitor rebuilt its mesh");
                text.text = "\u9b5a 6/9"; refresh();
                Need(!source.forceRenderingOff && !led.GetComponent<MeshRenderer>().enabled, "Localized font fallback missing");
                text.text = "00:29.9"; refresh();
                Need(source.forceRenderingOff && led.GetComponent<MeshRenderer>().enabled, "LED did not recover after language switch");
                source.enabled = false; refresh();
                Need(!led.GetComponent<MeshRenderer>().enabled, "Hidden source left LED visible");
                source.enabled = true; refresh();
                Need(led.GetComponent<MeshRenderer>().enabled, "LED did not recover after source was shown");
                string previousLanguage = LocalizationManager.CurrentLanguageCode;
                try
                {
                    LocalizationManager.SetLanguage("ar");
                    readability.GetType().GetMethod("HandleLanguageChanged", F).Invoke(readability, null);
                    text.text = "\u062c\u0627\u0647\u0632 3 / 4"; refresh();
                    string arabic = text.text;
                    Need(arabic.Contains("3 / 4"), "Arabic progress fraction reversed");
                    Need(arabic != "\u062c\u0627\u0647\u0632 3 / 4", "Arabic letters were not shaped");
                    refresh(); Need(text.text == arabic, "Arabic was shaped twice");
                    LocalizationManager.SetLanguage("fr");
                    readability.GetType().GetMethod("HandleLanguageChanged", F).Invoke(readability, null);
                    text.text = "Pr\u00eats 3 / 4"; refresh();
                    Need(text.font == LocalizationManager.LoadCurrentFont(), "Monitor language font did not update");
                }
                finally { LocalizationManager.SetLanguage(previousLanguage); }
                Debug.Log("[MONITOR AND COIN REGRESSION] PASS / 8 rules, LED, language fonts, Arabic shaping and fractions, visibility");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
