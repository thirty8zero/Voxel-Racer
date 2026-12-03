using UnityEngine;

namespace VoxelRacer
{
    /// <summary>One bounded local spray emitter; distant landmarks keep only their animated meshes.</summary>
    [DisallowMultipleComponent]
    public sealed class VoxelWaterfallEffects : MonoBehaviour
    {
        public ParticleSystem spray;
        [Min(20)] public float effectDistance = 180;
        private Camera view;
        private float nextCheck;

        private void Update()
        {
            if (Time.unscaledTime < nextCheck || spray == null) return;
            nextCheck = Time.unscaledTime + .25f;
            if (view == null || !view.isActiveAndEnabled) view = Camera.main;
            RefreshVisibility(view);
        }

        public void RefreshVisibility(Camera camera)
        {
            if (spray == null) return;
            SetVisible(camera != null && (camera.transform.position - spray.transform.position).sqrMagnitude < effectDistance * effectDistance);
        }

        public void SetVisible(bool visible)
        {
            if (spray == null) return;
            if (visible && !spray.isPlaying) spray.Play();
            else if (!visible && (spray.isPlaying || spray.particleCount > 0)) spray.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        }

        private void OnDisable() => SetVisible(false);
    }
}
