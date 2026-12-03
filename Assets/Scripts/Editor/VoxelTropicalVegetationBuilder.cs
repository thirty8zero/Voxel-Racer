using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static partial class VoxelTropicalBuilder
    {
        internal static readonly string[] MiddlePlantNames={"BroadleafShrub","YoungPalm","ElephantEar","FloweringShrub"};

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Update Regional Vegetation")]
        public static void UpdateRegionalVegetation()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Build vegetation in Edit Mode.");
            var profile=AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder+"/TropicalLandscape.asset");
            var set=AssetDatabase.LoadAssetAtPath<VoxelScenerySet>(ResourceFolder+"/TropicalScenerySet.asset");
            var palette=profile!=null?profile.forestPalette:null;
            if(profile==null||set==null||palette==null)throw new InvalidOperationException("Build the tropical forest first.");
            bool firstInstall=!palette.entries.Any(e=>e.middleLayer);
            var material=AssetDatabase.LoadAssetAtPath<Material>(ResourceFolder+"/TropicalVegetation.mat");
            var entries=new List<VoxelScenerySet.Entry>(set.entries);
            var models=new List<VoxelForestPalette.Entry>(palette.entries);
            foreach(string name in MiddlePlantNames)
            {
                TryMiddlePlantDraft(name,false,out var detail);
                var prefab=SaveModel(name,detail,material);
                TryMiddlePlantDraft(name,true,out var lowDraft);
                var low=SaveMesh(name+"Canopy",lowDraft);
                var full=prefab.GetComponent<MeshFilter>().sharedMesh;
                FitCanopyBounds(low,full.bounds);
                var entry=entries.FirstOrDefault(e=>e.prefab==prefab);
                if(entry==null)
                {
                    float radius=Mathf.Max(full.bounds.extents.x,full.bounds.extents.z);
                    entries.Add(new VoxelScenerySet.Entry{prefab=prefab,weight=1,radius=radius,spacing=.2f,
                        roadClearance=2,maximumRoadDistance=32,scaleRange=new Vector2(.8f,1.3f)});
                }
                var model=models.FirstOrDefault(e=>e.prefab==prefab);
                if(model==null)
                {
                    model=new VoxelForestPalette.Entry{prefab=prefab,middleLayer=true,regionWeights=RegionWeights(name)};
                    models.Add(model);
                }
                model.detailedMesh=full;model.canopyMesh=low;model.material=material;
            }
            if(firstInstall)
            {
                foreach(var model in models.Where(e=>!e.middleLayer))model.regionWeights=RegionWeights(model.prefab.name);
                profile.regionalVegetation=true;EditorUtility.SetDirty(profile);
            }
            set.entries=entries.ToArray();palette.entries=models.ToArray();
            EditorUtility.SetDirty(set);EditorUtility.SetDirty(palette);AssetDatabase.SaveAssets();
            Debug.Log("Updated four middle-layer plant models and regional forest metadata; existing route, road, material and distribution edits retained.");
        }

        private static Vector4 RegionWeights(string name)
        {
            if(name.StartsWith("Palm"))return new Vector4(4,.4f,.3f,1.1f);
            if(name.StartsWith("JungleTree"))return new Vector4(.18f,2.8f,.6f,1);
            if(name=="BananaCluster")return new Vector4(.4f,.65f,8,.15f);
            return name switch {
                "BroadleafShrub"=>new Vector4(.4f,2,1.2f,1.7f),
                "YoungPalm"=>new Vector4(3,.5f,.5f,.65f),
                "ElephantEar"=>new Vector4(.3f,2.2f,2,.4f),
                _=>new Vector4(1.2f,.45f,1.1f,.6f)
            };
        }
        private static void FitCanopyBounds(Mesh low,Bounds source)
        {
            var bounds=low.bounds;
            var ratio=new Vector3(source.size.x/Mathf.Max(.01f,bounds.size.x),source.size.y/Mathf.Max(.01f,bounds.size.y),source.size.z/Mathf.Max(.01f,bounds.size.z));
            var vertices=low.vertices;
            for(int i=0;i<vertices.Length;i++)vertices[i]=source.center+Vector3.Scale(vertices[i]-bounds.center,ratio);
            low.vertices=vertices;low.RecalculateBounds();low.RecalculateNormals();EditorUtility.SetDirty(low);
        }
        private static bool TryMiddlePlantDraft(string name,bool low,out Draft m)
        {
            m=new Draft();
            if(!MiddlePlantNames.Contains(name))return false;
            var stemColour=new Color(.28f,.39f,.12f,0);
            if(name=="YoungPalm")
            {
                var crown=new Vector3(.15f,2.8f,0);
                m.Tube(Vector3.zero,crown,.13f,.07f,low?4:6,Bark);
                for(int leaf=0;leaf<(low?6:9);leaf++)
                {
                    Vector3 dir=Quaternion.Euler(0,leaf*137.5f,0)*Vector3.forward;
                    if(low)SimpleLeaf(m,crown,dir,2.1f,.46f,Leaf);
                    else
                    {
                        Blade(m,crown,dir,2.1f,.34f,leaf%2==0?Leaf:YoungLeaf);
                        for(int rib=1;rib<5;rib++)
                        {
                            Vector3 at=crown+dir*(rib*.37f)+Vector3.up*(Mathf.Sin(rib*.6f)*.5f);
                            Vector3 across=Vector3.Cross(Vector3.up,dir)*(.65f-rib*.07f);
                            m.Tri(at,at+across-dir*.2f-Vector3.up*.2f,at+dir*.28f,Leaf);
                            m.Tri(at,at+dir*.28f,at-across-dir*.2f-Vector3.up*.2f,YoungLeaf);
                        }
                    }
                }
            }
            else if(name=="ElephantEar")
            {
                for(int leaf=0;leaf<(low?5:9);leaf++)
                {
                    Vector3 dir=Quaternion.Euler(0,leaf*137.5f,0)*Vector3.forward;
                    Vector3 root=dir*.22f,top=dir*(.35f+(leaf%3)*.12f)+Vector3.up*(1.1f+(leaf%3)*.28f);
                    if(!low)m.Tube(root,top,.045f,.025f,5,stemColour);
                    if(low)SimpleLeaf(m,top,dir,1.25f,.65f,Leaf);
                    else
                    {
                        var across=Vector3.Cross(Vector3.up,dir);
                        Vector3 ridge=top+dir*.5f+Vector3.up*.3f,tip=top+dir*1.3f-Vector3.up*.35f;
                        Vector3 l=top-dir*.12f-across*.47f,r=top-dir*.12f+across*.47f;
                        m.Tri(top,l,ridge,DarkLeaf);m.Tri(top,ridge,r,Leaf);
                        m.Tri(l,top+dir*.55f-across*.70f,ridge,Leaf);
                        m.Tri(r,ridge,top+dir*.55f+across*.70f,YoungLeaf);
                        m.Tri(top+dir*.55f-across*.70f,tip,ridge,DarkLeaf);
                        m.Tri(ridge,tip,top+dir*.55f+across*.70f,Leaf);
                    }
                }
            }
            else if(name=="BroadleafShrub")
            {
                for(int branch=0;branch<5;branch++)
                {
                    Vector3 dir=Quaternion.Euler(0,branch*72,0)*Vector3.forward;
                    Vector3 tip=dir*.7f+Vector3.up*(1.3f+(branch%2)*.3f);
                    if(!low)m.Tube(Vector3.zero,tip,.08f,.025f,5,Bark);
                    for(int leaf=0;leaf<(low?1:5);leaf++)
                    {
                        Vector3 facing=Quaternion.Euler(0,(leaf-2)*48,0)*dir;
                        var start=low?tip:Vector3.Lerp(Vector3.up*.4f,tip,.35f+leaf*.13f);
                        if(low)SimpleLeaf(m,start,facing,1.3f,.6f,Leaf);
                        else Blade(m,start,facing,1.0f,.37f,leaf%2==0?DarkLeaf:Leaf);
                    }
                }
            }
            else
            {
                var flower=new Color(.86f,.25f,.065f,1);var warm=new Color(.98f,.57f,.10f,1);
                for(int stem=0;stem<3;stem++)
                {
                    Vector3 root=new Vector3((stem-1)*.45f,0,stem%2*.35f),top=root+Vector3.up*(1.6f+stem*.23f);
                    if(!low)m.Tube(root,top,.045f,.02f,5,stemColour);
                    for(int leaf=0;leaf<(low?2:4);leaf++)
                    {
                        Vector3 dir=Quaternion.Euler(0,leaf*112+stem*53,0)*Vector3.forward;
                        var start=root+Vector3.up*(.55f+leaf*.26f);
                        if(low)SimpleLeaf(m,start,dir,1.4f,.45f,Leaf);
                        else Blade(m,start,dir,1.4f,.4f,leaf%2==0?Leaf:YoungLeaf);
                    }
                    for(int bloom=0;bloom<(low?1:4);bloom++)
                    {
                        var at=top+Vector3.up*(bloom*.13f);
                        var dir=new Vector3((bloom%2==0?1:-1)*.32f,.16f,.08f);
                        if(low)m.Tri(at-Vector3.right*.2f,at+Vector3.up*.35f,at+Vector3.right*.2f,flower);
                        else m.Ellipsoid(at+dir*.45f,new Vector3(.22f,.08f,.08f),bloom%2==0?flower:warm,5,2);
                    }
                }
            }
            return true;
        }
        private static void SimpleLeaf(Draft m,Vector3 start,Vector3 dir,float length,float width,Color colour)
        {
            Vector3 across=Vector3.Cross(Vector3.up,dir)*width;
            var middle=start+dir*length*.45f+Vector3.up*.35f;
            m.Tri(start,middle-across,start+dir*length-Vector3.up*.25f,colour);
            m.Tri(start,start+dir*length-Vector3.up*.25f,middle+across,colour);
        }
    }
}
