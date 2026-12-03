using System;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelTukTukRoofMissileBuilder
    {
        public const string TuningPath = "Assets/Resources/EnemyVehicles/TropicalTukTukRoofMissile.asset";
        public const string RigName = "Retracting Roof Missile Launcher";
        private static readonly Vector3 PlatformSize = new Vector3(.26f, .065f, .84f);

        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Build or Update Roof Missile Launcher")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Build in Edit Mode.");
            var root = PrefabUtility.LoadPrefabContents(VoxelTropicalTukTukBuilder.PrefabPath);
            try { Install(root); PrefabUtility.SaveAsPrefabAsset(root, VoxelTropicalTukTukBuilder.PrefabPath); }
            finally { PrefabUtility.UnloadPrefabContents(root); }
            var vehicle = AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(VoxelTropicalTukTukBuilder.TuningPath);
            EnsureSettings(vehicle);
            EditorUtility.SetDirty(vehicle); AssetDatabase.SaveAssetIfDirty(vehicle);
            VoxelTropicalTukTukBuilder.BuildPreviewCard();
            Debug.Log("Tuk Tuk roof hatch and rearward missile launcher saved; source weapon, paint, movement and arrival tuning preserved.");
        }
        public static void EnsureSettings(VoxelEnemyVehicleTuning vehicle)
        {
            if (vehicle.roofMissileAttack != null) return;
            var attack = AssetDatabase.LoadAssetAtPath<VoxelRoofMissileTuning>(TuningPath);
            if (attack == null)
            {
                attack = ScriptableObject.CreateInstance<VoxelRoofMissileTuning>();
                var player = Resources.Load<VoxelGunTuning>("Weapons/MissileWeaponTuning");
                attack.missilePrefab = player.missilePrefab;
                attack.projectileSpeed = player.projectileSpeed; attack.maximumRange = player.maximumRange;
                attack.descentDistance = player.missileDescentDistance; attack.cruiseHeight = player.missileCruiseHeight;
                attack.areaOfEffectRadius = player.areaOfEffectRadius;
                AssetDatabase.CreateAsset(attack, TuningPath);
            }
            vehicle.roofMissileAttack = attack;
            EditorUtility.SetDirty(vehicle); AssetDatabase.SaveAssetIfDirty(vehicle);
        }
        public static bool Install(GameObject root)
        {
            if (root.GetComponentInChildren<VoxelTukTukRoofLauncher>(true) is { } existing)
            {
                // Upgrade the first hinge prototype without rebuilding roof colours or rig references.
                existing.Stow();
                foreach(var door in new[]{existing.leftDoor,existing.rightDoor})
                {
                    if(door==null||Mathf.Abs(door.localPosition.y-2.46f)>.001f)continue;
                    var children=door.Cast<Transform>().ToArray();var positions=children.Select(t=>t.position).ToArray();
                    var p=door.localPosition;p.y=2.52f;door.localPosition=p;
                    for(int i=0;i<children.Length;i++)children[i].position=positions[i];
                }
                EnsureLiftSupport(existing);
                EnsureLaunchOrigin(existing);
                return false;
            }
            var cabin = root.transform.Find("Destructible Enclosed Cabin");
            if (cabin == null) throw new InvalidOperationException("Missing tuk tuk cabin.");
            var rig = Group(cabin, RigName).gameObject.AddComponent<VoxelTukTukRoofLauncher>();
            const float halfOpening = 1.8f / 7 * 1.5f;
            rig.leftDoor = Group(rig.transform, "Left lengthwise roof hatch", new Vector3(-halfOpening, 2.52f, -.59f));
            rig.rightDoor = Group(rig.transform, "Right lengthwise roof hatch", new Vector3(halfOpening, 2.52f, -.59f));
            // Reuse the exact existing camouflaged roof voxels, replacing rather than covering the skin.
            foreach (var panel in cabin.GetComponentsInChildren<MeshRenderer>().Where(r => r.name == "Roof").ToArray())
            {
                Vector3 position = root.transform.InverseTransformPoint(panel.transform.position);
                if (Mathf.Abs(position.x) >= halfOpening - .001f || Mathf.Abs(position.z + .59f) >= 2.42f / 9 * 3.51f) continue;
                if (Mathf.Abs(position.x) < .001f)
                {
                    var rightHalf = Object.Instantiate(panel.gameObject, panel.transform.parent).transform;
                    rightHalf.name = panel.name;
                    var size = panel.transform.localScale; size.x *= .5f;
                    panel.transform.localScale = rightHalf.localScale = size;
                    panel.transform.localPosition -= Vector3.right * (size.x * .5f);
                    rightHalf.localPosition += Vector3.right * (size.x * .5f);
                    rightHalf.SetParent(rig.rightDoor, true);
                }
                panel.transform.SetParent(position.x <= 0 ? rig.leftDoor : rig.rightDoor, true);
            }
            Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/CarMaterials/" + name + ".mat");
            var metal = Mat("MissileLauncherSteel"); var dark = Mat("MissileLauncherDark"); var silver = Mat("MissileBody");
            var fixedFrame = Group(rig.transform, "Protected hatch lift frame"); fixedFrame.gameObject.AddComponent<VoxelIndestructiblePart>();
            foreach (int side in new[] { -1, 1 })
            {
                foreach (float z in new[] { -1.22f, .04f })
                {
                    Box(fixedFrame, "Roof hinge", new Vector3(side * halfOpening, 2.405f, z), new Vector3(.065f, .04f, .12f), metal);
                    Box(fixedFrame, "Floor mounted lift support", new Vector3(side * .29f, 1.29f, z), new Vector3(.07f, 1.10f, .07f), metal);
                }
                Box(fixedFrame, "Hatch side sill", new Vector3(side * (halfOpening + .025f), 2.365f, -.59f), new Vector3(.05f, .07f, 1.90f), dark);
                Box(fixedFrame, "Lift guide sleeve", new Vector3(side * .20f, 2.09f, -.59f), new Vector3(.09f, .61f, .18f), metal);
            }
            Box(fixedFrame, "Lift chassis cross member", new Vector3(0, .74f, -.59f), new Vector3(.65f, .08f, 1.35f), metal);
            rig.liftRod = Box(fixedFrame, "Telescoping lift ram", new Vector3(0, 1.85f, -.59f), new Vector3(.13f, .18f, .16f), silver);
            rig.lift = Group(rig.transform, "Elevating launcher platform", rig.stowedPosition);
            var platform = Box(rig.lift, "Lift platform", Vector3.zero, PlatformSize, dark);
            platform.gameObject.AddComponent<VoxelIndestructiblePart>();
            var launcher = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/Weapons/MissileLauncher.prefab"), rig.lift, false);
            launcher.name = "Rear facing missile tube"; launcher.transform.localRotation = Quaternion.Euler(0, 180, 0);
            var playerMount = launcher.GetComponent<VoxelGunMount>();
            rig.muzzle = playerMount.muzzle; rig.launchBurst = playerMount.missileLaunchBurst;
            EnsureLaunchOrigin(rig);
            Object.DestroyImmediate(playerMount);
            var protection = launcher.GetComponent<VoxelIndestructiblePart>(); if (protection != null) Object.DestroyImmediate(protection);
            var brackets = launcher.transform.Find(VoxelMissileUpgradeState.RoofBracketName);
            if (brackets != null) Object.DestroyImmediate(brackets.gameObject);
            // A level saddle connects this central lift to the existing tube, instead of roof-edge brackets.
            foreach (float z in new[] { -.34f, .34f })
            {
                var saddle = Box(rig.lift, "Tube saddle", new Vector3(0, .045f, z), new Vector3(.22f, .09f, .12f), metal);
                saddle.gameObject.AddComponent<VoxelIndestructiblePart>();
            }
            rig.launcherPieces = launcher.GetComponentsInChildren<MeshRenderer>(true);
            EnsureLiftSupport(rig); rig.Stow(); return true;
        }
        private static void EnsureLiftSupport(VoxelTukTukRoofLauncher rig)
        {
            rig.lift.Find("Lift platform").localScale = PlatformSize;
            var frame=rig.transform.Find("Protected hatch lift frame");
            var metal=AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/CarMaterials/MissileLauncherSteel.mat");
            foreach(var t in frame.Cast<Transform>())
            {
                if(t.name=="Floor mounted lift support")
                {var p=t.localPosition;p.y=1.25f;t.localPosition=p;}
                if(t.name=="Lift guide sleeve")
                {var p=t.localPosition;p.x=Mathf.Sign(p.x)*.33f;t.localPosition=p;t.localScale=new Vector3(.07f,.61f,.18f);}
                if(t.name=="Lift chassis cross member")
                {t.localPosition=new Vector3(0,.65f,-.59f);t.localScale=new Vector3(.65f,.10f,1.35f);}
            }
            if(frame.Find("Hydraulic lift cylinder")!=null)return;
            Box(frame,"Hydraulic lift cylinder",new Vector3(0,1.24f,-.59f),new Vector3(.25f,1.08f,.28f),metal);
            foreach(int side in new[]{-1,1})
                Box(frame,"Lift upper longitudinal rail",new Vector3(side*.29f,1.82f,-.59f),new Vector3(.07f,.06f,1.35f),metal);
            Box(frame,"Lift guide crosshead",new Vector3(0,1.82f,-.59f),new Vector3(.73f,.06f,.20f),metal);
        }
        private static void EnsureLaunchOrigin(VoxelTukTukRoofLauncher rig)
        {
            // Player launchers place a fully clear rocket at z=1. The enemy visibly
            // launches out of the front collar instead, including at close range.
            if(rig.muzzle!=null)rig.muzzle.localPosition=new Vector3(0,.17f,.59f);
        }
        private static Transform Group(Transform parent, string name, Vector3 position = default)
        { var t = new GameObject(name).transform; t.SetParent(parent, false); t.localPosition = position; return t; }
        private static Transform Box(Transform parent, string name, Vector3 position, Vector3 size, Material material)
        {
            var t = Group(parent, name, position); t.localScale = size;
            t.gameObject.AddComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial = material; return t;
        }
    }
}
