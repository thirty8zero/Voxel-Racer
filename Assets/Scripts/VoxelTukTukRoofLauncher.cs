using UnityEngine;

namespace VoxelRacer
{
    public enum VoxelRoofLauncherPhase { Stowed, Opening, Rising, Ready, AfterShot, Lowering, Closing, RaisingHealthBar, LoweringHealthBar }

    /// <summary>Saved model articulation, armed only by the grounded enemy's Configure path.</summary>
    [DefaultExecutionOrder(650)]
    public sealed class VoxelTukTukRoofLauncher : MonoBehaviour
    {
        public Transform leftDoor, rightDoor, lift, muzzle, liftRod;
        public ParticleSystem launchBurst;
        public MeshRenderer[] launcherPieces;
        public Vector3 stowedPosition = new Vector3(0, 1.94f, -.59f);
        public float liftHeight = 1.02f;
        public float doorAngle = 110;
        public VoxelRoofLauncherPhase Phase { get; private set; }
        public int ShotsFired { get; private set; }
        public int ChanceChecks { get; private set; }
        public VoxelMissileProjectile LastMissile { get; private set; }
        public bool IsConfigured => enemy != null && settings != null;
        private VoxelEnemyCar enemy;
        private VoxelCarController player;
        private EndlessVoxelRoad road;
        private VoxelRoofMissileTuning settings;
        private VoxelLandingBounce landing;
        private Transform healthBar;
        private Vector3 normalHealthBarPosition;
        private bool landingChecked;
        private float clock, nextCheck, phaseTime;

