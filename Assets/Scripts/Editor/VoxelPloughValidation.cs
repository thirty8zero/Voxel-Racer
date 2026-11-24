using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelPloughValidation
    {
        private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
        private const BindingFlags Statics = BindingFlags.Static | BindingFlags.NonPublic;
        private static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }

        [MenuItem("Tools/Voxel Racer/Validate Plough Upgrade")]
        public static void Run()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Run in Edit Mode.");
            int cash = VoxelCurrencyState.Balance;
            var owned = VoxelPloughUpgradeState.InstalledTuning;
            var randomState = UnityEngine.Random.state;
            var missing = (HashSet<string>)typeof(VoxelCarRunState).GetField("missingVoxelPaths", Statics).GetValue(null);
            var armor = (Dictionary<string, int>)typeof(VoxelCarRunState).GetField("armorHealth", Statics).GetValue(null);
            var savedMissing = missing.ToArray(); var savedArmor = armor.ToArray();
            var nameField = typeof(VoxelCarRunState).GetField("carDefinitionName", Statics); var savedName = nameField.GetValue(null);
            var oldEvent = Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>();
            var root = new GameObject("Temporary plough validation");
            var incompatible = ScriptableObject.CreateInstance<VoxelCarDefinition>();
            try
            {
                var tuning = VoxelPloughTuning.Load();
                var bullBar = VoxelPloughTuning.LoadBullBar();
                var definition = AssetDatabase.LoadAssetAtPath<VoxelCarDefinition>("Assets/Resources/Cars/SpyCar2PlayerCar.asset");
                Check(tuning != null && tuning.Fits(definition) && !tuning.Fits(incompatible) && !tuning.Fits(null), "Compatibility failed");
                Check(bullBar != null && bullBar.Fits(definition) && !bullBar.Fits(incompatible) &&
                    bullBar.upgradeLevel < tuning.upgradeLevel, "Bull Bar compatibility or tier failed");
                var car = MakeCar(root.transform, definition);
                int integrity = car.TotalIntegrityVoxels;
                car.GetComponentsInChildren<MeshRenderer>().First(r => r.GetComponentInParent<VoxelIndestructiblePart>() == null).gameObject.SetActive(false);
                VoxelPloughUpgradeState.BeginNewRun(); VoxelCurrencyState.Reset();
                if (tuning.purchasePrice > 0) Check(!VoxelPloughUpgradeState.TryPurchase(tuning, definition), "Unaffordable purchase allowed");
                if (bullBar.purchasePrice > 0) Check(!VoxelPloughUpgradeState.TryPurchase(bullBar, definition), "Unaffordable Bull Bar purchase allowed");
                var shop = root.AddComponent<VoxelRepairUpgradeSceneController>();
                typeof(VoxelRepairUpgradeSceneController).GetField("definition", Fields).SetValue(shop, definition);
                typeof(VoxelRepairUpgradeSceneController).GetProperty("DisplayedCar").SetValue(shop, car);
                typeof(VoxelRepairUpgradeSceneController).GetMethod("BuildUi", Fields).Invoke(shop, null);
                int startingCash = bullBar.purchasePrice + tuning.purchasePrice + 123;
                VoxelCurrencyState.Add(startingCash);
                typeof(VoxelRepairUpgradeSceneController).GetMethod("RefreshUi", Fields).Invoke(shop, null);
                var bullButton = root.GetComponentsInChildren<Button>(true).Single(b => b.name == "Bull Bar Purchase Button");
                var ploughButton = root.GetComponentsInChildren<Button>(true).Single(b => b.name == "Plough Purchase Button");
                var shopType = typeof(VoxelRepairUpgradeSceneController);
                var confirm = shopType.GetMethod("ConfirmUpgradePurchase", Fields);
                var placementField = shopType.GetField("upgradePlacement", Fields);
                VoxelGarageUpgradeDockValidation.RevealUpgradeCard(bullButton).onClick.Invoke();
                var placement = (VoxelGarageUpgradePlacement)placementField.GetValue(shop);
                Check(placement != null && Mounted(placement.Car) == bullBar && Mounted(car.gameObject) == null &&
                    !VoxelPloughUpgradeState.IsPurchased && VoxelCurrencyState.Balance == startingCash, "Bull Bar preview changed the real car or cash");
                Check(ploughButton.GetComponent<VoxelGarageUpgradeCard>().State == VoxelGarageUpgradeState.Locked, "Previewing the Bull Bar unlocked the Plough");
                shopType.GetMethod("CancelUpgradePlacement", Fields).Invoke(shop, null);
                Check(placementField.GetValue(shop) == null && VoxelCurrencyState.Balance == startingCash, "Cancel did not clear the Bull Bar preview");
                VoxelGarageUpgradeDockValidation.RevealUpgradeCard(bullButton).onClick.Invoke();
                confirm.Invoke(shop, null);
                Check(VoxelPloughUpgradeState.InstalledTuning == bullBar && Mounted(car.gameObject) == bullBar &&
                    VoxelCurrencyState.Balance == startingCash - bullBar.purchasePrice &&
                    !VoxelPloughUpgradeState.TryPurchase(bullBar, definition), "Bull Bar purchase or duplicate prevention failed");
                Check(Mathf.Approximately(VoxelPloughUpgradeState.ImpactDamage(100f, car.transform, Vector3.forward), 100f + bullBar.impactDamageBonusPercent) &&
                    Mathf.Approximately(VoxelPloughUpgradeState.PlayerDamage(100f, car.transform, Vector3.forward), 100f - bullBar.playerDamageReductionPercent),
                    "Bull Bar did not apply its own front ram tuning");
                var bullRebuild = MakeCar(root.transform, definition);
                VoxelPloughUpgradeState.ApplyTo(bullRebuild.transform, definition);
                VoxelCarRunState.Apply(bullRebuild, definition);
                Check(Mounted(bullRebuild.gameObject) == bullBar && bullRebuild.MissingIntegrityVoxels == 1,
                    "Bull Bar or body damage lost on rebuild");
                VerifyEnemyCollisions(root.transform, definition, bullBar);

                var laterSibling = new GameObject("Subsequent car part").transform;
                laterSibling.SetParent(car.transform, false);
                int laterSiblingIndex = laterSibling.GetSiblingIndex();
                var button = VoxelGarageUpgradeDockValidation.RevealUpgradeCard(ploughButton);
                Check(button.interactable, "Plough shop disabled"); button.onClick.Invoke();
                placement = (VoxelGarageUpgradePlacement)placementField.GetValue(shop);
                Check(Mounted(placement.Car) == tuning && Mounted(car.gameObject) == bullBar, "Plough preview failed to replace the Bull Bar");
                confirm.Invoke(shop, null);
                Check(VoxelPloughUpgradeState.InstalledTuning == tuning && Mounted(car.gameObject) == tuning &&
                    VoxelCurrencyState.Balance == 1230 && button.GetComponent<VoxelGarageUpgradeCard>().State == VoxelGarageUpgradeState.Equipped &&
                    laterSibling.GetSiblingIndex() == laterSiblingIndex, "Plough replacement purchase or sibling paths failed");
                Check(!VoxelPloughUpgradeState.TryPurchase(bullBar, definition), "Downgrade allowed");
                Check(!VoxelPloughUpgradeState.TryPurchase(tuning, definition), "Duplicate purchase allowed");
                VoxelPloughUpgradeState.ApplyTo(car.transform, definition);
                Check(car.transform.Cast<Transform>().Count(t => t.name == VoxelPloughUpgradeState.InstanceName) == 1, "Duplicate mount");
                Check(car.TotalIntegrityVoxels == integrity && car.MissingIntegrityVoxels == 1, "Installing plough changed integrity");
                var next = MakeCar(root.transform, definition);
                VoxelPloughUpgradeState.ApplyTo(next.transform, definition); VoxelCarRunState.Apply(next, definition);
                Check(next.MissingIntegrityVoxels == 1, "Scene transition lost body damage");
                VerifyDamage(car, tuning);
                VerifyEnemyCollisions(root.transform, definition, tuning);
                var entries = VoxelUpgradeFitCatalog.Discover();
                var entry = entries.Single(e => e.Asset == tuning);
                var preview = Object.Instantiate(definition.visualPrefab, root.transform);
                var baseRenderers = preview.GetComponentsInChildren<Renderer>(true);
                entry.Build(preview.transform);
                Check(preview.transform.Find(VoxelPloughUpgradeState.InstanceName) != null, "Preview mount missing");
                Check(preview.transform.Find(VoxelPloughUpgradeState.InstanceName).GetComponentsInChildren<Collider>().Length == 0, "Plough should use existing swept collision system");
                Directory.CreateDirectory("Temp/Plough");
                Render(preview, "FrontLeft", false); Render(preview, "FrontRight", true);
                foreach (var other in entries.Where(e => e.Asset != tuning && e.Fits(definition))) other.Build(preview.transform);
                Check(Mounted(preview) == tuning, "Lower-tier preview replaced the Plough");
                Render(preview, "Combined", false);
                foreach (var r in baseRenderers) if (r.GetComponentInParent<VoxelIndestructiblePart>() == null) r.enabled = false;
                Render(preview, "BodyHidden", true);
                foreach (var r in baseRenderers) r.enabled = false;
                Render(preview, "UpgradesOnly", false);
                RenderBullBar(root.transform, definition, bullBar, tuning, entries);
                Check(VoxelCurrencyState.Balance == 1230 && VoxelPloughUpgradeState.IsPurchased, "Preview changed purchases");
                VoxelPloughUpgradeState.BeginNewRun();
                Check(!VoxelPloughUpgradeState.IsPurchased && Mathf.Approximately(VoxelPloughUpgradeState.ImpactDamage(20, car.transform, Vector3.forward), 20), "New run did not reset combat bonus");
                File.WriteAllText("Temp/Plough/Validation.txt", "PASS: Bull Bar and Plough shop preview, cancellation, exclusive basket, affordability, purchase, replacement and downgrade prevention; compatibility; damage and selected tier persistence; actual enemy/boss collision damage and protection; side/rear exclusions; fractional protection; preview and dashboard discovery; combined fit, both sides, body-hidden and upgrades-only renders; new-run reset.");
                Debug.Log(File.ReadAllText("Temp/Plough/Validation.txt"));
            }
            finally
            {
                Object.DestroyImmediate(root); Object.DestroyImmediate(incompatible);
                typeof(VoxelPloughUpgradeState).GetField("<InstalledTuning>k__BackingField", Statics).SetValue(null, owned);
                VoxelCurrencyState.Reset(); VoxelCurrencyState.Add(cash);
                missing.Clear(); foreach (var p in savedMissing) missing.Add(p);
                armor.Clear(); foreach (var p in savedArmor) armor.Add(p.Key, p.Value); nameField.SetValue(null, savedName);
                UnityEngine.Random.state = randomState;
                if (oldEvent == null) { var e = Object.FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>(); if (e != null) Object.DestroyImmediate(e.gameObject); }
            }
        }

        private static VoxelPloughTuning Mounted(GameObject car) =>
            car.transform.Find(VoxelPloughUpgradeState.InstanceName)?.GetComponent<VoxelPloughMount>()?.Tuning;

        private static void RenderBullBar(Transform root, VoxelCarDefinition definition, VoxelPloughTuning bullBar,
            VoxelPloughTuning plough, IReadOnlyList<VoxelUpgradeFitEntry> entries)
        {
            var entry = entries.Single(e => e.Asset == bullBar);
            Check(entry.Fits(definition) && VoxelUpgradeDashboardCatalog.Discover().Count(e => e.Asset == bullBar) == 1,
                "Bull Bar is missing from Fit Preview or the Dashboard");
            var car = Object.Instantiate(definition.visualPrefab, root);
            var originals = car.GetComponentsInChildren<Renderer>(true);
            entry.Build(car.transform);
            var mount = car.transform.Find(VoxelPloughUpgradeState.InstanceName);
            Check(Mounted(car) == bullBar && mount.GetComponent<VoxelIndestructiblePart>() != null &&
                mount.GetComponentsInChildren<Collider>().Length == 0 && mount.GetComponentsInChildren<MeshRenderer>().Length == 1,
                "Bull Bar must mount as one protected, collider-free renderer");
            var bounds = mount.GetComponent<MeshRenderer>().bounds;
            Check(bounds.min.y > .25f && bounds.max.y < .85f && bounds.size.x < 2.2f,
                $"Bull Bar exceeds the intended clearance envelope: {bounds}");
            Render(car, "BullBarLeft", false);
            Render(car, "BullBarRight", true);
            Render(car, "BullBarDetail", true, close: true);
            foreach (var other in entries.Where(e => e.Asset != plough && e.Asset != bullBar && e.Fits(definition)))
                other.Build(car.transform);
            Render(car, "BullBarCombined", false);
            foreach (var renderer in originals)
                if (renderer.GetComponentInParent<VoxelIndestructiblePart>() == null) renderer.enabled = false;
            Render(car, "BullBarBodyHidden", true);
            foreach (var renderer in originals) renderer.enabled = false;
            Render(car, "BullBarUpgradesOnly", true, close: true);
            entries.Single(e => e.Asset == plough).Build(car.transform);
            Check(Mounted(car) == plough, "Higher-tier preview did not replace the Bull Bar");
        }

        private static VoxelCarController MakeCar(Transform root, VoxelCarDefinition definition)
        {
            var holder = new GameObject("Test car"); holder.transform.SetParent(root, false);
            Object.Instantiate(definition.visualPrefab, holder.transform);
            var car = holder.AddComponent<VoxelCarController>(); car.enabled = false;
            car.SetTuning(definition.tuning); car.debrisVoxelsPerDamagedVoxel = 0;
            car.ResetIntegrityBaseline(); return car;
        }
        private static void VerifyDamage(VoxelCarController car, VoxelPloughTuning tuning)
        {
            foreach (float damage in new[] { .5f, 20f, 100f })
            {
                Check(Mathf.Approximately(VoxelPloughUpgradeState.ImpactDamage(damage, car.transform, Vector3.forward), damage * (1 + tuning.impactDamageBonusPercent / 100)), "Front damage scaling failed");
                foreach (var direction in new[] { Vector3.back, Vector3.left, Vector3.right })
                {
                    Check(Mathf.Approximately(VoxelPloughUpgradeState.ImpactDamage(damage, car.transform, direction), damage), "Non-front damage boosted");
                    Check(Mathf.Approximately(VoxelPloughUpgradeState.PlayerDamage(damage, car.transform, direction), damage), "Non-front damage reduced");
                }
            }
            int before = car.RemainingIntegrityVoxels;
            car.damageVoxelsPerHit = 1;
            for (int i = 0; i < 20; i++)
            {
                typeof(VoxelCarController).GetField("nextDamageTime", Fields).SetValue(car, -1f);
                car.ApplyCollisionDamage(new Vector3(0, .5f, 2), Vector3.forward, "Plough validation");
            }
            int expected = Mathf.FloorToInt(20 * (1f - tuning.playerDamageReductionPercent / 100f) + .0001f);
            Check(before - car.RemainingIntegrityVoxels == expected, "Fractional voxel protection incorrect");
            Check(car.damageVoxelsPerHit == 1, "Damage setting leaked");
        }

        private static void VerifyEnemyCollisions(Transform root, VoxelCarDefinition definition, VoxelPloughTuning plough)
        {
            var traffic = ScriptableObject.CreateInstance<VoxelObstacleCarTuning>();
            traffic.obstacleDamageVoxelsMin = traffic.obstacleDamageVoxelsMax = 0;
            var boss = Object.Instantiate(Resources.Load<VoxelBossDefinition>("Bosses/RedVanBoss"));
            // The one-voxel fixture must survive so the handler reports the actual health damage.
            boss.ramDamageVoxelsMin = boss.ramDamageVoxelsMax = 0;
            try
            {
                foreach (bool isBoss in new[] { false, true })
                {
                    var car = MakeCar(root, definition);
                    VoxelPloughUpgradeState.ApplyTo(car.transform, definition);
                    var go = new GameObject("Test collision enemy"); go.transform.SetParent(root, false);
                    go.transform.position = Vector3.forward * 4;
                    var body = GameObject.CreatePrimitive(PrimitiveType.Cube); body.transform.SetParent(go.transform, false);
                    var enemy = go.AddComponent<VoxelEnemyCar>(); enemy.enabled = false;
                    var tuning = ScriptableObject.CreateInstance<VoxelEnemyVehicleTuning>();
                    try
                    {
                        tuning.vehicleHealth = 10000;
                        tuning.playerRamDamage = isBoss ? boss.playerRamDamage : Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/BlackInterceptorTuning").playerRamDamage;
                        tuning.playerDamageVoxelsMin = tuning.playerDamageVoxelsMax = 4;
                        typeof(VoxelEnemyCar).GetField("target", Fields).SetValue(enemy, car);
                        typeof(VoxelEnemyCar).GetField("trafficTuning", Fields).SetValue(enemy, traffic);
                        typeof(VoxelEnemyCar).GetField("bossSettings", Fields).SetValue(enemy, isBoss ? boss : null);
                        typeof(VoxelEnemyCar).GetProperty("Tuning").SetValue(enemy, tuning);
                        typeof(VoxelEnemyCar).GetProperty("CurrentHealth").SetValue(enemy, tuning.vehicleHealth);
                        int before = car.RemainingIntegrityVoxels;
                        typeof(VoxelEnemyCar).GetMethod("RamByPlayer", Fields).Invoke(enemy, new object[] { (Vector3?)Vector3.forward });
                        float expected = tuning.playerRamDamage * (1 + plough.impactDamageBonusPercent / 100);
                        Check(Mathf.Abs((tuning.vehicleHealth - enemy.CurrentHealth) - expected) < .01f, "Enemy/boss ram did not apply plough bonus");
                        Check(before - car.RemainingIntegrityVoxels == Mathf.FloorToInt(4 * (1 - plough.playerDamageReductionPercent / 100)), "Enemy collision did not apply protection");
                    }
                    finally { Object.DestroyImmediate(tuning); }
                }
            }
            finally { Object.DestroyImmediate(traffic); Object.DestroyImmediate(boss); }
        }

        private static void Render(GameObject source, string name, bool right, bool close = false)
        {
            var preview = new PreviewRenderUtility();
            try
            {
                preview.AddSingleGO(Object.Instantiate(source));
                preview.camera.transform.position = close ? new Vector3(right ? 2.5f : -2.5f, 1.7f, 5.8f) :
                    new Vector3(right ? 6 : -6, 3.7f, 8);
                preview.camera.transform.LookAt(new Vector3(0, .5f, close ? 2.4f : .35f));
                preview.camera.fieldOfView = 37;
                preview.camera.nearClipPlane = .1f; preview.camera.farClipPlane = 50;
                preview.camera.clearFlags = CameraClearFlags.SolidColor; preview.camera.backgroundColor = new Color(.17f, .20f, .23f);
                preview.ambientColor = new Color(.5f, .5f, .5f);
                preview.lights[0].intensity = 1.8f; preview.lights[0].transform.rotation = Quaternion.Euler(40, 150, 0);
                preview.lights[1].intensity = 1; preview.lights[1].transform.rotation = Quaternion.Euler(30, 210, 0);
                preview.BeginStaticPreview(new Rect(0, 0, 1280, 800)); preview.Render(true);
                var image = preview.EndStaticPreview(); File.WriteAllBytes("Temp/Plough/" + name + ".png", image.EncodeToPNG()); Object.DestroyImmediate(image);
            }
            finally { preview.Cleanup(); }
        }
    }
}
