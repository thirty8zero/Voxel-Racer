using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace VoxelRacer.Editor
{
    /// <summary>Direct test entry without reordering the campaign or saving an editor scene.</summary>
    [InitializeOnLoad]
    public static class VoxelTropicalPlayTest
    {
        private const string Pending="VoxelRacer.TropicalTest.Pending";
        private const string Previous="VoxelRacer.TropicalTest.PreviousIndex";
        static VoxelTropicalPlayTest() { EditorApplication.playModeStateChanged+=Changed; }

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Play Tropical Paradise 1")]
        public static void Play()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Start from Edit Mode.");
            var track=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath);
            if(track==null) throw new InvalidOperationException("Build Tropical Paradise 1 first.");
            SessionState.SetInt(Previous,VoxelTrackProgressState.CurrentTrackIndex);
            SessionState.SetBool(Pending,true);EditorApplication.isPlaying=true;
        }
        private static void Changed(PlayModeStateChange state)
        {
            if(!SessionState.GetBool(Pending,false))return;
            if(state==PlayModeStateChange.EnteredPlayMode)EditorApplication.update+=StartTest;
            if(state==PlayModeStateChange.EnteredEditMode)
            {
                EditorApplication.update-=StartTest;
                typeof(VoxelTrackProgressState).GetField("currentTrackIndex",BindingFlags.Static|BindingFlags.NonPublic)
                    .SetValue(null,SessionState.GetInt(Previous,0));
                SessionState.SetBool(Pending,false);
            }
        }
        private static void StartTest()
        {
            if(!Application.isPlaying || VoxelLoadingScreen.IsLoading)return;
            EditorApplication.update-=StartTest;
            var track=AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(VoxelTropicalBuilder.TrackPath);
            int index=Array.IndexOf(VoxelTrackSequence.Load().tracks,track);
            if(index<0)throw new InvalidOperationException("Tropical Paradise 1 is missing from the campaign.");
            typeof(VoxelTrackProgressState).GetField("currentTrackIndex",BindingFlags.Static|BindingFlags.NonPublic).SetValue(null,index);
            int scene=SceneUtility.GetBuildIndexByScenePath("Assets/Scenes/"+track.raceSceneName+".unity");
            if(scene<0)throw new InvalidOperationException("Race scene is not in Build Settings.");
            VoxelLoadingScreen.LoadScene(scene);
        }
    }
}
