using UnityEngine;
using UnityEngine.Serialization;

namespace VoxelRacer
{
    [CreateAssetMenu(menuName = "Voxel Racer/Armor Upgrade", fileName = "DoorArmorTuning")]
    public sealed class VoxelArmorTuning : ScriptableObject
    {
        public string displayName = "DOOR ARMOUR";
        [TextArea(2, 5), Tooltip("Overview shown in the upgrade dashboard and garage. Leave blank to use the default copy.")]
        public string description;
        public GameObject panelPrefab;
        [FormerlySerializedAs("purchasePrice")]
        [Min(0)] public int panelPurchasePrice = 1000;
        [Tooltip("Damage points needed to remove one armour voxel. A normal body voxel costs one point.")]
        [Min(1)] public int voxelHitPoints = 2;
        [Tooltip("Higher levels replace lower-level armour on the same door; panels never stack.")]
        [Min(1)] public int upgradeLevel = 1;
        [Tooltip("The car this panel was fitted to. Other cars cannot purchase it.")]
        public GameObject compatibleCarPrefab;
        [Tooltip("Right panel position relative to the car visual. Left mirrors X and rotates 180 degrees.")]
        public Vector3 rightMountPosition = new Vector3(1.19f, 0.42f, -0.175f);

        public bool Fits(VoxelCarDefinition car) => car != null && compatibleCarPrefab != null &&
            car.visualPrefab == compatibleCarPrefab;

        public static VoxelArmorTuning Load() => Resources.Load<VoxelArmorTuning>("Armor/DoorArmorTuning");
        public static VoxelArmorTuning LoadExtended() => Resources.Load<VoxelArmorTuning>("Armor/ExtendedDoorArmorTuning");
    }
}
