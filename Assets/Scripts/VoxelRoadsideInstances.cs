using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Near scenery uses the distant renderer's shared instancing batches. Footprints remain available for placement.</summary>
    public sealed class VoxelRoadsideInstances : MonoBehaviour
    {
        private struct Item
        {
            public Mesh mesh; public Material material; public Matrix4x4 matrix; public Bounds bounds; public Transform source;
        }
        private readonly List<Item> items = new();
        private float started;
        public int Count => items.Count;
        internal void Capture()
        {
            items.Clear(); started=Time.time;
            foreach(var instance in GetComponentsInChildren<VoxelSceneryInstance>())
            foreach(var filter in instance.GetComponentsInChildren<MeshFilter>())
            {
                var renderer=filter.GetComponent<MeshRenderer>();
                if(renderer==null || filter.sharedMesh==null || filter.sharedMesh.subMeshCount!=1 || !renderer.enabled)continue;
                if(instance.GetComponentInChildren<Collider>()!=null)continue;
                items.Add(new Item { mesh=filter.sharedMesh,material=renderer.sharedMaterial,matrix=filter.transform.localToWorldMatrix,bounds=renderer.bounds,source=filter.transform });
                renderer.enabled=false;
            }
        }
        internal void RefreshTransforms()
        {
            for(int i=0;i<items.Count;i++)
            {
                var item=items[i];if(item.source==null)continue;
                item.matrix=item.source.localToWorldMatrix;
                var bounds=item.mesh.bounds;var e=bounds.extents;
                var a=item.matrix.MultiplyVector(new Vector3(e.x,0,0));var b=item.matrix.MultiplyVector(new Vector3(0,e.y,0));var c=item.matrix.MultiplyVector(new Vector3(0,0,e.z));
                var extent=new Vector3(Mathf.Abs(a.x)+Mathf.Abs(b.x)+Mathf.Abs(c.x),Mathf.Abs(a.y)+Mathf.Abs(b.y)+Mathf.Abs(c.y),Mathf.Abs(a.z)+Mathf.Abs(b.z)+Mathf.Abs(c.z));
                item.bounds=new Bounds(item.matrix.MultiplyPoint3x4(bounds.center),extent*2);items[i]=item;
            }
        }
        internal int Append(Dictionary<(Mesh,Material),List<Matrix4x4>> batches,Plane[] planes,Camera camera)
        {
            int count=0;
            float growth=Application.isPlaying?Mathf.SmoothStep(0,1,Mathf.Clamp01(Time.time-started)):1;
            foreach(var item in items)
            {
                if(!GeometryUtility.TestPlanesAABB(planes,item.bounds))continue;
                var key=(item.mesh,item.material);
                if(!batches.TryGetValue(key,out var list)){ list=new List<Matrix4x4>();batches.Add(key,list); }
                var matrix=item.matrix;
                for(int axis=0;axis<3;axis++)matrix.SetColumn(axis,matrix.GetColumn(axis)*growth);
                list.Add(matrix);count++;
            }
            return count;
        }
    }
}
