using System;
using System.Reflection;
using DrawBody.Prototype;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace DrawBody.EditorTools
{
    public static class UntimedCoinDescentRegression
    {
        private const BindingFlags F = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        private static void Set(object value, string name, object data) => value.GetType().GetField(name, F).SetValue(value, data);
        public static void Run()
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            GameObject root = new GameObject("Untimed coin regression");
            try
            {
                StageManager manager = root.AddComponent<StageManager>();
                Set(manager, "currentStageId", "9-2"); Set(manager, "stageRuleMode", StageRuleMode.TimedCollection);
                Set(manager, "challengeRemaining", 0f);
                foreach (string name in new[] { "CollectionState", "CollectionSnapshotState" })
                {
                    Type type = typeof(StageManager).GetNestedType(name, BindingFlags.NonPublic);
                    object state = Activator.CreateInstance(type, true);
                    Set(state, "Count", 7); Set(state, "RemainingSeconds", 15f);
                    typeof(StageManager).GetMethod(name == "CollectionState" ? "ApplyCollectibleState" : "ApplyCollectionSnapshot", F)
                        .Invoke(manager, new[] { state });
                    if ((float)typeof(StageManager).GetField("challengeRemaining", F).GetValue(manager) != 0f)
                        throw new Exception("9-2 accepted a timed host state.");
                }
                typeof(StageManager).GetMethod("ApplyChallengeFailed", F).Invoke(manager, null);
                if ((bool)typeof(StageManager).GetField("challengeFailed", F).GetValue(manager))
                    throw new Exception("9-2 accepted timeout failure.");
                var factory = root.AddComponent<StageObjectFactory>();
                factory.ConfigureStageVisualTheme("9-2", root.transform);
                StageObjectData data = StageObjectFactory.CreateDefaultData(StageObjectType.ChallengeClock, Vector2.zero);
                data.objectId = "copied-clock-with-an-arbitrary-id";
                GameObject clock = factory.Create(data, root.transform);
                bool progress = false;
                foreach (TextMesh text in clock.GetComponentsInChildren<TextMesh>())
                {
                    if (text.text == "TIME" || text.text.Contains(":")) throw new Exception("9-2 contains timer text at creation.");
                    if (text.text.StartsWith("COIN")) progress = true;
                }
                if (!progress) throw new Exception("Untimed monitor lost coin progress.");
                Debug.Log("[UNTIMED COIN DESCENT] PASS / snapshots, timeout, copied monitor initial text");
            }
            finally { Object.DestroyImmediate(root); }
        }
    }
}
