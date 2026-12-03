using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static class VoxelTropicalPhoneBuild
    {
        public const string Output="Temp/TropicalPhone/";
        public const string Package="com.voxelracer.tropicalbenchmark";
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Build Isolated Phone Benchmark")]
        public static void Queue()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode||BuildPipeline.isBuildingPlayer)throw new InvalidOperationException("Build from idle Edit Mode.");
            Directory.CreateDirectory(Output);File.WriteAllText(Output+"BuildStatus.txt","Queued");
            EditorApplication.delayCall+=Build;
        }
        public static void Build()
        {
            EditorApplication.delayCall-=Build;
            string app=PlayerSettings.GetApplicationIdentifier(NamedBuildTarget.Android);
            bool timing=PlayerSettings.enableFrameTimingStats;
            try
            {
                File.WriteAllText(Output+"BuildStatus.txt","Building");
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,Package);
                PlayerSettings.enableFrameTimingStats=true;
                var options=new BuildPlayerOptions{
                    scenes=EditorBuildSettings.scenes.Where(s=>s.enabled).Select(s=>s.path).ToArray(),
                    target=BuildTarget.Android,locationPathName=Output+"TropicalBenchmark.apk",options=BuildOptions.None,
                    extraScriptingDefines=new[]{"VOXEL_DEVICE_BENCHMARK"}};
                var report=BuildPipeline.BuildPlayer(options);
                File.WriteAllText(Output+"BuildStatus.txt",$"{report.summary.result}\nErrors {report.summary.totalErrors}\nTime {report.summary.totalTime}\nBytes {report.summary.totalSize}");
            }
            catch(Exception e){File.WriteAllText(Output+"BuildStatus.txt","FAILED\n"+e);Debug.LogException(e);}
            finally
            {
                PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android,app);
                PlayerSettings.enableFrameTimingStats=timing;AssetDatabase.SaveAssets();
            }
        }
    }
}
