using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class VoxelRoadLandscape
    {
        private readonly Dictionary<int, GameObject> scenicInstances = new();
        private readonly List<int> expiredScenic = new();
        public int ActiveScenicLandmarks => scenicInstances.Count;
        public int ActiveScenicTriangles { get; private set; }
        public int ActiveScenicRenderers => scenicInstances.Count;

        private void RefreshScenicLandmarks(EndlessVoxelRoad road, VoxelLandscapeProfile profile, float focus, float reach)
        {
            expiredScenic.Clear();
            foreach (var pair in scenicInstances)
                if (!profile.TryGetScenicLandmark(pair.Key, road.roadWidth, out var f) || Mathf.Abs(f.distance-focus)>reach+f.halfSize.y)
                    expiredScenic.Add(pair.Key);
            foreach (int key in expiredScenic)
            {
                ActiveScenicTriangles -= (int)scenicInstances[key].GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)/3;
                Release(scenicInstances[key]); scenicInstances.Remove(key);
            }
            int first = Mathf.Max(0, Mathf.FloorToInt((focus-reach-100)/profile.ScenicCellLength));
            int last = Mathf.CeilToInt((focus+reach+100)/profile.ScenicCellLength);
            for (int cell=first;cell<=last;cell++)
            {
                if (!profile.TryGetScenicLandmark(cell, road.roadWidth, out var f) || Mathf.Abs(f.distance-focus)>reach+f.halfSize.y) continue;
                var pose=road.Evaluate(f.distance); var position=pose.position+pose.right*f.offset;
                // A second bend can approach the outside of a building; test the real nearby road.
                bool blocked=false;
                for(float d=f.distance-40;d<=f.distance+40;d+=4)
                {
                    var delta=road.Evaluate(d).position-position; delta.y=0;
                    if(delta.sqrMagnitude<Mathf.Pow(road.roadWidth*.5f+11,2)){blocked=true;break;}
                }
                if(blocked)continue;
                if(!scenicInstances.TryGetValue(cell,out var instance)||instance==null)
                {
                    instance=Instantiate(f.prefab,transform);scenicInstances[cell]=instance;
                    ActiveScenicTriangles+=(int)instance.GetComponent<MeshFilter>().sharedMesh.GetIndexCount(0)/3;
                }
                instance.transform.SetPositionAndRotation(position,pose.rotation);
                instance.transform.localScale=Vector3.one;
            }
        }

        private void ClearScenicLandmarks()
        {
            foreach(var pair in scenicInstances)Release(pair.Value);
            scenicInstances.Clear();expiredScenic.Clear();ActiveScenicTriangles=0;
        }
    }
}
