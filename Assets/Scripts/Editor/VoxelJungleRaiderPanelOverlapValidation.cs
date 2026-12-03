using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderPanelOverlapValidation
    {
        private sealed class Face
        {
            internal MeshRenderer Owner;
            internal int Axis,Sign;
            internal float Plane,AMin,AMax,BMin,BMax;
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Body Surface Overlaps")]
        public static void Run()=>Audit("PanelOverlapValidation.txt",true);
        public static void Probe()=>Audit("PanelOverlapsBefore.txt",false);
        private static void Audit(string filename,bool requireClear)
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(VoxelJungleRaiderBuilder.PrefabPath);
            // Prefab assets are not active scene instances; inspect authored
            // activeSelf through their ancestry instead of activeInHierarchy.
            var renderers=prefab.GetComponentsInChildren<MeshRenderer>(true)
                .Where(r=>r.enabled && r.GetComponentsInParent<Transform>(true).All(t=>t.gameObject.activeSelf)).ToArray();
            if(renderers.Length==0)throw new InvalidOperationException("Raider audit found no authored renderers.");
            var faces=new List<Face>();int duplicates=0,conflicts=0,bodyConflicts=0;var report=new StringBuilder();
            const float epsilon=.00001f;
            foreach(var renderer in renderers)
            {
                var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;
                if(mesh.vertexCount!=24 || mesh.triangles.Length!=36)continue;
                var vertices=mesh.vertices;var normals=mesh.normals;
                foreach(var normal in normals.Distinct())
                {
                    Vector3 direction=renderer.transform.TransformDirection(normal).normalized;
                    int axis=Mathf.Abs(direction.x)>.99999f?0:Mathf.Abs(direction.y)>.99999f?1:Mathf.Abs(direction.z)>.99999f?2:-1;
                    if(axis<0)continue;
                    var points=Enumerable.Range(0,vertices.Length).Where(i=>normals[i]==normal)
                        .Select(i=>prefab.transform.InverseTransformPoint(renderer.transform.TransformPoint(vertices[i]))).ToArray();
                    int a=(axis+1)%3,b=(axis+2)%3;
                    faces.Add(new Face{Owner=renderer,Axis=axis,Sign=direction[axis]>0?1:-1,Plane=points[0][axis],
                        AMin=points.Min(p=>p[a]),AMax=points.Max(p=>p[a]),BMin=points.Min(p=>p[b]),BMax=points.Max(p=>p[b])});
                }
            }
            faces=faces.OrderBy(f=>f.Axis).ThenBy(f=>f.Sign).ThenBy(f=>f.Plane).ToList();
            for(int i=0;i<faces.Count;i++)for(int j=i+1;j<faces.Count;j++)
            {
                var a=faces[i];var b=faces[j];
                if(a.Axis!=b.Axis || a.Sign!=b.Sign || b.Plane-a.Plane>epsilon)break;
                if(a.Owner==b.Owner || Mathf.Min(a.AMax,b.AMax)-Mathf.Max(a.AMin,b.AMin)<=epsilon ||
                    Mathf.Min(a.BMax,b.BMax)-Mathf.Max(a.BMin,b.BMin)<=epsilon)continue;
                conflicts++;
                if(a.Owner.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Paint panel ") ||
                    b.Owner.GetComponent<MeshFilter>().sharedMesh.name.StartsWith("Paint panel "))bodyConflicts++;
                report.AppendLine($"Coplanar axis {a.Axis}, sign {a.Sign}, plane {a.Plane:F5}: {a.Owner.name} at {a.Owner.transform.position:F3} / {b.Owner.name} at {b.Owner.transform.position:F3}");
            }
            Bounds ModelBounds(MeshRenderer r)
            {
                var vertices=r.GetComponent<MeshFilter>().sharedMesh.vertices;
                var bounds=new Bounds(prefab.transform.InverseTransformPoint(r.transform.TransformPoint(vertices[0])),Vector3.zero);
                foreach(var vertex in vertices)bounds.Encapsulate(prefab.transform.InverseTransformPoint(r.transform.TransformPoint(vertex)));
                return bounds;
            }
            foreach(var group in renderers.GroupBy(ModelBounds))
                if(group.Count()>1)
                {
                    duplicates+=group.Count()-1;
                    report.AppendLine("Duplicate bounds: "+string.Join(", ",group.Select(r=>r.name)));
                }
            report.Insert(0,$"{renderers.Length} active renderers; {faces.Count} axis-aligned block faces; {duplicates} duplicate bounds; {bodyConflicts} body-panel conflicts; {conflicts} total overlapping same-facing coplanar face pairs (including tread/structural joints).\n");
            Directory.CreateDirectory(VoxelJungleRaiderValidation.Output);File.WriteAllText(VoxelJungleRaiderValidation.Output+"/"+filename,report.ToString());
            if(requireClear && (duplicates!=0 || bodyConflicts!=0))throw new InvalidOperationException("Raider body surface overlaps remain; see "+filename);
            Debug.Log(report.ToString().Split('\n')[0]+" Full report: "+VoxelJungleRaiderValidation.Output+"/"+filename);
        }
    }
}
