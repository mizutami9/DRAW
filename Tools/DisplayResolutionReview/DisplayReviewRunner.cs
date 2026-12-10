using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using DrawBody.Prototype;
using UnityEngine;

public sealed class DisplayReviewRunner : MonoBehaviour
{
    [Serializable] public class Step
    {
        public string name,mode,choices;
        public int selectedWidth,selectedHeight,renderWidth,renderHeight,currentWidth,currentHeight,monitorWidth,monitorHeight;
        public bool fullScreen,changed;
    }
    [Serializable] public class Report { public string version; public List<Step> steps=new List<Step>();public int stalls; }
    readonly Report report=new Report();string output;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot(){new GameObject("Display review").AddComponent<DisplayReviewRunner>();}
    IEnumerator Start()
    {
        Application.runInBackground=true;Application.targetFrameRate=60;QualitySettings.vSyncCount=0;
        var args=Environment.GetCommandLineArgs();output=args.SkipWhile(s=>s!="-display-review-output").Skip(1).First();Directory.CreateDirectory(output);
        report.version=args.Contains("-fixed")?"fixed":"baseline";
        if(args.Contains("-restore-only"))
        {
            yield return new WaitForSecondsRealtime(1f);Record("restored-on-launch",true);
            File.WriteAllText(Path.Combine(output,"review.json"),JsonUtility.ToJson(report,true));
            if(DisplaySettings.IsFullScreen)DisplaySettings.ToggleScreenMode();yield return new WaitForSecondsRealtime(.3f);Application.Quit();yield break;
        }
        foreach(string key in new[]{"display_settings_initialized","display_fullscreen","display_width","display_height"})PlayerPrefs.DeleteKey(key);
        DisplaySettings.ApplySavedSettings();yield return new WaitForSecondsRealtime(1f);Record("initial",true);
        for(int i=0;i<8;i++)
        {
            int w=DisplaySettings.Width,h=DisplaySettings.Height;DisplaySettings.CycleResolution();
            yield return new WaitForSecondsRealtime(.5f);
            bool changed=w!=DisplaySettings.Width||h!=DisplaySettings.Height;if(!changed)report.stalls++;
            Record("fullscreen-cycle-"+i,changed);
            if(i<2){ScreenCapture.CaptureScreenshot(Path.Combine(output,"fullscreen-"+i+".png"));yield return new WaitForEndOfFrame();}
        }
        DisplaySettings.ToggleScreenMode();yield return new WaitForSecondsRealtime(.5f);Record("windowed",true);
        for(int i=0;i<4;i++){int w=DisplaySettings.Width,h=DisplaySettings.Height;DisplaySettings.CycleResolution();yield return new WaitForSecondsRealtime(.4f);Record("windowed-cycle-"+i,w!=DisplaySettings.Width||h!=DisplaySettings.Height);}
        DisplaySettings.ToggleScreenMode();yield return new WaitForSecondsRealtime(.5f);Record("fullscreen-again",true);
        DisplaySettings.CycleResolution();yield return new WaitForSecondsRealtime(.5f);DisplaySettings.Save();DisplaySettings.ApplySavedSettings();yield return new WaitForSecondsRealtime(.5f);Record("saved-small-reapplied",true);
        File.WriteAllText(Path.Combine(output,"review.json"),JsonUtility.ToJson(report,true));
        DisplaySettings.ToggleScreenMode();yield return new WaitForSecondsRealtime(.3f);
        Application.Quit();
    }
    void Record(string name,bool changed)
    {
        var info=Screen.mainWindowDisplayInfo;var current=Screen.currentResolution;
        var choices=(Vector2Int[])typeof(DisplaySettings).GetMethod("GetResolutionChoices",BindingFlags.NonPublic|BindingFlags.Static).Invoke(null,null);
        var step=new Step{name=name,selectedWidth=DisplaySettings.Width,selectedHeight=DisplaySettings.Height,renderWidth=Screen.width,renderHeight=Screen.height,currentWidth=current.width,currentHeight=current.height,monitorWidth=info.width,monitorHeight=info.height,mode=Screen.fullScreenMode.ToString(),fullScreen=Screen.fullScreen,changed=changed,choices=string.Join(",",choices.Select(c=>c.x+"x"+c.y))};
        report.steps.Add(step);Debug.Log("DISPLAY_REVIEW "+JsonUtility.ToJson(step));
    }
    void OnGUI(){GUI.Label(new Rect(30,30,1000,80),"NICO DRAW display regression\n"+DisplaySettings.Width+" x "+DisplaySettings.Height+" / actual "+Screen.width+" x "+Screen.height);}
}
