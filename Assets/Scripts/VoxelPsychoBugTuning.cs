using UnityEngine;
using UnityEngine.Serialization;

namespace VoxelRacer
{
    public enum VoxelEnemySideAttack { Ram, WindowShotgun }
    /// <summary>Optional advanced driving module; identity, model and durability remain on the enemy tuning.</summary>
    [CreateAssetMenu(menuName = "Voxel Racer/Enemies/Psycho Bug Behaviour", fileName = "PsychoBugBehaviour")]
    public sealed class VoxelPsychoBugTuning : ScriptableObject, ISerializationCallbackReceiver
    {
        [Header("Movement")]
        [Min(.05f)] public float decisionInterval = .2f;
        [Min(0)] public float acceleration = 28f;
        [Min(0)] public float braking = 38f;
        [Min(0)] public float maximumSpeedMultiplier = 1.35f;
        [Tooltip("Minimum cruising multiplier of the player's engine-adjusted normal top speed. Each enemy rolls once at spawn between Min and Max; traffic and attack manoeuvres can override cruising.")]
        [FormerlySerializedAs("cruiseSpeedMultiplier")]
        [Min(0)] public float minimumCruiseSpeedMultiplier = .95f;
        [Tooltip("Maximum cruising multiplier, sampled once per spawn. Equal Min and Max retain a fixed cruise speed. Player braking does not lower the cruise target; traffic can still force a stop.")]
        [Min(0)] public float maximumCruiseSpeedMultiplier = -1f;
        [Tooltip("Minimum forward cruising/shooting speed in m/s. Fast ram returns use a temporary attack-only reverse; ordinary ram returns may brake to minimumRamSpeed. Obstacles can still force a stop.")]
        [Min(0)] public float minimumDrivingSpeed = 6f;
        [Min(0)] public float positioningSpeed = 28f;
        [Min(.01f)] public float positioningResponse = 2.6f;
        [Tooltip("Damps relative approach speed so returning to the player does not overshoot and repeatedly miss attack alignment.")]
        [Min(0)] public float positioningDamping = .6f;
        [Min(.1f)] public float laneChangeSpeed = 10f;
        [Tooltip("Allow general shooting/positioning reverse motion. Fast Ram Return has its own temporary attack-only reverse, independent of this setting.")]
        public bool allowReverse;
        [Min(0)] public float maximumReverseSpeed = 5f;

        [Header("Engagement Range")]
        [Tooltip("Allows the Bug time to catch up after a player escape before ordinary distance cleanup removes it.")]
        [Min(0)] public float maximumDistanceBehind = 75f;
        [Tooltip("Never shorter than the track's spawn lead plus its normal margin.")]
        [Min(0)] public float maximumDistanceAhead = 200f;

        [Header("Traffic Awareness")]
        [Tooltip("Drive over potholes and oil slicks without braking or rejecting their lanes. Solid obstacles, mines and other vehicles still block movement. Does not change player hazard effects.")]
        public bool ignoreRoadSurfaceHazards;
        public bool weaveThroughTraffic = true;
        [Range(0, 1)] public float weaveChance = .55f;
        [Min(0)] public float trafficClearance = 2f;
        [Min(.1f)] public float trafficPredictionSeconds = 1.2f;
        [Tooltip("Longer safety horizon for merging into oncoming traffic. Predicts the Bug at its maximum possible forward speed rather than assuming it stays slow.")]
        [Min(.1f)] public float oncomingPredictionSeconds = 3f;
        [Min(.1f)] public float trafficLookAhead = 26f;
        [Min(.01f)] public float trafficScanInterval = .15f;

        [Header("Shooting Windows")]
        [Tooltip("Briefly holds the player's lane ahead. Projectile damage can interrupt this window with an evasive move.")]
        public bool shootingWindows = true;
        [Min(6)] public float shootingDistanceAhead = 14f;
        [Min(0)] public float minimumShootingDuration = .4f;
        [Min(0)] public float maximumShootingDuration = .65f;
        [Tooltip("Time before another shooting window is eligible. The Bug must already be ahead; nearby ram opportunities can defer the window longer.")]
        [Min(0)] public float maximumTimeBetweenShootingWindows = 12f;
        [Tooltip("Maximum time spent trying to reach a shooting position before returning to the ram approach.")]
        [Min(.1f)] public float shootingPositioningTimeout = 2f;

