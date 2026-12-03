using UnityEngine;
namespace VoxelRacer
{
    [DefaultExecutionOrder(700)]
    public sealed class VoxelMissileProjectile : MonoBehaviour
    {
        private VoxelGunTuning tuning;
        private VoxelRoofMissileTuning hostileTuning;
        private VoxelCarController hostileTarget;
        private int hostileDamage;
        private string hostileSource;
        private float travelDirection = 1;
        private bool hostile;
        private Vector3 previousPlayerPosition;
        private float DescentDistance => hostile ? hostileTuning.descentDistance : tuning.missileDescentDistance;
        private float CruiseHeight => hostile ? hostileTuning.cruiseHeight : tuning.missileCruiseHeight;
        private bool FollowRoad => hostile ? hostileTuning.followRoad : tuning.missileFollowRoad;
        private float MaximumRange => Mathf.Max(.1f, hostile ? hostileTuning.maximumRange : tuning.maximumRange);
        private float BlastRadius => Mathf.Max(0, hostile ? hostileTuning.areaOfEffectRadius : tuning.areaOfEffectRadius);
        public bool IsHostile => hostile;
        public bool IsFinished => finished;
        private VoxelScorePopup.WeaponSource damagePopupSource;
        private Transform owner;
        private EndlessVoxelRoad road;
        private Vector3 start, forward, right;
        private float startDistance, laneOffset, launchOffset, launchHeight, side, speed, travelled, laneHalfWidth, edgeOffset;
        private bool finished, settled;
        private Vector3 settledPosition, settledForward;
        private Vector3 launchCorrection;
        private int launchFrame;
        private ParticleSystem hostileSmoke;
        private float smokePerMetre, smokePerSecond, smokeRemainder;
        private Vector3 previousSmokePosition;
        private readonly RaycastHit[] hits = new RaycastHit[64];
        public static VoxelMissileProjectile Create(Vector3 muzzle, VoxelCarController car, float side, VoxelGunTuning tuning)
        {
            if (tuning.missilePrefab == null) return null;
            var go = Instantiate(tuning.missilePrefab, muzzle, car.transform.rotation); go.name = "Player Missile";
            var missile = go.AddComponent<VoxelMissileProjectile>();
            missile.tuning = tuning; missile.owner = car.transform; missile.road = car.TrackPath;
            missile.damagePopupSource = tuning.DamagePopupSource;
            missile.start = muzzle; missile.side = side < 0 ? -1 : 1;
            missile.forward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
            missile.right = Vector3.Cross(Vector3.up, missile.forward);
            missile.speed = Mathf.Max(1, tuning.projectileSpeed) + Mathf.Max(0, car.CurrentSpeed);
            missile.launchHeight = muzzle.y - car.transform.position.y;
            missile.launchOffset = Vector3.Dot(muzzle - car.transform.position, missile.right);
            missile.laneHalfWidth = Mathf.Max(.05f, car.laneWidth * .5f);
            missile.edgeOffset = Mathf.Max(0, missile.laneHalfWidth - tuning.missileLaneEdgeInset);
            missile.laneOffset = car.CollisionTrackPosition.x;
            if (missile.road != null)
            {
                float index = Mathf.Clamp(Mathf.Round(missile.laneOffset / car.laneWidth + (car.laneCount - 1) * .5f), 0, car.laneCount - 1);
                float centre = (index - (car.laneCount - 1) * .5f) * car.laneWidth;
                missile.launchOffset += missile.laneOffset - centre;
                missile.laneOffset = centre;
            }
            missile.startDistance = car.CollisionTrackPosition.y + Vector3.Dot(muzzle - car.transform.position, missile.forward);
            return missile;
        }
        public static VoxelMissileProjectile CreateHostile(Vector3 muzzle, VoxelEnemyCar enemy,
            VoxelCarController player, EndlessVoxelRoad path, VoxelRoofMissileTuning settings)
        {
            if (settings == null || settings.missilePrefab == null || enemy == null || player == null) return null;
            var go = Instantiate(settings.missilePrefab, muzzle, Quaternion.LookRotation(-enemy.transform.forward));
            go.name = "Tuk Tuk Rearward Missile";
            // A sibling survives its firing vehicle's destruction and is cleaned up with the encounter.
            go.transform.SetParent(enemy.transform.parent, true);
            var missile = go.AddComponent<VoxelMissileProjectile>();
            missile.hostile = true; missile.hostileTuning = settings; missile.hostileTarget = player;
            missile.previousPlayerPosition = player.transform.position;
            missile.hostileSource = enemy.Tuning.displayName + " missile";
            int minimum = Mathf.Max(0, settings.damageVoxelsMin);
            missile.hostileDamage = Random.Range(minimum, Mathf.Max(minimum, settings.damageVoxelsMax) + 1);
            missile.owner = enemy.transform; missile.road = path; missile.travelDirection = -1;
            missile.start = muzzle; missile.forward = -enemy.transform.forward;
            missile.right = enemy.transform.right; missile.speed = Mathf.Max(1, settings.projectileSpeed);
            float width = path != null ? path.roadWidth / Mathf.Max(1, path.laneCount) : player.laneWidth;
            int count = path != null ? path.laneCount : player.laneCount;
            float index = Mathf.Clamp(Mathf.Round(enemy.LaneOffset / width + (count - 1) * .5f), 0, count - 1);
            missile.laneOffset = (index - (count - 1) * .5f) * width;
            missile.laneHalfWidth = 0; // Exact player mesh hits, never widen into neighbouring lanes.
            missile.side = 1; missile.edgeOffset = 0;
            missile.startDistance = enemy.TrackDistance + Vector3.Dot(muzzle - enemy.transform.position, enemy.transform.forward);
            var pose = path != null ? path.Evaluate(missile.startDistance) : default;
            missile.launchHeight = path != null ? muzzle.y - pose.position.y : muzzle.y - enemy.transform.position.y;
            missile.launchOffset = path != null ? Vector3.Dot(muzzle - pose.position, pose.right) - missile.laneOffset : 0;
            // The longitudinal road projection on a bend is approximate. Preserve the
            // exact visible launch position, blending the correction out during descent.
            missile.launchCorrection=muzzle-missile.PositionAt(0);
            missile.launchFrame=Time.frameCount;
            missile.StartHostileEffects();
            return missile;
        }
        private Vector3 PositionAt(float distance)
        {
            float descent = Mathf.Max(.1f, DescentDistance);
            if (road != null && !FollowRoad && distance >= descent)
            {
                if (!settled)
                {
                    var exitPose = road.Evaluate(startDistance + descent * travelDirection);
                    settledPosition = exitPose.position + exitPose.right * (laneOffset + side * edgeOffset) + Vector3.up * CruiseHeight;
                    settledForward = exitPose.forward * travelDirection;
                    settled = true;
                }
                return settledPosition + settledForward * (distance - descent);
            }
            float blend = Mathf.SmoothStep(0, 1, distance / descent);
            float height = Mathf.Lerp(launchHeight, CruiseHeight, blend);
            float lateral = Mathf.Lerp(launchOffset, side * edgeOffset, blend);
            if (road != null)
            {
                var pose = road.Evaluate(startDistance + distance * travelDirection);
                return pose.position + pose.right * (laneOffset + lateral) + Vector3.up * height + launchCorrection*(1-blend);
            }
            return start + forward * distance + right * (lateral - launchOffset) + Vector3.up * (height - launchHeight);
        }
        private void Update()
        {
            // Present a real launch pose before any flight, even if another caller fires in Update.
            if(hostile&&Time.frameCount==launchFrame)return;
            Advance(Time.deltaTime);
        }
        private void StartHostileEffects()
        {
            foreach(var particles in GetComponentsInChildren<ParticleSystem>())
            {
                var main=particles.main;
                particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
                if(main.simulationSpace==ParticleSystemSimulationSpace.World)
                {
                    hostileSmoke=particles;
                    var emission=particles.emission;
                    smokePerMetre=emission.enabled?Mathf.Max(0,emission.rateOverDistance.constant):0;
                    smokePerSecond=emission.enabled?Mathf.Max(0,emission.rateOverTime.constant):0;
                    // Emit along the collision-checked path, before an immediate impact
                    // can stop the system. Native emission would first see the end pose.
                    emission.enabled=false;
                    previousSmokePosition=start;
                    particles.Play(true);
                    if(smokePerMetre>0||smokePerSecond>0)EmitSmokeAt(start);
                }
                else
                {
                    particles.Play(true);
                    if(particles.emission.enabled)particles.Emit(2);
                }
            }
        }
        private void EmitSmokeAt(Vector3 position)
        {
            var emit=new ParticleSystem.EmitParams { position=position, applyShapeToPosition=false };
            hostileSmoke.Emit(emit,1);
        }
        private void AdvanceHostileSmoke(float seconds,float distance)
        {
            if(hostileSmoke==null)return;
            var position=hostileSmoke.transform.position;
            // Until the nozzle has cleared the tube, smoke exits its opening.
            if(distance<1&&Vector3.Dot(position-start,forward)<0)position=start;
            float amount=(position-previousSmokePosition).magnitude*smokePerMetre+seconds*smokePerSecond;
            float total=smokeRemainder+amount;
            int count=Mathf.Min(hostileSmoke.main.maxParticles,Mathf.FloorToInt(total));
            for(int i=0;i<count;i++)
            {
                float fraction=amount>0?Mathf.Clamp01((i+1-smokeRemainder)/amount):1;
                EmitSmokeAt(Vector3.Lerp(previousSmokePosition,position,fraction));
            }
            smokeRemainder=total-Mathf.Floor(total);previousSmokePosition=position;
        }
        private void Advance(float dt)
        {
            if (VoxelPauseMenu.IsPaused || finished || dt <= 0) return;
            if (hostile && (hostileTarget == null || hostileTarget.IsDestroyed ||
                VoxelMissionProgress.Active?.IsComplete == true || VoxelMissionProgress.Active?.IsFailed == true))
            { Finish(); return; }
            float end = Mathf.Min(travelled + speed * dt, MaximumRange);
            float stepStart = travelled, stepLength = Mathf.Max(.0001f, end - travelled);
            Vector3 playerMotion = hostile ? hostileTarget.transform.position - previousPlayerPosition : Vector3.zero;
            // Short swept segments follow the descent and road curves even at low frame rates.
            while (travelled < end)
            {
                float nextDistance = Mathf.Min(travelled + .75f, end);
                float segmentTravel=nextDistance-travelled;
                Vector3 next = PositionAt(nextDistance), from = transform.position;
                Vector3 delta = next - from; float length = delta.magnitude;
                Vector3 direction = length > .0001f ? delta / length : forward;
                bool struck = VoxelMissileTarget.Trace(from, direction, length, out var target, out var voxel, out var point, out float nearest, laneHalfWidth, owner);
                bool playerHit = false;
                if (hostile)
                {
                    // Sweep relative to the player's motion too. At long frame times the
                    // car can cross a rearward missile between its two rendered positions.
                    Vector3 relativeStart = from + playerMotion * (1 - (travelled - stepStart) / stepLength);
                    Vector3 relativeEnd = next + playerMotion * (1 - (nextDistance - stepStart) / stepLength);
                    Vector3 relativeDelta = relativeEnd - relativeStart;
                    float relativeLength = relativeDelta.magnitude;
                    if (relativeLength > .00001f && hostileTarget.TryFindHostileProjectileHit(relativeStart, relativeDelta / relativeLength,
                        relativeLength, out _, out float along))
                    {
                        float fraction = Mathf.Clamp01(along / relativeLength), playerDistance = fraction * length;
                        if (playerDistance <= nearest)
                        { struck = playerHit = true; nearest = playerDistance; point = Vector3.Lerp(from, next, fraction); target = null; voxel = null; }
                    }
                }
                int count = Physics.RaycastNonAlloc(from, direction, hits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < count; i++)
                {
                    var hit = hits[i];
                    if ((owner != null && hit.transform.IsChildOf(owner)) || hit.transform.IsChildOf(transform) ||
                        hit.collider.GetComponentInParent<VoxelMissileTarget>() != null || hit.distance >= nearest) continue;
                    struck = true; playerHit = hostile && hit.collider.GetComponentInParent<VoxelCarController>() == hostileTarget;
                    nearest = hit.distance; point = hit.point; target = null; voxel = null;
                }
                if (struck)
                {
                    float fraction=length>.0001f?Mathf.Clamp01(nearest/length):0;
                    if(hostile)
                    {
                        transform.SetPositionAndRotation(point,Quaternion.LookRotation(direction));
                        AdvanceHostileSmoke(segmentTravel*fraction/speed,travelled+segmentTravel*fraction);
                    }
                    Detonate(point, direction, target, voxel, true, playerHit); return;
                }
                transform.SetPositionAndRotation(next, Quaternion.LookRotation(direction)); travelled = nextDistance;
                if(hostile)AdvanceHostileSmoke(segmentTravel/speed,travelled);
            }
            if (hostile) previousPlayerPosition = hostileTarget.transform.position;
            if (travelled >= MaximumRange) Detonate(transform.position, transform.forward, null, null, false);
        }
        private void Detonate(Vector3 point, Vector3 direction, VoxelMissileTarget target, Transform voxel, bool impact, bool playerHit = false)
        {
            if (finished) return;
            transform.position = point;
            if (hostile)
            {
                if (hostileDamage > 0 && hostileTarget != null &&
                    (playerHit || hostileTarget.TryFindHostileBlastPoint(point, BlastRadius, out _)))
                {
                    int previous = hostileTarget.damageVoxelsPerHit;
                    try { hostileTarget.damageVoxelsPerHit = hostileDamage; hostileTarget.ApplyDamage(point, direction, hostileSource); }
                    finally { hostileTarget.damageVoxelsPerHit = previous; }
                }
            }
            else VoxelMissileTarget.Blast(point, BlastRadius, tuning.damagePerBullet, direction, target, voxel, damagePopupSource);
            VoxelDestructionExplosion.Play(point, Mathf.Max(.5f, BlastRadius), shakeCamera: impact);
            Finish();
        }
        private void Finish()
        {
            finished = true;
            foreach (var particles in GetComponentsInChildren<ParticleSystem>())
            {
                particles.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                particles.transform.SetParent(null, true);
                Destroy(particles.gameObject, 2f);
            }
            Destroy(gameObject);
        }
    }
}
