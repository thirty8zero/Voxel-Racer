using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    /// <summary>A same-direction traffic-car variant that can be damaged by player projectiles.</summary>
    public sealed partial class VoxelEnemyCar : MonoBehaviour
    {
        private enum DebrisStyle { Weapon, Ram, Explosion }
        public VoxelEnemyVehicleTuning Tuning { get; private set; }
        public float CurrentHealth { get; private set; }
        public float HealthPercent => Tuning == null ? 0f : Mathf.Clamp01(CurrentHealth / Tuning.vehicleHealth);
        public float LaneOffset => laneOffset + sideRamOffset;
        public float TrackDistance => trackDistance + rearRamForwardOffset;
        public bool IsDrivingTraffic => !hasBeenRammed && !IsLeavingMission;
        internal bool IsLeavingMission => finishExit.Active;
        internal Vector2 FinishExitSpeedRange => finishExit.SpeedRange;
        private VoxelEnemyFinishExit finishExit;

        private readonly Dictionary<Transform, float> voxelHealth = new();
        internal static readonly List<VoxelEnemyCar> ActiveProjectileTargets = new();
        private VoxelProjectileVoxelCache projectileVoxels;
        private VoxelVehicleDamageParts damageParts;
        private VoxelVehicleDamageParts DamageParts => damageParts ??= new VoxelVehicleDamageParts(transform);
        private void OnEnable() { if (!ActiveProjectileTargets.Contains(this)) ActiveProjectileTargets.Add(this); }
        private void OnDisable() => ActiveProjectileTargets.Remove(this);

        private void CacheProjectileVoxels() => projectileVoxels = new VoxelProjectileVoxelCache(transform,
            renderer => renderer.transform != transform &&
                renderer.GetComponentInParent<VoxelEnemyHealthBar>() == null &&
                renderer.GetComponentInParent<VoxelIndestructiblePart>() == null);
        private VoxelCarController target;
        private VoxelObstacleCarTuning trafficTuning;
        private EndlessVoxelRoad path;
        private float trackDistance;
        private float laneOffset;
        private float currentSpeed;
        private float spawnSpeed;
        private float approachSpeed;
        private float engageSpeed;
        private bool hasBeenRammed;
        private float destroyTime;
        private float nextCollisionTime;
        private Vector3 velocity;
        private VoxelRamWreckMotion ramWreckMotion;
        private bool ramKillPending;
        private VoxelEnemyHealthBar healthBar;
        private VoxelRearRamWobble rearRamWobble;
        private Bounds bossShellExplosionBounds;
        private VoxelObstacleSpawner spawner;
        private float targetLaneOffset;
        private bool evasiveChanceRolled;
        private bool evasiveLaneChangePending;
        private float laneChangeSpeedBoostUntil = -1f;
        private float speedMatchUntil = -1f;
        private float rearRamEscapeUntil = -1f;
        private VoxelVehicleCollision.RearContact rearContact;
        private float rearImpactBounceStartedAt = -1f;
        private float rearRamForwardOffset;
        private float rearRamPushDistance;
        private float rearRamPushStartedAt = -1f;
        private float rearRamPushDuration;
        private VoxelEasingType rearRamPushEasing;
        private float sideRamOffset;
        private float sideRamOffsetStart;
        private float sideRamStartedAt = -1f;
        private float sideRamDuration;
        private VoxelEasingType sideRamEasing;
        private Transform[] modelWheels;
        public event System.Action<VoxelEnemyCar> Defeated;
        public bool IsBoss => bossSettings!=null;
        public VoxelBossDefinition BossDefinition => bossSettings;
        private VoxelBossDefinition bossSettings;
        private VoxelBossSpikeAttackTuning spikeAttackTuning;
        private float bossLaneWidth, bossVisualScale, nextBossLaneChange;
        private int bossLaneCount, bossLanePair;
        private bool bossMovingAway;
        private bool bossCatchingUp;
        private bool bossEntranceActive;
        private float bossEntranceElapsed;
        private float bossEntranceDuration;
        private float bossEntranceStartGap;
        private float bossEntranceEndGap;
        public bool IsBossEntering => bossEntranceActive;
        public void ConfigureBoss(VoxelBossDefinition settings,float laneWidth,int laneCount)
        {
            bossSettings=settings;bossLaneWidth=laneWidth;bossLaneCount=Mathf.Max(2,laneCount);
            bossVisualScale=laneWidth*1.8f/Mathf.Max(.1f,settings.referenceBodyWidth);
            bossLanePair=(bossLaneCount-2)/2;
            nextBossLaneChange=Time.time+Mathf.Max(.1f,settings.minimumLaneChangeInterval);
            spikeAttackTuning=settings.GetAttack<VoxelBossSpikeAttackTuning>();
            spikeCheckTime=spikeAttackTuning!=null
                ? Mathf.Max(1,spikeAttackTuning.checkInterval)+Mathf.Max(0,settings.entranceDuration)
                : float.PositiveInfinity;
        }
        public void BeginBossEntrance(float destinationGap)
        {
            if (!IsBoss || target == null || bossSettings.entranceDuration <= 0f || bossSettings.entranceApproachDistance <= 0f)
                return;

            bossEntranceStartGap = TrackDistance - target.CollisionTrackPosition.y;
            bossEntranceEndGap = Mathf.Max(0f, destinationGap);
            bossEntranceDuration = bossSettings.entranceDuration;
            bossEntranceElapsed = 0f;
            bossEntranceActive = bossEntranceStartGap > bossEntranceEndGap;
        }
        private Vector2 previousCollisionRelative;
        private float nextMineTime;
        private float postDropLaneChangeAt = float.PositiveInfinity;

        public void Configure(VoxelCarController player, VoxelObstacleCarTuning traffic, VoxelEnemyVehicleTuning enemy,
            EndlessVoxelRoad road, float distance, float offset)
        {
            target = player;
            rearContact = default;
            ramWreckMotion = default;
            ramKillPending = false;
            rearImpactBounceStartedAt = -1f;
            VoxelMissileTarget.Register(gameObject);
            trafficTuning = traffic;
            Tuning = enemy;
            path = road;
            trackDistance = distance;
            spawnLeadDistance = distance - player.TrackDistance;
            laneOffset = offset;
            if(IsBoss) laneOffset=(bossLanePair-(bossLaneCount-2)*.5f)*bossLaneWidth;
            targetLaneOffset = laneOffset;
            spawner = GetComponentInParent<VoxelObstacleSpawner>();
            CurrentHealth = enemy.vehicleHealth;
            float minimumMultiplier = Mathf.Min(enemy.minimumSpawnSpeedMultiplier, enemy.maximumSpawnSpeedMultiplier);
            float maximumMultiplier = Mathf.Max(enemy.minimumSpawnSpeedMultiplier, enemy.maximumSpawnSpeedMultiplier);
            // Enemy speed is selected once from the player's tuned maximum rather than
            // its live acceleration speed, so early spawns cannot become stationary.
            float playerMaximumSpeed = Mathf.Max(0f, player.topSpeed);
            spawnSpeed = playerMaximumSpeed * Random.Range(minimumMultiplier, maximumMultiplier);
            approachSpeed = playerMaximumSpeed * Random.Range(
                Mathf.Min(enemy.minimumApproachSpeedMultiplier, enemy.maximumApproachSpeedMultiplier),
                Mathf.Max(enemy.minimumApproachSpeedMultiplier, enemy.maximumApproachSpeedMultiplier));
            engageSpeed = playerMaximumSpeed * Random.Range(
                Mathf.Min(enemy.minimumEngageSpeedMultiplier, enemy.maximumEngageSpeedMultiplier),
                Mathf.Max(enemy.minimumEngageSpeedMultiplier, enemy.maximumEngageSpeedMultiplier));
            currentSpeed = spawnSpeed;
            if(IsBoss) currentSpeed=GetBossDriveSpeed();
            else if (!IsPsychoBug) currentSpeed = Mathf.Max(currentSpeed, Mathf.Max(0f, Tuning.minimumDrivingSpeed));
            CreateModel(enemy);
            if (spikeAttackTuning != null)
            {
                CacheSpikePlayerBounds();
                CacheSpikeBossSideProfile(enemy.modelPrefab);
            }
            if(!IsBoss) healthBar = VoxelEnemyHealthBar.Create(transform, enemy, player.transform);
            ApplyTrackPose();
            VoxelNightHeadlights.Attach(gameObject, road != null ? road.trackDefinition : VoxelRacerBootstrap.ActiveTrack);
            previousCollisionRelative=target.CollisionTrackPosition-new Vector2(LaneOffset,TrackDistance);
            gameObject.AddComponent<VoxelVehicleDamageEffects>().Configure();
            if(IsBoss)
            {
                var effects=GetComponent<VoxelVehicleDamageEffects>();
                effects.smokeDamageThreshold=bossSettings.smokeDamageThreshold;
                effects.fireDamageThreshold=bossSettings.fireDamageThreshold;
                foreach(var ps in GetComponentsInChildren<ParticleSystem>())
                    ps.transform.localPosition=new Vector3(0,ps.name=="Damage Fire"?1.4f:1.25f,1.5f)*bossVisualScale;
            }
            nextMineTime = Time.time + (enemy.mineLayer != null ? Mathf.Max(.1f, enemy.mineLayer.dropInterval) : 0f);
            CacheProjectileVoxels();
            ConfigurePsychoBug();
            if (enemy.roofMissileAttack != null)
                GetComponentInChildren<VoxelTukTukRoofLauncher>(true)?.Configure(this, player, road, enemy.roofMissileAttack);
        }

        private GameObject arrivalVisual;
        internal void AdoptArrivalVisual(GameObject visual)=>arrivalVisual=visual;
        private void CreateModel(VoxelEnemyVehicleTuning enemy)
        {
            Transform visualRoot;
            if (enemy.modelPrefab != null)
            {
                var visual=arrivalVisual!=null?arrivalVisual:Instantiate(enemy.modelPrefab, transform, false);
                if(arrivalVisual!=null)
                {
                    visual.transform.SetParent(transform,false);visual.transform.localPosition=Vector3.zero;
                    visual.transform.localRotation=Quaternion.identity;visual.transform.localScale=enemy.modelPrefab.transform.localScale;
                    arrivalVisual=null;
                }
                visualRoot = visual.transform;
                VoxelVehicleDriveline.Ensure(visual);
                if(IsBoss)
                {
                    visual.transform.localScale*=bossVisualScale;
                    CacheBossShellExplosionBounds(visualRoot);
                    bichoRig = visual.GetComponent<VoxelBichoLocoRig>();
                    var hopperSettings = bossSettings.GetAttack<VoxelBichoLocoTuning>();
                    if (bichoRig != null && hopperSettings != null) bichoRig.Configure(this, hopperSettings, target, path);
                    visual.AddComponent<VoxelBossEntrance>().Configure(bossSettings.entranceDuration);
                }
            }
            else
            {
                visualRoot = new GameObject("Enemy Car Visuals").transform;
                visualRoot.SetParent(transform, false);
                VoxelRacerBootstrap.CreateObstacleCarVisuals(visualRoot);
                VoxelVehicleDriveline.Ensure(visualRoot.gameObject);
                ApplyBlackPaint();
                if (IsBoss) CacheBossShellExplosionBounds(visualRoot);
            }
            rearRamWobble = VoxelRearRamWobble.Bind(gameObject, visualRoot);
            damageParts = new VoxelVehicleDamageParts(transform);
            var wheels = new List<Transform>();
            foreach (var child in GetComponentsInChildren<Transform>())
                if (child.name == "Obstacle Voxel Wheel") wheels.Add(child);
            modelWheels = wheels.ToArray();
        }

        private void Update()
        {
            if (VoxelPauseMenu.IsPaused) return;
            if (target == null || Tuning == null)
            {
                Destroy(gameObject);
                return;
            }

            if (hasBeenRammed)
            {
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
                return;
            }
            if (IsLeavingMission)
            {
                currentSpeed = finishExit.Advance(Time.deltaTime, TrackDistance - target.TrackDistance, gameObject);
                trackDistance += currentSpeed * Time.deltaTime;
                ApplyTrackPose();
                RotateWheels();
                return;
            }

            // Psycho Bug movement runs after the player's Update, so alignment and
            // contact use the same frame regardless of MonoBehaviour update order.
            RefreshBichoBodyPhase();
            if (IsPsychoBug) return;

            if(IsBoss && bossEntranceActive)
            {
                AdvanceBossEntrance(Time.deltaTime);
                ApplyTrackPose();
                RotateWheels();
                previousCollisionRelative = target.CollisionTrackPosition - new Vector2(LaneOffset, TrackDistance);
                return;
            }

            if(IsBoss) UpdateSpikeAttack(Time.deltaTime);
            UpdateRamResponse();
            currentSpeed = IsBoss ? AdvanceBossSpeed(Time.deltaTime) : GetCurrentDriveSpeed();
            trackDistance += currentSpeed * Time.deltaTime;
            if(IsBoss) { if(!SpikeAttackActive) UpdateBossLaneChange(); } else UpdateEvasiveLaneChange();
            ApplyTrackPose();
            RotateWheels();
            UpdateMineLayer();

            if (spikeAttackTuning == null) CheckVehicleContact();
            if (!IsBoss && (TrackDistance < target.TrackDistance - 30f || TrackDistance > target.TrackDistance + GetMaximumDistanceAhead()))
                Destroy(gameObject);
        }

        private void CheckVehicleContact()
        {
            if (SpikePhase == SpikeAttackPhase.SideRamImpact) return;
            var relative=target.CollisionTrackPosition-new Vector2(LaneOffset,TrackDistance);
            if (TryBichoHopperContact(relative)) { previousCollisionRelative = relative; return; }
            if (spikeAttackDodged)
            {
                CheckDodgedSpikeContact(relative);
                previousCollisionRelative = relative;
                return;
            }

            bool spikeBodyContact = spikeAttackTuning != null && !SpikeAttackDangerous;
            float spikeReach = SpikeAttackDangerous ? SpikeHitDistance - Tuning.collisionHalfLength : 0f;
            Vector2 spikeShift = new Vector2(0, spikeReach * .5f);
            Vector2 halfSize = IsPsychoBug ? PsychoCollisionSize : spikeBodyContact ? SpikeBodyHalfSize :
                new Vector2(Tuning.collisionHalfWidth, Tuning.collisionHalfLength + spikeReach * .5f);
            bool contactFound=VoxelVehicleCollision.Sweep(previousCollisionRelative + spikeShift,relative + spikeShift,
                halfSize,out var contact);
            if (!IsBoss && rearContact.TryRecontact(previousCollisionRelative, relative, out var rearContactPoint))
            {
                contactFound = true;
                contact = rearContactPoint;
            }
            Vector2 motion = relative - previousCollisionRelative;
            previousCollisionRelative=relative;
            if (contactFound)
            {
                // Contact always ends the slam, even while ordinary collision damage is on cooldown.
                if (IsPsychoBug && PsychoPhase == PsychoBugPhase.Slamming) ApplyPsychoRam(contact);
                else if(SpikeAttackDangerous) ApplySpikeRam();
                else if(!(SpikeAttackActive && spikeRamApplied) && Time.time >= nextCollisionTime)
                {
                    if (spikeBodyContact && IsSpikeBodySide(contact, halfSize)) return;
                    Vector3 direction = spikeBodyContact ? -Mathf.Sign(contact.y) * transform.forward :
                        VoxelVehicleCollision.ImpactDirection(contact,target.transform);

                    bool rearImpact = !IsBoss && IsRearImpact(direction);
                    if (rearImpact && !rearContact.ReadyForAnotherImpact) return;
                    if (rearImpact)
                    {
                        float impactSpeed = currentSpeed + Mathf.Max(0f, motion.y / Mathf.Max(.0001f, Time.deltaTime));
                        rearContact.Begin(target, transform,
                            new Vector2(Tuning.collisionHalfWidth, Tuning.collisionHalfLength), impactSpeed);
                        rearImpactBounceStartedAt = Time.time;
                    }
                    RamByPlayer(direction);
                    if (rearImpact && rearContact.Active)
                    {
                        if (hasBeenRammed) AddRearImpactVelocity();
                        else currentSpeed = Mathf.Max(currentSpeed, rearContact.BounceSpeed);
                    }
                }
            }
        }

        private float GetBossDriveSpeed()
        {
            if (bichoRig != null) return bichoRig.DesiredSpeed(TrackDistance - target.CollisionTrackPosition.y, currentSpeed, 0);
            float minimum=Mathf.Max(Tuning.collisionHalfLength+5f,Mathf.Min(bossSettings.minimumDistanceAhead,bossSettings.maximumDistanceAhead));
            float maximum=Mathf.Max(minimum+2f,Mathf.Max(bossSettings.minimumDistanceAhead,bossSettings.maximumDistanceAhead));
            float gap=TrackDistance-target.CollisionTrackPosition.y;
            float catchDistance=Mathf.Clamp(bossSettings.catchUpDistance,2,bossSettings.WarningDistance);
            if(gap>=catchDistance) bossCatchingUp=true;
            else if(bossCatchingUp && gap<=Mathf.Clamp(bossSettings.catchUpResumeDistance,1,catchDistance-1))
            {
                bossCatchingUp=false;
                bossMovingAway=true;
            }
            float topSpeed=target.EffectiveTopSpeed;
            float cruise=topSpeed*Mathf.Clamp(bossSettings.minimumCruiseSpeedFraction,.1f,1f);
            if(bossCatchingUp) return Mathf.Max(cruise,topSpeed*Mathf.Clamp(bossSettings.catchUpSpeedFraction,.1f,1f));
            // Start recovering before the player closes the minimum gap while we accelerate.
            float closingSpeed=Mathf.Max(0,topSpeed-currentSpeed);
            float recoveryDistance=closingSpeed*closingSpeed/(2f*Mathf.Max(.1f,bossSettings.acceleration));
            if(gap<=minimum+1f+recoveryDistance) bossMovingAway=true;
            if(gap>=maximum-1f) bossMovingAway=false;
            float desired=bossMovingAway?maximum:minimum;
            return Mathf.Clamp(topSpeed+Mathf.Clamp((desired-gap)*2f,-bossSettings.distanceAdjustmentSpeed,bossSettings.distanceAdjustmentSpeed),cruise,topSpeed+bossSettings.distanceAdjustmentSpeed);
        }
        private void AdvanceBossEntrance(float deltaTime)
        {
            bossEntranceElapsed += Mathf.Max(0f, deltaTime);
            float progress = Mathf.Clamp01(bossEntranceElapsed / Mathf.Max(.01f, bossEntranceDuration));
            float easedProgress = Mathf.SmoothStep(0f, 1f, progress);
            float gap = Mathf.Lerp(bossEntranceStartGap, bossEntranceEndGap, easedProgress);
            trackDistance = target.CollisionTrackPosition.y + gap;
            if (progress >= 1f)
                bossEntranceActive = false;
        }
        private float AdvanceBossSpeed(float deltaTime)
        {
            float desired=bichoRig != null ? bichoRig.DesiredSpeed(TrackDistance - target.CollisionTrackPosition.y, currentSpeed, deltaTime) :
                SpikeAttackActive ? GetSpikeAttackSpeed() : GetBossDriveSpeed();
            float rate=desired>currentSpeed ? bossSettings.acceleration : bossSettings.braking;
            if(SpikeAttackActive) rate=desired>currentSpeed ? spikeAttackTuning.acceleration : spikeAttackTuning.braking;
            return Mathf.MoveTowards(currentSpeed,desired,Mathf.Max(.1f,rate)*Mathf.Max(0,deltaTime));
        }
        private void UpdateBossLaneChange()
        {
            if(Time.time>=nextBossLaneChange && Mathf.Abs(laneOffset-targetLaneOffset)<.02f)
            {
                int minimumPair = 0, maximumPair = bossLaneCount - 2;
                if (bichoRig != null) bichoRig.LanePairRange(bossLaneCount, out minimumPair, out maximumPair);
                int pairs = maximumPair - minimumPair + 1;
                if(pairs>1)
                {
                    int candidate=Random.Range(minimumPair,maximumPair);
                    if(candidate>=bossLanePair)candidate++;
                    bossLanePair=candidate;
                    targetLaneOffset=(candidate-(bossLaneCount-2)*.5f)*bossLaneWidth;
                }
                nextBossLaneChange=float.PositiveInfinity;
            }
            laneOffset=Mathf.MoveTowards(laneOffset,targetLaneOffset,Mathf.Max(.1f,bossSettings.laneChangeSpeed)*Time.deltaTime);
            if(float.IsPositiveInfinity(nextBossLaneChange) && Mathf.Abs(laneOffset-targetLaneOffset)<.02f)
            {
                float min=Mathf.Max(.1f,bossSettings.minimumLaneChangeInterval);
                nextBossLaneChange=Time.time+Random.Range(min,Mathf.Max(min,bossSettings.maximumLaneChangeInterval));
            }
        }

        private void UpdateMineLayer()
        {
            if (bichoRig != null) { bichoRig.Advance(Time.deltaTime, currentSpeed, trafficTuning.wheelSpinDegreesPerUnit); return; }
            if(SpikeAttackActive) return;
            var mines = Tuning.mineLayer;
            if (mines == null || target.IsDestroyed || VoxelMissionProgress.Active?.IsComplete == true ||
                (VoxelStartCountdown.Active != null && !VoxelStartCountdown.Active.IsComplete)) return;
            if (Time.time < nextMineTime) return;
            nextMineTime = Time.time + Mathf.Max(.1f, mines.dropInterval);
            if (Random.value >= Mathf.Clamp01(mines.dropChance) || mines.minePrefab == null) return;
            int count=IsBoss?2:1;
            for(int i=0;i<count;i++)
            {
                var mine = new GameObject("Enemy Road Mine").AddComponent<VoxelRoadMine>();
                mine.transform.SetParent(transform.parent, false);
                float offset=LaneOffset+(IsBoss?(i==0?-.5f:.5f)*bossLaneWidth:0);
                mine.Configure(target, path, mines, TrackDistance-(IsBoss?3f*bossVisualScale:2.9f),offset);
            }
            if(!IsBoss) SchedulePostDropLaneChange(mines, Random.value, Time.time);
        }

        private void SchedulePostDropLaneChange(VoxelMineLayerTuning mines, float roll, float now)
        {
            float chance = Mathf.Clamp01(mines.postDropLaneChangeChance);
            if (chance <= 0f || (chance < 1f && roll >= chance)) return;
            // Further drops never postpone an already pending move or build up a queue of swerves.
            postDropLaneChangeAt = Mathf.Min(postDropLaneChangeAt, now + Mathf.Max(0f, mines.postDropLaneChangeDelay));
        }

        public void TakeProjectileHit(Transform hitVoxel, float damage, Vector3 hitPoint, Vector3 impactDirection,
            VoxelScorePopup.WeaponSource weaponSource = VoxelScorePopup.WeaponSource.DefaultGun)
        {
            TakeProjectileHit(hitVoxel, damage, hitPoint, impactDirection, true, weaponSource);
        }

        /// <summary>Used by hostile hazards. Damage is physical only and never becomes player mission credit.</summary>
        public void TakeHostileProjectileHit(Transform hitVoxel, float damage, Vector3 hitPoint, Vector3 impactDirection)
        {
            TakeProjectileHit(hitVoxel, damage, hitPoint, impactDirection, false);
        }

        private void TakeProjectileHit(Transform hitVoxel, float damage, Vector3 hitPoint, Vector3 impactDirection,
            bool awardMissionPoints, VoxelScorePopup.WeaponSource weaponSource = VoxelScorePopup.WeaponSource.DefaultGun)
        {
            if (IsLeavingMission) return;
            if (bichoRig != null && !hasBeenRammed && damage > 0 && ConsumeBichoProjectile(hitVoxel, damage, hitPoint, impactDirection, awardMissionPoints, weaponSource)) return;
            if (hasBeenRammed || damage <= 0f || (hitVoxel != null && (!hitVoxel.gameObject.activeInHierarchy || hitVoxel.GetComponentInParent<VoxelIndestructiblePart>() != null)))
                return;

            // Keep the animated rear-attack assembly intact while allowing shots to
            // continue reducing the boss's overall health.
            bool hitAttackRig = IsSpikeAttackActivePart(hitVoxel);
            if(hitAttackRig) hitVoxel = null;
            else hitVoxel = DamageParts.PreferBody(hitVoxel, hitPoint);

            CurrentHealth = Mathf.Max(0f, CurrentHealth - damage * (IsBoss ? Mathf.Max(0, bossSettings.gunHealthDamageMultiplier) : 1f));
            TryRequestEvasiveLaneChange();
            OnPsychoProjectileDamage();
            if(hitAttackRig && awardMissionPoints)
                VoxelScorePopup.Show(transform.position + Vector3.up * (Tuning.healthBarHeightOffset + 0.45f),
                    VoxelMissionProgress.GetEnemyVoxelDamagePoints(), VoxelScorePopup.Style.WeaponDamage, healthBar: healthBar, weaponSource: weaponSource);
            if (hitVoxel != null)
            {
                if (awardMissionPoints)
                {
                    VoxelScorePopup.Show(transform.position + Vector3.up * (Tuning.healthBarHeightOffset + 0.45f),
                        VoxelMissionProgress.GetEnemyVoxelDamagePoints(), VoxelScorePopup.Style.WeaponDamage, healthBar: healthBar, weaponSource: weaponSource);
                }
                voxelHealth.TryGetValue(hitVoxel, out float remainingVoxelHealth);
                remainingVoxelHealth = remainingVoxelHealth <= 0f ? Tuning.voxelHealth : remainingVoxelHealth;
                remainingVoxelHealth -= damage;
                if (remainingVoxelHealth <= 0f)
                {
                    voxelHealth.Remove(hitVoxel);
                    SpawnDebris(hitVoxel, impactDirection, DebrisStyle.Weapon);
                    hitVoxel.gameObject.SetActive(false);
                    if (awardMissionPoints) VoxelMissionProgress.ReportEnemyVoxelDestroyed(1, hitPoint);
                }
                else
                    voxelHealth[hitVoxel] = remainingVoxelHealth;
            }

            CheckBossBodyDestroyed();
            if(healthBar!=null) healthBar.SetHealth(HealthPercent);
            if (CurrentHealth <= 0f)
                Explode(hitPoint, impactDirection, awardMissionPoints);
            if (awardMissionPoints && (hitVoxel != null || hitAttackRig)) VoxelMissionProgress.ReportEnemyVoxelDamage(1, this);
        }

        /// <summary>
        /// Finds an intact voxel on the rearmost surface reached by a bullet path.
        /// Sustained forward fire therefore peels each surface vertically before it
        /// advances into the vehicle, rather than drilling a narrow horizontal tunnel.
        /// </summary>
        public bool TryGetNextProjectileVoxel(Vector3 segmentStart, Vector3 direction, float segmentLength,
            out Transform hitVoxel)
        {
            hitVoxel = null;
            if (hasBeenRammed || segmentLength <= 0f)
                return false;
            if (bichoRig != null && bichoRig.Trace(segmentStart, direction, segmentLength, out hitVoxel)) return true;

            if (projectileVoxels == null) CacheProjectileVoxels();
            if (!projectileVoxels.MayReachSurface(segmentStart, direction, segmentLength, 1.45f)) return false;

            Vector3 right = Vector3.Cross(Vector3.up, direction).normalized;
            float rearSurfaceDistance = float.PositiveInfinity;
            foreach (var piece in projectileVoxels.Pieces)
            {
                if (!piece.Active) continue;
                Transform voxel = piece.Transform;

                Vector3 offset = voxel.position - segmentStart;
                float forwardDistance = Vector3.Dot(offset, direction);
                if (forwardDistance < 0f || forwardDistance > segmentLength)
                    continue;

                float lateralDistance = Mathf.Abs(Vector3.Dot(offset, right));
                if (lateralDistance > 1.45f)
                    continue;

                rearSurfaceDistance = Mathf.Min(rearSurfaceDistance, forwardDistance);
            }

            if (float.IsPositiveInfinity(rearSurfaceDistance))
                return false;

            const float RearSurfaceDepth = 0.4f;
            float bestScore = float.PositiveInfinity;
            foreach (var piece in projectileVoxels.Pieces)
            {
                if (!piece.Active) continue;
                Transform voxel = piece.Transform;

                Vector3 offset = voxel.position - segmentStart;
                float forwardDistance = Vector3.Dot(offset, direction);
                if (forwardDistance < rearSurfaceDistance || forwardDistance > rearSurfaceDistance + RearSurfaceDepth)
                    continue;

                float lateralDistance = Mathf.Abs(Vector3.Dot(offset, right));
                if (lateralDistance > 1.45f)
                    continue;

                Vector3 pointOnPath = segmentStart + direction * forwardDistance;
                float verticalDistance = Mathf.Abs(voxel.position.y - pointOnPath.y);
                float score = verticalDistance * 2f + lateralDistance + Random.value * Tuning.rearSurfaceHitRandomness;
                if (score >= bestScore)
                    continue;

                bestScore = score;
                hitVoxel = voxel;
            }

            return hitVoxel != null;
        }

        // Match the traffic spawner's configurable lead distance so an enemy created
        // offscreen is not immediately removed by its lifetime culling.
        private float spawnLeadDistance;
        private float GetMaximumDistanceAhead() => Mathf.Max(IsPsychoBug ? Psycho.maximumDistanceAhead : 110f,
            Mathf.Max(spawnLeadDistance, trafficTuning != null ? trafficTuning.spawnDistanceAhead : 110f) + 30f);

        /// <summary>Detonates a previously damaged interceptor when the mission ends, without awarding extra points.</summary>
        public void DetonateForMissionCompletion()
        {
            if (hasBeenRammed || Tuning == null || CurrentHealth >= Tuning.vehicleHealth)
                return;

            Explode(transform.position, transform.forward, false);
        }

        internal void FinishMission()
        {
            if (!IsDrivingTraffic || Tuning == null || target == null) return;
            if (CurrentHealth < Tuning.vehicleHealth)
            {
                DetonateForMissionCompletion();
                return;
            }
            if (IsBoss) return;

            finishExit.Begin(currentSpeed, target.EffectiveTopSpeed, TrackDistance >= target.CollisionTrackPosition.y);
            rearContact = default;
            ActiveProjectileTargets.Remove(this);
            if (TryGetComponent<VoxelMissileTarget>(out var missileTarget)) missileTarget.enabled = false;
            if (healthBar != null) healthBar.gameObject.SetActive(false);
        }

        private void Explode(Vector3 hitPoint, Vector3 impactDirection, bool awardMissionPoints = true)
        {
            if(hasBeenRammed) return;
            if (awardMissionPoints)
            {
                VoxelMissionProgress.ReportEnemyVehicleDestroyed(transform.position, Tuning, this);
                VoxelScorePopup.Show(transform.position + Vector3.up * (Tuning.healthBarHeightOffset + 0.55f),
                    VoxelMissionProgress.GetEnemyVehicleDestroyedPoints(Tuning), VoxelScorePopup.Style.EnemyDestroyed, healthBar: healthBar);
            }
            if (IsBoss && bossSettings.useWorldScaleForDestructionExplosion)
                VoxelDestructionExplosion.PlayAtWorldScale(transform.position + Vector3.up * .8f, bossSettings.destructionExplosionScale, true);
            else VoxelDestructionExplosion.Play(transform.position + Vector3.up * 0.8f, Tuning.explosionEffectScale);
            if(healthBar!=null) healthBar.gameObject.SetActive(false);
            velocity = impactDirection.normalized * Random.Range(Tuning.explosionForwardForceMin, Tuning.explosionForwardForceMax)
                + Vector3.up * Tuning.explosionUpwardForce;
            if (ramKillPending)
            {
                if (!IsBoss)
                    ramWreckMotion.Begin(target, impactDirection, currentSpeed, ref velocity);
                ramKillPending = false;
                if (ramWreckMotion.Active && rearRamWobble != null) rearRamWobble.enabled = false;
            }
            if (!IsBoss)
                DamageParts.StripEnemyWreck(hitPoint, Tuning.explosionVoxelCount,
                    voxel => SpawnDebris(voxel, impactDirection, DebrisStyle.Explosion));
            else
            {
                var voxels = new List<Transform>();
                Bounds bodyBounds = default;
                foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
                    if (renderer.transform != transform && renderer.GetComponentInParent<VoxelEnemyHealthBar>() == null && renderer.GetComponentInParent<VoxelIndestructiblePart>() == null)
                    {
                        if (voxels.Count == 0) bodyBounds = renderer.bounds;
                        else bodyBounds.Encapsulate(renderer.bounds);
                        voxels.Add(renderer.transform);
                    }
                DamageParts.Sort(voxels, hitPoint);
                int maximumDetachedVoxels = Mathf.FloorToInt(voxels.Count * Mathf.Clamp01(bossSettings.maximumDestructionRemovalFraction));
                int removeCount = Mathf.Min(Mathf.Max(0, bossSettings.onDestroyVoxelsRemoved), maximumDetachedVoxels);
                Vector3 center = bodyBounds.center;
                Vector3 drift = Vector3.ProjectOnPlane(velocity, Vector3.up);
                VoxelVehicleDamageParts.DetachSorted(voxels, removeCount, bossSettings.maximumDestructionDebris,
                    voxel =>
                    {
                        // Expand around the body while carrying the wreck's horizontal momentum.
                        Vector3 outward = Vector3.ProjectOnPlane(voxel.position - center, Vector3.up);
                        if (outward.sqrMagnitude < .001f)
                            outward = Quaternion.AngleAxis(Random.Range(0f, 360f), Vector3.up) * Vector3.forward;
                        SpawnDebris(voxel, outward, DebrisStyle.Explosion, drift);
                    });
            }

            hasBeenRammed = true;
            destroyTime = Time.time + Tuning.destroyedLifetime;
            if (IsBoss) StartBossShellFireSmoke();
            if (IsBoss && bossSettings.detachSpikesOnDestruction && Application.isPlaying)
            {
                var rig = GetComponentInChildren<VoxelBossSpikeRig>();
                if (rig != null) rig.DetachOnDestruction(bossSettings, velocity);
            }
            if(IsBoss) Defeated?.Invoke(this);
        }

        private void CacheBossShellExplosionBounds(Transform visual)
        {
            // Capture the intact shell before the entrance shrinks it or combat removes
            // bodywork. Exclude detached attack rigs from the four shell corners.
            bool found = false;
            foreach (var piece in visual.GetComponentsInChildren<MeshRenderer>())
            {
                if (piece.GetComponentInParent<VoxelIndestructiblePart>() != null ||
                    piece.GetComponentInParent<VoxelBichoHopper>() != null) continue;
                Bounds bounds = piece.localBounds;
                for (int corner = 0; corner < 8; corner++)
                {
                    var offset = Vector3.Scale(bounds.extents, new Vector3(
                        (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                    Vector3 point = transform.InverseTransformPoint(piece.transform.TransformPoint(bounds.center + offset));
                    if (!found) { bossShellExplosionBounds = new Bounds(point, Vector3.zero); found = true; }
                    else bossShellExplosionBounds.Encapsulate(point);
                }
            }
            if (!found) bossShellExplosionBounds = new Bounds(Vector3.up * .8f,
                new Vector3(bossLaneWidth * 1.8f, 1.6f, bossSettings.bodyCollisionHalfLength * bossVisualScale * 2f));
        }

        private void StartBossShellFireSmoke()
        {
            // Reuse and enlarge the existing persistent centre pair without moving it.
            GetComponent<VoxelVehicleDamageEffects>()?.BurnUntilDestroyed(1.5f);
            // Effect-only randomness must not change subsequent gameplay/debris rolls.
            var random = Random.state;
            Vector3 centre = bossShellExplosionBounds.center;
            Vector3 extent = bossShellExplosionBounds.extents * .8f;
            for (int corner = 0; corner < 4; corner++)
            {
                Vector3 localPosition = centre + new Vector3((corner & 1) == 0 ? -extent.x : extent.x,
                    0f, (corner & 2) == 0 ? -extent.z : extent.z);
                var origin = new GameObject("Boss Shell Fire Smoke " + corner);
                origin.transform.SetParent(transform, false);
                origin.transform.localPosition = localPosition;
                var effects = origin.AddComponent<VoxelVehicleDamageEffects>();
                effects.ConfigureExternalHealth(Vector3.zero, 0f, 0f);
                effects.BurnUntilDestroyed(Random.Range(1f, 1.5f));
            }
            Random.state = random;
        }

        private void CheckBossBodyDestroyed()
        {
            // An extreme total-health setting must not leave an invisible, unhittable boss.
            if(!IsBoss) return;
            foreach(var renderer in GetComponentsInChildren<MeshRenderer>())
                if(renderer.GetComponentInParent<VoxelEnemyHealthBar>()==null && renderer.GetComponentInParent<VoxelIndestructiblePart>()==null) return;
            CurrentHealth=0;
        }

        private void RamByPlayer(Vector3? sweptDirection = null)
        {
            if (bichoRig != null && bichoRig.HasLiveHoppers)
            { ApplyBichoRam(null, sweptDirection ?? (transform.position - target.transform.position).normalized); return; }
            nextCollisionTime = Time.time + trafficTuning.collisionCooldown;
            Vector3 hitDirection = sweptDirection ?? (transform.position - target.transform.position).normalized;
            if (hitDirection.sqrMagnitude < 0.001f)
                hitDirection = target.transform.forward;
            bool rearImpact = IsRearImpact(hitDirection);
            if (rearImpact) rearRamWobble?.Play(target);
            float boostRamMultiplier = target.BoostRamDamageMultiplier;
            OnPsychoPlayerRam();

            int originalPlayerDamage = target.damageVoxelsPerHit;
            target.damageVoxelsPerHit = Random.Range(
                Mathf.Min(Tuning.playerDamageVoxelsMin, Tuning.playerDamageVoxelsMax),
                Mathf.Max(Tuning.playerDamageVoxelsMin, Tuning.playerDamageVoxelsMax) + 1);
            Vector3 playerContact = target.GetDamageSurfacePoint(transform.position);
            target.ApplyCollisionDamage(playerContact, hitDirection, "Enemy collision");
            target.damageVoxelsPerHit = originalPlayerDamage;

            bool stagedSideRam = SpikePhase == SpikeAttackPhase.SideRamImpact;
            if (!stagedSideRam) VoxelSpikeImpact.PlayVehicleRamSparks(transform, playerContact, hitDirection, path);
            Vector3 damagePoint = stagedSideRam ? spikeSideImpactPoint :
                transform.position - hitDirection * trafficTuning.impactVoxelDamageSurfaceOffset;
            int removedVoxels = ApplyVoxelDamage(damagePoint,
                hitDirection, Mathf.RoundToInt(boostRamMultiplier * VoxelPloughUpgradeState.ImpactDamage(Random.Range(
                    Mathf.Min(IsBoss ? bossSettings.ramDamageVoxelsMin : trafficTuning.obstacleDamageVoxelsMin,
                        IsBoss ? bossSettings.ramDamageVoxelsMax : trafficTuning.obstacleDamageVoxelsMax),
                    Mathf.Max(IsBoss ? bossSettings.ramDamageVoxelsMin : trafficTuning.obstacleDamageVoxelsMin,
                        IsBoss ? bossSettings.ramDamageVoxelsMax : trafficTuning.obstacleDamageVoxelsMax) + 1), target.transform, hitDirection)));
            float ramDamage = VoxelPloughUpgradeState.ImpactDamage(
                VoxelWheelSpikeUpgradeState.CalculateRamDamage(Tuning.playerRamDamage, rearImpact), target.transform, hitDirection) * boostRamMultiplier;
            VoxelMissionProgress.ReportEnemyVoxelDestroyed(removedVoxels, transform.position);
            CurrentHealth = Mathf.Max(0f, CurrentHealth - ramDamage);
            CheckBossBodyDestroyed();
            VoxelScorePopup.Show(transform.position + Vector3.up * (Tuning.healthBarHeightOffset + 0.45f),
                VoxelMissionProgress.GetEnemyRamDamagePoints(ramDamage), VoxelScorePopup.Style.RamDamage, healthBar: healthBar);
            if(healthBar!=null) healthBar.SetHealth(HealthPercent);
            if (CurrentHealth <= 0f)
            {
                ramKillPending = true;
                Explode(transform.position - hitDirection * trafficTuning.impactVoxelDamageSurfaceOffset, hitDirection);
            }
            else if (!stagedSideRam)
            {
                BeginRamResponse(rearImpact, hitDirection);
                target.ApplyRamResponse(rearImpact, hitDirection, Tuning);
            }
            VoxelMissionProgress.ReportEnemyRamDamage(ramDamage, this);
        }

        internal int GetRamVoxelLimit(int requested) => IsBoss
            ? Mathf.Clamp(requested, 0, Mathf.Max(0, bossSettings.maximumVoxelsRemovedPerRam))
            : Mathf.Max(0, requested);

        private int ApplyVoxelDamage(Vector3 hitPoint, Vector3 impactDirection, int voxelCount)
        {
            var candidates = new List<Transform>();
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
                if (renderer.transform != transform && renderer.GetComponentInParent<VoxelEnemyHealthBar>() == null && renderer.GetComponentInParent<VoxelIndestructiblePart>() == null)
                    candidates.Add(renderer.transform);

            DamageParts.Sort(candidates, hitPoint);
            int destroyCount = Mathf.Min(GetRamVoxelLimit(voxelCount), candidates.Count);
            for (int index = 0; index < destroyCount; index++)
            {
                SpawnDebris(candidates[index], impactDirection, DebrisStyle.Ram);
                candidates[index].gameObject.SetActive(false);
            }
            return destroyCount;
        }

        private void ApplyTrackPose()
        {
            if (path == null)
                return;
            VoxelTrackPose pose = path.Evaluate(TrackDistance);
            transform.position = pose.position + pose.right * (laneOffset + sideRamOffset);
            transform.rotation = pose.rotation;
        }

        /// <summary>Returns true for the current and reserved destination lanes while an evasive move is in progress.</summary>
        public bool OccupiesLane(float candidateOffset, float laneWidth)
        {
            float tolerance = laneWidth * 0.25f;
            if (IsPsychoBug)
            {
                float minimum = Mathf.Min(LaneOffset, targetLaneOffset);
                float maximum = Mathf.Max(LaneOffset, targetLaneOffset);
                if (PsychoAttacking && !UsesWindowShotgun)
                {
                    minimum = Mathf.Min(minimum, psychoAttackLane);
                    maximum = Mathf.Max(maximum, psychoAttackLane);
                }
                return candidateOffset >= minimum - tolerance && candidateOffset <= maximum + tolerance;
            }
            return Mathf.Abs(laneOffset - candidateOffset) <= tolerance ||
                Mathf.Abs(targetLaneOffset - candidateOffset) <= tolerance;
        }

        private void TryRequestEvasiveLaneChange()
        {
            if (evasiveChanceRolled || Tuning == null || IsPsychoBug)
                return;

            float damagePercent = 1f - HealthPercent;
            if (damagePercent < Tuning.laneChangeDamagePercent)
                return;

            evasiveChanceRolled = true;
            evasiveLaneChangePending = Random.value <= Tuning.laneChangeChance;
        }

        private void UpdateEvasiveLaneChange()
        {
            if (Tuning == null)
                return;

            bool postDropReady = Time.time >= postDropLaneChangeAt;
            bool settledInLane = Mathf.Abs(laneOffset - targetLaneOffset) < .01f;
            if ((evasiveLaneChangePending || postDropReady) && settledInLane && spawner != null &&
                spawner.TryFindSafeEnemyLane(this, out float safeLaneOffset))
            {
                targetLaneOffset = safeLaneOffset;
                evasiveLaneChangePending = false;
                if (postDropReady) postDropLaneChangeAt = float.PositiveInfinity;
                if (Random.value <= Tuning.laneChangeSpeedBoostChance)
                    laneChangeSpeedBoostUntil = Time.time + Tuning.laneChangeSpeedBoostDuration;
            }

            laneOffset = Mathf.MoveTowards(laneOffset, targetLaneOffset,
                Tuning.laneChangeSpeed * Time.deltaTime);
        }

        private float GetPhaseSpeed()
        {
            float distanceAhead = TrackDistance - target.TrackDistance;
            if (distanceAhead <= Tuning.engageSpeedDistance)
                return engageSpeed;
            if (distanceAhead <= Tuning.approachSpeedDistance)
                return approachSpeed;
            return spawnSpeed;
        }

        private float GetCurrentDriveSpeed()
        {
            bool escaping = Time.time < rearRamEscapeUntil;
            float speed = escaping ? GetRearRamEscapeSpeed(Time.deltaTime) :
                Time.time < speedMatchUntil ? target.CurrentSpeed : GetPhaseSpeed();
            if (!escaping && Time.time < laneChangeSpeedBoostUntil)
                speed *= 1f + Tuning.laneChangeSpeedBoostMultiplier;
            if (rearImpactBounceStartedAt >= 0f && Time.time - rearImpactBounceStartedAt < .35f)
                speed = Mathf.Max(speed, Mathf.Lerp(rearContact.BounceSpeed, speed,
                    Mathf.Clamp01((Time.time - rearImpactBounceStartedAt) / .35f)));
            // A surviving ram victim must keep driving when the player brakes to a stop.
            return Mathf.Max(speed, Mathf.Max(0f, Tuning.minimumDrivingSpeed));
        }

        private void ResolveRearContact()
        {
            if (!rearContact.Active || VoxelPauseMenu.IsPaused || target == null || target.IsDestroyed || Time.timeScale <= 0f) return;
            if (hasBeenRammed) { rearContact.ResolveWreck(transform); return; }
            float distance = TrackDistance;
            if (rearContact.Resolve(LaneOffset, ref distance))
            {
                if (IsPsychoBug)
                {
                    // Keep the Bug's existing traffic clearance when the boost pushes from behind.
                    float seconds = Mathf.Max(.001f, Time.deltaTime);
                    float requested = distance - TrackDistance;
                    float safe = Mathf.Max(0f, LimitPsychoStepSpeed(requested / seconds, seconds)) * seconds;
                    if (safe < requested)
                    {
                        distance = TrackDistance + safe;
                        rearContact.HoldPlayerBehind(distance);
                    }
                }
                trackDistance = distance - rearRamForwardOffset;
                ApplyTrackPose();
            }
            previousCollisionRelative = target.CollisionTrackPosition - new Vector2(LaneOffset, TrackDistance);
        }

        private void AddRearImpactVelocity()
        {
            Vector3 forward = path != null ? path.Evaluate(TrackDistance).forward : Vector3.forward;
            velocity += forward * Mathf.Max(0f, rearContact.BounceSpeed - Vector3.Dot(velocity, forward));
        }

        private float GetRearRamEscapeSpeed(float seconds)
        {
            float escapeSpeed = Mathf.Max(Mathf.Max(0f, Tuning.minimumDrivingSpeed),
                target.EffectiveTopSpeed * Mathf.Max(0f, Tuning.rearRamEscapeSpeedMultiplier));
            // Do not brake an enemy already travelling faster, or multiply this burst by an evasive burst.
            return Mathf.Max(currentSpeed, Mathf.MoveTowards(currentSpeed, escapeSpeed,
                Mathf.Max(0f, Tuning.rearRamEscapeAcceleration) * Mathf.Max(0f, seconds)));
        }

        private bool IsRearImpact(Vector3 playerToEnemyDirection)
        {
            float forward = Vector3.Dot(playerToEnemyDirection, transform.forward);
            float lateral = Mathf.Abs(Vector3.Dot(playerToEnemyDirection, transform.right));
            return forward > lateral;
        }

        private void BeginRamResponse(bool rearImpact, Vector3 playerToEnemyDirection)
        {
            speedMatchUntil = Mathf.Max(speedMatchUntil, Time.time + Tuning.playerRamSpeedMatchDuration);
            if (rearImpact)
            {
                if (!IsBoss && !IsPsychoBug && Tuning.rearRamEscapeSpeedMultiplier > 0f && Tuning.rearRamEscapeDuration > 0f)
                    rearRamEscapeUntil = Time.time + Tuning.rearRamEscapeDuration;
                rearRamPushDistance = Tuning.rearRamEnemyForwardPushDistance;
                rearRamPushDuration = Tuning.rearRamEnemyForwardPushDuration;
                rearRamPushEasing = Tuning.rearRamEnemyForwardPushEasing;
                rearRamPushStartedAt = Time.time;
                rearRamForwardOffset = 0f;
                return;
            }

            float side = Mathf.Sign(Vector3.Dot(playerToEnemyDirection, transform.right));
            sideRamOffsetStart = side * Tuning.sideRamEnemyLaneShiftDistance;
            if (IsPsychoBug)
            {
                Vector2 start = new(LaneOffset, TrackDistance);
                Vector2 recoil = new(laneOffset + sideRamOffsetStart, TrackDistance);
                sideRamOffsetStart = Mathf.Lerp(sideRamOffset, sideRamOffsetStart, GetPsychoTrafficStepFraction(start, recoil, 0f));
            }
            sideRamOffset = sideRamOffsetStart;
            sideRamDuration = Tuning.sideRamEnemyLaneShiftDuration;
            sideRamEasing = Tuning.sideRamEnemyLaneShiftEasing;
            sideRamStartedAt = Time.time;
        }

        private void UpdateRamResponse()
        {
            if (rearRamPushStartedAt >= 0f)
            {
                float progress = rearRamPushDuration <= 0.001f ? 1f :
                    Mathf.Clamp01((Time.time - rearRamPushStartedAt) / rearRamPushDuration);
                rearRamForwardOffset = Mathf.Lerp(0f, rearRamPushDistance,
                    VoxelEasing.Evaluate(rearRamPushEasing, progress));
                if (progress >= 1f)
                {
                    trackDistance += rearRamPushDistance;
                    rearRamForwardOffset = 0f;
                    rearRamPushStartedAt = -1f;
                }
            }

            if (sideRamStartedAt < 0f)
                return;

            float sideProgress = sideRamDuration <= .001f ? 1f :
                Mathf.Clamp01((Time.time - sideRamStartedAt) / sideRamDuration);
            sideRamOffset = Mathf.Lerp(sideRamOffsetStart, 0f, VoxelEasing.Evaluate(sideRamEasing, sideProgress));
            if (sideProgress >= 1f)
                sideRamStartedAt = -1f;
        }

        private void RotateWheels()
        {
            foreach (Transform child in modelWheels)
                child.Rotate(Vector3.right, currentSpeed * trafficTuning.wheelSpinDegreesPerUnit * Time.deltaTime, Space.Self);
        }

        private void ApplyBlackPaint()
        {
            foreach (var renderer in GetComponentsInChildren<MeshRenderer>())
            {
                bool isPaint = renderer.sharedMaterial == VoxelRacerBootstrap.ObstacleCarPaintMaterial;
                bool isTrim = renderer.sharedMaterial == VoxelRacerBootstrap.ObstacleCarTrimMaterial;
                if (!isPaint && !isTrim)
                    continue;

                Color colour = isPaint
                    ? new Color(0.025f, 0.025f, 0.03f)
                    : new Color(0.34f, 0.37f, 0.42f);
                var properties = new MaterialPropertyBlock();
                renderer.GetPropertyBlock(properties);
                properties.SetColor("_BaseColor", colour);
                properties.SetColor("_Color", colour);
                renderer.SetPropertyBlock(properties);
            }
        }

        private void SpawnDebris(Transform source, Vector3 impactDirection, DebrisStyle style, Vector3 inheritedVelocity = default)
        {
            if (!Application.isPlaying) return;
            float scale;
            float forwardForceMin;
            float forwardForceMax;
            float upwardForce;
            float spreadForce;
            float lifetime;
            if (style == DebrisStyle.Weapon)
            {
                scale = Tuning.weaponDebrisScale;
                forwardForceMin = Tuning.weaponDebrisForwardForceMin;
                forwardForceMax = Tuning.weaponDebrisForwardForceMax;
                upwardForce = Tuning.weaponDebrisUpwardForce;
                spreadForce = Tuning.weaponDebrisSpreadForce;
                lifetime = Tuning.weaponDebrisLifetime;
            }
            else if (style == DebrisStyle.Ram)
            {
                scale = Tuning.ramDebrisScale;
                forwardForceMin = Tuning.ramDebrisForwardForceMin;
                forwardForceMax = Tuning.ramDebrisForwardForceMax;
                upwardForce = Tuning.ramDebrisUpwardForce;
                spreadForce = Tuning.ramDebrisSpreadForce;
                lifetime = Tuning.ramDebrisLifetime;
            }
            else
            {
                scale = Tuning.explosionDebrisScale;
                forwardForceMin = Tuning.explosionForwardForceMin;
                forwardForceMax = Tuning.explosionForwardForceMax;
                upwardForce = Tuning.explosionUpwardForce;
                spreadForce = Tuning.explosionSpreadForce;
                lifetime = Tuning.explosionDebrisLifetime;
            }

            var debris = GameObject.CreatePrimitive(PrimitiveType.Cube);
            debris.name = "Enemy Car Damage Voxel";
            debris.transform.position = source.position + impactDirection.normalized * 0.25f + Random.insideUnitSphere * 0.16f;
            debris.transform.rotation = Random.rotation;
            var sourceRenderer = source.GetComponent<MeshRenderer>();
            debris.transform.localScale = VoxelDebris.GetSourceSize(sourceRenderer) * scale;
            var debrisRenderer = debris.GetComponent<MeshRenderer>();
            debrisRenderer.sharedMaterial = sourceRenderer.sharedMaterial;
            var colourOverrides = new MaterialPropertyBlock();
            sourceRenderer.GetPropertyBlock(colourOverrides);
            debrisRenderer.SetPropertyBlock(colourOverrides);
            Destroy(debris.GetComponent<BoxCollider>());
            Vector3 burst = impactDirection.normalized * Random.Range(forwardForceMin, forwardForceMax)
                + Random.insideUnitSphere * spreadForce + Vector3.up * upwardForce;
            debris.AddComponent<VoxelDebris>().Launch(burst + inheritedVelocity, lifetime);
        }
    }
}
