using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    /// <summary>A destructible traffic car that can drive with or against the player.</summary>
    public sealed partial class VoxelObstacleCar : MonoBehaviour
    {
        public event System.Action<VoxelObstacleCar> Defeated;
        public bool IsEnemyTraffic { get; private set; }
        private enum DebrisStyle { Weapon, Ram, Explosion }
        [Header("Persistent Tuning")]
        public VoxelObstacleCarTuning tuning;

        public VoxelEnemyVehicleTuning EnemyTuning { get; private set; }
        public float VoxelHealth => EnemyTuning != null ? EnemyTuning.voxelHealth : 1f;
        public float CurrentHealth { get; private set; }
        public float LaneOffset => laneOffset;
        public float TrackDistance => trackDistance;
        public bool TravelsWithPlayer => travelsWithPlayer;
        public float TravelSpeed => travelSpeed;
        // Include later phases when deciding whether a car behind a forced spawn can catch it.
        public float MaximumPhaseTravelSpeed => Mathf.Max(travelSpeed, Mathf.Max(spawnSpeed, Mathf.Max(approachSpeed, engageSpeed)));
        public float TrafficHalfLength => collisionHalfLength;
        public float TrafficHalfWidth => collisionHalfWidth;
        public bool IsDrivingTraffic => !hasBeenHit && !IsLeavingMission;
        internal bool IsLeavingMission => finishExit.Active;
        internal Vector2 FinishExitSpeedRange
        {
            get
            {
                Vector2 range = finishExit.SpeedRange;
                return new Vector2(Mathf.Min(range.x, travelSpeed), range.y);
            }
        }
        private VoxelEnemyFinishExit finishExit;
        private Vector2? carrierPlayerHalfSize;
        public const float TrafficGap = 1.5f;
        private static readonly List<VoxelObstacleCar> ActiveTraffic = new();
        private void OnEnable() { if(!ActiveTraffic.Contains(this)) ActiveTraffic.Add(this); }
        private void OnDisable() => ActiveTraffic.Remove(this);

        private VoxelCarController target;
        private bool travelsWithPlayer;
        private bool UsesVanImpactSettings => !IsEnemyTraffic && EnemyTuning != null && EnemyTuning.useVanImpactSettings;
        private Vector2 previousCollisionRelative;
        private VoxelVehicleCollision.RearContact rearContact;
        private float rearImpactSpeed;
        private float travelSpeed;
        private float spawnSpeed;
        private float approachSpeed;
        private float engageSpeed;
        private float collisionHalfWidth = 1.35f;
        private float collisionHalfLength = 2.3f;
        private bool hasBeenHit;
        private Vector3 velocity;
        private VoxelRamWreckMotion ramWreckMotion;
        private float destroyTime;
        private float nextCollisionTime;
        private EndlessVoxelRoad path;
        private float trackDistance;
        private float spawnLeadDistance;
        private float laneOffset;
        private readonly Dictionary<Transform, float> projectileVoxelHealth = new();
        private bool nearMissCandidate;
        private Transform[] modelWheels = System.Array.Empty<Transform>();
        private VoxelProjectileVoxelCache projectileVoxels;
        private VoxelVehicleDamageParts damageParts;
        private VoxelVehicleDamageParts DamageParts => damageParts ??= new VoxelVehicleDamageParts(transform);
        private VoxelRearRamWobble rearRamWobble;
        private void CacheProjectileVoxels() => projectileVoxels = new VoxelProjectileVoxelCache(transform,
            renderer => renderer.GetComponentInParent<VoxelIndestructiblePart>() == null, true);
        private bool nearMissAwarded;
        private float closestNearMissDistance = float.PositiveInfinity;

        public bool Configure(VoxelCarController player, VoxelObstacleCarTuning value, bool sameDirection,
            EndlessVoxelRoad road, float distance, float offset, float matchingTravelSpeed = -1f, VoxelEnemyVehicleTuning vehicleOverride = null)
        {
            IsEnemyTraffic = vehicleOverride != null;
            EnemyTuning = vehicleOverride != null ? vehicleOverride : value.ChooseCivilianVehicle();
            if (EnemyTuning == null || (!IsEnemyTraffic && EnemyTuning.modelPrefab == null))
            {
                enabled = false;
                return false;
            }
            target = player;
            rearContact = default;
            ramWreckMotion = default;
            rearImpactSpeed = 0f;
            VoxelMissileTarget.Register(gameObject);
            tuning = value;
            travelsWithPlayer = sameDirection;
            path = road;
            trackDistance = distance;
            spawnLeadDistance = distance - player.TrackDistance;
            laneOffset = offset;
            float playerMaximumSpeed = Mathf.Max(0f, player.topSpeed);
            if (matchingTravelSpeed >= 0f)
            {
                // Start at the existing lane speed. Following clearance below also
                // handles later phase changes in the leading vehicle's speed.
                spawnSpeed = matchingTravelSpeed;
                approachSpeed = matchingTravelSpeed;
                engageSpeed = matchingTravelSpeed;
            }
            else
            {
                GetPhaseMultiplierRange(tuning, sameDirection, 0, out float spawnMin, out float spawnMax);
                GetPhaseMultiplierRange(tuning, sameDirection, 1, out float approachMin, out float approachMax);
                GetPhaseMultiplierRange(tuning, sameDirection, 2, out float engageMin, out float engageMax);
                spawnSpeed = playerMaximumSpeed * Random.Range(spawnMin, spawnMax);
                approachSpeed = playerMaximumSpeed * Random.Range(approachMin, approachMax);
                engageSpeed = playerMaximumSpeed * Random.Range(engageMin, engageMax);
            }
            travelSpeed = spawnSpeed;
            collisionHalfWidth = EnemyTuning.collisionHalfWidth;
            collisionHalfLength = EnemyTuning.collisionHalfLength;
            CurrentHealth = EnemyTuning.vehicleHealth;
            if (!IsEnemyTraffic) gameObject.name = EnemyTuning.displayName + (sameDirection ? " (Same Direction)" : " (Oncoming)");
            BuildVisuals();
            if (!IsEnemyTraffic) ApplyRandomPaintColour();
            ApplyTrackPose();
            VoxelNightHeadlights.Attach(gameObject, road != null ? road.trackDefinition : VoxelRacerBootstrap.ActiveTrack);
            previousCollisionRelative=target.CollisionTrackPosition-new Vector2(laneOffset,trackDistance);
            gameObject.AddComponent<VoxelVehicleDamageEffects>().Configure();
            return true;
        }

        private void Update()
        {
            if (VoxelPauseMenu.IsPaused) return;
            if (target == null || tuning == null)
            {
                Destroy(gameObject);
                return;
            }

            if (IsLeavingMission)
            {
                float dt = Time.deltaTime;
                Vector2 playerPosition = target.CollisionTrackPosition;
                travelSpeed = finishExit.Advance(dt, trackDistance - target.TrackDistance, gameObject);
                if (carrierPlayerHalfSize is Vector2 playerSize)
                {
                    travelSpeed = GetSafeTrafficSpeed(travelSpeed, dt, includeDeparting: true);
                    float gap = playerPosition.y - trackDistance;
                    if (dt > 0f && gap >= 0f && Mathf.Abs(playerPosition.x - laneOffset) < playerSize.x + collisionHalfWidth)
                    {
                        // A following car can begin its exit without passing through the player.
                        float clearance = playerSize.y + collisionHalfLength + TrafficGap;
                        travelSpeed = Mathf.Min(travelSpeed, Mathf.Max(0f, gap - clearance) / dt);
                    }
                }
                float signedSpeed = travelsWithPlayer ? travelSpeed : -travelSpeed;
                trackDistance += signedSpeed * dt;
                ApplyTrackPose();
                RotateWheels(signedSpeed);
                return;
            }
            if (!hasBeenHit)
            {
                float direction = travelsWithPlayer ? 1f : -1f;
                travelSpeed = GetSafeTrafficSpeed(GetPhaseSpeed(),Time.deltaTime);
                trackDistance += direction * travelSpeed * Time.deltaTime;
                ApplyTrackPose();
                RotateWheels(direction * travelSpeed);

                var relative=target.CollisionTrackPosition-new Vector2(laneOffset,trackDistance);
                Vector2 previousRelative = previousCollisionRelative;
                bool contactFound=VoxelVehicleCollision.Sweep(previousRelative,relative,
                    new Vector2(collisionHalfWidth,collisionHalfLength),out var contact);
                previousCollisionRelative=relative;
                if (contactFound && Time.time >= nextCollisionTime)
                {
                    rearImpactSpeed = direction * travelSpeed + Mathf.Max(0f,
                        (relative.y - previousRelative.y) / Mathf.Max(.0001f, Time.deltaTime));
                    HitCar(VoxelVehicleCollision.ImpactDirection(contact,target.transform));
                }
                else
                    UpdateNearMiss(previousRelative, relative);

                if (trackDistance < target.TrackDistance - 30f ||
                         trackDistance > target.TrackDistance + GetMaximumDistanceAhead())
                    Destroy(gameObject);
                return;
            }

            if (ramWreckMotion.Active) ramWreckMotion.Advance(transform, ref velocity, Time.deltaTime);
            else
            {
                velocity += Physics.gravity * Time.deltaTime;
                transform.position += velocity * Time.deltaTime;
                if (velocity.sqrMagnitude > 0.001f)
                    transform.Rotate(velocity.normalized * 300f * Time.deltaTime, Space.World);
            }
            if (Time.time >= destroyTime)
                Destroy(gameObject);
        }

        public void GetPlayerCollisionDamageRange(out int minimum, out int maximum)
        {
            int first = IsEnemyTraffic && EnemyTuning != null ? EnemyTuning.playerDamageVoxelsMin : tuning.playerDamageVoxelsMin;
            int second = IsEnemyTraffic && EnemyTuning != null ? EnemyTuning.playerDamageVoxelsMax : tuning.playerDamageVoxelsMax;
            minimum = Mathf.Max(0, Mathf.Min(first, second));
            maximum = Mathf.Max(minimum, Mathf.Max(first, second));
        }

        internal void FinishMission()
        {
            if (!IsEnemyTraffic || !IsDrivingTraffic || EnemyTuning == null || target == null) return;
            if (CurrentHealth < EnemyTuning.vehicleHealth)
            {
                DestroyFromWeaponHit(transform.position, transform.forward, false);
                return;
            }

            BeginFinishExit(travelsWithPlayer && trackDistance >= target.CollisionTrackPosition.y);
        }

        internal void LeaveCarrierLanes(Vector2 playerHalfSize)
        {
            if (!isActiveAndEnabled || !travelsWithPlayer || hasBeenHit || target == null) return;
            carrierPlayerHalfSize = playerHalfSize;
            BeginFinishExit(pullAway: true);
        }

        private void BeginFinishExit(bool pullAway)
        {
            finishExit.Begin(travelSpeed, target.EffectiveTopSpeed, pullAway);
            if (TryGetComponent<VoxelMissileTarget>(out var missileTarget)) missileTarget.enabled = false;
        }

        private void HitCar(Vector3? sweptDirection = null)
        {
            nextCollisionTime = Time.time + tuning.collisionCooldown;
            hasBeenHit = true;
            Vector3 hitDirection = sweptDirection ?? (transform.position - target.transform.position).normalized;
            if (hitDirection.sqrMagnitude < 0.001f)
                hitDirection = travelsWithPlayer ? target.transform.forward : -target.transform.forward;
            if (Vector3.Dot(hitDirection, target.transform.forward) > Mathf.Abs(Vector3.Dot(hitDirection, target.transform.right)))
            {
                rearContact.Begin(target, transform, new Vector2(collisionHalfWidth, collisionHalfLength), rearImpactSpeed);
                rearRamWobble?.Play(target);
            }

            GetPlayerCollisionDamageRange(out int damageMin, out int damageMax);
            int selectedPlayerDamage = Random.Range(damageMin, damageMax + 1);
            int originalPlayerDamage = target.damageVoxelsPerHit;
#if UNITY_EDITOR
            int integrityBeforeHit = target.RemainingIntegrityVoxels;
#endif
            target.damageVoxelsPerHit = selectedPlayerDamage;
            Vector3 playerContact = target.GetDamageSurfacePoint(transform.position);
            target.ApplyCollisionDamage(playerContact, hitDirection, IsEnemyTraffic ? EnemyTuning.displayName + " collision" : (UsesVanImpactSettings ? "Civilian van collision" : "Civilian car collision"));
            target.damageVoxelsPerHit = originalPlayerDamage;
            VoxelSpikeImpact.PlayVehicleRamSparks(transform, playerContact, hitDirection, path);
#if UNITY_EDITOR
            int integrityAfterHit = target.RemainingIntegrityVoxels;
            Debug.Log($"Civilian collision: tuning={tuning.name}, configured={damageMin}-{damageMax}, " +
                $"selected={selectedPlayerDamage}, removed={integrityBeforeHit - integrityAfterHit}, " +
                $"integrity={target.IntegrityPercent:F1}%.", this);
#endif

            // Begin damage on the surface facing the player, rather than from the traffic
            // car's centre, so detached voxels consistently identify the collision point.
            float damageSurfaceOffset = UsesVanImpactSettings
                ? tuning.semiImpactVoxelDamageSurfaceOffset
                : tuning.impactVoxelDamageSurfaceOffset;
            Vector3 obstacleImpactPoint = transform.position - hitDirection * damageSurfaceOffset;
            int obstacleDamageCount = Random.Range(
                Mathf.Min(tuning.obstacleDamageVoxelsMin, tuning.obstacleDamageVoxelsMax),
                Mathf.Max(tuning.obstacleDamageVoxelsMin, tuning.obstacleDamageVoxelsMax) + 1);
            float enemyBoostDamage = obstacleDamageCount * (IsEnemyTraffic ? target.BoostRamDamageMultiplier : 1f);
            obstacleDamageCount = Mathf.RoundToInt(VoxelPloughUpgradeState.ImpactDamage(enemyBoostDamage, target.transform, hitDirection));
            int damagedVoxelCount = ApplyVoxelDamage(obstacleImpactPoint, hitDirection, obstacleDamageCount, DebrisStyle.Ram);
            ReportVoxelDamage(damagedVoxelCount);
            ReportVoxelDestroyed(damagedVoxelCount, transform.position);
            if (IsEnemyTraffic)
                DamageParts.StripEnemyWreck(obstacleImpactPoint, EnemyTuning.explosionVoxelCount,
                    voxel => SpawnDebris(voxel, hitDirection, DebrisStyle.Explosion));
            ReportDestroyed(true);
            CurrentHealth = 0f;
            VoxelDestructionExplosion.Play(transform.position + Vector3.up * 0.8f,
                EnemyTuning != null ? EnemyTuning.explosionEffectScale : 1f);
            velocity = hitDirection * tuning.launchForce + Vector3.up * tuning.launchUpwardForce;
            if (IsEnemyTraffic)
            {
                ramWreckMotion.Begin(target, hitDirection, travelsWithPlayer ? travelSpeed : 0f, ref velocity);
                if (ramWreckMotion.Active && rearRamWobble != null) rearRamWobble.enabled = false;
            }
            if (rearContact.Active)
            {
                Vector3 forward = path != null ? path.Evaluate(trackDistance).forward : Vector3.forward;
                velocity += forward * Mathf.Max(0f, rearContact.BounceSpeed - Vector3.Dot(velocity, forward));
            }
            destroyTime = Time.time + tuning.destroyedLifetime;
        }

        private void LateUpdate()
        {
            if (hasBeenHit && !VoxelPauseMenu.IsPaused && Time.timeScale > 0f) rearContact.ResolveWreck(transform);
        }

        /// <summary>Finds the nearest intact traffic voxel along a finite bullet segment, without per-voxel colliders.</summary>
        public static bool TryFindProjectileHit(Vector3 start, Vector3 direction, float distance,
            out VoxelObstacleCar vehicle, out Transform voxel, out Vector3 point, out float hitDistance)
        {
            vehicle = null; voxel = null; point = default; hitDistance = float.PositiveInfinity;
            if (distance <= 0 || direction.sqrMagnitude < .000001f) return false;
            direction.Normalize();
            foreach (var car in ActiveTraffic)
            {
                if (car == null || !car.IsDrivingTraffic || !car.gameObject.activeInHierarchy) continue;
                if (car.projectileVoxels == null) car.CacheProjectileVoxels();
                if (!car.projectileVoxels.MayIntersect(start, direction, Mathf.Min(distance, hitDistance))) continue;
                foreach (var piece in car.projectileVoxels.Pieces)
                {
                    if (!piece.Active || piece.Renderer == null || !piece.Renderer.enabled) continue;
                    // Test in the voxel's own space, so rotated cars and the spinning dish remain hittable.
                    var localStart = piece.Transform.InverseTransformPoint(start);
                    var localDirection = piece.Transform.InverseTransformVector(direction).normalized;
                    var bounds = piece.Bounds;
                    float entry = 0;
                    if (!bounds.Contains(localStart) && !bounds.IntersectRay(new Ray(localStart, localDirection), out entry)) continue;
                    var worldPoint = piece.Transform.TransformPoint(localStart + localDirection * entry);
                    float along = Vector3.Dot(worldPoint - start, direction);
                    if (along < 0 || along > distance || along >= hitDistance) continue;
                    vehicle = car; voxel = piece.Transform; point = worldPoint; hitDistance = along;
                }
            }
            return vehicle != null;
        }

        /// <summary>Applies weapon damage without giving civilians an enemy health bar.</summary>
        public void TakeProjectileHit(Transform hitVoxel, float damage, Vector3 hitPoint, Vector3 impactDirection)
        {
            TakeProjectileHit(hitVoxel, damage, hitPoint, impactDirection, true);
        }

        /// <summary>Used by hostile hazards. Civilian damage remains physical but does not penalise or reward the player.</summary>
        public void TakeHostileProjectileHit(Transform hitVoxel, float damage, Vector3 hitPoint, Vector3 impactDirection)
        {
            TakeProjectileHit(hitVoxel, damage, hitPoint, impactDirection, false);
        }

        private void TakeProjectileHit(Transform hitVoxel, float damage, Vector3 hitPoint, Vector3 impactDirection,
            bool awardMissionPoints)
        {
            if (!IsDrivingTraffic || EnemyTuning == null || damage <= 0f || (hitVoxel != null &&
                (!hitVoxel.gameObject.activeInHierarchy || hitVoxel.GetComponentInParent<VoxelIndestructiblePart>() != null)))
                return;

            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage);
            hitVoxel = DamageParts.PreferBody(hitVoxel, hitPoint);
            if (hitVoxel != null)
            {
                if (awardMissionPoints)
                    ReportVoxelDamage(1);
                projectileVoxelHealth.TryGetValue(hitVoxel, out float remainingVoxelHealth);
                remainingVoxelHealth = remainingVoxelHealth <= 0f ? EnemyTuning.voxelHealth : remainingVoxelHealth;
                remainingVoxelHealth -= damage;
                if (remainingVoxelHealth <= 0f)
                {
                    projectileVoxelHealth.Remove(hitVoxel);
                    SpawnDebris(hitVoxel, impactDirection, DebrisStyle.Weapon);
                    hitVoxel.gameObject.SetActive(false);
                    if (awardMissionPoints) ReportVoxelDestroyed(1, hitPoint);
                }
                else
                    projectileVoxelHealth[hitVoxel] = remainingVoxelHealth;
            }

            if (CurrentHealth <= 0f)
                DestroyFromWeaponHit(hitPoint, impactDirection, awardMissionPoints);
        }

        private void DestroyFromWeaponHit(Vector3 hitPoint, Vector3 impactDirection, bool awardMissionPoints = true)
        {
            hasBeenHit = true;
            if (IsEnemyTraffic)
                DamageParts.StripEnemyWreck(hitPoint, EnemyTuning.explosionVoxelCount,
                    voxel => SpawnDebris(voxel, impactDirection, DebrisStyle.Explosion));
            ReportDestroyed(awardMissionPoints);
            VoxelDestructionExplosion.Play(transform.position + Vector3.up * 0.8f,
                EnemyTuning != null ? EnemyTuning.explosionEffectScale : 1f);
            if (!IsEnemyTraffic)
                ApplyVoxelDamage(hitPoint, impactDirection, EnemyTuning.explosionVoxelCount, DebrisStyle.Explosion);
            velocity = impactDirection.normalized * tuning.launchForce + Vector3.up * tuning.launchUpwardForce;
            destroyTime = Time.time + EnemyTuning.destroyedLifetime;
        }

        private void ReportVoxelDamage(int count)
        {
            if (IsEnemyTraffic) VoxelMissionProgress.ReportEnemyVoxelDamage(count, this);
            else VoxelMissionProgress.ReportCivilianVoxelDamage(count);
        }
        private void ReportVoxelDestroyed(int count, Vector3 position)
        {
            if (IsEnemyTraffic) VoxelMissionProgress.ReportEnemyVoxelDestroyed(count, position);
            else VoxelMissionProgress.ReportCivilianVoxelDestroyed(count, position);
        }
        private void ReportDestroyed(bool award)
        {
            CurrentHealth = 0;
            if (award)
            {
                if (IsEnemyTraffic) VoxelMissionProgress.ReportEnemyVehicleDestroyed(transform.position, EnemyTuning, this);
                else VoxelMissionProgress.ReportCivilianVehicleDestroyed(transform.position);
            }
            Defeated?.Invoke(this);
        }

        private void ApplyTrackPose()
        {
            if (path == null)
                return;
            VoxelTrackPose pose = path.Evaluate(trackDistance);
            transform.position = pose.position + pose.right * laneOffset;
            transform.rotation = travelsWithPlayer ? pose.rotation : pose.rotation * Quaternion.Euler(0f, 180f, 0f);
        }

        private float GetPhaseSpeed()
        {
            float distanceAhead = trackDistance - target.TrackDistance;
            if (distanceAhead <= tuning.engageSpeedDistance)
                return engageSpeed;
            if (distanceAhead <= tuning.approachSpeedDistance)
                return approachSpeed;
            return spawnSpeed;
        }

        private float GetSafeTrafficSpeed(float desiredSpeed, float deltaTime, bool includeDeparting = false)
        {
            if(deltaTime<=0) return 0;
            float direction=travelsWithPlayer?1f:-1f;
            float allowedDistance=Mathf.Max(0,desiredSpeed)*deltaTime;
            foreach(var other in ActiveTraffic)
            {
                if(other==this || other==null || (!other.IsDrivingTraffic && !(includeDeparting && other.IsLeavingMission)) ||
                    other.target==null || other.path!=path ||
                    other.transform.parent!=transform.parent || other.travelsWithPlayer!=travelsWithPlayer ||
                    Mathf.Abs(other.laneOffset-laneOffset)>=collisionHalfWidth+other.collisionHalfWidth) continue;
                float ahead=(other.trackDistance-trackDistance)*direction;
                if(ahead<=0) continue;
                float clearance=collisionHalfLength+other.collisionHalfLength+TrafficGap;
                // Bound this frame's movement against the leader's current position:
                // safe even if it brakes, or Unity updates the follower first.
                allowedDistance=Mathf.Min(allowedDistance,Mathf.Max(0,ahead-clearance));
            }
            // A braking Bug must also block the oncoming car's movement. Reserving the
            // current position keeps this independent of which vehicle Update runs first.
            foreach(var enemy in VoxelEnemyCar.ActiveProjectileTargets)
            {
                if(enemy==null || !enemy.IsPsychoTrafficPeer(path,transform.parent) ||
                    Mathf.Abs(enemy.LaneOffset-laneOffset)>=collisionHalfWidth+enemy.Tuning.collisionHalfWidth) continue;
                float ahead=(enemy.TrackDistance-trackDistance)*direction;
                if(ahead<=0) continue;
                float clearance=collisionHalfLength+enemy.Tuning.collisionHalfLength+TrafficGap;
                allowedDistance=Mathf.Min(allowedDistance,Mathf.Max(0,ahead-clearance));
            }
            return allowedDistance/deltaTime;
        }

        private static void GetPhaseMultiplierRange(VoxelObstacleCarTuning value, bool sameDirection,
            int phase, out float minimum, out float maximum)
        {
            if (sameDirection)
            {
                minimum = phase == 0 ? value.sameDirectionSpawnSpeedMultiplierMin
                    : phase == 1 ? value.sameDirectionApproachSpeedMultiplierMin
                    : value.sameDirectionEngageSpeedMultiplierMin;
                maximum = phase == 0 ? value.sameDirectionSpawnSpeedMultiplierMax
                    : phase == 1 ? value.sameDirectionApproachSpeedMultiplierMax
                    : value.sameDirectionEngageSpeedMultiplierMax;
            }
            else
            {
                minimum = phase == 0 ? value.oncomingSpawnSpeedMultiplierMin
                    : phase == 1 ? value.oncomingApproachSpeedMultiplierMin
                    : value.oncomingEngageSpeedMultiplierMin;
                maximum = phase == 0 ? value.oncomingSpawnSpeedMultiplierMax
                    : phase == 1 ? value.oncomingApproachSpeedMultiplierMax
                    : value.oncomingEngageSpeedMultiplierMax;
            }

            minimum = Mathf.Max(0f, Mathf.Min(minimum, maximum));
            maximum = Mathf.Max(minimum, maximum);
        }

        // Vehicles may be spawned farther ahead than the original 110-unit prototype
        // distance. Keep them alive until the player can reasonably reach them.
        private float GetMaximumDistanceAhead() => Mathf.Max(110f,
            Mathf.Max(spawnLeadDistance, tuning != null ? tuning.spawnDistanceAhead : 110f) + 30f);

        private void UpdateNearMiss(Vector2 previousRelative, Vector2 currentRelative)
        {
            VoxelMissionTuning mission = VoxelMissionProgress.Active?.Tuning;
            if (mission == null || nearMissAwarded)
                return;

            float combinedHalfWidth = collisionHalfWidth + mission.civilianNearMissPlayerHalfWidth;
            float combinedHalfLength = collisionHalfLength + mission.civilianNearMissPlayerHalfLength;
            float clearDistance = GetSweptClearDistance(previousRelative, currentRelative,
                combinedHalfWidth, combinedHalfLength);
            if (clearDistance <= mission.civilianNearMissDistance)
            {
                nearMissCandidate = true;
                closestNearMissDistance = Mathf.Min(closestNearMissDistance, clearDistance);
            }

            // A close call is resolved only after the two vehicle bounds have
            // separated longitudinally.  This deliberately accepts either pass
            // direction: the player can overtake a slow semi, or a faster/oncoming
            // vehicle can pass the player. The previous behind-player-only test
            // silently rejected the latter case.
            float safePassDistance = combinedHalfLength + mission.civilianNearMissPassClearance;
            bool safelyPassed = Mathf.Abs(currentRelative.y) > safePassDistance;
            if (!nearMissCandidate || !safelyPassed)
                return;

            float closeness = 1f - Mathf.Clamp01(closestNearMissDistance / mission.civilianNearMissDistance);
            float stepFraction = mission.civilianNearMissScoreStepPercent * 0.01f;
            int closerSteps = Mathf.FloorToInt(closeness / stepFraction + 0.0001f);
            int points = Mathf.Clamp(mission.civilianNearMissMinPoints + closerSteps,
                mission.civilianNearMissMinPoints, mission.civilianNearMissMaxPoints);
            nearMissAwarded = true;
            VoxelMissionProgress.ReportCivilianNearMiss(points, transform.position);
            VoxelScorePopup.ShowNearMiss(transform.position + Vector3.up * 2.8f, points,
                mission.civilianNearMissPopupDuration);
        }

        private static float GetSweptClearDistance(Vector2 previous, Vector2 current,
            float combinedHalfWidth, float combinedHalfLength)
        {
            // Find the closest point on this frame's relative-motion segment to
            // the combined vehicle bounds. Endpoint-only sampling can miss a
            // fast pass's actual closest approach and award too few points.
            Vector2 movement = current - previous;
            float low = 0f;
            float high = 1f;
            for (int iteration = 0; iteration < 16; iteration++)
            {
                float middle = (low + high) * 0.5f;
                Vector2 relative = previous + movement * middle;
                float derivative = GetClearanceDerivative(relative, movement,
                    combinedHalfWidth, combinedHalfLength);
                if (derivative < 0f)
                    low = middle;
                else
                    high = middle;
            }

            float closestTime = (low + high) * 0.5f;
            Vector2 closest = previous + movement * closestTime;
            float lateralGap = Mathf.Max(0f, Mathf.Abs(closest.x) - combinedHalfWidth);
            float longitudinalGap = Mathf.Max(0f, Mathf.Abs(closest.y) - combinedHalfLength);
            return Mathf.Sqrt(lateralGap * lateralGap + longitudinalGap * longitudinalGap);
        }

        private static float GetClearanceDerivative(Vector2 relative, Vector2 movement,
            float combinedHalfWidth, float combinedHalfLength)
        {
            float derivative = 0f;
            if (relative.x > combinedHalfWidth)
                derivative += movement.x * (relative.x - combinedHalfWidth);
            else if (relative.x < -combinedHalfWidth)
                derivative += movement.x * (relative.x + combinedHalfWidth);

            if (relative.y > combinedHalfLength)
                derivative += movement.y * (relative.y - combinedHalfLength);
            else if (relative.y < -combinedHalfLength)
                derivative += movement.y * (relative.y + combinedHalfLength);
            return derivative;
        }

        private int ApplyVoxelDamage(Vector3 hitPoint, Vector3 impactDirection, int voxelCount, DebrisStyle style)
        {
            var candidates = new List<Transform>();
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
                if (renderer.transform != transform && renderer.enabled && renderer.gameObject.activeInHierarchy &&
                    renderer.GetComponentInParent<VoxelIndestructiblePart>() == null)
                    candidates.Add(renderer.transform);

            DamageParts.Sort(candidates, hitPoint);
            int destroyCount = Mathf.Min(voxelCount, candidates.Count);
            for (int index = 0; index < destroyCount; index++)
            {
                Transform voxel = candidates[index];
                SpawnDebris(voxel, impactDirection, style);
                voxel.gameObject.SetActive(false);
            }
            return destroyCount;
        }

        private void SpawnDebris(Transform source, Vector3 impactDirection, DebrisStyle style)
        {
            if (!Application.isPlaying) return;
            VoxelEnemyVehicleTuning vehicleTuning = EnemyTuning;
            if (vehicleTuning == null)
                return;

            float scale;
            float forwardForceMin;
            float forwardForceMax;
            float upwardForce;
            float spreadForce;
            float lifetime;
            if (style == DebrisStyle.Weapon)
            {
                scale = vehicleTuning.weaponDebrisScale;
                forwardForceMin = vehicleTuning.weaponDebrisForwardForceMin;
                forwardForceMax = vehicleTuning.weaponDebrisForwardForceMax;
                upwardForce = vehicleTuning.weaponDebrisUpwardForce;
                spreadForce = vehicleTuning.weaponDebrisSpreadForce;
                lifetime = vehicleTuning.weaponDebrisLifetime;
            }
            else if (style == DebrisStyle.Ram)
            {
                scale = vehicleTuning.ramDebrisScale;
                forwardForceMin = vehicleTuning.ramDebrisForwardForceMin;
                forwardForceMax = vehicleTuning.ramDebrisForwardForceMax;
                upwardForce = vehicleTuning.ramDebrisUpwardForce;
                spreadForce = vehicleTuning.ramDebrisSpreadForce;
                lifetime = vehicleTuning.ramDebrisLifetime;
            }
            else
            {
                scale = vehicleTuning.explosionDebrisScale;
                forwardForceMin = vehicleTuning.explosionForwardForceMin;
                forwardForceMax = vehicleTuning.explosionForwardForceMax;
                upwardForce = vehicleTuning.explosionUpwardForce;
                spreadForce = vehicleTuning.explosionSpreadForce;
                lifetime = vehicleTuning.explosionDebrisLifetime;
            }

            var debris = GameObject.CreatePrimitive(PrimitiveType.Cube);
            debris.name = "Obstacle Car Damage Voxel";
            Vector3 burstDirection = (impactDirection.normalized + Vector3.up * 0.75f).normalized;
            debris.transform.position = source.position + burstDirection * 0.45f + Random.insideUnitSphere * 0.16f;
            debris.transform.rotation = Random.rotation;
            var sourceRenderer = source.GetComponent<MeshRenderer>();
            debris.transform.localScale = VoxelDebris.GetSourceSize(sourceRenderer) * Random.Range(0.75f, 1.15f) * scale;
            debris.GetComponent<MeshRenderer>().sharedMaterial = sourceRenderer.sharedMaterial;
            var paintProperties = new MaterialPropertyBlock();
            sourceRenderer.GetPropertyBlock(paintProperties);
            debris.GetComponent<MeshRenderer>().SetPropertyBlock(paintProperties);
            Destroy(debris.GetComponent<BoxCollider>());
            Vector3 burst = burstDirection * Random.Range(forwardForceMin, forwardForceMax)
                + Random.insideUnitSphere * spreadForce + Vector3.up * upwardForce;
            debris.AddComponent<VoxelDebris>().Launch(burst, lifetime);
        }

        private void BuildVisuals()
        {
            Transform visualRoot;
            if (EnemyTuning != null && EnemyTuning.modelPrefab != null)
                visualRoot = Instantiate(EnemyTuning.modelPrefab, transform, false).transform;
            else
            {
                visualRoot = new GameObject("Traffic Car Visuals").transform;
                visualRoot.SetParent(transform, false);
                VoxelRacerBootstrap.CreateObstacleCarVisuals(visualRoot);
            }
            VoxelVehicleDriveline.Ensure(visualRoot.gameObject);
            rearRamWobble = VoxelRearRamWobble.Bind(gameObject, visualRoot);
            damageParts = new VoxelVehicleDamageParts(transform);
            CacheProjectileVoxels();
            var wheels = new List<Transform>();
            foreach (var child in GetComponentsInChildren<Transform>())
                if (child.name == "Obstacle Voxel Wheel") wheels.Add(child);
            modelWheels = wheels.ToArray();
        }

        private void ApplyRandomPaintColour()
        {
            if (tuning.PaintColours == null || tuning.PaintColours.Length == 0)
                return;

            Color paintColour = tuning.PaintColours[Random.Range(0, tuning.PaintColours.Length)];
            var modelPaint = GetComponentInChildren<VoxelTrafficPaint>();
            Material paintMaterial = modelPaint != null ? modelPaint.bodyMaterial : VoxelRacerBootstrap.ObstacleCarPaintMaterial;
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
            {
                if (renderer.sharedMaterial != paintMaterial)
                    continue;

                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", paintColour);
                renderer.SetPropertyBlock(properties);
            }
        }

        private void RotateWheels(float speed)
        {
            foreach (Transform child in modelWheels)
                if (child != null)
                    child.Rotate(Vector3.right, speed * tuning.wheelSpinDegreesPerUnit * Time.deltaTime, Space.Self);
        }
    }
}
