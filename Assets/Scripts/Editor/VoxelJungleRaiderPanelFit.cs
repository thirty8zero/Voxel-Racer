using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderPanelFit
    {
        // The quarter panels own x=+/-(.92..1.04). Keep the original voxel
        // grid/count and trim only cells crossing a neighbouring panel boundary.
        private static void Clip(string name,ref Vector3 centre,ref Vector3 size,int axis,float minimum,float maximum)
        {
            float a=Mathf.Max(centre[axis]-size[axis]*.5f,minimum);
            float b=Mathf.Min(centre[axis]+size[axis]*.5f,maximum);
            if(b<=a)throw new InvalidOperationException("Panel trim removed a voxel: "+name);
            centre[axis]=(a+b)*.5f;size[axis]=b-a;
        }
        internal static void FitVoxel(string name,ref Vector3 centre,ref Vector3 size)
        {
            if(name=="Quarter panel voxel")
            {
                // Terminal side blocks now close the corners previously hidden
                // under the full-width end panels. Reuse the existing four cells.
                float upper=centre.y+size.y*.5f;
                float lower=centre.z< -2.19f && upper>1.37f && upper<1.38f?1.08f:
                    centre.z>2.22f && upper>1.37f && upper<1.38f?1.21f:centre.y-size.y*.5f;
                centre.y=(lower+upper)*.5f;size.y=upper-lower;
            }
            if(name=="Hood" || name=="Rear tailgate" || name=="Front panel" || name=="Windscreen scuttle voxel")Clip(name,ref centre,ref size,0,-.92f,.92f);
            if(name=="Hood")Clip(name,ref centre,ref size,2,.90f,float.PositiveInfinity);
            if(name=="Windscreen header voxel")Clip(name,ref centre,ref size,2,.50f,float.PositiveInfinity);
            if(name=="Headlamp surround")Clip(name,ref centre,ref size,2,2.33f,float.PositiveInfinity);
            if(name=="Front door glass voxel")
            {
                int row=Mathf.Clamp(Mathf.RoundToInt((centre.y-1.87f)/.1f),0,5);
                Clip(name,ref centre,ref size,2,float.NegativeInfinity,.78f-row*.06f-.08f);
            }
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Repair Body Panel Overlaps")]
        public static void Repair()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Repair the saved model in Edit Mode.");
            var root=PrefabUtility.LoadPrefabContents(VoxelJungleRaiderBuilder.PrefabPath);int changed=0;
            try
            {
                foreach(var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var transform=renderer.transform;var bounds=renderer.GetComponent<MeshFilter>().sharedMesh.bounds;
                    Vector3 before=root.transform.InverseTransformPoint(transform.TransformPoint(bounds.center));
                    Vector3 originalSize=Vector3.Scale(bounds.size,transform.lossyScale),centre=before,size=originalSize;
                    FitVoxel(renderer.name,ref centre,ref size);
                    if((centre-before).sqrMagnitude<1e-12f && (size-originalSize).sqrMagnitude<1e-12f)continue;
                    if(Quaternion.Angle(root.transform.rotation,transform.rotation)>.001f)throw new InvalidOperationException("Panel must remain axis-aligned: "+renderer.name);
                    var children=transform.Cast<Transform>().ToArray();
                    foreach(var child in children)child.SetParent(root.transform,true);
                    transform.localScale=Vector3.Scale(transform.localScale,new Vector3(size.x/originalSize.x,size.y/originalSize.y,size.z/originalSize.z));
                    transform.position+=root.transform.TransformPoint(centre)-transform.TransformPoint(bounds.center);
                    foreach(var child in children)child.SetParent(transform,true);
                    changed++;
                }
                if(changed>0)PrefabUtility.SaveAsPrefabAsset(root,VoxelJungleRaiderBuilder.PrefabPath);
            }
            finally{PrefabUtility.UnloadPrefabContents(root);}
            VoxelJungleRaiderDigitalCamouflage.Apply();
            VoxelJungleRaiderPanelOverlapValidation.Run();
            Debug.Log($"Repaired {changed} Raider panel voxels; original piece count, child fittings, rig and tuning retained.");
        }
    }
}
