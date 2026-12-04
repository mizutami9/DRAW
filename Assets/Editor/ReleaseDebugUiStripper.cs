using System;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace DrawBody.EditorTools
{
    // Process Unity's build-scene copy, never the user's open authoring scene.
    internal sealed class ReleaseDebugUiStripper : IProcessSceneWithReport
    {
        public int callbackOrder => 1100;
        public void OnProcessScene(Scene scene, BuildReport report)
        {
            if (report == null || (report.summary.options & UnityEditor.BuildOptions.Development) != 0) return;
            int removed = 0;
            foreach (GameObject root in scene.GetRootGameObjects()) removed += Strip(root.transform);
            Debug.Log("[RELEASE DEBUG UI] Removed debug objects=" + removed);
        }
        internal static int Strip(Transform target)
        {
            string name = target.name;
            if (name == "EditorTestReturnButton" || name == "RuntimeStageEditorPanel" || name == "RuntimeStageEditorRoot" || name == "StageSelectEditModeButton"
                || name.IndexOf("Debug", StringComparison.OrdinalIgnoreCase) >= 0
                && (target.GetComponent<UnityEngine.UI.Button>() != null
                    || name == "TrailerDebugOverlay" || name == "TitleDebugPanel"))
            {
                UnityEngine.Object.DestroyImmediate(target.gameObject);
                return 1;
            }
            int removed = 0;
            for (int i = target.childCount - 1; i >= 0; i--) removed += Strip(target.GetChild(i));
            foreach (MonoBehaviour component in target.GetComponents<MonoBehaviour>())
                if (component != null && (component.GetType().Name == "TrailerDebugMenuController"
                    || component.GetType().Name == "AiOnlineTestRuntime" || component.GetType().Name == "AiClearVideoRecorder"
                    || component.GetType().Name == "RuntimeStageEditor" || component.GetType().Name == "RuntimeStageEditorButtonCommand"
                    || component.GetType().Name == "StageEditorVisualPolisher" || component.GetType().Name == "StageEditButtonCommand"))
                { UnityEngine.Object.DestroyImmediate(component); removed++; }
            return removed;
        }
    }
}
