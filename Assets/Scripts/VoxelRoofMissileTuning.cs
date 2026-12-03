using UnityEngine;

namespace VoxelRacer
{
    [CreateAssetMenu(menuName = "Voxel Racer/Enemies/Roof Missile Attack", fileName = "TukTukRoofMissile")]
    public sealed class VoxelRoofMissileTuning : ScriptableObject
    {
        [Header("Firing")]
        public bool attackEnabled = true;
        [Tooltip("Active driving time after landing before the first chance check. Landing bounce must also finish.")]
        [Min(0), InspectorName("Initial Delay (s)")] public float initialDelay = 5;
        [Tooltip("Time between chance checks, measured from the start of the previous check. Failed or ineligible checks wait the full interval. An unfinished hatch cycle also blocks a new attack.")]
        [Min(.1f), InspectorName("Fire Interval (s)")] public float fireInterval = 7;
        [Range(0, 1), InspectorName("Fire Chance (0–1)")] public float fireChance = .75f;
        [Min(0), InspectorName("Minimum Player Distance (m)")] public float minimumPlayerDistance = 12;
        [Min(0), InspectorName("Maximum Player Distance (m)")] public float maximumPlayerDistance = 140;

        [Header("Hatch Sequence")]
        [Min(.05f), InspectorName("Door Opening Duration (s)")] public float doorOpeningDuration = .45f;
        [Min(.05f), InspectorName("Launcher Rise Duration (s)")] public float launcherRiseDuration = .55f;
        [Min(0), InspectorName("Ready Warning Duration (s)")] public float readyDuration = .4f;
        [Min(0), InspectorName("After Shot Hold (s)")] public float afterShotDuration = .3f;
        [Min(.05f), InspectorName("Launcher Lower Duration (s)")] public float launcherLowerDuration = .55f;
        [Min(.05f), InspectorName("Door Closing Duration (s)")] public float doorClosingDuration = .45f;

        [Header("Health Bar")]
        [Tooltip("Temporary height above the vehicle while the roof hatch is in use. The normal height remains on the vehicle tuning.")]
        [Min(0), InspectorName("Raised Height (m)")] public float raisedHealthBarHeight = 4.4f;
        [Tooltip("Time to raise the bar before the hatch opens, and to lower it after the hatch has fully closed. Uses scaled gameplay time.")]
        [Min(.01f), InspectorName("Move Duration (s)")] public float healthBarMoveDuration = .2f;

        [Header("Missile Damage")]
        [Tooltip("Player damage uses the existing voxel, armour and wheel-integrity damage path. Rolled once per missile; direct hit and splash never apply twice.")]
        [Min(0)] public int damageVoxelsMin = 25;
        [Min(0)] public int damageVoxelsMax = 35;
        [Tooltip("Splash distance from the explosion to the player's remaining body. Zero requires a direct hit.")]
        [Min(0), InspectorName("Area Of Effect Radius (m)")] public float areaOfEffectRadius = 1.8f;

        [Header("Missile Flight")]
        [Tooltip("The same saved rocket, exhaust and smoke prefab used by the player.")]
        public GameObject missilePrefab;
        [Tooltip("Rearward speed relative to the road, independent of the launch vehicle's forward speed.")]
        [Min(1), InspectorName("Projectile Speed (m/s)")] public float projectileSpeed = 75;
        [Min(.1f), InspectorName("Maximum Range (m)")] public float maximumRange = 150;
        [Min(.1f), InspectorName("Descent Distance (m)")] public float descentDistance = 14;
        [Min(.05f), InspectorName("Cruise Height Above Road (m)")] public float cruiseHeight = .65f;
        [Tooltip("Remain in the captured road lane on bends. Off flies straight along the tangent after descent, like the player's missile.")]
        public bool followRoad = true;

#if UNITY_EDITOR
        private void OnValidate()
        {
            damageVoxelsMax = Mathf.Max(damageVoxelsMin, damageVoxelsMax);
            maximumPlayerDistance = Mathf.Max(minimumPlayerDistance, maximumPlayerDistance);
            VoxelAssetSaveQueue.Request(this);
        }
#endif
    }
}
