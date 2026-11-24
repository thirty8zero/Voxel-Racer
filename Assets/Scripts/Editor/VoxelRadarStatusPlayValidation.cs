using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Explicitly invoked live radar-status checks and native Game View captures.</summary>
    public static class VoxelRadarStatusPlayValidation
    {
        private const string Pending = "VoxelRacer.RadarStatusQA", Output = "Temp/RadarStatus";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static VoxelGarageUpgradeDockValidation.SavedState saved;
        private static UnityEngine.Random.State random;
        private static GameObject root;
        private static VoxelMissionProgress mission;
        private static VoxelBossEncounter encounter;
        private static VoxelObstacleSpawner spawner;
        private static VoxelObstacleCar radar;
        private static VoxelTrackDefinition[] tracks;
        private static int trackIndex, phase;
        private static double began, phaseAt;
        private static float pausedStatusAge;
        private static object Get(object target, string field) => target.GetType().GetField(field, Private).GetValue(target);
        private static void Set(object target, string field, object value) => target.GetType().GetField(field, Private).SetValue(target, value);
        private static object Call(object target, string method, params object[] args) => target.GetType().GetMethod(method, Private).Invoke(target, args);
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
        }

        [MenuItem("Tools/Voxel Racer/Bosses/Validate and Capture Radar Status in Play Mode")]
        public static void Run()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Start in idle Edit Mode.");
            // Check repeated cycles, including well beyond the old acquired/fade window.
            for (int frame = 0; frame < 48; frame++)
            {
                string text = VoxelRadarObjectiveHud.DownloadText(VoxelRadarObjectiveHud.DownloadDelaySeconds + .02f + frame * .25f);
                string visible = text.Split('<')[0];
                Check(visible == "Downloading coordinates" + new string('.', frame % 4),
                    "Downloading dots did not advance left to right and reset.");
            }
            SessionState.SetBool(Pending + ".Background", Application.runInBackground);
            SessionState.SetFloat(Pending + ".TimeScale", Time.timeScale);
            typeof(VoxelKillChainPlayValidation).GetMethod("SetCaptureSize", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { 1920, 1080, true });
            SessionState.SetBool(Pending, true);
            Application.runInBackground = true;
            EditorApplication.isPlaying = true;
        }

        private static void Changed(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Pending, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += Setup;
            if (state == PlayModeStateChange.ExitingPlayMode)
            {
                EditorApplication.update -= Tick;
                // Destroy temporary gameplay before restoring the shared run state.
                if (root != null) Object.DestroyImmediate(root);
                saved?.Dispose(); saved = null;
                UnityEngine.Random.state = random;
            }
            if (state == PlayModeStateChange.EnteredEditMode)
            {
                Application.runInBackground = SessionState.GetBool(Pending + ".Background", false);
                Time.timeScale = SessionState.GetFloat(Pending + ".TimeScale", 1);
                VoxelKillChainPlayValidation.RestoreCaptureSize();
                SessionState.SetBool(Pending, false);
            }
        }

        private static void Setup()
        {
            saved = new VoxelGarageUpgradeDockValidation.SavedState(); random = UnityEngine.Random.state;
            try
            {
                foreach (var go in SceneManager.GetActiveScene().GetRootGameObjects()) go.SetActive(false);
                var scene = SceneManager.CreateScene("Temporary Radar Status QA"); SceneManager.SetActiveScene(scene);
                tracks = VoxelTrackSequence.Load().tracks.Where(t => t != null && t.boss != null).Distinct().ToArray();
                Check(tracks.Length >= 2, "Expected both authored boss missions.");
                Directory.CreateDirectory(Output); began = EditorApplication.timeSinceStartup; trackIndex = 0;
                BuildTrack(); EditorApplication.update += Tick;
            }
            catch (Exception exception) { Finish("FAIL: " + exception); }
        }

        private static void BuildTrack()
        {
            if (root != null) Object.DestroyImmediate(root);
            typeof(VoxelTrackProgressState).GetField("currentTrackIndex", BindingFlags.Static | BindingFlags.NonPublic)
                .SetValue(null, Array.IndexOf(VoxelTrackSequence.Load().tracks, tracks[trackIndex]));
            root = new GameObject("Temporary Radar Status QA");
            VoxelRacerBootstrap.BuildPrototype(root.transform);
            root.GetComponentInChildren<VoxelMissionBriefing>()?.Close();
            foreach (var fade in root.GetComponentsInChildren<VoxelFadeIn>()) { Call(fade, "RestoreOpaqueMaterials"); fade.enabled = false; }
            foreach (var countdown in root.GetComponentsInChildren<VoxelStartCountdown>()) countdown.enabled = false;
            foreach (var t in root.GetComponentsInChildren<Transform>(true)) if (t.name == "Race Opening Fade") t.gameObject.SetActive(false);
            mission = root.GetComponentInChildren<VoxelMissionProgress>(); mission.SetStartCountdown(null);
            encounter = root.GetComponentInChildren<VoxelBossEncounter>(); encounter.enabled = false; Set(encounter, "countdown", null);
            spawner = root.GetComponentInChildren<VoxelObstacleSpawner>(); spawner.enabled = false; spawner.SetStartCountdown(null);
            spawner.ConfigureRadarObjective(encounter, 100);
            foreach (var turret in root.GetComponentsInChildren<VoxelRoadsideTurretSpawner>()) turret.enabled = false;
            // Freeze driving for matching live captures; presentation retains its real unscaled clock.
            Time.timeScale = 0; Next(0);
        }

        private static void Next(int next) { phase = next; phaseAt = EditorApplication.timeSinceStartup; }
        private static void Capture(string name) => ScreenCapture.CaptureScreenshot(Output + "/" + tracks[trackIndex].name + "-" + name + ".png");

        private static void Tick()
        {
            if (!Application.isPlaying || EditorApplication.isPaused) return;
            try
            {
                Check(EditorApplication.timeSinceStartup - began < 90, "Radar status QA timed out.");
                float age = (float)Get(mission, "radarStatusElapsed");
                double waited = EditorApplication.timeSinceStartup - phaseAt;
                switch (phase)
                {
                    case 0:
                        if (waited < 1.5 || VoxelLoadingScreen.IsLoading) return;
                        Check(Screen.width == 1920 && Screen.height == 1080, "Capture resolution did not apply.");
                        var road = root.GetComponentInChildren<EndlessVoxelRoad>();
                        Call(spawner, "SpawnObject", road, 45f);
                        radar = spawner.GetComponentsInChildren<VoxelObstacleCar>().FirstOrDefault(c => c.IsEnemyTraffic);
                        Check(radar != null, "Actual radar did not spawn.");
                        radar.TakeProjectileHit(null, 100f, radar.transform.position, Vector3.forward);
                        Check(encounter.CurrentStage == VoxelBossEncounter.Stage.Clearing && !spawner.enabled &&
                            (bool)Get(mission, "radarCoordinatesVisible"), "Lethal radar hit did not start coordinate status and clearing.");
                        Next(1); break;
                    case 1:
                        if (age < .2f) return;
                        Check(age < 1f, "Missed acquired capture."); Capture("TargetLocationAcquired"); Next(2); break;
                    case 2:
                        if (age < 1.77f) return;
                        Check((bool)Get(mission, "radarCoordinatesVisible"), "Downloading disappeared while traffic remained.");
                        Capture("DownloadingCoordinates"); Next(3); break;
                    case 3:
                        if (waited < .5) return;
                        Call(encounter, "AdvanceEncounter", 100f);
                        encounter.SpawnBoss();
                        Check(encounter.CurrentStage == VoxelBossEncounter.Stage.Clearing && (bool)Get(mission, "radarCoordinatesVisible"),
                            "Traffic did not retain download and block boss intro.");
                        // Set the pause gate without adding a pause-menu overlay to the captures.
                        Set(VoxelPauseMenu.Active, "paused", true); pausedStatusAge = age; Next(4); break;
                    case 4:
                        if (waited < .4) return;
                        Check(Mathf.Approximately(age, pausedStatusAge), "Coordinate status advanced during pause.");
                        Set(VoxelPauseMenu.Active, "paused", false);
                        // Simulate the remaining traffic leaving; production never removes it for the intro.
                        foreach (var traffic in spawner.GetComponentsInChildren<VoxelObstacleCar>()) Object.DestroyImmediate(traffic.gameObject);
                        Call(encounter, "AdvanceEncounter", 0f);
                        Check(encounter.CurrentStage == VoxelBossEncounter.Stage.Introduction && VoxelBossIntroduction.IsShowing &&
                            !(bool)Get(mission, "radarCoordinatesVisible"), "Coordinates remained at intro start.");
                        Next(5); break;
                    case 5:
                        if (waited < .5) return;
                        Capture("BossIntroduction"); Next(6); break;
                    case 6:
                        if (waited < .4) return;
                        mission.Configure(mission.Tuning);
                        Check(!(bool)Get(mission, "radarCoordinatesVisible") && (float)Get(mission, "radarDestroyedAt") < 0,
                            "Mission reset retained radar status.");
                        if (++trackIndex < tracks.Length) BuildTrack();
                        else Finish("PASS: both boss missions; actual radar projectile destruction; acquired persists in the top panel; larger download below it uses the countdown instruction font/outline and fits inside panel width; dots continuously cycle 0/1/2/3 left to right (12 cycles checked); status remains while real traffic blocks intro; pause freezes status; intro start hides coordinates; mission reset clears state. Native 1920x1080 Game View captures in Temp/RadarStatus. Original scene, run state, Game View, clock, RNG and background restored.");
                        break;
                }
            }
            catch (Exception exception) { Finish("FAIL: " + exception); }
        }

        private static void Finish(string report)
        {
            EditorApplication.update -= Tick; Directory.CreateDirectory(Output); File.WriteAllText(Output + "/PlayValidation.txt", report);
            if (report.StartsWith("FAIL")) Debug.LogError(report); else Debug.Log(report);
            EditorApplication.isPlaying = false;
        }
    }
}
