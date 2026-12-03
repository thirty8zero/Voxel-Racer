using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelRacer
{
    /// <summary>Mirrored window mechanisms. Enemy AI owns timing; this rig owns only its visuals.</summary>
    public sealed class VoxelWindowShotgun : MonoBehaviour
    {
        public Transform[] windows = new Transform[2], slides = new Transform[2], aims = new Transform[2];
        public Transform[] receivers = new Transform[2], muzzles = new Transform[2], flashes = new Transform[2];
        private readonly Vector3[] windowRest = new Vector3[2], slideRest = new Vector3[2];
        private readonly Quaternion[] aimRest = new Quaternion[2];
        private readonly float[] extension = new float[2];
        private LineRenderer[] trails;
        private VoxelShotgunBurst shotBurst;
        private bool cached;
        private float flashRemaining;
        private VoxelEnemyCar enemy;
        public float Extension(int side) => extension[side < 0 ? 0 : 1];
        public Transform Muzzle(int side) => muzzles[side < 0 ? 0 : 1];
        public bool CanFire(int side)
        {
            int i = side < 0 ? 0 : 1;
            return receivers[i] != null && receivers[i].gameObject.activeInHierarchy &&
                muzzles[i] != null && muzzles[i].gameObject.activeInHierarchy;
        }
        private void Awake() { enemy = GetComponentInParent<VoxelEnemyCar>(); Cache(); }
        private void Cache()
        {
            if (cached) return;
            for (int i = 0; i < 2; i++)
            {
                if (windows[i] != null) windowRest[i] = windows[i].localPosition;
                if (slides[i] != null) slideRest[i] = slides[i].localPosition;
                if (aims[i] != null) aimRest[i] = aims[i].localRotation;
            }
            cached = true;
        }
        // Called after the enemy's road pose, also by isolated validation/rendering.
        public void Present(int side, float amount, Vector3 worldAim, float seconds, float retractDuration)
        {
            Cache();
            for (int i = 0; i < 2; i++)
            {
                float wanted = (side < 0 ? 0 : 1) == i ? Mathf.Clamp01(amount) : 0f;
                extension[i] = wanted >= extension[i] ? wanted :
                    Mathf.MoveTowards(extension[i], wanted, seconds / Mathf.Max(.01f, retractDuration));
                float open = Mathf.SmoothStep(0, 1, Mathf.Clamp01(extension[i] / .45f));
                float slide = Mathf.SmoothStep(0, 1, Mathf.InverseLerp(.25f, 1, extension[i]));
                if (windows[i] != null) windows[i].localPosition = windowRest[i] + Vector3.down * (.65f * open);
                if (slides[i] != null) slides[i].localPosition = slideRest[i] + Vector3.forward * (.62f * slide);
                if (aims[i] != null)
                    aims[i].rotation = extension[i] > .01f && worldAim.sqrMagnitude > .01f && (side < 0 ? 0 : 1) == i
                        ? Quaternion.LookRotation(worldAim, transform.up)
                        : aims[i].parent.rotation * aimRest[i];
            }
            flashRemaining = Mathf.Max(0, flashRemaining - seconds);
            if (flashRemaining <= 0) ClearFlash();
        }
        public void Flash(int side, Vector3[] ends)
        {
            int i = side < 0 ? 0 : 1;
            if (!CanFire(side)) return;
            if (trails == null)
            {
                trails = new LineRenderer[5];
                var material = Resources.Load<Material>("Effects/YellowVoxelImpactSpark");
                for (int ray = 0; ray < trails.Length; ray++)
                {
                    var go = new GameObject("Shotgun flash tracer"); go.transform.SetParent(transform, false);
                    go.AddComponent<VoxelIndestructiblePart>();
                    var line = go.AddComponent<LineRenderer>(); line.sharedMaterial = material;
                    line.positionCount = 2; line.useWorldSpace = true; line.startWidth = .045f; line.endWidth = .01f;
                    line.shadowCastingMode = ShadowCastingMode.Off; line.receiveShadows = false;
                    trails[ray] = line;
                }
            }
            for (int ray = 0; ray < trails.Length; ray++)
            {
                trails[ray].SetPosition(0, muzzles[i].position); trails[ray].SetPosition(1, ends[ray]); trails[ray].enabled = true;
            }
            if (flashes[i] != null) flashes[i].gameObject.SetActive(true);
            if (shotBurst == null)
            {
                var burstRoot = new GameObject("Window Shotgun Burst");burstRoot.transform.SetParent(transform,false);
                burstRoot.AddComponent<VoxelIndestructiblePart>();shotBurst=burstRoot.AddComponent<VoxelShotgunBurst>();
                if(enemy==null)enemy=GetComponentInParent<VoxelEnemyCar>();
            }
            shotBurst.Play(muzzles[i].position,muzzles[i].forward,
                enemy!=null?enemy.transform.forward*enemy.DriveSpeed:Vector3.zero);
            flashRemaining = .09f;
        }
        private void ClearFlash()
        {
            foreach (var flash in flashes) if (flash != null) flash.gameObject.SetActive(false);
            if (trails != null) foreach (var line in trails) if (line != null) line.enabled = false;
        }
        public void Stow()
        {
            Cache();
            for (int i = 0; i < 2; i++)
            {
                extension[i] = 0;
                if (windows[i] != null) windows[i].localPosition = windowRest[i];
                if (slides[i] != null) slides[i].localPosition = slideRest[i];
                if (aims[i] != null) aims[i].localRotation = aimRest[i];
            }
            flashRemaining = 0; ClearFlash();shotBurst?.Clear();
        }
        private void LateUpdate() { if (enemy != null && !enemy.IsDrivingEnemy) Stow(); }
        private void OnDisable() => Stow();
    }
}