        [Header("Side Attack")]
        public VoxelEnemySideAttack sideAttack = VoxelEnemySideAttack.Ram;
        [InspectorName("Side Attack Enabled")] public bool sideRamEnabled = true;
        [Tooltip("Chance per eligible Decision Interval check to begin side-attack alignment. 0.12 means 12%; cooldown, traffic and positioning gates still apply.")]
        [InspectorName("Attack Chance (0–1)")]
        [Range(0, 1)] public float sideRamChance = 1f;
        [Tooltip("Chance to open with a ram approach, rolled once per spawn. Otherwise the Bug cruises/weaves first for Initial Ram Delay; normal attack chances and safety gates still apply afterwards.")]
        [Range(0, 1)] public float initialRamChance = .5f;
        [Tooltip("Window Shotgun: minimum active driving time before its first attack. Ram: delay before deliberate/passing attacks when the opening ram roll fails. Traffic reactions remain available.")]
        [InspectorName("Initial Attack Delay (s)")]
        [Min(0)] public float initialRamDelay = 3f;
        [Tooltip("When cruising or returning to a shooting position, becoming level in the adjacent lane starts attack alignment without a random chance roll. Still respects cooldown, recovery, exposure and the attacker limit.")]
        [InspectorName("Attack On Passing Alignment")] public bool ramOnPassingAlignment = true;
        [Tooltip("Minimum player/committed ram speed in m/s. A slower player cancels alignment; a Bug slowed below this during warning/slam abandons the attack. Fast returns may temporarily reverse before settling to player speed. Zero disables this guard.")]
        [InspectorName("Minimum Attack Speed (m/s)")]
        [Min(0)] public float minimumRamSpeed = 6f;
        [Tooltip("Minimum player speed in m/s for a deliberate ram approach. Below this speed the Bug breaks away. Fast returns may reverse temporarily; forward-only returns retain the minimumRamSpeed floor.")]
        [Min(0)] public float minimumAlignmentSpeed = 14f;
        [Tooltip("Boss-style rapid return to side-ram alignment, allowing temporary reverse only after reaching the adjacent lane. Slow-player, traffic and attack gates still apply.")]
        public bool fastRamReturn = true;
        [Tooltip("Maximum relative closing speed in m/s during a fast side-ram return.")]
        [Min(.1f)] public float ramReturnClosingSpeed = 60f;
        [Tooltip("Distance in metres at which a fast return starts reducing its closing speed toward a match. Applies from ahead or behind; stopping-distance safety can slow it earlier. Zero disables this extra slowdown range.")]
        [Min(0)] public float ramReturnSlowdownDistance = 50f;
        [Tooltip("Relative closing speed per metre of remaining gap; eases into matched position and speed.")]
        [Min(.1f)] public float ramReturnClosingResponse = 8f;
        [Tooltip("Acceleration in m/s² when recovering from a fast return into matched speed.")]
        [Min(.1f)] public float ramReturnAcceleration = 100f;
        [Tooltip("Fraction of the player's current speed used while braking back from a lead for a ram. The minimumRamSpeed floor still applies. Lower values return more aggressively.")]
        [Range(0, 1)] public float ramReturnSpeedFraction = .2f;
        [Tooltip("Braking deceleration in m/s² while returning to ram alignment, including attack-only reverse. Separate from ordinary traffic/cruise braking.")]
        [Min(0)] public float ramReturnBraking = 90f;
        [Min(.1f)] public float alignmentTolerance = .8f;
        [Tooltip("Maximum speed difference before the warning begins, preventing the Bug from overshooting a braking player during its wind-up.")]
        [Min(.1f)] public float ramSpeedTolerance = 1f;
        [Min(0)] public float alignmentHoldDuration = .15f;
        [Tooltip("Abandon ram positioning after this many seconds without meaningful progress toward alignment.")]
        [Min(.1f)] public float positioningTimeout = 18f;
        [Tooltip("Lead to build before a fresh ram approach when the player brakes alongside or the Bug loses its attack lane. Zero disables this breakaway behavior.")]
        [Min(0f)] public float repositionDistanceAhead;
        [Min(.05f)] public float warningDuration = 1f;
        [Min(0)] public float pullAwayDistance = .18f;
        [Min(.1f)] public float slamSpeed = 14f;
        [Min(.05f)] public float slamTimeout = .65f;
        [Min(0)] public float minimumAttackCooldown = .5f;
        [Min(0)] public float maximumAttackCooldown = .9f;
        [Min(0)] public int sideRamDamageMin = 6;
        [Min(0)] public int sideRamDamageMax = 10;
        [Tooltip("Player collision envelope, added to this enemy's physical half width/length for swept contact.")]
        [Min(.1f)] public float playerCollisionHalfWidth = 1.3f;
        [Min(.1f)] public float playerCollisionHalfLength = 2.5f;
        [InspectorName("Maximum Simultaneous Side Attacks")]
        [Min(1)] public int maximumSimultaneousRams = 1;