        public void Configure(VoxelEnemyCar owner, VoxelCarController target, EndlessVoxelRoad path, VoxelRoofMissileTuning tuning)
        {
            enemy = owner; player = target; road = path; settings = tuning;
            healthBar = owner.GetComponentInChildren<VoxelEnemyHealthBar>(true)?.transform;
            if (healthBar != null) normalHealthBarPosition = healthBar.localPosition;
            clock = phaseTime = 0; nextCheck = Mathf.Max(0, tuning.initialDelay);
            ShotsFired = ChanceChecks = 0; landingChecked = false; Stow();
        }
        private void LateUpdate()
        {
            if (enemy != null && enemy.isActiveAndEnabled) Advance(Time.deltaTime);
        }
        public void Advance(float seconds)
        {
            if (VoxelPauseMenu.IsPaused || seconds <= 0 || !IsConfigured) return;
            if (!enemy.IsDrivingEnemy || player == null || player.IsDestroyed || !settings.attackEnabled ||
                VoxelMissionProgress.Active?.IsComplete == true || VoxelMissionProgress.Active?.IsFailed == true)
            { Stow(); return; }
            if (VoxelStartCountdown.Active != null && !VoxelStartCountdown.Active.IsComplete) return;
            clock += seconds;
            if (Phase == VoxelRoofLauncherPhase.Stowed)
            {
                if (clock < nextCheck) return;
                nextCheck = clock + Mathf.Max(.1f, settings.fireInterval);
                if (!landingChecked) { landing = enemy.GetComponent<VoxelLandingBounce>(); landingChecked = true; }
                if (landing != null && landing.IsBouncing || !Eligible() || !CanFire()) return;
                ChanceChecks++;
                if (settings.fireChance <= 0 || settings.fireChance < 1 && Random.value >= settings.fireChance) return;
                Phase = VoxelRoofLauncherPhase.RaisingHealthBar; phaseTime = 0;
            }
            if (!CanFire()) { Stow(); return; }
            // Consume each phase boundary exactly, including at low frame rates.
            float remaining = seconds;
            for (int boundary = 0; boundary < 10 && remaining > 0; boundary++)
            {
                float duration = Duration(Phase);
                float step = Mathf.Min(remaining, Mathf.Max(0, duration - phaseTime));
                phaseTime += step; remaining -= step;
                Present(Phase, duration > 0 ? phaseTime / duration : 1);
                if (phaseTime + .00001f < duration) break;
                phaseTime = 0;
                if (Phase == VoxelRoofLauncherPhase.Ready)
                {
                    // A lane change/ram during the warning can cancel this shot.
                    if (Eligible()) Fire();
                    Phase = VoxelRoofLauncherPhase.AfterShot;
                }
                else if (Phase == VoxelRoofLauncherPhase.RaisingHealthBar) Phase = VoxelRoofLauncherPhase.Opening;
                else if (Phase == VoxelRoofLauncherPhase.Closing) Phase = VoxelRoofLauncherPhase.LoweringHealthBar;
                else if (Phase == VoxelRoofLauncherPhase.LoweringHealthBar) { Phase = VoxelRoofLauncherPhase.Stowed; break; }
                else Phase++;
            }
        }
        private bool Eligible()
        {
            float gap = enemy.TrackDistance - player.CollisionTrackPosition.y;
            float laneWidth = road != null ? road.roadWidth / Mathf.Max(1, road.laneCount) : player.laneWidth;
            float lane = Mathf.Round(enemy.LaneOffset / laneWidth + ((road != null ? road.laneCount : player.laneCount) - 1) * .5f);
            float centre = (lane - ((road != null ? road.laneCount : player.laneCount) - 1) * .5f) * laneWidth;
            return gap >= Mathf.Max(0, settings.minimumPlayerDistance) && gap <= settings.maximumPlayerDistance &&
                Mathf.Abs(enemy.LaneOffset - centre) < .08f && settings.missilePrefab != null;
        }
        public bool CanFire()
        {
            if (muzzle == null || lift == null || !lift.gameObject.activeInHierarchy || launcherPieces == null || launcherPieces.Length == 0) return false;
            foreach (var piece in launcherPieces) if (piece == null || !piece.enabled || !piece.gameObject.activeInHierarchy) return false;
            return true;
        }
        private float Duration(VoxelRoofLauncherPhase phase) => phase switch
        {
            VoxelRoofLauncherPhase.RaisingHealthBar or VoxelRoofLauncherPhase.LoweringHealthBar => Mathf.Max(.01f, settings.healthBarMoveDuration),
            VoxelRoofLauncherPhase.Opening => Mathf.Max(.05f, settings.doorOpeningDuration),
            VoxelRoofLauncherPhase.Rising => Mathf.Max(.05f, settings.launcherRiseDuration),
            VoxelRoofLauncherPhase.Ready => Mathf.Max(0, settings.readyDuration),
            VoxelRoofLauncherPhase.AfterShot => Mathf.Max(0, settings.afterShotDuration),
            VoxelRoofLauncherPhase.Lowering => Mathf.Max(.05f, settings.launcherLowerDuration),
            VoxelRoofLauncherPhase.Closing => Mathf.Max(.05f, settings.doorClosingDuration),
            _ => 0
        };
        private void Fire()
        {
            LastMissile = VoxelMissileProjectile.CreateHostile(muzzle.position, enemy, player, road, settings);
            if (LastMissile == null) return;
            ShotsFired++;
            if (launchBurst != null) { launchBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear); launchBurst.Play(true); }
        }
        public void Present(VoxelRoofLauncherPhase phase, float progress)
        {
            float t = Mathf.SmoothStep(0, 1, Mathf.Clamp01(progress));
            bool closed = phase == VoxelRoofLauncherPhase.Stowed || phase == VoxelRoofLauncherPhase.RaisingHealthBar || phase == VoxelRoofLauncherPhase.LoweringHealthBar;
            float doors = closed ? 0 : phase == VoxelRoofLauncherPhase.Opening ? t : phase == VoxelRoofLauncherPhase.Closing ? 1 - t : 1;
            float rise = phase == VoxelRoofLauncherPhase.Rising ? t : phase == VoxelRoofLauncherPhase.Lowering ? 1 - t :
                phase == VoxelRoofLauncherPhase.Ready || phase == VoxelRoofLauncherPhase.AfterShot ? 1 : 0;
            if (leftDoor != null) leftDoor.localRotation = Quaternion.Euler(0, 0, doorAngle * doors);
            if (rightDoor != null) rightDoor.localRotation = Quaternion.Euler(0, 0, -doorAngle * doors);
            if (lift != null) lift.localPosition = stowedPosition + Vector3.up * (liftHeight * rise);
            if (healthBar != null)
            {
                float blend = phase == VoxelRoofLauncherPhase.Stowed ? 0 : phase == VoxelRoofLauncherPhase.RaisingHealthBar ? t :
                    phase == VoxelRoofLauncherPhase.LoweringHealthBar ? 1 - t : 1;
                var position = normalHealthBarPosition;
                position.y = Mathf.Lerp(position.y, Mathf.Max(position.y, settings.raisedHealthBarHeight), blend);
                healthBar.localPosition = position;
            }
            if (liftRod != null)
            {
                float bottom = 1.76f, top = stowedPosition.y + liftHeight * rise;
                liftRod.localPosition = new Vector3(0, (bottom + top) * .5f, stowedPosition.z);
                liftRod.localScale = new Vector3(.13f, top - bottom, .16f);
            }
        }
        public void Stow()
        {
            Phase = VoxelRoofLauncherPhase.Stowed; phaseTime = 0; Present(Phase, 0);
            if (launchBurst != null) launchBurst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        private void OnDisable() => Stow();
    }
}
