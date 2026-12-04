using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;
namespace DrawBody.EditorTools
{
    public static class FourPlayerCheckBuild
    {
        public static void Run()
        {
            UnityEngine.Profiling.Profiler.enabled=false;
            string manifest="Assets/Resources/Security/content_manifest.json";
            byte[] original=File.ReadAllBytes(manifest);
            string product=PlayerSettings.productName,company=PlayerSettings.companyName;
            try
            {
                PlayerSettings.productName="PICO Four Player Validation";PlayerSettings.companyName="PICO Development Checks";
                string path="Artifacts/FourPlayerIceCurrent/FourPlayerIce.exe";Directory.CreateDirectory(Path.GetDirectoryName(path));
                var result=BuildPipeline.BuildPlayer(new BuildPlayerOptions{scenes=new[]{"Assets/Scenes/GameScene.unity"},locationPathName=path,
                    target=BuildTarget.StandaloneWindows64,options=BuildOptions.Development,extraScriptingDefines=new[]{"NICO_DRAW_AI_TEST"}});
                if(result.summary.result!=BuildResult.Succeeded)throw new Exception("Four-player test build failed: "+result.summary.result);
                Debug.Log("[FOUR ICE BUILD] PASS bytes="+result.summary.totalSize+" seconds="+result.summary.totalTime.TotalSeconds);
            }
            finally {PlayerSettings.productName=product;PlayerSettings.companyName=company;File.WriteAllBytes(manifest,original);AssetDatabase.ImportAsset(manifest,ImportAssetOptions.ForceSynchronousImport);}
        }
    }
}
