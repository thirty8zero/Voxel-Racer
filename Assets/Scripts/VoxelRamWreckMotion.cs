using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Directional, collider-free flight for cars destroyed by a player ram.</summary>
    internal struct VoxelRamWreckMotion
    {
        internal const float SpinDegreesPerSecond = 900f;
        internal const float LaunchKick = 15f;
        internal const float UpwardSpeed = 15f;
        public bool Active { get; private set; }
        public Vector3 SpinAxis { get; private set; }

        public void Begin(VoxelCarController player, Vector3 impactDirection, float victimSpeed, ref Vector3 velocity)
        {
            this = default;
            Vector3 forward = player.TrackPath != null
                ? player.TrackPath.Evaluate(player.CollisionTrackPosition.y).forward : player.transform.forward;
            forward = Vector3.ProjectOnPlane(forward, Vector3.up).normalized;
            if (forward.sqrMagnitude < .001f) forward = Vector3.forward;
            Vector3 right = Vector3.Cross(Vector3.up, forward);
            float longitudinal = Vector3.Dot(impactDirection, forward);
            float lateral = Vector3.Dot(impactDirection, right);
            bool rear = longitudinal > Mathf.Abs(lateral);
            bool side = Mathf.Abs(lateral) >= Mathf.Abs(longitudinal) && Mathf.Abs(lateral) > .001f;
            if (!rear && !side) return;

            // Lethal rams override the incoming normal destruction forces.
            float speed = Mathf.Max(0f, player.CurrentSpeed, victimSpeed) + LaunchKick * .5f;
            // Extra forward carry keeps side-kill rolls visible farther down the road.
            velocity = forward * (side ? speed * 1.5f : speed) + Vector3.up * UpwardSpeed;
            if (side) velocity += right * (Mathf.Sign(lateral) * speed);
            SpinAxis = rear ? right : -forward * Mathf.Sign(lateral);
            Active = true;
        }

        public void Advance(Transform wreck, ref Vector3 velocity, float seconds)
        {
            seconds = Mathf.Max(0f, seconds);
            wreck.position += velocity * seconds + Physics.gravity * (.5f * seconds * seconds);
            velocity += Physics.gravity * seconds;
            wreck.Rotate(SpinAxis, SpinDegreesPerSecond * seconds, Space.World);
        }
    }
}
