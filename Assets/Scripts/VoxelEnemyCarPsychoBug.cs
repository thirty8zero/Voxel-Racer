using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    public enum PsychoBugPhase { PositioningForShot, Exposed, Hunting, Aligning, Warning, Slamming, Recovering, Staggered, Repositioning }

    public sealed partial class VoxelEnemyCar
    {
        public bool IsPsychoBug => (!IsBoss && Tuning != null && Tuning.psychoBug != null) || IsBichoPsychoPhase;
        public PsychoBugPhase PsychoPhase { get; private set; }
        public float DriveSpeed => currentSpeed;
        public bool IsDrivingEnemy => Tuning != null && IsDrivingTraffic && CurrentHealth > 0;
        private VoxelPsychoBugTuning Psycho => IsBichoPsychoPhase ? bichoBodyBehaviour : Tuning.psychoBug;
        private float psychoClock, psychoPhaseTime, psychoNextDecision, psychoNextScan, psychoNextAttack;
        private float psychoNextTrafficDecision;
        private float psychoCruiseSpeedMultiplier;
        private float psychoExposureDeadline, psychoExposureDuration, psychoAlignedTime;
        private float psychoWarningLane, psychoAttackLane, psychoAttackSpeed, psychoRecoveryLane;
        private float psychoEvasionAt = float.PositiveInfinity, psychoNextEvasion, psychoEscapeUntil;
        private bool psychoRamApplied, psychoFeint;
        private float psychoLaneOrigin, psychoAlignmentBestGap;
        private bool psychoClearingLane;
        private readonly List<MonoBehaviour> psychoTraffic = new();

        private void ConfigurePsychoBug()
        {
            if (!IsPsychoBug) return;
            float minimumCruise = Mathf.Max(0f, Psycho.minimumCruiseSpeedMultiplier);
            float maximumCruise = Mathf.Max(minimumCruise, Psycho.maximumCruiseSpeedMultiplier);
            // Match ordinary phase speeds: one roll per configured enemy, never
            // per frame. Fixed ranges preserve the previous gameplay RNG sequence.
            psychoCruiseSpeedMultiplier = maximumCruise > minimumCruise
                ? Random.Range(minimumCruise, maximumCruise) : minimumCruise;
            psychoClock = psychoNextDecision = psychoNextScan = psychoNextTrafficDecision = 0;
            psychoNextAttack = Mathf.Max(0, Psycho.minimumAttackCooldown);
            windowShotgun = UsesWindowShotgun ? GetComponentInChildren<VoxelWindowShotgun>(true) : null;
            shotgunPending = false;
            shotgunEscaping = false;
            psychoBehindEscaping = psychoBehindRouteReady = false;
            windowShotgun?.Stow();
            // Roll once, rather than retrying the opening chance on every decision tick.
            // Both deliberate and opportunistic attacks share this deadline.
            bool openingRam = UsesWindowShotgun || Psycho.initialRamChance >= 1 ||
                (Psycho.initialRamChance > 0 && Random.value < Psycho.initialRamChance);
            if (!openingRam)
                psychoNextAttack = Mathf.Max(psychoNextAttack, Mathf.Max(0, Psycho.initialRamDelay));
            if (UsesWindowShotgun) psychoNextAttack = Mathf.Max(0, Psycho.initialRamDelay);
            psychoEvasionAt = float.PositiveInfinity; psychoNextEvasion = psychoEscapeUntil = 0;
            psychoLaneOrigin = NearestPsychoLane(laneOffset); psychoClearingLane = false;
            ResetPsychoExposureDeadline();
            // A non-ram opening keeps normal independent cruising and traffic reactions.
            SetPsychoPhase(PsychoBugPhase.Hunting);
        }

        private void ResetPsychoExposureDeadline() => psychoExposureDeadline = psychoClock + Mathf.Max(0, Psycho.maximumTimeBetweenShootingWindows);
        private void SetPsychoPhase(PsychoBugPhase phase)
        {
            PsychoPhase = phase; psychoPhaseTime = psychoAlignedTime = 0;
            if (phase == PsychoBugPhase.Aligning)
                psychoAlignmentBestGap = Mathf.Abs(TrackDistance - target.CollisionTrackPosition.y);
        }
        private void FinishPsychoAttack(bool staggered = false)
        {
            shotgunPending = false;
            shotgunEscaping = false;
            psychoBehindEscaping = psychoBehindRouteReady = false;
            psychoNextAttack = Mathf.Max(psychoNextAttack, psychoClock + Random.Range(Mathf.Max(0, Psycho.minimumAttackCooldown),
                Mathf.Max(Psycho.minimumAttackCooldown, Psycho.maximumAttackCooldown)));
            // Recover to the lane occupied before the attack, never to the player's live lane.
            targetLaneOffset = psychoRecoveryLane = PsychoAttacking ? psychoRecoveryLane : NearestPsychoLane(laneOffset);
            SetPsychoPhase(staggered ? PsychoBugPhase.Staggered : PsychoBugPhase.Recovering);
        }

        private float PsychoLaneWidth => path != null ? path.roadWidth / Mathf.Max(1, path.laneCount) : 3f;
        private int PsychoRoadLaneCount => path != null ? Mathf.Max(1, path.laneCount) : 4;
        // The large boss uses centres of two-lane pairs, while ordinary Bugs use single lanes.
        private int PsychoLaneCount => IsBichoPsychoPhase ? Mathf.Max(1, PsychoRoadLaneCount - 1) : PsychoRoadLaneCount;
        private float PsychoLane(int index) => (index - (PsychoLaneCount - 1) * .5f) * PsychoLaneWidth;
        private float NearestPsychoLane(float offset) => PsychoLane(Mathf.Clamp(
            Mathf.RoundToInt(offset / PsychoLaneWidth + (PsychoLaneCount - 1) * .5f), 0, PsychoLaneCount - 1));
        private bool PsychoSettled => Mathf.Abs(laneOffset - targetLaneOffset) < .04f && Mathf.Abs(sideRamOffset) < .04f;
        private bool PsychoAttacking => PsychoPhase == PsychoBugPhase.Warning || PsychoPhase == PsychoBugPhase.Slamming;
        // Boss tuning's generic width already includes a player margin. Use the model's
        // actual half-width here before adding the Psycho controller's player envelope.
        private Vector2 PsychoCollisionSize => new((IsBichoPsychoPhase ? bossLaneWidth * .9f : Tuning.collisionHalfWidth) + Psycho.playerCollisionHalfWidth,
            Tuning.collisionHalfLength + Psycho.playerCollisionHalfLength);
        private float PsychoAlignmentMinimum => Mathf.Max(0, Mathf.Max(Psycho.minimumRamSpeed, Psycho.minimumAlignmentSpeed));
        private bool PsychoCanApproach => target.CurrentSpeed >= PsychoAlignmentMinimum &&
            (Psycho.repositionDistanceAhead <= 0f || !target.IsBraking);
        private bool PsychoFastRamReturn => Psycho.fastRamReturn && PsychoPhase == PsychoBugPhase.Aligning &&
            PsychoSettled && PsychoCanApproach;
        private float PsychoReverseLimit => PsychoFastRamReturn ? Mathf.Max(0, Psycho.ramReturnClosingSpeed - target.CurrentSpeed) :
            Psycho.allowReverse ? Mathf.Max(0, Psycho.maximumReverseSpeed) : 0f;
        internal bool IsPsychoTrafficPeer(EndlessVoxelRoad road, Transform parent) =>
            IsPsychoBug && IsDrivingEnemy && path == road && transform.parent == parent;

        private void UpdatePsychoBugAfterPlayer()
        {
            if (!IsPsychoBug || hasBeenRammed || target == null || VoxelPauseMenu.IsPaused || target.IsDestroyed ||
                VoxelMissionProgress.Active?.IsComplete == true || VoxelMissionProgress.Active?.IsFailed == true ||
                (VoxelStartCountdown.Active != null && !VoxelStartCountdown.Active.IsComplete)) return;
            AdvancePsychoBug(Time.deltaTime);
            ApplyTrackPose();
            RotateWheels();
            UpdateMineLayer();
            CheckVehicleContact();
            UpdateWindowShotgun(Time.deltaTime);
            if (!IsBoss && (TrackDistance < target.TrackDistance - Mathf.Max(0, Psycho.maximumDistanceBehind) ||
                TrackDistance > target.TrackDistance + GetMaximumDistanceAhead())) Destroy(gameObject);
        }

        private void AdvancePsychoBug(float seconds)
        {
            if (seconds <= 0 || !IsPsychoBug) return;
            Vector2 previousPosition = new(LaneOffset, TrackDistance);
            UpdateRamResponse();
            psychoClock += seconds; psychoPhaseTime += seconds;
            if (psychoClock >= psychoNextScan) RefreshPsychoTraffic();
            Vector2 player = target.CollisionTrackPosition;
            // The player has already taken this frame's drive step. Compare both
            // cars at the start of that step before integrating the Bug's motion.
            player.y -= target.CurrentSpeed * seconds;
            if (Mathf.Abs(laneOffset - NearestPsychoLane(laneOffset)) < .04f && !PsychoAttacking)
                psychoLaneOrigin = NearestPsychoLane(laneOffset);
            if (psychoClearingLane && PsychoSettled) psychoClearingLane = false;
            // Traffic safety follows the scan cadence, independently of slower attack/weave decisions.
            bool trafficDecisionDue = psychoClock >= psychoNextTrafficDecision;
            if (trafficDecisionDue) psychoNextTrafficDecision = psychoClock + Mathf.Max(.01f, Psycho.trafficScanInterval);
            bool beganBehindEscape = TryBeginPsychoBehindEscape(player);
            if (IsBehindPlayerEscaping && (trafficDecisionDue || beganBehindEscape)) ChoosePsychoBehindEscapeLane();
            float cruiseSpeed = target.EffectiveTopSpeed * psychoCruiseSpeedMultiplier;
            bool tryingToCruise = PsychoPhase == PsychoBugPhase.Hunting || PsychoPhase == PsychoBugPhase.Repositioning;
            float trafficCruiseSpeed = PsychoPhase == PsychoBugPhase.Repositioning
                ? target.EffectiveTopSpeed * Psycho.maximumSpeedMultiplier : cruiseSpeed;
            bool canChooseTrafficLane = trafficDecisionDue && !psychoClearingLane && (PsychoSettled || PsychoAttacking) &&
                Psycho.weaveThroughTraffic && !IsBehindPlayerEscaping;
            bool needsPass = canChooseTrafficLane && tryingToCruise && LimitPsychoTrafficSpeed(trafficCruiseSpeed) < trafficCruiseSpeed - 1f;
            if (canChooseTrafficLane && (needsPass || !PsychoRouteSafe(targetLaneOffset, false)))
            {
                if (PsychoAttacking || PsychoPhase == PsychoBugPhase.Aligning) FinishPsychoAttack();
                if (PsychoPhase == PsychoBugPhase.Exposed || PsychoPhase == PsychoBugPhase.PositioningForShot)
                { ResetPsychoExposureDeadline(); SetPsychoPhase(PsychoBugPhase.Hunting); }
                ChoosePsychoLane(targetLaneOffset, true);
                // Finish a safe pass even if following distance briefly tightens during the merge.
                if (needsPass && !PsychoSettled) psychoClearingLane = true;
            }
            if (!PsychoAttacking && !PsychoSettled &&
                !(psychoClearingLane ? PsychoExitRouteSafe(targetLaneOffset, keepFollowingGap: false) : PsychoRouteSafe(targetLaneOffset, true)))
                ResolvePsychoBlockedMerge();
            // React before choosing an attack/shot position, so those decisions cannot overwrite
            // the escape lane. Repeated hits do not postpone the already scheduled reaction.
            if (!IsBehindPlayerEscaping && !PsychoAttacking && psychoClock >= psychoEvasionAt)
                BeginPsychoDamageEscape();
            bool escaping = IsBehindPlayerEscaping || psychoClock < psychoEscapeUntil;
            float playerGap = TrackDistance - player.y;
            if (!escaping && Psycho.repositionDistanceAhead > 0f && !PsychoAttacking &&
                PsychoPhase != PsychoBugPhase.Repositioning && PsychoPhase != PsychoBugPhase.Staggered &&
                PsychoPhase != PsychoBugPhase.Recovering)
            {
                bool alongside = Mathf.Abs(playerGap) <= PsychoCollisionSize.y;
                bool lostAttackLane = PsychoPhase == PsychoBugPhase.Aligning &&
                    !IsPsychoRamLane(targetLaneOffset, NearestPsychoLane(player.x));
                bool pacingOutsideRamRange = alongside && PsychoPhase == PsychoBugPhase.Hunting && PsychoSettled &&
                    Psycho.sideRamEnabled && psychoClock >= psychoNextAttack && PsychoCanApproach &&
                    Mathf.Abs(currentSpeed - target.CurrentSpeed) <= Psycho.ramSpeedTolerance &&
                    Mathf.Abs(laneOffset - player.x) > PsychoLaneWidth * PsychoRamLaneRange;
                if ((alongside && target.IsBraking) || lostAttackLane || pacingOutsideRamRange) BeginPsychoReposition();
            }
            // Alignment must never park beside a stopped player, or lock a zero launch speed.
            // A committed attack retains its launch speed when the player brakes, unless the
            // Bug itself is slowed below the configured threshold (for example by traffic).
            if ((PsychoPhase == PsychoBugPhase.Aligning && target.CurrentSpeed < PsychoAlignmentMinimum) ||
                (PsychoAttacking && Psycho.minimumRamSpeed > 0 && currentSpeed < Psycho.minimumRamSpeed))
                FinishPsychoAttack();
            if (!escaping && Psycho.ramOnPassingAlignment && Psycho.sideRamEnabled &&
                PsychoCanApproach &&
                (PsychoPhase == PsychoBugPhase.Hunting || PsychoPhase == PsychoBugPhase.PositioningForShot) &&
                psychoClock >= psychoNextAttack && PsychoSettled && IsPsychoSideAligned(player) && CanReservePsychoAttack())
                SetPsychoPhase(PsychoBugPhase.Aligning);
            float desiredGap;
            switch (PsychoPhase)
            {
                case PsychoBugPhase.PositioningForShot:
                    desiredGap = Mathf.Max(PsychoCollisionSize.y + Psycho.trafficClearance, Psycho.shootingDistanceAhead);
                    if (psychoClock >= psychoNextDecision && PsychoSettled)
                        ChoosePsychoLane(NearestPsychoLane(player.x), false);
                    if (Mathf.Abs(player.x - laneOffset) < (IsBichoPsychoPhase ? PsychoLaneWidth * .5f + .15f : .15f) && PsychoSettled &&
                        Mathf.Abs(TrackDistance - player.y - desiredGap) < 2f)
                    {
                        psychoExposureDuration = Random.Range(Mathf.Max(0, Psycho.minimumShootingDuration),
                            Mathf.Max(Psycho.minimumShootingDuration, Psycho.maximumShootingDuration));
                        SetPsychoPhase(PsychoBugPhase.Exposed);
                    }
                    else if (psychoPhaseTime >= Mathf.Max(.1f, Psycho.shootingPositioningTimeout))
                    {
                        // A blocked shooting lane must not suppress attacks indefinitely.
                        ResetPsychoExposureDeadline(); SetPsychoPhase(PsychoBugPhase.Hunting);
                    }
                    break;
                case PsychoBugPhase.Exposed:
                    desiredGap = Mathf.Max(PsychoCollisionSize.y + Psycho.trafficClearance, Psycho.shootingDistanceAhead);
                    // Hold the lane briefly unless incoming damage triggers an escape.
                    if (psychoPhaseTime >= psychoExposureDuration)
                    {
                        ResetPsychoExposureDeadline(); SetPsychoPhase(PsychoBugPhase.Hunting);
                    }
                    break;
                case PsychoBugPhase.Hunting:
                    desiredGap = 0;
                    if (escaping) break;
                    // Offer an occasional shot when already ahead. Driving away from a
                    // nearby ram opportunity just to manufacture a shot causes long lapses.
                    if (Psycho.shootingWindows && psychoClock >= psychoExposureDeadline &&
                        TrackDistance - player.y >= Mathf.Max(PsychoCollisionSize.y + Psycho.trafficClearance, Psycho.shootingDistanceAhead) - 2f)
                        SetPsychoPhase(PsychoBugPhase.PositioningForShot);
                    else if (psychoClock >= psychoNextDecision && PsychoSettled)
                    {
                        psychoNextDecision = psychoClock + Mathf.Max(.05f, Psycho.decisionInterval);
                        if (!TryBeginPsychoAlignment(player.x) && Psycho.weaveThroughTraffic && Random.value < Psycho.weaveChance)
                            ChoosePsychoLane(laneOffset + (Random.value < .5f ? -1 : 1) * PsychoLaneWidth, false);
                    }
                    break;
                case PsychoBugPhase.Repositioning:
                    desiredGap = Mathf.Max(Psycho.repositionDistanceAhead, PsychoCollisionSize.y + Psycho.trafficClearance);
                    if (playerGap >= desiredGap && PsychoSettled && !TryBeginPsychoAlignment(player.x))
                        SetPsychoPhase(PsychoBugPhase.Hunting);
                    break;
                case PsychoBugPhase.Aligning:
                    // Clear the player's lateral envelope before braking back to level. Otherwise
                    // a merge from the shooting lane can stop halfway when its predicted path closes.
                    desiredGap = PsychoSettled ? 0 : Mathf.Max(PsychoCollisionSize.y + Psycho.trafficClearance, Psycho.shootingDistanceAhead);
                    float alignmentGap = Mathf.Abs(TrackDistance - player.y);
                    // Acceleration, player speed changes or traffic may initially
                    // widen the gap. Measure renewed closing from that point,
                    // rather than timing out before regaining the original lead.
                    if (alignmentGap > psychoAlignmentBestGap) psychoAlignmentBestGap = alignmentGap;
                    if (alignmentGap < psychoAlignmentBestGap - 1f)
                    { psychoAlignmentBestGap = alignmentGap; psychoPhaseTime = 0; }
                    bool aligned = PsychoSettled && IsPsychoSideAligned(player) &&
                        (Psycho.minimumRamSpeed <= 0 || currentSpeed >= Psycho.minimumRamSpeed) &&
                        Mathf.Abs(currentSpeed - target.CurrentSpeed) <= Mathf.Max(.1f, Psycho.ramSpeedTolerance);
                    if (aligned)
                        psychoAlignedTime += seconds;
                    else psychoAlignedTime = 0;
                    if (aligned && psychoAlignedTime >= Mathf.Max(0, Psycho.alignmentHoldDuration) && CanReservePsychoAttack())
                        BeginPsychoRam();
                    else if (psychoPhaseTime >= Mathf.Max(.1f, Psycho.positioningTimeout))
                    {
                        if (Psycho.repositionDistanceAhead > 0f) BeginPsychoReposition();
                        else FinishPsychoAttack();
                    }
                    break;
                case PsychoBugPhase.Warning:
                    desiredGap = 0;
                    if (UsesWindowShotgun)
                    {
                        // Match speed in our own lane while the facing window opens.
                        // The shotgun replaces the lateral lunge entirely.
                        if (!PsychoRouteSafe(psychoWarningLane, false) ||
                            Mathf.Abs(TrackDistance - player.y) > PsychoCollisionSize.y + Psycho.alignmentTolerance ||
                            windowShotgun == null || !windowShotgun.CanFire(shotgunSide)) FinishPsychoAttack();
                        else if (psychoPhaseTime >= Mathf.Max(Psycho.warningDuration, Psycho.shotgunExtensionDuration))
                            shotgunPending = true;
                        break;
                    }
                    // Fixed lane target and launch speed make a boost/lane escape meaningful.
                    float away = Mathf.Sign(psychoWarningLane - psychoAttackLane);
                    float boundary = IsBichoPsychoPhase ? Mathf.Abs(PsychoLane(PsychoLaneCount - 1)) :
                        Mathf.Max(0, (PsychoLaneCount * PsychoLaneWidth) * .5f - Tuning.collisionHalfWidth);
                    float warningEnd = Mathf.Clamp(psychoWarningLane + away * Mathf.Max(0, Psycho.pullAwayDistance), -boundary, boundary);
                    float progress = Mathf.Clamp01(psychoPhaseTime / Mathf.Max(.05f, Psycho.warningDuration));
                    laneOffset = Mathf.Lerp(psychoWarningLane, warningEnd, Mathf.SmoothStep(0, 1, progress));
                    if (!PsychoRouteSafe(laneOffset, false) || Mathf.Abs(TrackDistance - player.y) > PsychoCollisionSize.y + Psycho.alignmentTolerance)
                        FinishPsychoAttack();
                    else if (progress >= 1)
                    {
                        if (psychoFeint || Mathf.Abs(TrackDistance + psychoAttackSpeed * seconds - target.CollisionTrackPosition.y) >
                            Mathf.Max(.1f, Psycho.alignmentTolerance)) FinishPsychoAttack();
                        else SetPsychoPhase(PsychoBugPhase.Slamming);
                    }
                    break;
                case PsychoBugPhase.Slamming:
                    desiredGap = 0;
                    if (Mathf.Abs(TrackDistance - player.y) > Mathf.Max(.1f, Psycho.alignmentTolerance) ||
                        Mathf.Abs(TrackDistance + psychoAttackSpeed * seconds - target.CollisionTrackPosition.y) > Mathf.Max(.1f, Psycho.alignmentTolerance) ||
                        !PsychoRouteSafe(psychoAttackLane, false)) FinishPsychoAttack();
                    else
                    {
                        laneOffset = Mathf.MoveTowards(laneOffset, psychoAttackLane, Mathf.Max(.1f, Psycho.slamSpeed) * seconds);
                        if (psychoPhaseTime >= Mathf.Max(.05f, Psycho.slamTimeout)) FinishPsychoAttack();
                    }
                    break;
                default:
                    desiredGap = Mathf.Max(PsychoCollisionSize.y + Psycho.trafficClearance, Psycho.recoveryDistanceAhead);
                    float duration = PsychoPhase == PsychoBugPhase.Staggered ? Psycho.staggerDuration : Psycho.recoveryDuration;
                    if (!PsychoLeadEscaping && psychoPhaseTime >= Mathf.Max(0, duration))
                        SetPsychoPhase(PsychoBugPhase.Hunting);
                    break;
            }

            bool positioning = PsychoPhase == PsychoBugPhase.Aligning || PsychoPhase == PsychoBugPhase.PositioningForShot ||
                PsychoPhase == PsychoBugPhase.Exposed;
            if (PsychoPhase == PsychoBugPhase.Recovering || PsychoPhase == PsychoBugPhase.Staggered)
                cruiseSpeed += Mathf.Clamp((desiredGap - (TrackDistance - player.y)) * Psycho.positioningResponse, 0, Psycho.positioningSpeed);
            if (PsychoPhase == PsychoBugPhase.Repositioning)
                cruiseSpeed = target.EffectiveTopSpeed * Psycho.maximumSpeedMultiplier;
            float desiredSpeed = PsychoAttacking ? psychoAttackSpeed :
                IsBehindPlayerEscaping ? GetPsychoBehindEscapeSpeed(player.y, seconds) :
                IsShotgunEscaping ? GetShotgunEscapeSpeed(player.y, seconds) :
                PsychoPhase == PsychoBugPhase.Aligning && PsychoSettled ? GetPsychoRamApproachSpeed(TrackDistance - player.y, seconds) :
                positioning ? GetPsychoPositioningSpeed(desiredGap, player.y) :
                Mathf.Clamp(cruiseSpeed, 0, target.EffectiveTopSpeed * Psycho.maximumSpeedMultiplier);
            if (escaping && !PsychoLeadEscaping)
                desiredSpeed = Mathf.Max(desiredSpeed, target.EffectiveTopSpeed * Mathf.Max(0, Psycho.damageEscapeSpeedMultiplier));
            // Shooting windows hold a steady lane, but do not park just because the player has.
            if (!PsychoAttacking && !PsychoLeadEscaping && !PsychoFastRamReturn && !(positioning && Psycho.allowReverse))
            {
                float drivingFloor = Mathf.Min(Mathf.Max(0, Psycho.minimumDrivingSpeed),
                    target.EffectiveTopSpeed * Psycho.maximumSpeedMultiplier);
                // Deliberate ram returns may brake below ordinary cruising speed.
                if (PsychoPhase == PsychoBugPhase.Aligning)
                    drivingFloor = Mathf.Max(0, Psycho.minimumRamSpeed);
                desiredSpeed = Mathf.Max(desiredSpeed, drivingFloor);
            }
            desiredSpeed = LimitPsychoTrafficSpeed(desiredSpeed);
            float rate = desiredSpeed > currentSpeed ? (PsychoLeadEscaping ? Psycho.shotgunEscapeAcceleration : PsychoFastRamReturn ? Psycho.ramReturnAcceleration : Psycho.acceleration) :
                PsychoPhase == PsychoBugPhase.Aligning ? Mathf.Max(Psycho.braking, Psycho.ramReturnBraking) : Psycho.braking;
            currentSpeed = Mathf.MoveTowards(currentSpeed, desiredSpeed, Mathf.Max(0, rate) * seconds);
            // Never use the fail-safe burst to run through the player's car while
            // waiting for the lateral passing corridor to clear.
            if (IsBehindPlayerEscaping && PsychoBehindOverlapsPlayerLane)
                currentSpeed = Mathf.Min(currentSpeed, Mathf.Max(0, target.CurrentSpeed));
            if (PsychoPhase == PsychoBugPhase.Aligning && PsychoSettled && !escaping)
            {
                float gap = TrackDistance - player.y;
                float nextGap = gap + (currentSpeed - target.CurrentSpeed) * seconds;
                // A long frame must not carry a fast return through the alignment point.
                if (gap * nextGap < 0) currentSpeed = target.CurrentSpeed - gap / seconds;
            }
            currentSpeed = LimitPsychoStepSpeed(currentSpeed, seconds);
            if (PsychoAttacking && Psycho.minimumRamSpeed > 0 && currentSpeed < Psycho.minimumRamSpeed)
                FinishPsychoAttack();
            trackDistance += currentSpeed * seconds;

            if (!PsychoAttacking)
            {
                bool routeSafe = psychoClearingLane
                    ? PsychoExitRouteSafe(targetLaneOffset, keepFollowingGap: false) : PsychoRouteSafe(targetLaneOffset, true);
                if (!routeSafe && !PsychoSettled)
                {
                    ResolvePsychoBlockedMerge();
                    routeSafe = psychoClearingLane && PsychoExitRouteSafe(targetLaneOffset, keepFollowingGap: false);
                }
                if (routeSafe)
                    laneOffset = Mathf.MoveTowards(laneOffset, targetLaneOffset, Mathf.Max(.1f, Psycho.laneChangeSpeed) * seconds);
                // Traffic safety has its own cadence even when hunting consumed a combat decision.
                else if (PsychoPhase != PsychoBugPhase.Exposed && PsychoSettled && Psycho.weaveThroughTraffic && trafficDecisionDue)
                    ChoosePsychoLane(targetLaneOffset, true);
            }
            ResolvePsychoTrafficStep(previousPosition, seconds);
            TryBeginPsychoBehindEscape(target.CollisionTrackPosition);
            CompleteShotgunEscape();
        }

        private void BeginPsychoReposition()
        {
            if (PsychoPhase == PsychoBugPhase.Exposed || PsychoPhase == PsychoBugPhase.PositioningForShot)
                ResetPsychoExposureDeadline();
            SetPsychoPhase(PsychoBugPhase.Repositioning);
        }

        private bool TryBeginPsychoAlignment(float playerLane)
        {
            if (!Psycho.sideRamEnabled || !PsychoCanApproach || psychoClock < psychoNextAttack ||
                Random.value >= Psycho.sideRamChance || !TryChoosePsychoSide(playerLane))
                return false;

            SetPsychoPhase(PsychoBugPhase.Aligning);
            return true;
        }

        private float PsychoRamLaneRange => IsBichoPsychoPhase ? 1.6f : 1.3f;
        private bool IsPsychoRamLane(float offset, float playerLane)
        {
            float separation = Mathf.Abs(offset - playerLane);
            return separation >= PsychoCollisionSize.x && separation <= PsychoLaneWidth * PsychoRamLaneRange;
        }

        private bool IsPsychoSideAligned(Vector2 player) =>
            Mathf.Abs(TrackDistance - player.y) <= Mathf.Max(.1f, Psycho.alignmentTolerance) &&
            IsPsychoRamLane(laneOffset, player.x);

        private float GetPsychoPositioningSpeed(float desiredGap, float playerDistance)
        {
            float difference = desiredGap - (TrackDistance - playerDistance);
            float adjustment = Mathf.Clamp(difference * Mathf.Max(.01f, Psycho.positioningResponse) -
                (currentSpeed - target.CurrentSpeed) * Mathf.Max(0, Psycho.positioningDamping),
                -Mathf.Max(0, Psycho.positioningSpeed), Mathf.Max(0, Psycho.positioningSpeed));
            float minimum = Psycho.allowReverse ? -Mathf.Max(0, Psycho.maximumReverseSpeed) : 0;
            // Chase uses normal engine-adjusted top speed as the ceiling, never the boost bonus.
            float maximum = Mathf.Max(0, target.EffectiveTopSpeed) * Mathf.Max(0, Psycho.maximumSpeedMultiplier);
            return Mathf.Clamp(target.CurrentSpeed + adjustment, minimum, maximum);
        }

        private float GetPsychoRamApproachSpeed(float gap, float seconds)
        {
            if (PsychoFastRamReturn)
            {
                // Boss-style relative closing removes forward cruise speed as the return-time limit.
                // Reserve both the current step and the distance needed to regain matched speed.
                float recovery = Mathf.Max(.1f, gap >= 0 ? Psycho.ramReturnAcceleration : Psycho.ramReturnBraking);
                float step = recovery * seconds;
                float closingLimit = Mathf.Max(.1f, Psycho.ramReturnClosingSpeed);
                // Ease off over the authored distance, before the emergency stopping
                // envelope takes over. A square-root profile reaches alignment without
                // a long crawl, and is symmetric for approaches from either direction.
                float slowdownLimit = Psycho.ramReturnSlowdownDistance > 0
                    ? closingLimit * Mathf.Sqrt(Mathf.Clamp01(Mathf.Abs(gap) / Psycho.ramReturnSlowdownDistance))
                    : closingLimit;
                float closing = Mathf.Min(slowdownLimit,
                    Mathf.Abs(gap) * Mathf.Max(.1f, Psycho.ramReturnClosingResponse),
                    Mathf.Sqrt(step * step + 2f * recovery * Mathf.Abs(gap)) - step);
                return Mathf.Clamp(target.CurrentSpeed - Mathf.Sign(gap) * closing, -PsychoReverseLimit,
                    target.EffectiveTopSpeed * Mathf.Max(0, Psycho.maximumSpeedMultiplier));
            }
            if (Psycho.allowReverse) return GetPsychoPositioningSpeed(0, TrackDistance - gap);
            float playerSpeed = target.CurrentSpeed;
            float floor = Mathf.Min(playerSpeed, Mathf.Max(0, Psycho.minimumRamSpeed));
            float returnSpeed = Mathf.Max(floor, playerSpeed * Mathf.Clamp01(Psycho.ramReturnSpeedFraction));
            float room = Mathf.Max(0, Mathf.Abs(gap) - Mathf.Max(.1f, Psycho.alignmentTolerance) * .5f);
            // Reserve this entire drive step as well as the speed-matching distance.
            // The continuous sqrt(2*a*room) envelope brakes too late on long frames:
            // a clipped arrival can still have closing speed and fall through the
            // alignment point on the following frame. Use the actual recovery rate
            // from either side, including ordinary braking when it is stronger.
            float recoveryRate = Mathf.Max(.1f, gap >= 0 ? Psycho.acceleration : Mathf.Max(Psycho.braking, Psycho.ramReturnBraking));
            float recoveryStep = recoveryRate * seconds;
            float relativeSpeed = Mathf.Sqrt(recoveryStep * recoveryStep + 2 * recoveryRate * room) - recoveryStep;
            float speed = gap >= 0 ? playerSpeed - Mathf.Min(playerSpeed - returnSpeed, relativeSpeed) : playerSpeed + relativeSpeed;
            return Mathf.Clamp(speed, floor, target.EffectiveTopSpeed * Mathf.Max(0, Psycho.maximumSpeedMultiplier));
        }

        private void ResolvePsychoBlockedMerge()
        {
            if (IsBehindPlayerEscaping) psychoBehindRouteReady = false;
            float blockedLane = NearestPsychoLane(targetLaneOffset);
            if (PsychoPhase == PsychoBugPhase.Aligning) FinishPsychoAttack();
            if (PsychoPhase == PsychoBugPhase.Exposed || PsychoPhase == PsychoBugPhase.PositioningForShot)
            { ResetPsychoExposureDeadline(); SetPsychoPhase(PsychoBugPhase.Hunting); }
            float best = float.PositiveInfinity;
            for (int lane = 0; lane < PsychoLaneCount; lane++)
            {
                float candidate = PsychoLane(lane);
                if (!PsychoExitRouteSafe(candidate)) continue;
                float score = Mathf.Abs(candidate - laneOffset) + (Mathf.Abs(candidate - blockedLane) < .04f ? PsychoLaneWidth * 2 : 0);
                if (Mathf.Abs(candidate - psychoLaneOrigin) < .04f) score -= .05f;
                if (score >= best) continue;
                best = score; targetLaneOffset = candidate;
            }
            // Commit to a clear centre instead of allowing attack/weave decisions
            // to overwrite the recovery route while the car straddles two lanes.
            psychoClearingLane = !float.IsPositiveInfinity(best);
        }

        private void BeginPsychoRam()
        {
            psychoWarningLane = laneOffset; psychoAttackLane = IsBichoPsychoPhase
                ? Mathf.Clamp(target.CollisionTrackPosition.x, PsychoLane(0), PsychoLane(PsychoLaneCount - 1))
                : target.CollisionTrackPosition.x;
            psychoRecoveryLane = targetLaneOffset = NearestPsychoLane(laneOffset);
            // Once the alignment guard admits a near match, remove the last small
            // relative drift before the fixed-speed warning and lateral slam.
            psychoAttackSpeed = Mathf.Abs(currentSpeed - target.CurrentSpeed) <= Mathf.Max(.1f, Psycho.ramSpeedTolerance)
                ? target.CurrentSpeed : currentSpeed;
            currentSpeed = psychoAttackSpeed;
            psychoRamApplied = false; psychoFeint = Random.value < Psycho.feintChance;
            psychoEvasionAt = float.PositiveInfinity;
            SetPsychoPhase(PsychoBugPhase.Warning);
            if (UsesWindowShotgun) BeginWindowShotgun();
        }
        private bool CanReservePsychoAttack()
        {
            int attackers = 0;
            foreach (var enemy in ActiveProjectileTargets)
                if (enemy != this && enemy != null && enemy.target == target && enemy.IsPsychoBug && enemy.IsDrivingEnemy && enemy.PsychoAttacking)
                    attackers++;
            return attackers < Mathf.Max(1, Psycho.maximumSimultaneousRams);
        }
        private bool TryChoosePsychoSide(float playerLane)
        {
            RefreshPsychoTraffic();
            if (IsBichoPsychoPhase)
            {
                float best = float.PositiveInfinity; bool found = false;
                for (int lane = 0; lane < PsychoLaneCount; lane++)
                {
                    float candidate = PsychoLane(lane), separation = Mathf.Abs(candidate - playerLane);
                    if (separation < PsychoCollisionSize.x || !PsychoRouteSafe(candidate, true)) continue;
                    float score = separation + Mathf.Abs(candidate - laneOffset) * .01f;
                    if (score >= best) continue;
                    best = score; targetLaneOffset = candidate; found = true;
                }
                return found;
            }
            float playerLaneCenter = NearestPsychoLane(playerLane);
            float left = playerLaneCenter - PsychoLaneWidth, right = playerLaneCenter + PsychoLaneWidth;
            float first = Mathf.Abs(laneOffset - left) < Mathf.Abs(laneOffset - right) ? left : right;
            float second = first == left ? right : left;
            if (ValidPsychoLane(first) && IsPsychoRamLane(first, playerLaneCenter) && ShotgunSideAvailable(first, playerLaneCenter) && PsychoRouteSafe(first, true))
            { targetLaneOffset = first; return true; }
            if (ValidPsychoLane(second) && IsPsychoRamLane(second, playerLaneCenter) && ShotgunSideAvailable(second, playerLaneCenter) && PsychoRouteSafe(second, true))
            { targetLaneOffset = second; return true; }
            return false;
        }
        private bool ValidPsychoLane(float value) => value >= PsychoLane(0) - .01f && value <= PsychoLane(PsychoLaneCount - 1) + .01f;
        private bool ShotgunSideAvailable(float from, float playerLane) => !UsesWindowShotgun ||
            windowShotgun != null && windowShotgun.CanFire(playerLane < from ? -1 : 1);
        private void ChoosePsychoLane(float goal, bool excludeCurrent)
        {
            // New obstacles may spawn between routine scans. An optional dodge or
            // attack must use the current occupants when committing to a lane.
            RefreshPsychoTraffic();
            psychoNextDecision = psychoClock + Mathf.Max(.05f, Psycho.decisionInterval);
            float best = float.PositiveInfinity;
            for (int lane = 0; lane < PsychoLaneCount; lane++)
            {
                float candidate = PsychoLane(lane);
                if (Mathf.Abs(candidate - laneOffset) > PsychoLaneWidth * 1.25f ||
                    (excludeCurrent && Mathf.Abs(candidate - laneOffset) < .1f) || !PsychoRouteSafe(candidate, true)) continue;
                float score = Mathf.Abs(candidate - goal);
                if (score < best) { best = score; targetLaneOffset = candidate; }
            }
        }

        private void OnPsychoProjectileDamage()
        {
            if (!IsPsychoBug || IsBehindPlayerEscaping || !Psycho.damageEvasion || PsychoAttacking || PsychoPhase == PsychoBugPhase.Staggered ||
                psychoClock < psychoNextEvasion || Random.value >= Psycho.damageEvasionChance) return;
            psychoEvasionAt = Mathf.Min(psychoEvasionAt, psychoClock + Mathf.Max(0, Psycho.damageReactionDelay));
            psychoNextEvasion = psychoEvasionAt + Mathf.Max(0, Psycho.damageEvasionCooldown);
        }
        private void BeginPsychoDamageEscape()
        {
            psychoEvasionAt = float.PositiveInfinity;
            psychoEscapeUntil = psychoClock + Mathf.Max(0, Psycho.damageEscapeDuration);
            if (PsychoPhase == PsychoBugPhase.Exposed || PsychoPhase == PsychoBugPhase.PositioningForShot)
                ResetPsychoExposureDeadline();
            // Preserve a recovery/counter-ram stun rather than shortening it with a projectile.
            if (PsychoPhase != PsychoBugPhase.Recovering && PsychoPhase != PsychoBugPhase.Staggered)
                SetPsychoPhase(PsychoBugPhase.Hunting);
            // Try both sides; choosing the current lane would silently waste a reaction at
            // a road edge or when the random side is occupied. No safe lane means accelerate.
            // Do not consume another random draw for existing behaviour assets (default zero).
            // Keep an already committed merge; holding a lane must not snap or cancel it.
            if (Psycho.damageEscapeHoldLaneChance <= 0f ||
                (Psycho.damageEscapeHoldLaneChance < 1f && Random.value >= Psycho.damageEscapeHoldLaneChance))
                ChoosePsychoLane(laneOffset + (Random.value < .5f ? -1 : 1) * PsychoLaneWidth, true);
        }
        private void OnPsychoPlayerRam()
        {
            if (!IsPsychoBug || !Psycho.playerRamInterrupts) return;
            psychoEvasionAt = float.PositiveInfinity;
            psychoEscapeUntil = 0;
            FinishPsychoAttack(true);
        }
        private void ApplyPsychoRam(Vector2 contact)
        {
            if (UsesWindowShotgun) return;
            if (psychoRamApplied) return;
            psychoRamApplied = true;
            Vector3 enemyDirection = VoxelVehicleCollision.ImpactDirection(contact, target.transform);
            int original = target.damageVoxelsPerHit;
            try
            {
                int minimum = Mathf.Max(0, Psycho.sideRamDamageMin);
                target.damageVoxelsPerHit = Random.Range(minimum, Mathf.Max(minimum, Psycho.sideRamDamageMax) + 1);
                if (target.damageVoxelsPerHit > 0)
                    target.ApplyCollisionDamage(target.GetDamageSurfacePoint(transform.position), -enemyDirection,
                        IsBichoPsychoPhase ? bossSettings.bossName + " side ram" :
                        (Tuning.displayName == "Psycho Bug Enemy" ? "Psycho Bug" : Tuning.displayName) + " side ram", enemyDirection);
                target.ApplyRamResponse(false, enemyDirection, Tuning);
            }
            finally { target.damageVoxelsPerHit = original; }
            nextCollisionTime = Time.time + Mathf.Max(.1f, trafficTuning != null ? trafficTuning.collisionCooldown : .5f);
            FinishPsychoAttack();
            // Traffic can enter the launch lane during the ram. Restore immediate
            // clearance from the player only if the way back is still clear.
            var start = new Vector2(LaneOffset, TrackDistance);
            var recovery = new Vector2(psychoRecoveryLane + sideRamOffset, TrackDistance);
            if (GetPsychoTrafficStepFraction(start, recovery, 0f) >= 1f)
            {
                laneOffset = psychoRecoveryLane;
                ApplyTrackPose();
            }
            previousCollisionRelative = target.CollisionTrackPosition - new Vector2(LaneOffset, TrackDistance);
        }

        private bool PsychoRouteSafe(float destination, bool includePlayer) => PsychoRouteClear(destination, includePlayer, false);
        private void RefreshPsychoTraffic()
        {
            Transform owner = spawner != null ? spawner.transform : transform.parent != null ? transform.parent : transform;
            owner.GetComponentsInChildren(false, psychoTraffic);
            psychoNextScan = psychoClock + Mathf.Max(.01f, Psycho.trafficScanInterval);
        }
        private bool PsychoExitRouteSafe(float destination, bool keepFollowingGap = true) =>
            PsychoRouteClear(destination, true, true, keepFollowingGap);
        private bool PsychoRouteClear(float destination, bool includePlayer, bool laneExitOnly, bool keepFollowingGap = true)
        {
            if(Mathf.Abs(destination-laneOffset)>.04f&&VoxelParachuteArrival.BlocksLane(transform.parent,path,destination,Tuning.collisionHalfWidth))return false;
            float mergeTime = Mathf.Abs(destination - laneOffset) / Mathf.Max(.1f, Psycho.laneChangeSpeed);
            // An aborted merge must clear the lane boundary first. A possible
            // hazard after that move can be handled once settled, rather than
            // reserving two lanes indefinitely because the long forecast is blocked.
            // Reserve usable driving/braking room AFTER the merge, rather than ending the
            // prediction at its endpoint. Slow lateral movement must not consume all look-ahead.
            float onwardSpeed = PsychoTrafficPlanningSpeed;
            float brakingRoomSeconds = onwardSpeed / (2f * Mathf.Max(.01f, Psycho.braking)) + Mathf.Max(.01f, Psycho.trafficScanInterval);
            // Even a settled car needs enough notice to complete a future avoidance lane
            // change before its forward braking limiter has to bring it to a crawl.
            float manoeuvreTime = Mathf.Max(mergeTime, PsychoLaneWidth / Mathf.Max(.1f, Psycho.laneChangeSpeed));
            float horizon = laneExitOnly ? Mathf.Max(.02f, mergeTime) :
                manoeuvreTime + Mathf.Max(.1f, Mathf.Max(Psycho.trafficPredictionSeconds, brakingRoomSeconds));
            if (includePlayer && !PsychoMotionClear(destination, target.CollisionTrackPosition.x, target.CollisionTrackPosition.y,
                    Psycho.playerCollisionHalfWidth, Psycho.playerCollisionHalfLength, target.CurrentSpeed, horizon, 0, laneExitOnly)) return false;
            float clearance = keepFollowingGap ? Psycho.trafficClearance : 0f;
            foreach (var occupant in psychoTraffic)
            {
                if (!TryPsychoOccupant(occupant, out float offset, out float distance, out float width, out float length, out float speed)) continue;
                // A new destination must have a way forward, not merely be clear
                // until the prediction window ends. Do not dodge/attack into a
                // lane with an intact stationary hazard ahead and then stop there.
                // Emergency exits retain their short sweep so a trapped car can
                // still leave an overlap; passed/destroyed hazards do not block.
                bool stationaryHazard = occupant is VoxelFuelDrumObstacle or VoxelObstacle or VoxelPotholeObstacle or VoxelOilSlickObstacle or VoxelRoadMine;
                if (!laneExitOnly && Mathf.Abs(destination - laneOffset) > .04f && stationaryHazard &&
                    Mathf.Abs(destination - offset) < Tuning.collisionHalfWidth + width &&
                    distance - TrackDistance >= -(Tuning.collisionHalfLength + length + Mathf.Max(0f, clearance)))
                    return false;
                // A civilian stopped by traffic can resume its authored phase speed as
                // soon as its leader clears. Preserve its oncoming direction and reserve
                // that closing speed when selecting a lane, even while it is stopped.
                if (occupant is VoxelObstacleCar civilian && !civilian.TravelsWithPlayer)
                {
                    speed = -civilian.MaximumPhaseTravelSpeed;
                    float oncomingHorizon = Mathf.Max(horizon, Psycho.oncomingPredictionSeconds);
                    float closingSpeed = Mathf.Max(onwardSpeed, PsychoDriveSpeedCeiling) - speed;
                    // Reserve the destination until the approaching car has ACTUALLY
                    // passed. A fastest-speed sweep alone can assume it passes before
                    // our merge, although a braking/stopped car still occupies that lane.
                    if (distance >= TrackDistance && Mathf.Abs(destination - offset) < Tuning.collisionHalfWidth + width &&
                        distance - TrackDistance <= Tuning.collisionHalfLength + length + Mathf.Max(0f, clearance) + closingSpeed * oncomingHorizon)
                        return false;
                }
                if (!PsychoMotionClear(destination, offset, distance, width, length, speed, horizon, clearance, laneExitOnly)) return false;
                if (occupant is VoxelEnemyCar enemy && Mathf.Abs(enemy.targetLaneOffset - offset) > .1f &&
                    !PsychoMotionClear(destination, enemy.targetLaneOffset, distance, width, length, speed, horizon, clearance, laneExitOnly)) return false;
            }
            return true;
        }
        private float PsychoDriveSpeedCeiling => PsychoLeadEscaping ? Mathf.Max(target.EffectiveTopSpeed * Psycho.maximumSpeedMultiplier,
            Mathf.Max(0, target.CurrentSpeed) + Mathf.Max(.1f, Psycho.shotgunEscapeClosingSpeed)) : target.EffectiveTopSpeed * Psycho.maximumSpeedMultiplier;
        private float PsychoTrafficPlanningSpeed => PsychoLeadEscaping ? Mathf.Max(currentSpeed, PsychoDriveSpeedCeiling) : Mathf.Max(currentSpeed, target.EffectiveTopSpeed *
            (PsychoPhase == PsychoBugPhase.Repositioning ? Psycho.maximumSpeedMultiplier :
                Mathf.Max(psychoCruiseSpeedMultiplier, psychoClock < psychoEscapeUntil ? Psycho.damageEscapeSpeedMultiplier : 0f)));

        private bool PsychoMotionClear(float destination, float otherLane, float distance, float width, float length, float speed, float horizon, float clearance, bool laneExitOnly)
        {
            float predictionSpeed = currentSpeed;
            if (speed < 0 && distance > TrackDistance)
            {
                // Committing to an obstacle pass must not discard the head-on
                // forecast. Short exit forecasts are only for other hazards.
                horizon = Mathf.Max(horizon, Psycho.oncomingPredictionSeconds);
                predictionSpeed = Mathf.Max(predictionSpeed, PsychoDriveSpeedCeiling);
            }
            float onwardSpeed = laneExitOnly ? predictionSpeed : Mathf.Max(predictionSpeed, PsychoTrafficPlanningSpeed);
            if (Mathf.Abs(distance - TrackDistance) > Psycho.trafficLookAhead +
                Mathf.Max(Mathf.Abs(speed-predictionSpeed),Mathf.Abs(speed-onwardSpeed)) * horizon + length) return true;
            Vector2 previous = new(laneOffset - otherLane, TrackDistance - distance);
            Vector2 size = new(Tuning.collisionHalfWidth + width, Tuning.collisionHalfLength + length + Mathf.Max(0f, clearance));
            float lateralSpeed = PsychoPhase == PsychoBugPhase.Slamming ? Psycho.slamSpeed : Psycho.laneChangeSpeed;
            float mergeSeconds = Mathf.Min(horizon, Mathf.Abs(destination - laneOffset) / Mathf.Max(.1f, lateralSpeed));
            // Predict the real merge duration, then the straight drive in the destination lane.
            // Stretching the diagonal across the entire horizon falsely rejected quick escapes
            // around barrels and could leave the Bug braking in an otherwise clear lane.
            Vector2 merge = new(Mathf.MoveTowards(laneOffset, destination, Mathf.Max(.1f, lateralSpeed) * mergeSeconds) - otherLane,
                previous.y + (predictionSpeed - speed) * mergeSeconds);
            if (mergeSeconds > 0 && !PsychoSeparating(previous, merge, size) && VoxelVehicleCollision.Sweep(previous, merge, size, out _)) return false;
            // A blocked/slow car will accelerate once clear. Forecast that free-lane speed
            // beyond the merge without assuming it accelerates through the source obstacle.
            Vector2 next = new(merge.x, merge.y + (onwardSpeed - speed) * (horizon - mergeSeconds));
            return PsychoSeparating(merge, next, size) || !VoxelVehicleCollision.Sweep(merge, next, size, out _);
        }
        private void ResolvePsychoTrafficStep(Vector2 previous, float seconds)
        {
            Vector2 next = new(LaneOffset, TrackDistance);
            float allowed = GetPsychoTrafficStepFraction(previous, next, seconds);
            if (allowed >= 1f) return;

            Vector2 safe = Vector2.Lerp(previous, next, allowed);
            if (!PsychoAttacking && !Mathf.Approximately(next.x, previous.x))
            {
                // A blocked forward step must not pin the Bug to the lane it is
                // trying to leave. Check the sideways-only path against traffic too.
                Vector2 lateral = new(next.x, previous.y);
                float lateralAllowed = GetPsychoTrafficStepFraction(previous, lateral, seconds);
                if (lateralAllowed > allowed) safe = Vector2.Lerp(previous, lateral, lateralAllowed);
            }
            laneOffset = safe.x - sideRamOffset;
            trackDistance = safe.y - rearRamForwardOffset;
            currentSpeed = (safe.y - previous.y) / seconds;
            if (PsychoAttacking) FinishPsychoAttack();
        }

        private float GetPsychoTrafficStepFraction(Vector2 previous, Vector2 next, float seconds)
        {
            float allowed = 1f;
            if (IsBehindPlayerEscaping)
            {
                Vector2 playerEnd = target.CollisionTrackPosition;
                Vector2 playerStart = playerEnd - new Vector2(0, target.CurrentSpeed * seconds);
                allowed = Mathf.Min(allowed, PsychoStepFraction(previous - playerStart, next - playerEnd,
                    PsychoCollisionSize + Vector2.one * .02f));
            }
            foreach (var occupant in psychoTraffic)
            {
                if (!TryPsychoOccupant(occupant, out float offset, out float distance, out float width, out float length, out float speed)) continue;
                // Sweep both axes against current positions. Do not spend predicted future
                // clearance if another car brakes, or its Update has already run this frame.
                Vector2 start = previous - new Vector2(offset, distance);
                Vector2 end = next - new Vector2(offset, distance);
                Vector2 size = new(Tuning.collisionHalfWidth + width + .02f, Tuning.collisionHalfLength + length + .02f);
                allowed = Mathf.Min(allowed, PsychoStepFraction(start, end, size));
                if (speed != 0 && seconds > 0)
                    allowed = Mathf.Min(allowed, PsychoStepFraction(start, end - new Vector2(0, speed * seconds), size));
            }
            return allowed;
        }
        private static float PsychoStepFraction(Vector2 start, Vector2 end, Vector2 size)
        {
            if (PsychoSeparating(start, end, size)) return 1;
            if (!VoxelVehicleCollision.Sweep(start, end, size, out var contact)) return 1;
            Vector2 delta = end - start;
            float fraction = delta.sqrMagnitude > .000001f ? Mathf.Clamp01(Vector2.Dot(contact - start, delta) / delta.sqrMagnitude) : 0;
            return Mathf.Max(0, fraction - .001f);
        }
        private static bool PsychoSeparating(Vector2 start, Vector2 end, Vector2 size) =>
            Mathf.Abs(start.x) <= size.x && Mathf.Abs(start.y) <= size.y &&
            start.x * end.x >= 0 && start.y * end.y >= 0 &&
            Mathf.Abs(end.x) >= Mathf.Abs(start.x) && Mathf.Abs(end.y) >= Mathf.Abs(start.y) &&
            (Mathf.Abs(end.x) > Mathf.Abs(start.x) + .0001f || Mathf.Abs(end.y) > Mathf.Abs(start.y) + .0001f);
        private float LimitPsychoTrafficSpeed(float desired)
        {
            foreach (var occupant in psychoTraffic)
            {
                if (!TryPsychoOccupant(occupant, out float offset, out float distance, out float width, out float length, out float speed)) continue;
                bool overlaps = Mathf.Abs(offset - LaneOffset) < Tuning.collisionHalfWidth + width;
                if (occupant is VoxelEnemyCar enemy) overlaps |= Mathf.Abs(enemy.targetLaneOffset - LaneOffset) < Tuning.collisionHalfWidth + width;
                if (!overlaps) continue;
                float gap = distance - TrackDistance;
                float room = Mathf.Max(0, Mathf.Abs(gap) - Tuning.collisionHalfLength - length - Psycho.trafficClearance);
                // Reserve reaction distance between snapshots rather than brake at the last instant.
                float reactionRoom = Mathf.Max(0, room - Mathf.Abs(currentSpeed - speed) * Mathf.Max(.01f, Psycho.trafficScanInterval));
                float closing = Mathf.Sqrt(2 * Mathf.Max(.01f, Psycho.braking) * reactionRoom);
                if (gap >= 0) desired = Mathf.Min(desired, speed + closing);
                else if (desired < speed) desired = Mathf.Max(desired, speed - closing);
            }
            // Stopping for an oncoming car is preferable to reversing into unknown traffic.
            return Mathf.Clamp(desired, -PsychoReverseLimit,
                Mathf.Max(0, PsychoDriveSpeedCeiling));
        }
        private float LimitPsychoStepSpeed(float speed, float seconds)
        {
            // Emergency movement cap for a late spawn or long frame: normal braking cannot
            // consume more front/rear clearance than exists during this step.
            foreach (var occupant in psychoTraffic)
            {
                if (!TryPsychoOccupant(occupant, out float offset, out float distance, out float width, out float length, out float otherSpeed) ||
                    Mathf.Abs(offset - LaneOffset) >= Tuning.collisionHalfWidth + width) continue;
                float gap = distance - TrackDistance;
                float room = Mathf.Max(0, Mathf.Abs(gap) - Tuning.collisionHalfLength - length - Mathf.Max(0, Psycho.trafficClearance));
                if (gap >= 0 && speed > otherSpeed) speed = Mathf.Min(speed, Mathf.Max(0, otherSpeed + room / seconds));
                else if (gap < 0 && speed < otherSpeed) speed = Mathf.Max(speed, Mathf.Min(0, otherSpeed - room / seconds));
            }
            return speed;
        }
        private bool TryPsychoOccupant(MonoBehaviour occupant, out float offset, out float distance, out float width, out float length, out float speed)
        {
            offset = distance = width = length = speed = 0;
            if (occupant == null || occupant == this || !occupant.gameObject.activeInHierarchy) return false;
            switch (occupant)
            {
                case VoxelParachuteArrival arrival when arrival.HasReservation && arrival.Road==path && arrival.Spawner!=null && arrival.Spawner.transform==transform.parent:
                    offset=arrival.LandingOffset;distance=arrival.TrackDistance;width=arrival.Vehicle.collisionHalfWidth;
                    length=arrival.Vehicle.collisionHalfLength+arrival.Vehicle.parachuteArrival.landingClearance;
                    speed=target.CurrentSpeed;return true;
                case VoxelObstacleCar civilian when civilian.IsDrivingTraffic:
                    offset = civilian.LaneOffset; distance = civilian.TrackDistance; length = civilian.TrafficHalfLength;
                    width = civilian.TrafficHalfWidth;
                    speed = civilian.TravelSpeed * (civilian.TravelsWithPlayer ? 1 : -1); return true;
                case VoxelEnemyCar enemy when enemy.IsDrivingEnemy:
                    offset = enemy.LaneOffset; distance = enemy.TrackDistance; width = enemy.Tuning.collisionHalfWidth;
                    length = enemy.Tuning.collisionHalfLength; speed = enemy.DriveSpeed; return true;
                case VoxelObstacle crate when crate.IsRoadHazard: offset = crate.LaneOffset; distance = crate.TrackDistance; width = 1; length = 1; return true;
                case VoxelFuelDrumObstacle drums when drums.IsRoadHazard: offset = drums.LaneOffset; distance = drums.TrackDistance; width = 2; length = 2; return true;
                // All planning, braking and physical step sweeps use this filter.
                case VoxelPotholeObstacle pothole when !Psycho.ignoreRoadSurfaceHazards: offset = pothole.LaneOffset; distance = pothole.TrackDistance; width = PsychoLaneWidth * .42f; length = 1.35f; return true;
                case VoxelOilSlickObstacle oil when !Psycho.ignoreRoadSurfaceHazards && !oil.HasTriggered: offset = oil.LaneOffset; distance = oil.TrackDistance; width = PsychoLaneWidth * .4f; length = 1.5f; return true;
                // The boss cannot be hurt by its leftover mines; they must not prevent its body phase closing in.
                case VoxelRoadMine mine when !IsBichoPsychoPhase: offset = mine.LaneOffset; distance = mine.TrackDistance; width = .6f; length = .6f; return true;
                default: return false;
            }
        }
    }
}
