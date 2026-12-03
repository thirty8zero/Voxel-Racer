using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Visual weight transfer. Road/contact coordinates and wheel spin remain controller-owned.</summary>
    [DefaultExecutionOrder(200)]
    public sealed class VoxelJungleRaiderSuspension : MonoBehaviour
    {
        public Transform body;
        public Transform[] steering = System.Array.Empty<Transform>();
        public Transform[] links = System.Array.Empty<Transform>();
        public Vector3[] bodyAnchors = System.Array.Empty<Vector3>();
        public Vector3[] axleAnchors = System.Array.Empty<Vector3>();
        public Transform[] upperMounts = System.Array.Empty<Transform>();
        public Transform[] lowerMounts = System.Array.Empty<Transform>();
        [Range(0, 18)] public float maximumRoll = 8f;
        [Range(0, 12)] public float maximumPitch = 4f;
        [Min(1)] public float springFrequency = 9f;
        [Range(.1f, 2f)] public float damping = .55f;
        private VoxelEnemyCar enemy;
        private Vector3 restPosition, angles, angularVelocity;
        private float previousLane, previousSpeed, previousLateralSpeed;
        private bool sampled;
        private bool poseCached;

        private void Awake()
        {
            enemy = GetComponentInParent<VoxelEnemyCar>();
            CachePose();
        }

        private void CachePose()
        {
            if (poseCached || body == null) return;
            restPosition = body.localPosition; poseCached = true;
        }

        private void LateUpdate()
        {
            if (enemy == null || body == null || VoxelPauseMenu.IsPaused || Time.deltaTime <= 0) return;
            if (!enemy.IsDrivingTraffic || enemy.CurrentHealth <= 0) { sampled = false; return; }
            if (!sampled)
            {
                previousLane = enemy.LaneOffset; previousSpeed = enemy.DriveSpeed;
                previousLateralSpeed = 0; sampled = true; return;
            }
            float dt = Time.deltaTime;
            float lateralSpeed = (enemy.LaneOffset - previousLane) / dt;
            float forwardAcceleration = (enemy.DriveSpeed - previousSpeed) / dt;
            float lateralAcceleration = (lateralSpeed - previousLateralSpeed) / dt;
            Advance(dt, lateralSpeed, lateralAcceleration, forwardAcceleration);
            previousLane = enemy.LaneOffset; previousSpeed = enemy.DriveSpeed; previousLateralSpeed = lateralSpeed;
        }

        // Also used by isolated editor validation/rendering; inputs are metres/second and metres/second squared.
        public void Advance(float seconds, float lateralSpeed, float lateralAcceleration, float forwardAcceleration)
        {
            if (body == null || seconds <= 0) return;
            CachePose();
            Vector3 target = new(
                Mathf.Clamp(-forwardAcceleration * .32f, -maximumPitch, maximumPitch), 0,
                Mathf.Clamp(lateralSpeed * 1.6f + lateralAcceleration * .10f, -maximumRoll, maximumRoll));
            float remaining = Mathf.Min(seconds, .5f);
            while (remaining > 0)
            {
                float dt = Mathf.Min(remaining, 1f / 120f); remaining -= dt;
                angularVelocity += ((target - angles) * (springFrequency * springFrequency) -
                    angularVelocity * (2f * damping * springFrequency)) * dt;
                angles += angularVelocity * dt;
                angles.x = Mathf.Clamp(angles.x, -maximumPitch, maximumPitch);
                angles.z = Mathf.Clamp(angles.z, -maximumRoll, maximumRoll);
            }
            body.localPosition = restPosition;
            body.localRotation = Quaternion.Euler(angles);
            foreach (var pivot in steering)
                if (pivot != null) pivot.localRotation = Quaternion.Euler(0, Mathf.Clamp(lateralSpeed * 3, -12, 12), 0);
            PlaceLinks();
        }

        private void PlaceLinks()
        {
            for (int i = 0; i < links.Length && i < bodyAnchors.Length && i < axleAnchors.Length; i++)
            {
                if (links[i] == null) continue;
                Vector3 a = body.localPosition + body.localRotation * bodyAnchors[i];
                Vector3 b = axleAnchors[i];
                if (i < upperMounts.Length && upperMounts[i] != null)
                    a = links[i].parent.InverseTransformPoint(upperMounts[i].position);
                if (i < lowerMounts.Length && lowerMounts[i] != null)
                    b = links[i].parent.InverseTransformPoint(lowerMounts[i].position);
                Vector3 delta = b - a;
                links[i].localPosition = (a + b) * .5f;
                links[i].localRotation = Quaternion.FromToRotation(Vector3.up, delta);
                Vector3 scale = links[i].localScale; scale.y = delta.magnitude; links[i].localScale = scale;
            }
        }

        private void OnDisable()
        {
            sampled = false; angles = angularVelocity = Vector3.zero;
            if (body != null && poseCached) { body.localPosition = restPosition; body.localRotation = Quaternion.identity; }
            foreach (var pivot in steering) if (pivot != null) pivot.localRotation = Quaternion.identity;
            if (body != null && poseCached) PlaceLinks();
        }
    }
}
