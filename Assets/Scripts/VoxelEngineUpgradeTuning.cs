using UnityEngine;
namespace VoxelRacer
{
    [CreateAssetMenu(menuName="Voxel Racer/Engine Upgrade",fileName="V6EngineUpgradeTuning")]
    public sealed class VoxelEngineUpgradeTuning : ScriptableObject
    {
        public string displayName="V6 ENGINE + SPOILER";
        [TextArea(2, 5), Tooltip("Overview shown in the upgrade dashboard and garage. Leave blank to use the default copy.")]
        public string description;
        [Tooltip("Bundled engine, exhausts and rear spoiler; gameplay and fit previews mount this same prefab.")]
        public GameObject enginePrefab;
        public GameObject compatibleCarPrefab;
        [Min(0)] public int purchasePrice=15000;
        [Min(0)] public float topSpeedBonusPercent=15;
        [Min(0)] public float accelerationBonusPercent=25;
        public bool Fits(VoxelCarDefinition car) => car!=null && enginePrefab!=null && compatibleCarPrefab!=null && car.visualPrefab==compatibleCarPrefab;
        public static VoxelEngineUpgradeTuning Load() => Resources.Load<VoxelEngineUpgradeTuning>("Upgrades/V6EngineUpgradeTuning");
    }
}
