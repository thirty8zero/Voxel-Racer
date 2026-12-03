using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class VoxelEnemyCar
    {
        private VoxelWindowShotgun windowShotgun;
        private int shotgunSide;
        private bool shotgunPending;
        private bool shotgunEscaping;
        private Vector3 shotgunAim;
        private readonly Vector3[] shotgunEnds = new Vector3[5];
        private RaycastHit[] shotgunHits = new RaycastHit[32];
        public bool UsesWindowShotgun => IsPsychoBug && Psycho.sideAttack == VoxelEnemySideAttack.WindowShotgun;
        public bool IsShotgunEscaping => UsesWindowShotgun && shotgunEscaping;
        private float ShotgunEscapeLead => Mathf.Max(Psycho.recoveryDistanceAhead, PsychoCollisionSize.y + Psycho.trafficClearance);

        private float GetShotgunEscapeSpeed(float playerDistance, float seconds)
        {
            float remaining = Mathf.Max(0, ShotgunEscapeLead - (TrackDistance - playerDistance));
            float braking = Mathf.Max(.1f, Psycho.braking);
            // Keep enough room to shed the relative speed after this whole step,
            // including a long frame. Match the player as the lead point approaches.
            float step = braking * seconds;
            float closing = Mathf.Min(Mathf.Max(.1f, Psycho.shotgunEscapeClosingSpeed),
                Mathf.Sqrt(step * step + 2 * braking * remaining) - step);
            return Mathf.Max(0, target.CurrentSpeed) + closing;
        }

        private void CompleteShotgunEscape()
        {
            // Check the final swept-safe position, after both cars' drive steps.
            if (PsychoLeadEscaping && psychoPhaseTime >= Mathf.Max(0, Psycho.recoveryDuration) &&
                (!IsBehindPlayerEscaping || (PsychoSettled && !PsychoBehindOverlapsPlayerLane)) &&
                TrackDistance - target.CollisionTrackPosition.y >= ShotgunEscapeLead - .1f)
            {
                shotgunEscaping = false;
                psychoBehindEscaping = psychoBehindRouteReady = false;
                SetPsychoPhase(PsychoBugPhase.Hunting);
            }
        }

        private void BeginWindowShotgun()
        {
            shotgunSide = target.CollisionTrackPosition.x < laneOffset ? -1 : 1;
            // Snapshot the side/aim at warning time. Moving ahead, braking or changing
            // lane during extension can dodge the blast; it never homes after warning.
            var muzzle = windowShotgun != null ? windowShotgun.Muzzle(shotgunSide) : null;
            // Aim through the cabin/body mass rather than the lowest outer tyre
            // returned by a ground-height collision-surface query.
            Vector3 aimAt = target.transform.position + target.transform.up * .8f;
            Vector3 origin = muzzle != null ? muzzle.position : transform.position + Vector3.up * 2.1f;
            // The barrel will travel 0.62m sideways while deploying.
            origin += transform.right * (shotgunSide * .62f);
            shotgunAim = transform.InverseTransformDirection((aimAt - origin).normalized);
            shotgunPending = false;
        }
        private void UpdateWindowShotgun(float seconds)
        {
            if (windowShotgun == null || !UsesWindowShotgun) return;
            if (VoxelPauseMenu.IsPaused || target == null || target.IsDestroyed ||
                VoxelMissionProgress.Active?.IsComplete == true || VoxelMissionProgress.Active?.IsFailed == true) return;
            if (!IsDrivingEnemy) { shotgunPending = false; windowShotgun.Stow(); return; }
            bool extending = PsychoPhase == PsychoBugPhase.Warning;
            windowShotgun.Present(shotgunSide, extending ? Mathf.Clamp01(psychoPhaseTime /
                Mathf.Max(.1f, Psycho.shotgunExtensionDuration)) : 0, transform.TransformDirection(shotgunAim),
                seconds, Psycho.shotgunRetractionDuration);
            if (!shotgunPending || !extending) return;
            shotgunPending = false;
            bool fired = windowShotgun.CanFire(shotgunSide);
            if (fired) FireWindowShotgun();
            FinishPsychoAttack();
            // Retraction and the first escape acceleration step run together on
            // the next frame. Recovery time never delays the start of this escape.
            shotgunEscaping = fired;
        }
        private void FireWindowShotgun()
        {
            var muzzle = windowShotgun.Muzzle(shotgunSide);
            Vector3 start = muzzle.position, aim = transform.TransformDirection(shotgunAim).normalized;
            bool hitPlayer = false; Vector3 playerPoint = default; float nearestPlayer = float.PositiveInfinity;
            for (int ray = 0; ray < shotgunEnds.Length; ray++)
            {
                Vector3 direction = Quaternion.AngleAxis((ray - 2) * Psycho.shotgunSpreadAngle * .5f, transform.up) * aim;
                float distance = Mathf.Max(.1f, Psycho.shotgunRange);
                int count;
                while ((count = Physics.RaycastNonAlloc(start, direction, shotgunHits, distance, ~0, QueryTriggerInteraction.Ignore)) == shotgunHits.Length)
                    shotgunHits = new RaycastHit[shotgunHits.Length * 2];
                for (int i = 0; i < count; i++)
                {
                    var obstacle = shotgunHits[i];
                    if (obstacle.collider == null || obstacle.collider.transform.IsChildOf(transform) ||
                        obstacle.collider.GetComponentInParent<VoxelCarController>() == target) continue;
                    distance = Mathf.Min(distance, obstacle.distance);
                }
                if (target.TryFindHostileProjectileHit(start, direction, distance, out var point, out float along))
                {
                    distance = along;
                    if (along < nearestPlayer) { hitPlayer = true; playerPoint = point; nearestPlayer = along; }
                }
                shotgunEnds[ray] = start + direction * distance;
            }
            windowShotgun.Flash(shotgunSide, shotgunEnds);
            if (!hitPlayer) return;
            int previousDamage = target.damageVoxelsPerHit;
            try
            {
                int minimum = Mathf.Max(0, Psycho.shotgunDamageMin);
                target.damageVoxelsPerHit = Random.Range(minimum, Mathf.Max(minimum, Psycho.shotgunDamageMax) + 1);
                if (target.damageVoxelsPerHit > 0) target.ApplyDamage(playerPoint, aim, Tuning.displayName + " window shotgun");
            }
            finally { target.damageVoxelsPerHit = previousDamage; }
        }
    }
}
