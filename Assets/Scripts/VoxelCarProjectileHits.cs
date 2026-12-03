using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class VoxelCarController
    {
        private VoxelProjectileVoxelCache hostileProjectileVoxels;

        internal bool TryFindHostileBlastPoint(Vector3 centre, float radius, out Vector3 point)
        {
            point = default;
            if (radius <= 0 || IsDestroyed || !gameObject.activeInHierarchy) return false;
            hostileProjectileVoxels ??= new VoxelProjectileVoxelCache(transform,
                renderer => renderer.transform != transform && renderer.GetComponentInParent<VoxelIndestructiblePart>() == null, true);
            float nearest = radius * radius; bool found = false;
            foreach (var piece in hostileProjectileVoxels.Pieces)
            {
                if (!piece.Active || !piece.Renderer.enabled) continue;
                Vector3 closest = piece.Transform.TransformPoint(piece.Bounds.ClosestPoint(piece.Transform.InverseTransformPoint(centre)));
                float square = (closest - centre).sqrMagnitude;
                if (square > nearest) continue;
                point = closest; nearest = square; found = true;
            }
            return found;
        }

        internal bool TryFindHostileProjectileHit(Vector3 start, Vector3 direction, float length,
            out Vector3 point, out float distance)
        {
            point = default; distance = float.PositiveInfinity;
            if (IsDestroyed || !gameObject.activeInHierarchy) return false;
            // Authored player cars need no per-voxel physics colliders. Membership
            // is cached; damage, wheel rotation and car movement are read live.
            hostileProjectileVoxels ??= new VoxelProjectileVoxelCache(transform,
                renderer => renderer.transform != transform && renderer.GetComponentInParent<VoxelIndestructiblePart>() == null, true);
            return hostileProjectileVoxels.TryFindHit(start, direction, length, out point, out distance);
        }
    }
}
