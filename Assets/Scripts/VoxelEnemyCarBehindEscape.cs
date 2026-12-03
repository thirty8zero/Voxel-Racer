using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class VoxelEnemyCar
    {
        private bool psychoBehindEscaping, psychoBehindRouteReady;
        public bool IsBehindPlayerEscaping => IsPsychoBug && psychoBehindEscaping;
        private bool PsychoLeadEscaping => IsShotgunEscaping || IsBehindPlayerEscaping;

        private bool TryBeginPsychoBehindEscape(Vector2 player)
        {
            if (!Psycho.behindPlayerEscape || PsychoLeadEscaping || PsychoPhase == PsychoBugPhase.Staggered ||
                TrackDistance - player.y >= -Mathf.Max(0, Psycho.behindPlayerEscapeDistance)) return false;
            FinishPsychoAttack();
            psychoBehindEscaping = true;
            psychoBehindRouteReady = false;
            psychoEvasionAt = float.PositiveInfinity;
            psychoEscapeUntil = 0;
            return true;
        }

        private void ChoosePsychoBehindEscapeLane()
        {
            RefreshPsychoTraffic();
            // Finish a safe retreat to a lane centre before retrying a passing
            // route. Reconsidering every scan can otherwise reverse the merge
            // repeatedly as a distant hazard enters/leaves the forecast.
            if (psychoClearingLane && !PsychoSettled &&
                PsychoExitRouteSafe(targetLaneOffset, keepFollowingGap: false))
            {
                psychoBehindRouteReady = false;
                return;
            }
            float best = float.PositiveInfinity, destination = NearestPsychoLane(laneOffset);
            for (int lane = 0; lane < PsychoLaneCount; lane++)
            {
                float candidate = PsychoLane(lane);
                if (Mathf.Abs(candidate - laneOffset) > PsychoLaneWidth * 1.25f ||
                    Mathf.Abs(candidate - target.CollisionTrackPosition.x) < PsychoCollisionSize.x + .05f ||
                    !PsychoRouteSafe(candidate, true)) continue;
                float score = Mathf.Abs(candidate - laneOffset) + Mathf.Abs(candidate - targetLaneOffset) * .01f;
                if (score >= best) continue;
                best = score; destination = candidate;
            }
            psychoBehindRouteReady = !float.IsPositiveInfinity(best);
            if (psychoBehindRouteReady)
            {
                targetLaneOffset = destination;
                psychoClearingLane = false;
            }
            else if (Mathf.Abs(laneOffset - NearestPsychoLane(laneOffset)) > .04f)
            {
                // A blocked forward escape is not a reason to park between
                // lanes. Clear the lane boundary first, preferably back into
                // the lane occupied before this merge, using a swept-safe exit.
                if (PsychoExitRouteSafe(psychoLaneOrigin, keepFollowingGap: false))
                {
                    targetLaneOffset = psychoLaneOrigin;
                    psychoClearingLane = true;
                }
                else
                {
                    ResolvePsychoBlockedMerge();
                    if (!psychoClearingLane) targetLaneOffset = destination;
                }
            }
            else
            {
                targetLaneOffset = destination;
                psychoClearingLane = false;
            }
        }

        private bool PsychoBehindOverlapsPlayerLane =>
            Mathf.Abs(LaneOffset - target.CollisionTrackPosition.x) < PsychoCollisionSize.x + .02f;

        private float GetPsychoBehindEscapeSpeed(float playerDistance, float seconds)
        {
            if (!psychoBehindRouteReady || PsychoBehindOverlapsPlayerLane)
                return Mathf.Max(0, target.CurrentSpeed);
            return GetShotgunEscapeSpeed(playerDistance, seconds);
        }
    }
}
