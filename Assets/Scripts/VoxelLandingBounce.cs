using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Short visual-only impact hops. Driving and wheel/ram animation retain their own transforms.</summary>
    [DefaultExecutionOrder(600)]
    public sealed class VoxelLandingBounce : MonoBehaviour
    {
        private VoxelEnemyCar enemy;
        private VoxelParachuteArrivalTuning tuning;
        private Transform pivot;
        private Bounds bounds;
        private float elapsed;
        public bool IsBouncing=>enabled&&pivot!=null;
        public static VoxelLandingBounce Play(VoxelEnemyCar owner,Transform model,VoxelParachuteArrivalTuning settings)
        {
            if(settings.bounceHeight<=0)return null;
            var bounce=owner.gameObject.AddComponent<VoxelLandingBounce>();bounce.enemy=owner;bounce.tuning=settings;
            bounce.pivot=new GameObject("Landing Impact Bounce").transform;bounce.pivot.SetParent(owner.transform,false);
            model.SetParent(bounce.pivot,false);
            bool first=true;
            foreach(var renderer in model.GetComponentsInChildren<MeshRenderer>(true))
            {
                var b=renderer.localBounds;var matrix=bounce.pivot.worldToLocalMatrix*renderer.transform.localToWorldMatrix;
                for(int i=0;i<8;i++)
                {
                    var p=matrix.MultiplyPoint3x4(b.center+Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1)));
                    if(first){bounce.bounds=new Bounds(p,Vector3.zero);first=false;}else bounce.bounds.Encapsulate(p);
                }
            }
            bounce.bounds.Expand(new Vector3(.12f,.02f,.12f));bounce.Restore();return bounce;
        }
        private void LateUpdate()
        {
            if(VoxelPauseMenu.IsPaused)return;
            if(enemy==null||!enemy.IsDrivingTraffic||enemy.CurrentHealth<=0){Restore();enabled=false;return;}
            Advance(Time.deltaTime);
        }
        public void Advance(float seconds)
        {
            if(pivot==null||seconds<=0||!enabled)return;
            elapsed+=seconds;float p=Mathf.Clamp01(elapsed/Mathf.Max(.1f,tuning.bounceDuration));
            float hop=Mathf.Abs(Mathf.Sin(p*Mathf.PI*Mathf.Clamp(tuning.bounceCount,1,5)))*Mathf.Pow(1-p,1.6f);
            var q=Quaternion.Euler(Mathf.Sin(p*Mathf.PI*6)*tuning.bouncePitch*hop,0,Mathf.Sin(p*Mathf.PI*5+.4f)*tuning.bounceRoll*hop);
            Vector3 centre=q*bounds.center,e=bounds.extents;
            float bottom=centre.y-Mathf.Abs((q*Vector3.right).y)*e.x-Mathf.Abs((q*Vector3.up).y)*e.y-Mathf.Abs((q*Vector3.forward).y)*e.z;
            // Keep even unusually large edited roll/pitch values above the road.
            float height=Mathf.Max(tuning.bounceHeight*hop,-bottom);
            pivot.localPosition=Vector3.up*height;pivot.localRotation=q;
            if(p>=1){Restore();enabled=false;}
        }
        private void Restore(){if(pivot!=null){pivot.localPosition=Vector3.zero;pivot.localRotation=Quaternion.identity;}}
        private void OnDisable()=>Restore();
    }
}
