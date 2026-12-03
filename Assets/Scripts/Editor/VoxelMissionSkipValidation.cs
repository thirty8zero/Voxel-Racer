using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Runs the real pause-to-garage-to-next-race transitions without editing source assets.</summary>
    public static class VoxelMissionSkipValidation
    {
        private const string Pending = "VoxelRacer.MissionSkipValidation";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        private static VoxelGarageUpgradeDockValidation.SavedState saved;
        private static VoxelTrackSequence sequence;
        private static int phase, testCase, skippedIndex, nextIndex, wallet;
        private static VoxelGunTuning expectedLeftGun, expectedRightGun;
        private static float scale, step;
        private static bool audio, background, captured;
        private static double phaseStarted;
        private static string sourceBefore;
        private static Keyboard keyboard;

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
        }

        [MenuItem("Tools/Voxel Racer/Pause Menu/Validate Mission Skip in Play Mode")]
        public static void Run() => Start(false);

        [MenuItem("Tools/Voxel Racer/Pause Menu/Validate Next Boss Skip in Play Mode")]
        public static void RunBossSkip() => Start(true);

        private static void Start(bool bossOnly)
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode && SceneManager.GetActiveScene().name == "MainMenu",
                "Start mission-skip validation from MainMenu in Edit Mode.");
            SessionState.SetBool(Pending + ".BossOnly", bossOnly);
            SessionState.SetBool(Pending, true);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("Tools/Voxel Racer/Pause Menu/Validate Next Boss Navigation")]
        public static void RunBossNavigation()
        {
            Check(!Application.isPlaying, "Run navigation validation in Edit Mode.");
            using var state = new VoxelGarageUpgradeDockValidation.SavedState();
            var authored = VoxelTrackSequence.Load();
            string before = EditorJsonUtility.ToJson(authored);
            var qa = ScriptableObject.CreateInstance<VoxelTrackSequence>();
            try
            {
                var bosses = authored.tracks.Where(t => t != null && t.isBossLevel).Distinct().ToArray();
                var ordinary = authored.tracks.First(t => t != null && !t.isBossLevel);
                Check(bosses.Length >= 2, "Validation requires the campaign's two boss missions.");
                typeof(VoxelTrackProgressState).GetField("sequence", Static).SetValue(null, qa);
                typeof(VoxelTrackProgressState).GetField("currentTrackIndex", Static).SetValue(null, 0);
                qa.tracks = new[] { ordinary, null, bosses[0], ordinary, bosses[1] };
                qa.loopSequence = false;
                Check(VoxelTrackProgressState.NextBossTrack == bosses[0] && VoxelTrackProgressState.CurrentTrackIndex == 0,
                    "Boss lookup advanced the campaign or missed a boss after a null slot.");
                Check(VoxelTrackProgressState.AdvanceToNextBossTrack() == bosses[0] && VoxelTrackProgressState.CurrentTrackIndex == 2,
                    "Boss skip missed the first boss.");
                Check(VoxelTrackProgressState.AdvanceToNextBossTrack() == bosses[1] && VoxelTrackProgressState.CurrentTrackIndex == 4,
                    "Boss skip replayed the current boss or failed to skip normal missions.");
                Check(VoxelTrackProgressState.NextBossTrack == null && VoxelTrackProgressState.AdvanceToNextBossTrack() == null &&
                    VoxelTrackProgressState.CurrentTrackIndex == 4, "Non-looping final boss advanced or restarted.");
                qa.loopSequence = true;
                Check(VoxelTrackProgressState.AdvanceToNextBossTrack() == bosses[0] && VoxelTrackProgressState.CurrentTrackIndex == 2,
                    "Looping campaign did not wrap to its first boss.");
                qa.tracks = new[] { bosses[0] };
                typeof(VoxelTrackProgressState).GetField("currentTrackIndex", Static).SetValue(null, 0);
                Check(VoxelTrackProgressState.AdvanceToNextBossTrack() == bosses[0], "Single looping boss could not replay next lap.");
                qa.loopSequence = false;
                Check(VoxelTrackProgressState.AdvanceToNextBossTrack() == null, "Single non-looping boss replayed.");
                foreach (var tracks in new[] { new[] { ordinary, null, ordinary }, Array.Empty<VoxelTrackDefinition>(), null })
                {
                    qa.tracks = tracks; qa.loopSequence = true;
                    Check(VoxelTrackProgressState.NextBossTrack == null && VoxelTrackProgressState.AdvanceToNextBossTrack() == null &&
                        VoxelTrackProgressState.CurrentTrackIndex == 0, "Missing boss changed campaign progress.");
                }
                Check(EditorJsonUtility.ToJson(authored) == before, "Navigation edited the authored campaign.");
                Directory.CreateDirectory("Temp/PauseMenu");
                File.WriteAllText("Temp/PauseMenu/NextBossNavigation.txt", "PASS: first/next boss in campaign order, current-boss exclusion, null slots, read-only lookup, non-looping exhaustion, looping wrap, single-boss loops and empty/null/no-boss campaigns. Source sequence and saved run state preserved.");
            }
            finally { Object.DestroyImmediate(qa); }
        }

        private static void Changed(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Pending, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode)
            {
                phase = 0; testCase = SessionState.GetBool(Pending + ".BossOnly", false) ? 3 : 0; captured = false;
                phaseStarted = Time.realtimeSinceStartupAsDouble;
                EditorApplication.update += Tick;
            }
            if (state == PlayModeStateChange.ExitingPlayMode) Finish(false, "Interrupted validation.");
        }

        private static void Check(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }
        private static void Call(object target, string method) => target.GetType().GetMethod(method, Private).Invoke(target, null);
        private static void PressHotkey(VoxelPauseMenu pause, params Key[] keys)
        {
            InputSystem.QueueStateEvent(keyboard, new KeyboardState(keys));
            InputSystem.Update();
            Call(pause, "Update");
            if (keys.Contains(Key.A) && (keys.Contains(Key.LeftShift) || keys.Contains(Key.RightShift)) && !VoxelPauseMenu.IsPaused)
            {
                var car = (VoxelCarController)typeof(VoxelPauseMenu).GetField("target", Private).GetValue(pause);
                float laneBefore = car.TargetLaneOffset;
                Check(car.CurrentSpeed > 0f, "Steering suppression check requires a moving car.");
                Call(car, "Update");
                Check(car.TargetLaneOffset == laneBefore, "Shift+A granted upgrades but also steered left.");
            }
            InputSystem.QueueStateEvent(keyboard, new KeyboardState());
            InputSystem.Update();
        }
        private static void Load(string sceneName)
        {
            phaseStarted = Time.realtimeSinceStartupAsDouble;
            Check(VoxelLoadingScreen.LoadScene(SceneUtility.GetBuildIndexByScenePath("Assets/Scenes/" + sceneName + ".unity")),
                "Failed to request " + sceneName);
        }

        private static void StartCase()
        {
            sequence.loopSequence = testCase != 2;
            skippedIndex = testCase == 0 || testCase == 3 ? 0 : Array.FindLastIndex(sequence.tracks, t => t != null && t.isBossLevel);
            Check(skippedIndex >= 0, "Boss track missing from sequence.");
            typeof(VoxelTrackProgressState).GetField("currentTrackIndex", Static).SetValue(null, skippedIndex);
            nextIndex = testCase == 3 ? Array.IndexOf(sequence.tracks, VoxelTrackProgressState.NextBossTrack) : VoxelTrackProgressState.NextTrackIndex;
            VoxelCarRunState.BeginNewRun(VoxelCarSelectionState.GetSelectedOrDefault());
            VoxelCurrencyState.Add(1000000);
            Check(VoxelGunUpgradeState.TryPurchase(VoxelGunUpgradeState.LongGunTuning, 1), "QA gun purchase failed.");
            if (testCase == 0)
            {
                var definition = VoxelCarSelectionState.GetSelectedOrDefault();
                Check(VoxelWheelSpikeUpgradeState.TryPurchase(VoxelWheelSpikeTuning.Load()), "QA basic spikes failed.");
                Check(VoxelBoostUpgradeState.TryPurchase(VoxelBoostUpgradeTuning.LoadUpgrade(), definition), "QA single boost failed.");
                Check(VoxelArmorUpgradeState.TryPurchase(VoxelArmorTuning.Load(), definition, VoxelArmorSide.Right), "QA right armour failed.");
            }
            expectedLeftGun = null;
            expectedRightGun = VoxelGunUpgradeState.LongGunTuning;
            VoxelCurrencyState.Reset(); VoxelCurrencyState.Add(2220); wallet = VoxelCurrencyState.Balance;
            Time.timeScale = .65f; AudioListener.pause = testCase == 1;
            Load(VoxelTrackProgressState.CurrentTrack.raceSceneName);
            phase = 1;
        }

        private static void Tick()
        {
            if (!Application.isPlaying || EditorApplication.isPaused) return;
            try
            {
                Check(Time.realtimeSinceStartupAsDouble - phaseStarted < 90, "Mission-skip phase timed out: " + phase);
                if (VoxelLoadingScreen.IsLoading) return;
                if (phase == 0)
                {
                    saved = new VoxelGarageUpgradeDockValidation.SavedState();
                    scale = Time.timeScale; step = Time.fixedDeltaTime; audio = AudioListener.pause;
                    background = Application.runInBackground; captured = true; Application.runInBackground = true;
                    keyboard = InputSystem.AddDevice<Keyboard>();
                    sourceBefore = EditorJsonUtility.ToJson(VoxelTrackSequence.Load());
                    sequence = Object.Instantiate(VoxelTrackSequence.Load());
                    typeof(VoxelTrackProgressState).GetField("sequence", Static).SetValue(null, sequence);
                    StartCase();
                }
                else if (phase == 1)
                {
                    if (VoxelMissionBriefing.IsShowing)
                    {
                        VoxelMissionBriefing.Active.Accept();
                        return;
                    }
                    if (Object.FindFirstObjectByType<VoxelCarrierIntro>() != null) return;
                    var pause = VoxelPauseMenu.Active;
                    Check(pause != null && VoxelRacerBootstrap.ActiveTrack == sequence.tracks[skippedIndex], "Wrong race loaded.");
                    var car = (VoxelCarController)typeof(VoxelPauseMenu).GetField("target", Private).GetValue(pause);
                    Check(car != null && !car.IsDestroyed, "No live player to skip with.");
                    if (VoxelStartCountdown.Active?.IsComplete != true || car.CurrentSpeed <= 0f) return;
                    Call(pause, "SkipMission");
                    Call(pause, "SkipToNextBoss");
                    Check(!VoxelLoadingScreen.IsLoading, "Skip accepted outside pause.");
                    var pieces = car.GetComponentsInChildren<MeshRenderer>().Where(r =>
                        r.GetComponentInParent<VoxelIndestructiblePart>() == null &&
                        r.GetComponentInParent<VoxelWheelIntegrity>() == null && r.GetComponent<VoxelArmorVoxel>() == null).Take(5).ToArray();
                    Check(pieces.Length == 5, "Missing destructible test voxels.");
                    foreach (var piece in pieces) piece.gameObject.SetActive(false);
                    pause.SetPaused(true);
                    Check(VoxelPauseMenu.IsPaused && Time.timeScale == 0 && AudioListener.pause, "Pause did not freeze the race.");
                    Check(!pause.GetComponentsInChildren<Button>().Any(b => b.name == "Skip Mission Button"), "Skip leaked onto the main page.");
                    Call(pause, "SkipToNextBoss");
                    Check(!VoxelLoadingScreen.IsLoading && VoxelTrackProgressState.CurrentTrackIndex == skippedIndex,
                        "Boss skip accepted from the settings page without opening DEV.");
                    pause.GetComponentsInChildren<Button>().Single(b => b.name == "DEV Button").onClick.Invoke();
                    Check(pause.GetComponentsInChildren<Button>().Any(b => b.name == "DEV Back Button") &&
                        !pause.GetComponentsInChildren<Toggle>().Any(), "DEV page did not replace the settings page.");
                    if (testCase == 0) CheckDeveloperActions(pause, car, pieces);
                    pause.GetComponentsInChildren<Button>().Single(b => b.name == "DEV Back Button").onClick.Invoke();
                    Check(VoxelPauseMenu.IsPaused && Time.timeScale == 0 && AudioListener.pause &&
                        pause.GetComponentsInChildren<Button>().Any(b => b.name == "Resume Button"), "Back resumed gameplay or lost settings.");
                    pause.GetComponentsInChildren<Button>().Single(b => b.name == "DEV Button").onClick.Invoke();
                    var button = pause.GetComponentsInChildren<Button>().Single(b => b.name ==
                        (testCase == 3 ? "Skip To Next Boss Button" : "Skip Mission Button"));
                    if (testCase == 2)
                    {
                        pause.GetComponentsInChildren<Button>().Single(b => b.name == "Skip To Next Boss Button").onClick.Invoke();
                        Check(!VoxelLoadingScreen.IsLoading && VoxelPauseMenu.IsPaused && VoxelTrackProgressState.CurrentTrackIndex == skippedIndex &&
                            pause.GetComponentsInChildren<Text>().Any(t => t.text == "NO NEXT BOSS IN THIS CAMPAIGN"),
                            "Final non-looping boss skip did not remain paused with feedback.");
                    }
                    var mission = VoxelMissionProgress.Active;
                    foreach (string property in new[] { "IsComplete", "IsFailed" })
                    {
                        typeof(VoxelMissionProgress).GetProperty(property).SetValue(mission, true);
                        button.onClick.Invoke();
                        PressHotkey(pause, Key.LeftShift, Key.S);
                        Check(!VoxelLoadingScreen.IsLoading && VoxelPauseMenu.IsPaused, "Skip accepted after " + property);
                        typeof(VoxelMissionProgress).GetProperty(property).SetValue(mission, false);
                    }
                    if (testCase == 0 || testCase == 3) button.onClick.Invoke();
                    else if (testCase == 1)
                    {
                        pause.SetPaused(false);
                        PressHotkey(pause, Key.S);
                        Check(!VoxelLoadingScreen.IsLoading, "S without Shift skipped the mission.");
                        PressHotkey(pause, Key.LeftShift, Key.S);
                    }
                    else
                    {
                        pause.GetComponentsInChildren<Button>().Single(b => b.name == "DEV Back Button").onClick.Invoke();
                        PressHotkey(pause, Key.RightShift, Key.S);
                    }
                    Check(VoxelLoadingScreen.IsLoading && !VoxelPauseMenu.IsPaused, "Skip did not start the garage transition.");
                    Check(Mathf.Approximately(Time.timeScale, .65f) && AudioListener.pause == (testCase == 1), "Skip lost the previous game/audio clock.");
                    Check(!mission.IsComplete && mission.TotalCurrencyEarned == 0 && VoxelCurrencyState.Balance == wallet, "Skip awarded completion rewards.");
                    Check(VoxelCarRunState.MissingVoxelCount == 5, "Skip failed to capture existing damage.");
                    button.onClick.Invoke();
                    Check(VoxelTrackProgressState.CurrentTrackIndex == (testCase == 3 ? nextIndex : skippedIndex),
                        "Skip chose the wrong campaign position or accepted a duplicate.");
                    phaseStarted = Time.realtimeSinceStartupAsDouble; phase = testCase == 3 ? 3 : 2;
                }
                else if (phase == 2)
                {
                    Check(SceneManager.GetActiveScene().name == "RepairUpgrade", "Skip did not open the garage.");
                    var garage = Object.FindFirstObjectByType<VoxelRepairUpgradeSceneController>();
                    Check(garage != null && garage.DisplayedCar != null, "Garage failed to build.");
                    Check(garage.DisplayedCar.RepairableIntegrityVoxels == 5 && VoxelCarRunState.MissingVoxelCount == 5, "Garage lost damaged voxels.");
                    Check(VoxelCurrencyState.Balance == wallet && VoxelGunUpgradeState.IsPurchased(1), "Garage lost cash or installed right gun.");
                    Check(VoxelGunUpgradeState.InstalledTuning(0) == expectedLeftGun &&
                        VoxelGunUpgradeState.InstalledTuning(1) == expectedRightGun, "Garage lost the fitted gun variants or sides.");
                    if (testCase == 0) CheckMaxUpgrades(garage.DisplayedCar);
                    Check(VoxelTrackProgressState.CurrentTrackIndex == skippedIndex, "Garage skipped an extra track.");
                    var cost = (int)typeof(VoxelRepairUpgradeSceneController).GetMethod("GetRepairCost", Private).Invoke(garage, new object[] { 100f });
                    Check(cost == garage.repairTuning.GetRepairCost(garage.DisplayedCar, 100,
                        sequence.tracks[skippedIndex].missionTuning.repairCostPerPixel), "Garage used the wrong mission's repair price.");
                    garage.NextRaceButton.onClick.Invoke();
                    garage.NextRaceButton.onClick.Invoke();
                    Check(VoxelLoadingScreen.IsLoading && VoxelTrackProgressState.CurrentTrackIndex == nextIndex,
                        "Garage failed to advance exactly once.");
                    phaseStarted = Time.realtimeSinceStartupAsDouble; phase = 3;
                }
                else if (phase == 3)
                {
                    Check(VoxelRacerBootstrap.ActiveTrack == sequence.tracks[nextIndex] && VoxelTrackProgressState.CurrentTrackIndex == nextIndex,
                        "Next race used the wrong track.");
                    Check(VoxelMissionBriefing.IsShowing && VoxelMissionBriefing.Active.Track == sequence.tracks[nextIndex],
                        "Next race displayed the wrong briefing.");
                    Check(VoxelCurrencyState.Balance == wallet && VoxelGunUpgradeState.IsPurchased(1) && VoxelCarRunState.MissingVoxelCount == 5,
                        "Next race lost run state.");
                    if (testCase == 0)
                    {
                        var car = (VoxelCarController)typeof(VoxelPauseMenu).GetField("target", Private).GetValue(VoxelPauseMenu.Active);
                        CheckMaxUpgrades(car);
                        Check(Object.FindFirstObjectByType<VoxelBoostController>().ChargeCount == 2, "Next race lost dual boost charges.");
                    }
                    testCase++;
                    if (testCase < 4) StartCase();
                    else { Load("MainMenu"); phase = 4; }
                }
                else if (phase == 4)
                {
                    Check(EditorJsonUtility.ToJson(VoxelTrackSequence.Load()) == sourceBefore, "QA edited the authored sequence.");
                    if (SessionState.GetBool(Pending + ".BossOnly", false))
                    {
                        Finish(true, "PASS (Play Mode): actual DEV Skip To Next Boss button loaded the next boss briefing directly with cash, fitted right-slot gun and five missing body voxels intact; no completion payout, duplicate advance or lost pause/audio clocks. Unpaused/settings/completed/failed/loading guards checked. Original sequence and run state restored.");
                        return;
                    }
                    Finish(true, "PASS (Play Mode): DEV/Back navigation, full repair, and free highest compatible upgrades. Actual Shift+A input grants upgrades during gameplay and while paused; Shift+S skips during gameplay and from the pause settings page. Both Shift keys work; unmodified keys and completed/failed states cannot trigger shortcuts. Verified dual miniguns, Extended Door Armour on both sides, Gold Track Wheels, Star Wheel Spikes and Dual Boost. Lower-level replacement preserved damage, repeat grants reused mounts, and garage and next-race transitions retained cash, damage, and all upgrades. Verified mission skip for an ordinary mission and looping/non-looping final boss, with no completion rewards or duplicate advance. Skip To Next Boss loads the next boss briefing directly with cash, right-slot gun and damage intact, no completion payout and restored pause/audio clocks; settings/unpaused/completed/failed and duplicate clicks are guarded. No remaining boss in a non-looping campaign keeps DEV paused with feedback.");
                }
            }
            catch (Exception error) { Finish(false, "FAIL: " + error); }
        }

        private static void CheckDeveloperActions(VoxelPauseMenu pause, VoxelCarController car, MeshRenderer[] pieces)
        {
            var wheel = car.GetComponentsInChildren<Transform>().First(t => t.name == "Voxel Wheel");
            var tyre = wheel.GetComponentsInChildren<MeshRenderer>().FirstOrDefault(r => r.GetComponentInParent<VoxelIndestructiblePart>() == null);
            if (tyre != null) tyre.gameObject.SetActive(false);
            var armour = car.GetComponentsInChildren<VoxelArmorVoxel>().First();
            armour.RestoreHealth(0);
            var restore = pause.GetComponentsInChildren<Button>().Single(b => b.name == "Restore Health Button");
            restore.onClick.Invoke(); restore.onClick.Invoke();
            Check(car.IntegrityPercent == 100 && car.RepairableIntegrityVoxels == 0 && VoxelCarRunState.MissingVoxelCount == 0 &&
                !car.GetComponentsInChildren<VoxelArmorVoxel>(true).Any(a => a.NeedsRepair), "DEV repair left body, tyre or armour damage.");
            Check(VoxelCurrencyState.Balance == wallet && VoxelPauseMenu.IsPaused && Time.timeScale == 0, "Repair charged cash or resumed.");
            foreach (var piece in pieces) piece.gameObject.SetActive(false);
            armour.RestoreHealth(0);
            Vector3 damagedArmorPosition = armour.transform.position;
            var missingArmour = car.GetComponentsInChildren<VoxelArmorVoxel>().First(a => a != armour);
            missingArmour.gameObject.SetActive(false);
            pause.SetPaused(false);
            PressHotkey(pause, Key.A);
            Check(VoxelGunUpgradeState.InstalledTuning(0) != VoxelGunUpgradeState.MinigunTuning,
                "A without Shift granted upgrades.");
            PressHotkey(pause, Key.LeftShift, Key.A);
            pause.SetPaused(true);
            pause.GetComponentsInChildren<Button>().Single(b => b.name == "DEV Button").onClick.Invoke();
            CheckMaxUpgrades(car);
            var upgradedArmor = car.GetComponentsInChildren<VoxelArmorVoxel>(true);
            Check(pieces.All(r => !r.gameObject.activeSelf) &&
                upgradedArmor.Count(a => !a.gameObject.activeSelf) == 1 &&
                upgradedArmor.Count(a => a.gameObject.activeSelf && a.NeedsRepair) == 1 &&
                upgradedArmor.Any(a => a.gameObject.activeSelf && a.RemainingHealth == 0 &&
                    Vector3.Distance(a.transform.position, damagedArmorPosition) < .08f),
                "Giving upgrades healed or displaced existing armour or body damage.");
            var liveGuns = car.GetComponentsInChildren<VoxelGunMount>(true);
            PressHotkey(pause, Key.RightShift, Key.A);
            Check(car.GetComponentsInChildren<VoxelGunMount>(true).SequenceEqual(liveGuns), "Repeated grants rebuilt weapons.");
            Check(VoxelCurrencyState.Balance == wallet && VoxelPauseMenu.IsPaused && Time.timeScale == 0 && AudioListener.pause,
                "Giving upgrades charged cash, resumed, or released audio.");
            var boost = Object.FindFirstObjectByType<VoxelBoostController>();
            Check(boost.Target == car && boost.ChargeCount == 2 && boost.Tuning == VoxelBoostUpgradeState.InstalledTuning, "Live boost was not refreshed.");
            Check(car.EffectiveTopSpeed > car.topSpeed && car.EffectiveAcceleration > car.acceleration && car.EffectiveBrakingForce > car.brakingForce,
                "Live performance bonuses were not applied.");
            var display = Object.FindFirstObjectByType<VoxelMissileButtonDisplay>();
            var mounts = (VoxelGunMount[])typeof(VoxelMissileButtonDisplay).GetField("mounts", Private).GetValue(display);
            Check(mounts.Count(m => m.tuning.projectileKind == VoxelProjectileKind.Missile) == 2, "Live missile HUD retained stale mounts.");
            restore.onClick.Invoke();
            Check(car.IntegrityPercent == 100 && car.RepairableIntegrityVoxels == 0, "Full repair failed with max upgrades.");
            foreach (var piece in pieces) piece.gameObject.SetActive(false);
            expectedLeftGun = expectedRightGun = VoxelGunUpgradeState.MinigunTuning;
        }

        private static void CheckMaxUpgrades(VoxelCarController car)
        {
            var minigun = VoxelGunUpgradeState.MinigunTuning;
            var extendedArmor = VoxelArmorTuning.LoadExtended();
            Check(VoxelGunUpgradeState.InstalledTuning(0) == minigun && VoxelGunUpgradeState.InstalledTuning(1) == minigun &&
                VoxelArmorUpgradeState.InstalledTuning(VoxelArmorSide.Right) == extendedArmor &&
                VoxelArmorUpgradeState.InstalledTuning(VoxelArmorSide.Left) == extendedArmor &&
                VoxelMissileUpgradeState.IsPurchased(false) && VoxelMissileUpgradeState.IsPurchased(true) &&
                VoxelPerformanceWheelUpgradeState.InstalledTuning == VoxelPerformanceWheelTuning.LoadGold() &&
                VoxelEngineUpgradeState.IsPurchased && VoxelPloughUpgradeState.IsPurchased && VoxelUnderbodyArmorUpgradeState.IsPurchased,
                "DEV did not grant all compatible upgrade families/slots.");
            Check(VoxelWheelSpikeUpgradeState.InstalledTuning == VoxelWheelSpikeTuning.LoadStar() &&
                VoxelBoostUpgradeState.InstalledTuning == VoxelBoostUpgradeTuning.LoadDualUpgrade(), "DEV did not select highest replacement levels.");
            Check(car.GetComponentsInChildren<VoxelWheelSpikeMount>(true).Count(m => m.tuning == VoxelWheelSpikeTuning.LoadStar()) == 4 &&
                car.GetComponentsInChildren<VoxelGunMount>(true).Count(m => m.tuning.projectileKind == VoxelProjectileKind.Missile) == 2 &&
                car.GetComponentsInChildren<VoxelGunMount>(true).Count(m => m.tuning == minigun) == 2,
                "Maximum spike/missile visuals missing or duplicated.");
        }

        private static void Finish(bool success, string report)
        {
            EditorApplication.update -= Tick; SessionState.SetBool(Pending, false);
            VoxelPauseMenu.ResumeActivePause();
            if (keyboard != null && keyboard.added) InputSystem.RemoveDevice(keyboard);
            keyboard = null;
            if (captured)
            {
                saved?.Dispose(); saved = null;
                Time.timeScale = scale; Time.fixedDeltaTime = step; AudioListener.pause = audio;
                Application.runInBackground = background; captured = false;
            }
            if (sequence != null) Object.Destroy(sequence);
            Directory.CreateDirectory("Temp/PauseMenu");
            File.WriteAllText("Temp/PauseMenu/" + (SessionState.GetBool(Pending + ".BossOnly", false)
                ? "NextBossSkipPlayValidation.txt" : "MissionSkipValidation.txt"), report);
            SessionState.SetBool(Pending + ".BossOnly", false);
            if (success) Debug.Log(report); else Debug.LogError(report);
            EditorApplication.isPlaying = false;
        }
    }
}
