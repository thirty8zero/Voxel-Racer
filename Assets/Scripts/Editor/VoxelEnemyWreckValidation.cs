using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Exercises the real vehicle death handlers against instantiated authored models.</summary>
    public static class VoxelEnemyWreckValidation
    {
        private const string Pending = "VoxelRacer.EnemyWreckValidation";
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
        private static void Check(bool value, string message) { if (!value) throw new InvalidOperationException(message); }
        private static void Set(object owner, string field, object value) => owner.GetType().GetField(field, Private).SetValue(owner, value);
        private static void Property(object owner, string name, object value) => owner.GetType().GetProperty(name).SetValue(owner, value);
        private static void Call(object owner, string method, params object[] args) => owner.GetType().GetMethod(method, Private).Invoke(owner, args);

        [InitializeOnLoadMethod]
        private static void Hook()
        {
            EditorApplication.playModeStateChanged -= Changed;
            EditorApplication.playModeStateChanged += Changed;
        }

        [MenuItem("Tools/Voxel Racer/Validate Enemy Wreck Voxel Counts in Play Mode")]
        public static void Run()
        {
            Check(!EditorApplication.isPlayingOrWillChangePlaymode, "Start in Edit Mode.");
            SessionState.SetBool(Pending, true);
            EditorApplication.isPlaying = true;
        }

        private static void Changed(PlayModeStateChange state)
        {
            if (!SessionState.GetBool(Pending, false)) return;
            if (state == PlayModeStateChange.EnteredPlayMode) EditorApplication.delayCall += Validate;
            if (state == PlayModeStateChange.ExitingPlayMode) SessionState.SetBool(Pending, false);
        }

        private static void Validate()
        {
            var originalScene = SceneManager.GetActiveScene();
            var scene = SceneManager.CreateScene("Temporary enemy wreck QA");
            SceneManager.SetActiveScene(scene);
            var random = UnityEngine.Random.state;
            var globalFields = new[] { typeof(VoxelMissionProgress), typeof(VoxelStartCountdown), typeof(VoxelPauseMenu), typeof(VoxelLoadingScreen) }
                .Select(t => t.GetField("<Active>k__BackingField", Static)).ToArray();
            var globals = globalFields.Select(f => f.GetValue(null)).ToArray();
            var snapshots = new Dictionary<Object, string>();
            using var saved = new VoxelGarageUpgradeDockValidation.SavedState();
            var report = new List<string>();
            try
            {
                foreach (var field in globalFields) field.SetValue(null, null);
                var sources = Resources.LoadAll<VoxelEnemyVehicleTuning>("EnemyVehicles").Where(t => t.modelPrefab != null).ToArray();
                foreach (var source in sources) snapshots[source] = EditorJsonUtility.ToJson(source);
                var track = Resources.Load<VoxelTrackDefinition>("Tracks/Track01");
                snapshots[track.obstacleCarTuning] = EditorJsonUtility.ToJson(track.obstacleCarTuning);
                var bossSource = Resources.Load<VoxelBossDefinition>("Bosses/RedVanBoss");
                snapshots[bossSource] = EditorJsonUtility.ToJson(bossSource);

                foreach (string name in new[] { "BlackInterceptorTuning", "BI_MineLayerTuning", "PsychoBugEnemyTuning", "JungleRaiderTuning", "TropicalTukTukTuning", "RadarInterceptorTuning" })
                foreach (string mode in new[] { "Basic", "Thump", "Hostile", "HealthOnly", "MissileDirect", "MissileSplash", "RearRam", "LeftRam", "RightRam", "BoostRam", "PloughRam", "SpikeRam", "Mixed", "Completion", "AlreadyStripped" })
                {
                    if ((mode == "Completion" || mode == "AlreadyStripped") && name == "RadarInterceptorTuning") continue;
                    RunCase(sources.Single(t => t.name == name), mode, track.obstacleCarTuning, null, false);
                }
                RunCase(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/BlackInterceptorTuning"), "Boss", track.obstacleCarTuning, bossSource, false);
                foreach (var boss in Resources.LoadAll<VoxelBossDefinition>("Bosses").Where(b => b.bossPrefab != null))
                {
                    snapshots[boss] = EditorJsonUtility.ToJson(boss);
                    foreach (string mode in new[] { "RearRam", "LeftRam", "RightRam", "BoostRam", "PloughRam", "SpikeRam" })
                        RunCase(sources.Single(t => t.name == "BlackInterceptorTuning"), mode, track.obstacleCarTuning, boss, false);
                }
                foreach (var source in track.obstacleCarTuning.CivilianVehiclePool)
                    RunCase(source, "CivilianWeapon", track.obstacleCarTuning, null, true);
                RunCase(track.obstacleCarTuning.CivilianVehiclePool[0], "CivilianRam", track.obstacleCarTuning, null, true);
                foreach (string name in new[] { "BlackInterceptorTuning", "BI_MineLayerTuning", "PsychoBugEnemyTuning", "JungleRaiderTuning", "TropicalTukTukTuning", "RadarInterceptorTuning" })
                foreach (string mode in new[] { "FinishWeaponSurvivor", "FinishWeaponKill", "FinishDestruction", "FinishRearRam", "FinishSideRam", "FinishRamSurvivor", "FinishMissileSurvivor", "FinishMissileKill", "FinishOtherSource" })
                {
                    if (name == "RadarInterceptorTuning" && mode == "FinishRamSurvivor") continue;
                    RunCase(sources.Single(t => t.name == name), mode, track.obstacleCarTuning, null, false);
                }
                foreach (var pair in snapshots) Check(pair.Value == EditorJsonUtility.ToJson(pair.Key), "Authored tuning changed: " + pair.Key.name);
                report.Insert(0, "PASS (Play Mode controlled simulation): " + report.Count + " authored-model cases. Destructible-only original counts; all ordinary enemy and Radar death paths; protected structures; body-first removal; capped physical debris; unchanged damage/rewards and duplicate guards; rear ram kills pitch end over end; left/right kills retain outward barrel rolls with 50% extra forward carry; fixed spin axes and consistent flight at 30/60/120 FPS and 250ms steps on 0/63/180-degree headings; boss ram kills retain normal destruction flight without the added flip/roll; weapon/civilian motion unchanged; no live-damage floor or restored voxels; authored tuning and gameplay state preserved.");
            }
            catch (Exception error) { report.Insert(0, "FAIL: " + error); Debug.LogException(error); }
            finally
            {
                for (int i = 0; i < globalFields.Length; i++) globalFields[i].SetValue(null, globals[i]);
                UnityEngine.Random.state = random;
                SceneManager.SetActiveScene(originalScene);
                SceneManager.UnloadSceneAsync(scene);
                Directory.CreateDirectory("Temp/EnemyWrecks");
                File.WriteAllLines("Temp/EnemyWrecks/Validation.txt", report);
                Debug.Log(report[0]);
                SessionState.SetBool(Pending, false);
                EditorApplication.isPlaying = false;
            }

            void RunCase(VoxelEnemyVehicleTuning source, string mode, VoxelObstacleCarTuning trafficSource,
                VoxelBossDefinition bossSource, bool civilian)
            {
                var existingRoots = scene.GetRootGameObjects().ToHashSet();
                var assets = new List<Object>();
                string label = source.displayName + "/" + (bossSource != null ? bossSource.name + "/" : string.Empty) + mode;
                try
                {
                    VoxelPloughUpgradeState.BeginNewRun(); VoxelWheelSpikeUpgradeState.BeginNewRun();
                    var tuning = Object.Instantiate(source); assets.Add(tuning);
                    var traffic = Object.Instantiate(trafficSource); assets.Add(traffic);
                    // Exercise an intentionally small debris budget; it must not limit voxel cleanup.
                    tuning.explosionVoxelCount = 8;
                    var root = new GameObject("Wreck case: " + label);
                    var playerRoot = new GameObject("QA player"); playerRoot.transform.SetParent(root.transform, false);
                    var player = playerRoot.AddComponent<VoxelCarController>(); player.enabled = false;
                    Set(player, "nextDamageTime", float.PositiveInfinity);
                    var missionTuning = ScriptableObject.CreateInstance<VoxelMissionTuning>(); assets.Add(missionTuning);
                    missionTuning.requiredPoints = int.MaxValue; missionTuning.timeLimitSeconds = 10000;
                    missionTuning.enemyVoxelDamagePoints = 0; missionTuning.enemyVoxelMultiplier = 0;
                    missionTuning.enemyDestroyedMultiplier = 0;
                    var mission = root.AddComponent<VoxelMissionProgress>(); mission.enabled = false;
                    mission.Configure(missionTuning);
                    globalFields[0].SetValue(null, mission);
                    bool radar = source.name == "RadarInterceptorTuning";
                    bool trafficController = radar || civilian;
                    var vehicle = new GameObject("Vehicle"); vehicle.transform.SetParent(root.transform, false);
                    vehicle.transform.position = Vector3.forward * 10;
                    VoxelEnemyCar enemy = null; VoxelObstacleCar obstacle = null;
                    int callbacks = 0;
                    if (bossSource != null)
                    {
                        var boss = Object.Instantiate(bossSource); assets.Add(boss); boss.entranceDuration = 0;
                        boss.onDestroyVoxelsRemoved = boss.maximumDestructionDebris = 8;
                        // Isolate the lethal ram's wreck flight from pre-death carving.
                        if (mode.EndsWith("Ram")) boss.ramDamageVoxelsMin = boss.ramDamageVoxelsMax = 0;
                        tuning.modelPrefab = boss.bossPrefab; tuning.voxelHealth = boss.voxelHealth;
                        tuning.vehicleHealth = 1; tuning.playerRamDamage = boss.playerRamDamage; tuning.destructionScore = 0;
                        enemy = vehicle.AddComponent<VoxelEnemyCar>(); enemy.enabled = false;
                        enemy.ConfigureBoss(boss, 3, 4);
                    }
                    else if (!trafficController) { enemy = vehicle.AddComponent<VoxelEnemyCar>(); enemy.enabled = false; }
                    if (enemy != null) enemy.Configure(player, traffic, tuning, null, 10, 0);
                    else
                    {
                        obstacle = vehicle.AddComponent<VoxelObstacleCar>(); obstacle.enabled = false;
                        if (civilian)
                        {
                            var set = ScriptableObject.CreateInstance<VoxelCivilianTrafficSet>(); assets.Add(set);
                            set.civilianVehiclePool = new[] { tuning }; traffic.civilianTrafficSet = set;
                            Check(obstacle.Configure(player, traffic, true, null, 10, 0), label + ": civilian configure failed");
                        }
                        else obstacle.Configure(player, traffic, true, null, 10, 0, -1, tuning);
                        obstacle.Defeated += _ => callbacks++;
                    }
                    // El Bicho's body can only take a lethal ram after its hoppers
                    // are gone. Exercise that exposed-body path in this flight test.
                    if (bossSource != null && mode.EndsWith("Ram")) Set(enemy, "bichoRig", null);
                    var pieces = vehicle.GetComponentsInChildren<MeshRenderer>(true)
                        .Where(r => r.GetComponentInParent<VoxelEnemyHealthBar>() == null).ToArray();
                    var destructible = pieces.Where(r => r.GetComponentInParent<VoxelIndestructiblePart>() == null && r.enabled && r.gameObject.activeInHierarchy).ToArray();
                    var protectedPieces = pieces.Where(r => r.GetComponentInParent<VoxelIndestructiblePart>() != null && r.gameObject.activeInHierarchy).ToArray();
                    int original = destructible.Length, target = Mathf.FloorToInt(original * .095f);
                    Check(original > 100 && protectedPieces.Length > 0, label + ": incomplete model/protection test");
                    Bounds bounds = pieces[0].bounds; foreach (var piece in pieces) bounds.Encapsulate(piece.bounds);
                    Vector3 rear = new Vector3(0, .65f, bounds.min.z);
                    Vector3 direction = mode == "LeftRam" ? Vector3.left : mode == "RightRam" || mode == "SpikeRam" ? Vector3.right : Vector3.forward;
                    if (mode == "BoostRam")
                    {
                        var boostTuning = Object.Instantiate(VoxelBoostTuning.Load()); assets.Add(boostTuning);
                        var boost = root.AddComponent<VoxelBoostController>(); boost.Configure(player, boostTuning);
                        Check(boost.TryActivateBoost(), label + ": boost failed");
                    }
                    if (mode == "PloughRam")
                    {
                        var plough = VoxelPloughTuning.Load();
                        typeof(VoxelPloughUpgradeState).GetField("<InstalledTuning>k__BackingField", Static).SetValue(null, plough);
                        VoxelPloughUpgradeState.CreateVisual(player.transform, plough);
                    }
                    if (mode == "SpikeRam")
                    {
                        typeof(VoxelWheelSpikeUpgradeState).GetField("purchased", Static).SetValue(null, true);
                        typeof(VoxelWheelSpikeUpgradeState).GetField("installedTuning", Static)
                            .SetValue(null, Resources.Load<VoxelWheelSpikeTuning>("Upgrades/StarWheelSpikeTuning"));
                    }
                    int expectedRamPoints = 0, hits = 0;
                    if (mode.StartsWith("Finish"))
                    {
                        CheckFinishingEnemy();
                        return;
                    }
                    if (mode == "AlreadyStripped")
                    {
                        Property(enemy, "CurrentHealth", 10000f);
                        foreach (var piece in destructible.Skip(12)) piece.gameObject.SetActive(false);
                        var hit = destructible.First(r => r.gameObject.activeInHierarchy).transform;
                        enemy.TakeHostileProjectileHit(hit, tuning.voxelHealth, hit.position, direction);
                        Check(Count() == 11 && enemy.CurrentHealth > 0, label + ": live damage was clamped to a floor");
                        enemy.TakeHostileProjectileHit(null, enemy.CurrentHealth, rear, direction);
                    }
                    else if (mode == "Completion")
                    {
                        enemy.TakeHostileProjectileHit(null, 1f, rear, direction);
                        enemy.DetonateForMissionCompletion();
                    }
                    else
                    {
                        while (Health() > 0 && hits++ < 2000)
                        {
                            if (mode.EndsWith("Ram") || mode == "Mixed" && hits > 1)
                            {
                                if (enemy != null)
                                    expectedRamPoints += Mathf.RoundToInt(VoxelPloughUpgradeState.ImpactDamage(
                                        VoxelWheelSpikeUpgradeState.CalculateRamDamage(tuning.playerRamDamage, direction == Vector3.forward), player.transform, direction) *
                                        (root.GetComponent<VoxelBoostController>() != null ? root.GetComponent<VoxelBoostController>().RamDamageMultiplier : 1f));
                                Call((object)enemy ?? obstacle, enemy != null ? "RamByPlayer" : "HitCar", (Vector3?)direction);
                            }
                            else if (mode.StartsWith("Missile"))
                            {
                                Vector3 centre = mode == "MissileDirect" ? rear : destructible.First(r => r.gameObject.activeInHierarchy).bounds.center;
                                if (enemy != null) enemy.TakeMissileBlast(centre, 1.8f, 35, direction, pieces, mode == "MissileDirect");
                                else obstacle.TakeMissileBlast(centre, 1.8f, 35, direction, pieces, mode == "MissileDirect");
                            }
                            else
                            {
                                Transform voxel = mode == "HealthOnly" ? null : destructible.First(r => r.gameObject.activeInHierarchy).transform;
                                float damage = mode == "Thump" ? 2 : mode == "HealthOnly" || civilian ? Health() : 1;
                                if (mode == "Hostile")
                                {
                                    if (enemy != null) enemy.TakeHostileProjectileHit(voxel, damage, rear, direction);
                                    else obstacle.TakeHostileProjectileHit(voxel, damage, rear, direction);
                                }
                                else if (enemy != null) enemy.TakeProjectileHit(voxel, damage, rear, direction);
                                else obstacle.TakeProjectileHit(voxel, damage, rear, direction);
                            }
                        }
                        Check(hits < 2000, label + ": damage did not kill target");
                    }
                    int expected = mode == "AlreadyStripped" ? 11 : target;
                    if (civilian) expected = original - 1 - tuning.explosionVoxelCount;
                    if (bossSource != null) expected = original - Mathf.Min(8, Mathf.FloorToInt(original * tuning.maximumExplosionVoxelRemovalPercent));
                    // The boss's voxel HP absorbs its one lethal bullet without losing a piece.
                    if (civilian && mode == "CivilianRam") Check(Count() >= original - traffic.obstacleDamageVoxelsMax && Count() <= original - traffic.obstacleDamageVoxelsMin, label + ": civilian ram changed");
                    // Actual damage may already peel a smaller model below the wreck cap (for
                    // example a boosted ram). Cleanup must not restore those missing pieces.
                    // HealthOnly still proves the exact cap from an otherwise intact model;
                    // AlreadyStripped proves preservation of an explicitly smaller remainder.
                    else if (!civilian && bossSource == null && mode != "HealthOnly" && mode != "AlreadyStripped")
                        Check(Count() <= expected, label + ": expected at most " + expected + " destructible pieces, got " + Count());
                    else Check(Count() == expected, label + ": expected " + expected + " destructible pieces, got " + Count());
                    Check(protectedPieces.All(r => r.gameObject.activeInHierarchy), label + ": protected structure removed");
                    if (!civilian && bossSource == null && mode != "AlreadyStripped")
                    {
                        bool Wheel(MeshRenderer r) => r.GetComponentsInParent<Transform>().Any(t => t.name == VoxelVehicleDriveline.WheelName);
                        // Compact three-wheel models can have fewer wheel pieces than the
                        // 9.5% wreck remainder. Body-first means no wheel is removed while
                        // bodywork remains; it does not require inflating wheel detail to fill the cap.
                        bool bodyRemains = destructible.Any(r => r.gameObject.activeInHierarchy && !Wheel(r));
                        Check(!bodyRemains || destructible.Where(Wheel).All(r => r.gameObject.activeInHierarchy),
                            label + ": wreck removed wheel pieces while bodywork remained");
                    }
                    if (!civilian && mode != "AlreadyStripped")
                    {
                        int expectedScore = mode == "Hostile" || mode == "Completion" ? 0 : tuning.destructionScore + expectedRamPoints;
                        Check(mission.Points == expectedScore, label + ": extra/missing score, got " + mission.Points + ", expected " + expectedScore);
                    }
                    if (mode == "HealthOnly")
                    {
                        Check((int)typeof(VoxelMissionProgress).GetField("enemyVoxelsTowardsReward", Private).GetValue(mission) == 0, label + ": cleanup awarded voxel rewards");
                        Check(scene.GetRootGameObjects().SelectMany(go => go.GetComponentsInChildren<VoxelDebris>()).Count() == 8, label + ": debris budget ignored");
                    }
                    CheckRamWreckMotion((object)enemy ?? obstacle, player, direction,
                        bossSource == null && !civilian && (mode.EndsWith("Ram") || mode == "Mixed"), label);
                    if (mode == "Basic" || mode == "HealthOnly" || bossSource != null)
                    {
                        Vector3 weaponVelocity = (Vector3)((object)enemy ?? obstacle).GetType().GetField("velocity", Private)
                            .GetValue((object)enemy ?? obstacle);
                        float normalLift = enemy != null ? tuning.explosionUpwardForce : traffic.launchUpwardForce;
                        Check(Mathf.Abs(weaponVelocity.y - normalLift) < .001f,
                            label + ": normal destruction lost its authored upward force");
                    }
                    int score = mission.Points, count = Count(), callbackCount = callbacks;
                    if (enemy != null)
                    {
                        enemy.TakeProjectileHit(null, 10000, rear, direction);
                        enemy.TakeMissileBlast(rear, 100, 10000, direction, pieces, true);
                        enemy.DetonateForMissionCompletion();
                    }
                    else
                    {
                        obstacle.TakeProjectileHit(null, 10000, rear, direction);
                        obstacle.TakeMissileBlast(rear, 100, 10000, direction, pieces, true);
                    }
                    Check(mission.Points == score && Count() == count && callbacks == callbackCount, label + ": repeated death changed rewards/wreck/callbacks");
                    if (obstacle != null) Check(callbacks == 1, label + ": death callback count incorrect");
                    report.Add(label + ": " + count + "/" + original + " destructible pieces remain (" + (100f * count / original).ToString("F2") + "%), protected=" + protectedPieces.Length);

                    int Count() => destructible.Count(r => r.gameObject.activeInHierarchy && r.enabled);
                    float Health() => enemy != null ? enemy.CurrentHealth : obstacle.CurrentHealth;

                    void CheckFinishingEnemy()
                    {
                        missionTuning.completionSlowMotionDuration = 0;
                        missionTuning.enemyVoxelDamagePoints = 1;
                        missionTuning.fuelDrumDestroyedPoints = 1;
                        tuning.destructionScore = mode == "FinishDestruction" ? 5 : 0;
                        tuning.playerRamDamage = 5;
                        tuning.vehicleHealth = 1000;
                        Component completing = (Component)enemy ?? obstacle;
                        Property(completing, "CurrentHealth", 1000f);

                        // Enemy 1 is player-damaged in the same lane before enemy 2 supplies the finishing hit.
                        var earlierTuning = Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/BlackInterceptorTuning"));
                        assets.Add(earlierTuning); earlierTuning.vehicleHealth = 1000;
                        var earlierRoot = new GameObject("Earlier damaged enemy"); earlierRoot.transform.SetParent(root.transform, false);
                        var earlier = earlierRoot.AddComponent<VoxelEnemyCar>(); earlier.enabled = false;
                        earlier.Configure(player, traffic, earlierTuning, null, 25, 0);
                        Transform earlierVoxel = earlier.GetComponentsInChildren<MeshRenderer>().First(r =>
                            r.GetComponentInParent<VoxelIndestructiblePart>() == null && r.GetComponentInParent<VoxelEnemyHealthBar>() == null).transform;
                        earlier.TakeProjectileHit(earlierVoxel, 1f, earlierVoxel.position, Vector3.forward);
                        Check(!mission.IsComplete && mission.CompletionEnemy == null, label + ": an earlier hit claimed completion");

                        var hit = destructible.First().transform;
                        if (mode == "FinishOtherSource")
                        {
                            if (enemy != null) enemy.TakeProjectileHit(hit, 1f, hit.position, Vector3.forward);
                            else obstacle.TakeProjectileHit(hit, 1f, hit.position, Vector3.forward);
                        }
                        missionTuning.requiredPoints = mission.Points + 1;
                        if (mode == "FinishDestruction") missionTuning.enemyVoxelDamagePoints = 0;
                        if (mode == "FinishWeaponKill" || mode == "FinishDestruction" || mode == "FinishRearRam" ||
                            mode == "FinishSideRam" || mode == "FinishMissileKill") Property(completing, "CurrentHealth", .5f);
                        if (mode == "FinishOtherSource") VoxelMissionProgress.ReportFuelDrumDestroyed();
                        else if (mode.Contains("Ram"))
                            Call(completing, enemy != null ? "RamByPlayer" : "HitCar",
                                (Vector3?)(mode == "FinishSideRam" ? Vector3.right : Vector3.forward));
                        else if (mode.Contains("Missile"))
                        {
                            if (enemy != null) enemy.TakeMissileBlast(hit.position, .4f, 1f, Vector3.forward, pieces, true);
                            else obstacle.TakeMissileBlast(hit.position, .4f, 1f, Vector3.forward, pieces, true);
                        }
                        else
                        {
                            if (enemy != null) enemy.TakeProjectileHit(hit, 1f, hit.position, Vector3.forward);
                            else obstacle.TakeProjectileHit(hit, 1f, hit.position, Vector3.forward);
                        }
                        bool preserve = mode != "FinishOtherSource";
                        Check(mission.IsComplete && mission.CompletionEnemy == (preserve ? completing : null),
                            label + ": wrong threshold-crossing enemy");
                        int completedPoints = mission.Points, completedCash = VoxelCurrencyState.Balance;
                        VoxelMissionProgress.ReportEnemyVoxelDamage(1, earlier);
                        VoxelMissionProgress.ReportEnemyRamDamage(100f, earlier);
                        VoxelMissionProgress.ReportEnemyVehicleDestroyed(earlier.transform.position, earlierTuning, earlier);
                        Check(mission.CompletionEnemy == (preserve ? completing : null), label + ": a later event replaced the finishing enemy");

                        var finish = root.AddComponent<VoxelRunFinish>(); finish.enabled = false; finish.Configure(player, mission);
                        Call(finish, "Update");
                        Check(finish.HasFinished, label + ": real mission finish did not run");
                        Check(!earlier.gameObject.activeSelf, label + ": earlier damaged enemy escaped normal lane cleanup");
                        Check(vehicle.activeSelf == preserve, label + ": completing shell was cleared or unrelated shell was preserved");
                        Check(!(bool)completing.GetType().GetProperty("IsDrivingTraffic").GetValue(completing),
                            label + ": the surviving final-hit enemy did not become a shell");
                        if (preserve)
                        {
                            Check(protectedPieces.All(r => r.gameObject.activeInHierarchy), label + ": completing frame lost its protected structure");
                            float deadline = (float)completing.GetType().GetField("destroyTime", Private).GetValue(completing);
                            float lifetime = obstacle != null && mode.Contains("Ram") ? traffic.destroyedLifetime : tuning.destroyedLifetime;
                            Check(Mathf.Abs(deadline - (Time.time + lifetime)) < .001f,
                                label + ": completing shell lost its authored lifetime");
                            Call(finish, "ClearPlayerTravelLanes");
                            Call(completing, "Update");
                            Check(vehicle.activeSelf && (float)completing.GetType().GetField("destroyTime", Private).GetValue(completing) == deadline,
                                label + ": repeated finish cleanup removed the final shell or reset its lifetime");
                        }
                        Check(mission.Points == completedPoints && VoxelCurrencyState.Balance == completedCash,
                            label + ": finish cleanup awarded extra points or currency");
                        mission.Configure(missionTuning);
                        Check(mission.CompletionEnemy == null, label + ": a new mission retained the previous finishing enemy");
                        report.Add(label + ": correct final-hit attribution, earlier-enemy cleanup, protected shell/lifetime, repeated cleanup, no duplicate rewards, reset.");
                    }
                }
                finally
                {
                    foreach (var go in scene.GetRootGameObjects()) if (!existingRoots.Contains(go)) Object.DestroyImmediate(go);
                    foreach (var asset in assets) Object.DestroyImmediate(asset);
                    globalFields[0].SetValue(null, null);
                }
            }
        }

        private static void CheckRamWreckMotion(object owner, VoxelCarController player, Vector3 direction, bool expected, string label)
        {
            object motion = owner.GetType().GetField("ramWreckMotion", Private).GetValue(owner);
            var type = motion.GetType();
            Check((bool)type.GetProperty("Active").GetValue(motion) == expected, label + ": wrong directional ram-kill activation");
            if (!expected) return;
            Vector3 actualVelocity = (Vector3)owner.GetType().GetField("velocity", Private).GetValue(owner);
            Vector3 actualAxis = (Vector3)type.GetProperty("SpinAxis").GetValue(motion);
            bool rear = direction == Vector3.forward;
            Check(Mathf.Abs(actualVelocity.y - 15f) < .001f && actualVelocity.z > 0,
                label + ": lethal ram did not override normal lift with 15m/s up/forward flight");
            Check(rear ? Mathf.Abs(actualVelocity.x) < .001f && Vector3.Dot(actualAxis, Vector3.right) > .999f :
                Mathf.Abs(Mathf.Abs(actualVelocity.x) * 1.5f - actualVelocity.z) < .001f && actualVelocity.x * direction.x > 0 &&
                Vector3.Dot(actualAxis, -Vector3.forward * Mathf.Sign(direction.x)) > .999f,
                label + ": wrong rear pitch or diagonal outward barrel roll");
            var probe = new GameObject("Temporary directional wreck probe");
            Quaternion oldPlayerRotation = player.transform.rotation;
            try
            {
                foreach (float yaw in new[] { 0f, 63f, 180f })
                foreach (float dt in new[] { 1f / 30f, 1f / 60f, 1f / 120f, .25f })
                {
                    Quaternion heading = Quaternion.Euler(0, yaw, 0); player.transform.rotation = heading;
                    var arguments = new object[] { player, heading * direction, 20f, heading * new Vector3(0, 20, 25) };
                    type.GetMethod("Begin").Invoke(motion, arguments);
                    Vector3 velocity = (Vector3)arguments[3], launch = velocity;
                    float expectedForwardSpeed = (Mathf.Max(0f, player.CurrentSpeed, 20f) + 15f * .5f) * (rear ? 1f : 1.5f);
                    Check(Mathf.Abs(velocity.y - 15f) < .001f &&
                        Mathf.Abs(Vector3.Dot(velocity, heading * Vector3.forward) - expectedForwardSpeed) < .001f,
                        label + ": normal destruction forces overrode the ram's 15m/s lift or 15m/s kick");
                    Vector3 axis = (Vector3)type.GetProperty("SpinAxis").GetValue(motion);
                    Check(Mathf.Abs(Vector3.Dot(axis, heading * (rear ? Vector3.right : Vector3.forward))) > .999f,
                        label + ": spin axis did not follow impact heading");
                    probe.transform.SetPositionAndRotation(Vector3.zero, heading);
                    const float duration = .75f;
                    for (float elapsed = 0; elapsed < duration - .00001f;)
                    {
                        float step = Mathf.Min(dt, duration - elapsed);
                        var advance = new object[] { probe.transform, velocity, step };
                        type.GetMethod("Advance").Invoke(motion, advance); velocity = (Vector3)advance[1]; elapsed += step;
                    }
                    Vector3 expectedPosition = launch * duration + Physics.gravity * (.5f * duration * duration);
                    Check(Vector3.Distance(probe.transform.position, expectedPosition) < .002f &&
                        Quaternion.Angle(probe.transform.rotation, Quaternion.AngleAxis(900f * duration, axis) * heading) < .05f,
                        label + ": flight/flip changed with frame rate or heading");
                    var noStep = new object[] { probe.transform, velocity, 0f };
                    Vector3 before = probe.transform.position; Quaternion rotationBefore = probe.transform.rotation;
                    type.GetMethod("Advance").Invoke(motion, noStep);
                    Check(probe.transform.position == before && Quaternion.Angle(probe.transform.rotation, rotationBefore) < .01f,
                        label + ": wreck moved while game clock stopped");
                }
                // A frontal ram keeps the existing destruction motion.
                player.transform.rotation = Quaternion.identity;
                type.GetMethod("Begin").Invoke(motion, new object[] { player, Vector3.back, 20f, actualVelocity });
                Check(!(bool)type.GetProperty("Active").GetValue(motion), label + ": frontal hit gained rear/side flight");
            }
            finally { player.transform.rotation = oldPlayerRotation; Object.DestroyImmediate(probe); }
        }
    }
}
