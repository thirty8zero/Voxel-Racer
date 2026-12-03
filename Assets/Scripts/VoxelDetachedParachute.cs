using UnityEngine;
namespace VoxelRacer
{
    [DefaultExecutionOrder(500)]
    public sealed class VoxelDetachedParachute : MonoBehaviour
    {
        private VoxelCarController player;private EndlessVoxelRoad road;private VoxelParachuteArrivalTuning tuning;
        private float age,height,offset,gap;
        public void Configure(VoxelCarController p,EndlessVoxelRoad r,VoxelParachuteArrivalTuning t,float distance)
        {
            player=p;road=r;tuning=t;gap=distance-p.TrackDistance;
            var ground=r!=null?r.Evaluate(distance).position:Vector3.forward*distance;
            var rotation=r!=null?r.Evaluate(distance).rotation:Quaternion.identity;
            var local=Quaternion.Inverse(rotation)*(transform.position-ground);height=local.y;offset=local.x;
        }
        private void LateUpdate()
        {
            if(player==null||player.IsDestroyed||VoxelMissionProgress.Active!=null&&(VoxelMissionProgress.Active.IsComplete||VoxelMissionProgress.Active.IsFailed)){Destroy(gameObject);return;}
            if(VoxelPauseMenu.IsPaused)return;Advance(Time.deltaTime);
        }
        public void Advance(float seconds)
        {
            if(tuning==null||seconds<=0)return;age+=seconds;height+=tuning.canopyRiseSpeed*seconds;offset+=tuning.canopySideDrift*seconds;
            float d=player.TrackDistance+gap;var p=road!=null?road.Evaluate(d).position:Vector3.forward*d;var q=road!=null?road.Evaluate(d).rotation:Quaternion.identity;
            transform.SetPositionAndRotation(p+q*new Vector3(offset,height,0),q*Quaternion.Euler(0,age*12,Mathf.Sin(age)*6));
            if(age>=tuning.canopyLifetime)Destroy(gameObject);
        }
    }
}