        [Header("Window Shotgun")]
        [Tooltip("Total player voxel damage per blast, rolled once, not once per pellet.")]
        [Min(0)] public int shotgunDamageMin = 5;
        [Min(0)] public int shotgunDamageMax = 9;
        [Tooltip("Seconds to lower the facing window and extend its shotgun. Warning Duration includes this time.")]
        [Min(.1f)] public float shotgunExtensionDuration = .35f;
        [Min(.1f)] public float shotgunRetractionDuration = .25f;
        [Min(.1f)] public float shotgunRange = 8f;
        [Tooltip("Half angle of the five-ray shotgun fan. One blast can damage the player only once.")]
        [Range(0, 25)] public float shotgunSpreadAngle = 6f;
        [Tooltip("Additional forward speed above the player's current speed after firing or during the behind-player fail-safe. Independent of cruise and the normal speed ceiling; traffic braking still applies.")]
        [InspectorName("Escape Closing Speed (m/s)")]
        [Min(.1f)] public float shotgunEscapeClosingSpeed = 16f;
        [Tooltip("Acceleration after firing or during the behind-player fail-safe. Escape continues until Recovery Distance Ahead is reached, with braking near that point.")]
        [InspectorName("Escape Acceleration (m/s²)")]
        [Min(.1f)] public float shotgunEscapeAcceleration = 45f;

        [Header("Recovery & Interruption")]
        [Tooltip("Abandon an attack or slow cruising when this enemy falls behind the player. Find a safe passing lane, then use the escape speed/acceleration until Recovery Distance Ahead is reached. Counter-ram stagger still applies.")]
        [InspectorName("Behind Player Escape Fail-safe")]
        public bool behindPlayerEscape;
        [Tooltip("Maximum allowed distance behind the player before abandoning the attempt. Measured between vehicle track positions; traffic and player clearance still apply.")]
        [InspectorName("Escape When Behind (m)")]
        [Min(0)] public float behindPlayerEscapeDistance = 1f;
        [Min(0)] public float recoveryDuration = .35f;
        [Min(0)] public float recoveryDistanceAhead = 6f;
        public bool playerRamInterrupts = true;
        [Min(0)] public float staggerDuration = 1.25f;
        [Range(0, 1)] public float feintChance = .05f;

        [Header("Damage Evasion")]
        public bool damageEvasion = true;
        [Range(0, 1)] public float damageEvasionChance = 1f;
        [Min(0)] public float damageReactionDelay = .12f;
        [Min(0)] public float damageEvasionCooldown = .9f;
        [Tooltip("Brief acceleration burst while dodging, or when no adjacent lane is safe. Traffic braking still takes priority.")]
        [Min(0)] public float damageEscapeDuration = .45f;
        [Min(0)] public float damageEscapeSpeedMultiplier = 1.25f;
        [Tooltip("Chance that a damage reaction holds its current lane and accelerates instead of attempting a dodge. Zero preserves the original Psycho Bug behaviour. Traffic safety still takes priority.")]
        [Range(0, 1)] public float damageEscapeHoldLaneChance;

        public void OnBeforeSerialize() { }
        public void OnAfterDeserialize()
        {
            // Old behaviour assets contain only cruiseSpeedMultiplier. Its value
            // migrates to Min; an absent Max must retain that same fixed speed.
            if (maximumCruiseSpeedMultiplier < 0f)
                maximumCruiseSpeedMultiplier = minimumCruiseSpeedMultiplier;
        }

#if UNITY_EDITOR
        private void OnValidate()
        {
            minimumCruiseSpeedMultiplier = Mathf.Max(0f, minimumCruiseSpeedMultiplier);
            maximumCruiseSpeedMultiplier = Mathf.Max(minimumCruiseSpeedMultiplier, maximumCruiseSpeedMultiplier);
            maximumShootingDuration = Mathf.Max(minimumShootingDuration, maximumShootingDuration);
            maximumAttackCooldown = Mathf.Max(minimumAttackCooldown, maximumAttackCooldown);
            sideRamDamageMax = Mathf.Max(sideRamDamageMin, sideRamDamageMax);
            shotgunDamageMax = Mathf.Max(shotgunDamageMin, shotgunDamageMax);
            VoxelAssetSaveQueue.Request(this);
        }
#endif
    }
}
