using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Verifies the x10 migration against the pre-change monetary audit.</summary>
    public static class VoxelEconomyScaleValidation
    {
        [Serializable] private sealed class Audit { public Record[] records; }
        [Serializable] private sealed class Record
        {
            public string path, field;
            public int occurrence;
            public float value;
        }
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private static void Check(bool condition, string message)
        { if (!condition) throw new InvalidOperationException(message); }

        [MenuItem("Tools/Voxel Racer/Validate x10 Economy Migration")]
        public static void Run()
        {
            Check(!Application.isPlaying, "Run economy migration checks in Edit Mode.");
            var audit = JsonUtility.FromJson<Audit>(File.ReadAllText("Assets/Scripts/Editor/EconomyBeforeX10.json"));
            Check(audit?.records?.Length > 0, "Missing pre-migration audit.");
            using var saved = new VoxelGarageUpgradeDockValidation.SavedState();
            var random = UnityEngine.Random.state;
            float clock = Time.timeScale;
            var oldActive = VoxelMissionProgress.Active;
            var root = new GameObject("Temporary x10 economy validation"); root.SetActive(false);
            var tuning = ScriptableObject.CreateInstance<VoxelMissionTuning>();
            var repair = ScriptableObject.CreateInstance<VoxelRepairTuning>();
            int payoutCases = 0, crateCases = 0, repairCases = 0;
            try
            {
                foreach (var record in audit.records)
                {
                    var matches = Regex.Matches(File.ReadAllText(record.path),
                        @"(?m)^[ \t]*" + record.field + @":[ \t]*(-?\d+(?:\.\d+)?)");
                    Check(matches.Count > record.occurrence, "Missing monetary field: " + record.path + "/" + record.field);
                    float actual = float.Parse(matches[record.occurrence].Groups[1].Value, CultureInfo.InvariantCulture);
                    Check(Mathf.Abs(actual - record.value * 10f) < .001f,
                        "Monetary asset was not scaled exactly once: " + record.path + "/" + record.field);
                }
                Check(tuning.completionCurrencyAward == 1000 && tuning.repairCostPerPixel == 20,
                    "New mission defaults are still in the previous currency units.");
                var source = Resources.Load<VoxelStaticObstacleDefinition>("StaticObstacles/VoxelBox");
                foreach (var group in audit.records.GroupBy(r => r.path))
                foreach (var min in group.Where(r => r.field == "minimumCash"))
                {
                    float oldMax = group.Single(r => r.field == "maximumCash" && r.occurrence == min.occurrence).value;
                    var entry = new VoxelDestructionRewards.Entry
                    {
                        source = source, chance = 1, multiplierWeight = 0, cashWeight = 1, timeWeight = 0,
                        minimumCash = Mathf.RoundToInt(min.value * 10f), maximumCash = Mathf.RoundToInt(oldMax * 10f)
                    };
                    int oldLow = Mathf.Max(1, Mathf.RoundToInt(min.value / 10f));
                    int oldHigh = Mathf.Max(oldLow, Mathf.RoundToInt(oldMax / 10f));
                    for (int i = 0; i <= 1000; i++)
                    {
                        float roll = i / 1000f;
                        int oldStep = Mathf.Min(oldHigh - oldLow, Mathf.FloorToInt(roll * (oldHigh - oldLow + 1)));
                        int expected = (oldLow + oldStep) * 100;
                        var prize = VoxelDestructionRewards.Roll(new[] { entry }, source, 0, .5f, roll);
                        Check(prize.cash == expected, "Crate prize distribution changed: " + min.path);
                        crateCases++;
                    }
                }
                var mission = root.AddComponent<VoxelMissionProgress>(); mission.enabled = false;
                var complete = typeof(VoxelMissionProgress).GetMethod("CompleteMission", Private);
                foreach (var award in audit.records.Where(r => r.field == "completionCurrencyAward"))
                foreach (float multiplier in new[] { 1f, 1.235f, 2.455f, 5f })
                foreach (int seconds in new[] { 0, 7, 30 })
                {
                    tuning.completionCurrencyAward = Mathf.RoundToInt(award.value * 10f);
                    tuning.timeBonusCurrencyMultiplier = multiplier; tuning.maximumTimeMultiplier = 5;
                    tuning.timeLimitSeconds = 60;
                    mission.Configure(tuning);
                    mission.AdvanceBonusClock(60 - seconds);
                    mission.AddBonusCash(400);
                    int before = VoxelCurrencyState.Balance;
                    complete.Invoke(mission, null);
                    int expected = Mathf.RoundToInt(award.value * mission.FinalRewardMultiplier) * 10 + 400;
                    Check(mission.BaseCurrencyEarned == award.value * 10 && mission.TotalCurrencyEarned == expected &&
                        mission.BonusCashEarned == 400 && mission.TimeBonusCurrencyEarned == expected - 400 - mission.BaseCurrencyEarned &&
                        VoxelCurrencyState.Balance == before + expected, "Mission base/bonus/total/wallet did not scale together: " + award.path +
                        "; oldBase=" + award.value + "; multiplier=" + mission.FinalRewardMultiplier + "; seconds=" + seconds +
                        "; base=" + mission.BaseCurrencyEarned + "; bonus=" + mission.BonusCashEarned + "; total=" + mission.TotalCurrencyEarned +
                        "; expected=" + expected + "; credited=" + (VoxelCurrencyState.Balance - before));
                    complete.Invoke(mission, null);
                    Check(VoxelCurrencyState.Balance == before + expected, "Completion paid twice.");
                    payoutCases++;
                }
                var model = Object.Instantiate(Resources.Load<VoxelCarDefinition>("Cars/SpyCar2PlayerCar").visualPrefab, root.transform);
                var car = model.AddComponent<VoxelCarController>(); car.enabled = false; car.ResetIntegrityBaseline();
                foreach (var piece in car.GetComponentsInChildren<MeshRenderer>(true)
                    .Where(r => r.GetComponentInParent<VoxelIndestructiblePart>(true) == null).Take(5)) piece.gameObject.SetActive(false);
                var rates = audit.records.Where(r => r.field == "repairCostPerPixel").Select(r => r.value)
                    .Concat(new[] { 0f, .05f, .7f, 1.25f }).Distinct();
                foreach (float oldRate in rates)
                foreach (float percent in new[] { 10f, 25f, 50f, 100f })
                {
                    int voxels = percent == 100 ? car.RepairableIntegrityVoxels : Mathf.CeilToInt(car.TotalIntegrityVoxels * percent / 100f);
                    int expected = Mathf.CeilToInt(oldRate * voxels) * 10;
                    Check(repair.GetRepairCost(car, percent, oldRate * 10f) == expected,
                        "Repair rounding changed the old bill instead of multiplying it by ten.");
                    repairCases++;
                }
                string report = $"PASS: {audit.records.Length} authored monetary fields across {audit.records.Select(r => r.path).Distinct().Count()} asset files are exactly x10, including embedded boss mission rewards/rates. {crateCases} crate-roll comparisons preserve old prize odds/ranges at x10. {payoutCases} mission base/remaining-time/multiplier/bonus/total/wallet cases preserve x10 rounded payouts and pay once. {repairCases} partial/full/free/fractional repair cases preserve x10 rounded bills. New mission defaults use the new units; source assets/run state/RNG restored.";
                File.WriteAllText("Temp/EconomyScale/Validation.txt", report); Debug.Log(report);
            }
            catch (Exception error) { File.WriteAllText("Temp/EconomyScale/Validation.txt", "FAIL: " + error); throw; }
            finally
            {
                typeof(VoxelMissionProgress).GetProperty("Active").SetValue(null, oldActive);
                Time.timeScale = clock; UnityEngine.Random.state = random;
                Object.DestroyImmediate(root); Object.DestroyImmediate(tuning); Object.DestroyImmediate(repair);
            }
        }
    }
}
