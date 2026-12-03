using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderDigitalCamouflage
    {
        private sealed class PaintedVoxel
        {
            internal Mesh Mesh;
            internal double Area;
            internal Color32 Colour;
            internal Vector2 UV;
            internal readonly Dictionary<Color32,Vector2> Samples=new();
            internal readonly Dictionary<Color32,double> Coverage=new();
        }
        internal static int ProjectionAxis(string name) => name=="Hood" || name=="Roof" ? 1 :
            name=="Front panel" || name=="Rear tailgate" || name=="Headlamp surround" || name=="Tail lamp housing" ? 2 : 0;
        internal static Vector2 Project(string name,Vector3 position)
        {
            int axis=ProjectionAxis(name);
            return (axis==1?new Vector2(position.x,position.z):axis==2?new Vector2(position.x,position.y):new Vector2(position.z,position.y))*.38f;
        }
        internal static Vector2 VoxelUV(string name,Vector3 position,Material material)
            => TexelUV(Project(name,position),material);
        private static Vector2 TexelUV(Vector2 projected,Material material)
        {
            var texture=material.mainTexture;
            if(texture==null)throw new InvalidOperationException("Raider camouflage needs its existing source texture.");
            Vector2 scale=material.mainTextureScale,offset=material.mainTextureOffset;
            if(Mathf.Abs(scale.x)<.00001f || Mathf.Abs(scale.y)<.00001f)throw new InvalidOperationException("Camouflage texture scale cannot be zero.");
            Vector2 source=Vector2.Scale(projected,scale)+offset;
            // One mip-zero texel centre for every vertex of this physical voxel.
            // UV derivatives are zero, so filtering cannot blend a blotch edge
            // across the block. All faces retain the same original palette colour.
            Vector2 texel=new Vector2((Mathf.Floor(Mathf.Repeat(source.x,1)*texture.width)+.5f)/texture.width,
                (Mathf.Floor(Mathf.Repeat(source.y,1)*texture.height)+.5f)/texture.height);
            return new Vector2((texel.x-offset.x)/scale.x,(texel.y-offset.y)/scale.y);
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Apply Voxel-Aligned Digital Camouflage")]
        public static void Apply()=>Apply(true);
        internal static void Apply(bool refreshPreview)
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Apply paint in Edit Mode.");
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(VoxelJungleRaiderBuilder.PrefabPath);
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/EnemyVehicles/JungleRaiderArt/Jungle Camouflage.mat");
            var texture=material.mainTexture as Texture2D;
            string prefabBefore=EditorJsonUtility.ToJson(prefab),materialBefore=EditorJsonUtility.ToJson(material),textureBefore=EditorJsonUtility.ToJson(texture);
            var renderers=prefab.GetComponentsInChildren<MeshRenderer>(true);
            var painted=renderers.Where(r=>r.sharedMaterial==material).ToArray();
            var baseline=new Dictionary<Color32,double>();var digital=new Dictionary<Color32,double>();
            var voxels=new List<PaintedVoxel>();
            var pixels=texture.GetPixels32();
            Color32 Sample(Vector2 uv)
            {
                uv=Vector2.Scale(uv,material.mainTextureScale)+material.mainTextureOffset;
                return pixels[Mathf.FloorToInt(Mathf.Repeat(uv.y,1)*texture.height)*texture.width+Mathf.FloorToInt(Mathf.Repeat(uv.x,1)*texture.width)];
            }
            void Add(Dictionary<Color32,double> histogram,Color32 colour,double weight)
            {histogram.TryGetValue(colour,out double current);histogram[colour]=current+weight;}
            int changed=0;
            foreach(var renderer in painted)
            {
                var filter=renderer.GetComponent<MeshFilter>();var mesh=filter.sharedMesh;
                if(!mesh.name.StartsWith("Paint panel "))throw new InvalidOperationException("Unexpected shared paint mesh: "+mesh.name);
                Vector3 centre=prefab.transform.InverseTransformPoint(filter.transform.TransformPoint(mesh.bounds.center));
                Vector3 size=Vector3.Scale(mesh.bounds.size,filter.transform.lossyScale);
                int axis=ProjectionAxis(renderer.name);
                Vector2 extent=(axis==1?new Vector2(size.x,size.z):axis==2?new Vector2(size.x,size.y):new Vector2(size.z,size.y))*.38f;
                Vector2 source=Project(renderer.name,centre),sample=VoxelUV(renderer.name,centre,material);
                double area=extent.x*extent.y;
                var voxel=new PaintedVoxel{Mesh=mesh,Area=area,Colour=Sample(sample),UV=sample};
                for(int y=0;y<16;y++)for(int x=0;x<16;x++)
                {
                    Vector2 uv=source+Vector2.Scale(new Vector2((x+.5f)/16-.5f,(y+.5f)/16-.5f),extent);
                    Color32 colour=Sample(uv);
                    Add(baseline,colour,area/256);Add(voxel.Coverage,colour,1d/256);
                    if(!voxel.Samples.ContainsKey(colour))voxel.Samples[colour]=TexelUV(uv,material);
                }
                Add(digital,Sample(sample),area);
                voxels.Add(voxel);
            }
            // Only boundary voxels may pick another colour already present under
            // their own old footprint. Balance those rounding choices against the
            // source's surface-area proportions without randomising the pattern.
            foreach(var colour in baseline.Keys)if(!digital.ContainsKey(colour))digital[colour]=0;
            for(int iteration=0;iteration<voxels.Count*4;iteration++)
            {
                PaintedVoxel best=null;Color32 replacement=default;double bestScore=0;
                foreach(var voxel in voxels)
                {
                    double excess=digital[voxel.Colour]-baseline[voxel.Colour];
                    if(excess<=0)continue;
                    foreach(var choice in voxel.Coverage)
                    {
                        if(choice.Key.Equals(voxel.Colour) || choice.Value<.1)continue;
                        double deficit=digital[choice.Key]-baseline[choice.Key];
                        if(deficit>=0)continue;
                        double gain=excess*excess+deficit*deficit-
                            ((excess-voxel.Area)*(excess-voxel.Area)+(deficit+voxel.Area)*(deficit+voxel.Area));
                        double score=gain*choice.Value/voxel.Area;
                        if(score<=bestScore+1e-12)continue;
                        bestScore=score;best=voxel;replacement=choice.Key;
                    }
                }
                if(best==null)break;
                digital[best.Colour]-=best.Area;digital[replacement]+=best.Area;
                best.Colour=replacement;best.UV=best.Samples[replacement];
            }
            foreach(var voxel in voxels)
            {
                var uv=Enumerable.Repeat(voxel.UV,voxel.Mesh.vertexCount).ToArray();
                if(!voxel.Mesh.uv.SequenceEqual(uv)){voxel.Mesh.uv=uv;EditorUtility.SetDirty(voxel.Mesh);changed++;}
            }
            if(prefabBefore!=EditorJsonUtility.ToJson(prefab) || materialBefore!=EditorJsonUtility.ToJson(material) || textureBefore!=EditorJsonUtility.ToJson(texture))
                throw new InvalidOperationException("Paint conversion changed a source prefab/material/texture.");
            foreach(var mesh in painted.Select(r=>r.GetComponent<MeshFilter>().sharedMesh).Distinct())AssetDatabase.SaveAssetIfDirty(mesh);
            Validate();
            var report=new StringBuilder($"PASS: {painted.Length} painted voxels sampled from the existing camouflage texture; {changed} meshes updated. Every face of a voxel uses one exact source colour. Source prefab, texture and material unchanged; no geometry, hierarchy, damage, AI or tuning edits.\n");
            double total=baseline.Values.Sum();
            foreach(var colour in baseline.Keys.OrderBy(c=>c.r))
            {
                digital.TryGetValue(colour,out double after);
                report.AppendLine($"{ColorUtility.ToHtmlStringRGB(colour)}: original projected surface area {baseline[colour]/total:P1}; voxel-aligned {after/total:P1}.");
            }
            report.AppendLine($"Content: {renderers.Length} renderers including inactive effects; {renderers.Sum(r=>r.GetComponent<MeshFilter>().sharedMesh.triangles.Length/3)} triangles; {renderers.Select(r=>r.sharedMaterial).Distinct().Count()} shared materials; {prefab.GetComponentsInChildren<Collider>(true).Length} model colliders.");
            Directory.CreateDirectory(VoxelJungleRaiderValidation.Output+"/DigitalCamo");
            File.WriteAllText(VoxelJungleRaiderValidation.Output+"/DigitalCamo/Validation.txt",report.ToString());
            if(refreshPreview)VoxelJungleRaiderBuilder.BuildPreviewCard();
            Debug.Log(report.ToString());
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Validate Digital Camouflage")]
        public static void Validate()
        {
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(VoxelJungleRaiderBuilder.PrefabPath);
            var material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Resources/EnemyVehicles/JungleRaiderArt/Jungle Camouflage.mat");
            var palette=new HashSet<Color32>(((Texture2D)material.mainTexture).GetPixels32());
            foreach(var renderer in prefab.GetComponentsInChildren<MeshRenderer>(true).Where(r=>r.sharedMaterial==material))
            {
                var mesh=renderer.GetComponent<MeshFilter>().sharedMesh;var uv=mesh.uv;
                if(uv.Length!=mesh.vertexCount || uv.Any(v=>v!=uv[0]))throw new InvalidOperationException("Camouflage crosses a voxel boundary: "+renderer.name);
                Vector2 sample=Vector2.Scale(uv[0],material.mainTextureScale)+material.mainTextureOffset;
                var texture=(Texture2D)material.mainTexture;
                if(!palette.Contains((Color32)texture.GetPixel(Mathf.FloorToInt(Mathf.Repeat(sample.x,1)*texture.width),Mathf.FloorToInt(Mathf.Repeat(sample.y,1)*texture.height))))
                    throw new InvalidOperationException("Voxel introduced a new camouflage colour.");
            }
        }
    }
}
