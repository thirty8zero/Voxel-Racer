using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;

namespace VoxelRacer
{
    public sealed partial class VoxelDistantScenery
    {
        private sealed class ForestSpecies
        {
            public VoxelScenerySet.Entry source;
            public VoxelForestPalette.Entry model;
            public float radius;
            public int detailTriangles, canopyTriangles;
        }
        private struct ForestTree
        {
            public Matrix4x4 matrix;
            public Bounds bounds;
            public int species;
            public float radius;
            public float distance, lateral;
        }
        private sealed class ForestCell
        {
            public readonly List<ForestTree> trees=new(100);
            public Bounds bounds;
            public int generation;
        }
        private static readonly ProfilerMarker forestMarker=new("VoxelTropicalForest.Prepare");
        private readonly Dictionary<int,ForestCell> forestCells=new();
        private readonly List<int> forestQueue=new(), forestExpired=new();
        private readonly List<ForestSpecies> forestSpecies=new();
        private readonly Dictionary<(Mesh mesh,Material material,bool canopy,bool middle),List<Matrix4x4>> forestBatches=new();
        private readonly RoadSamples forestRoadSamples=new();
        private VoxelLandscapeProfile forestProfile;
        private VoxelScenerySet forestSet;
        private VoxelForestPalette forestPalette;
        private Func<float,VoxelTrackPose> forestEvaluate, forestEvaluateOpening;
        private MaterialPropertyBlock forestDetailProperties,forestCanopyProperties;
        private MaterialPropertyBlock middleDetailProperties,middleCanopyProperties;
        private int forestFocus=int.MinValue,forestCursor,forestGeneration,forestSetRevision;
        private uint forestPathRevision;
        private bool forestPlanning;
        private float forestWeight, middleWeight;
        public int VisibleMiddlePlantCount {get;private set;}
        public int CachedForestTreeCount {get;private set;}
        public int VisibleForestDetailCount {get;private set;}
        public int VisibleForestCanopyCount {get;private set;}
        public int ForestDrawCallCount {get;private set;}
        public int ForestTriangleCount {get;private set;}
        internal bool IsTropicalForestReady=>forestCursor>=forestQueue.Count;

        private void PrepareTropicalForest(Camera camera,VoxelScenerySet set)
        {
            var profile=road.trackDefinition!=null?road.trackDefinition.landscape:null;
            if(profile==null||profile.forestPalette==null){ClearTropicalForest();return;}
            using var sample=forestMarker.Auto();
            bool settings=forestProfile!=profile||forestSet!=set||forestPalette!=profile.forestPalette||forestSetRevision!=set.Revision;
            if(settings)
            {
                ClearTropicalForest();forestProfile=profile;forestSet=set;forestPalette=profile.forestPalette;forestSetRevision=set.Revision;
                forestEvaluate=road.Evaluate;forestEvaluateOpening=road.EvaluateOpeningTarget;
                forestWeight=middleWeight=0;
                foreach(var entry in set.entries)
                {
                    if(entry==null||entry.prefab==null||entry.weight<=0)continue;
                    VoxelForestPalette.Entry model=null;
                    foreach(var candidate in forestPalette.entries)if(candidate.prefab==entry.prefab){model=candidate;break;}
                    if(model==null||model.detailedMesh==null||model.canopyMesh==null||model.material==null)continue;
                    if(model.middleLayer&&!profile.regionalVegetation)continue;
                    var e=model.detailedMesh.bounds.extents;
                    forestSpecies.Add(new ForestSpecies{source=entry,model=model,radius=Mathf.Max(entry.radius,Mathf.Max(e.x,e.z)),
                        detailTriangles=(int)model.detailedMesh.GetIndexCount(0)/3,canopyTriangles=(int)model.canopyMesh.GetIndexCount(0)/3});
                    if(model.middleLayer)middleWeight+=entry.weight;else forestWeight+=entry.weight;
                }
                forestDetailProperties=new MaterialPropertyBlock();forestCanopyProperties=new MaterialPropertyBlock();
                SetForestProperties(forestDetailProperties,1,profile);SetForestProperties(forestCanopyProperties,2,profile);
                middleDetailProperties=new MaterialPropertyBlock();middleCanopyProperties=new MaterialPropertyBlock();
                SetForestProperties(middleDetailProperties,1,profile);SetForestProperties(middleCanopyProperties,2,profile);
                foreach(var block in new[]{middleDetailProperties,middleCanopyProperties})
                {block.SetFloat("_DrawDistance",profile.middlePlantDistance);block.SetFloat("_FadeStart",Mathf.Max(30,profile.middlePlantDistance-45));}
            }
            if(forestSpecies.Count==0)return;
            float span=road.segmentLength;
            int focus=Mathf.FloorToInt(road.SceneryTrackDistance/span);
            bool planning=road.HasOpeningPlan;
            // Committing the fully prepared opening keeps the same target route.
            // Retain those trees instead of rebuilding the entire forest under black.
            bool openingCommitted=forestPlanning&&!planning&&
                (road.PathRevision==forestPathRevision||road.PathRevision==forestPathRevision+1);
            bool routeChanged=!openingCommitted&&(road.PathRevision!=forestPathRevision||planning!=forestPlanning);
            if(openingCommitted){forestPathRevision=road.PathRevision;forestPlanning=false;}
            if(routeChanged)forestGeneration++;
            if(settings||routeChanged||focus!=forestFocus)
            {
                forestFocus=focus;forestPathRevision=road.PathRevision;forestPlanning=planning;
                float coverage=Mathf.Min(Mathf.Max(300,profile.forestDistance),road.horizonRoadDistance);
                int extent=Mathf.CeilToInt((coverage+90)/span);
                forestExpired.Clear();
                foreach(var cell in forestCells)if(Mathf.Abs(cell.Key-focus)>extent)forestExpired.Add(cell.Key);
                foreach(int key in forestExpired){CachedForestTreeCount-=forestCells[key].trees.Count;forestCells.Remove(key);}
                forestQueue.Clear();forestCursor=0;
                for(int key=focus-extent;key<=focus+extent;key++)
                    if(!forestCells.TryGetValue(key,out var cell)||cell.generation!=forestGeneration)forestQueue.Add(key);
                forestQueue.Sort(CompareForestCells);
                // This reference covers future curves and both sides of the full forest, rather than just the detailed road.
                forestRoadSamples.Capture(road.SceneryTrackDistance,coverage+profile.forestHalfWidth+100,planning?forestEvaluateOpening:forestEvaluate);
            }
            int budget=Application.isPlaying?4:int.MaxValue;
            while(forestCursor<forestQueue.Count&&budget-->0)
            {
                int key=forestQueue[forestCursor++];
                if(forestCells.TryGetValue(key,out var old))CachedForestTreeCount-=old.trees.Count;
                var cell=BuildForestCell(key,profile,planning?forestEvaluateOpening:forestEvaluate);
                forestCells[key]=cell;CachedForestTreeCount+=cell.trees.Count;
            }
            foreach(var batch in forestBatches.Values)batch.Clear();
            VisibleForestDetailCount=VisibleForestCanopyCount=ForestTriangleCount=ForestDrawCallCount=0;
            VisibleMiddlePlantCount=0;
            float far=Mathf.Min(camera.farClipPlane,profile.forestDistance);
            foreach(var cell in forestCells.Values)
            {
                if(!GeometryUtility.TestPlanesAABB(planes,cell.bounds))continue;
                foreach(var tree in cell.trees)
                {
                    var offset=tree.bounds.center-camera.transform.position;offset.y=0;float distance=offset.magnitude;
                    if(distance>far+tree.radius||!GeometryUtility.TestPlanesAABB(planes,tree.bounds))continue;
                    var species=forestSpecies[tree.species];
                    if(species.model.middleLayer)
                    {
                        if(distance>profile.middlePlantDistance+tree.radius)continue;
                        VisibleMiddlePlantCount++;
                    }
                    if(distance<profile.treeDetailEnd+tree.radius)
                    {ForestBatch(species.model.detailedMesh,species.model.material,false,species.model.middleLayer).Add(tree.matrix);VisibleForestDetailCount++;ForestTriangleCount+=species.detailTriangles;}
                    if(distance>profile.treeDetailStart-tree.radius)
                    {ForestBatch(species.model.canopyMesh,species.model.material,true,species.model.middleLayer).Add(tree.matrix);VisibleForestCanopyCount++;ForestTriangleCount+=species.canopyTriangles;}
                }
            }
            foreach(var batch in forestBatches.Values)ForestDrawCallCount+=(batch.Count+1022)/1023;
        }

        private int CompareForestCells(int a,int b)=>Mathf.Abs(a-forestFocus).CompareTo(Mathf.Abs(b-forestFocus));
        private List<Matrix4x4> ForestBatch(Mesh mesh,Material material,bool canopy,bool middle)
        {
            var key=(mesh,material,canopy,middle);
            if(!forestBatches.TryGetValue(key,out var batch))forestBatches.Add(key,batch=new List<Matrix4x4>(512));
            return batch;
        }
        private static void SetForestProperties(MaterialPropertyBlock block,int mode,VoxelLandscapeProfile profile)
        {
            block.SetFloat("_LodMode",mode);block.SetFloat("_LodStart",profile.treeDetailStart);block.SetFloat("_LodEnd",profile.treeDetailEnd);
            block.SetFloat("_DrawDistance",profile.forestDistance);block.SetFloat("_FadeStart",Mathf.Max(profile.treeDetailEnd+40,profile.forestDistance-110));
        }

        private ForestCell BuildForestCell(int key,VoxelLandscapeProfile profile,Func<float,VoxelTrackPose> evaluate)
        {
            var cell=new ForestCell{generation=forestGeneration};
            var random=new System.Random(unchecked(profile.scenerySeed^key*73856093));
            float Next()=>(float)random.NextDouble();
            int min=Mathf.Max(0,Mathf.Min(forestSet.minimumPerSegment,forestSet.maximumPerSegment));
            int max=Mathf.Max(min,forestSet.maximumPerSegment);
            int requested=random.Next(min,max+1);
            for(int band=0;band<(profile.regionalVegetation&&middleWeight>0?3:2);band++)
            for(int side=-1;side<=1;side+=2)
            {
                bool middle=band==2;
                int wanted=(middle?profile.middlePlantsPerSection:band==0?requested:profile.outerTreesPerSection)/2,accepted=0;
                if(profile.regionalVegetation)
                {
                    var centreRegion=profile.VegetationRegion((key+.5f)*road.segmentLength,side*20);
                    wanted=Mathf.RoundToInt(wanted*(middle?centreRegion.middleDensity:centreRegion.treeDensity));
                }
                for(int attempt=0;attempt<wanted*8&&accepted<wanted;attempt++)
                {
                    float choice=Next();int chosen=ChooseForestSpecies(choice,middle,Vector4.one,false);
                    if(chosen<0)continue;
                    var species=forestSpecies[chosen];var entry=species.source;
                    float scaleChoice=Next();
                    float scale=Mathf.Lerp(Mathf.Max(.1f,Mathf.Min(entry.scaleRange.x,entry.scaleRange.y)),Mathf.Max(.1f,Mathf.Max(entry.scaleRange.x,entry.scaleRange.y)),scaleChoice);
                    float radius=species.radius*scale;
                    float nearest=road.roadWidth*.5f+Mathf.Max(entry.roadClearance,middle?profile.middlePlantRoadClearance:profile.largeTreeRoadClearance)+radius;
                    float nearEdge=road.roadWidth*.5f+Mathf.Max(1,entry.maximumRoadDistance);
                    float low=band!=1?nearest:Mathf.Max(nearEdge+radius,nearest);
                    float high=band!=1?nearEdge:Mathf.Min(profile.forestHalfWidth,road.groundWidth*.5f-radius);
                    if(high<=low)continue;
                    float d=(key+.04f+Next()*.92f)*road.segmentLength;
                    float lateralChoice=Next(),lateral=side*Mathf.Lerp(low,high,lateralChoice);
                    var region=profile.VegetationRegion(d,lateral);
                    if(profile.regionalVegetation)
                    {
                        chosen=ChooseForestSpecies(choice,middle,region.mix,true);if(chosen<0)continue;
                        species=forestSpecies[chosen];entry=species.source;
                        scale=Mathf.Lerp(Mathf.Max(.1f,Mathf.Min(entry.scaleRange.x,entry.scaleRange.y)),Mathf.Max(.1f,Mathf.Max(entry.scaleRange.x,entry.scaleRange.y)),scaleChoice);
                        radius=species.radius*scale;
                        nearest=road.roadWidth*.5f+Mathf.Max(entry.roadClearance,middle?profile.middlePlantRoadClearance:profile.largeTreeRoadClearance)+radius;
                        nearEdge=road.roadWidth*.5f+Mathf.Max(1,entry.maximumRoadDistance);
                        low=band!=1?nearest:Mathf.Max(nearEdge+radius,nearest);
                        high=band!=1?nearEdge:Mathf.Min(profile.forestHalfWidth,road.groundWidth*.5f-radius);
                        if(high<=low)continue;
                        lateral=side*Mathf.Lerp(low,high,lateralChoice);
                    }
                    var pose=evaluate(d);
                    Vector3 position=pose.position+pose.right*lateral;
                    float density=forestSet.PlacementDensity(position)*profile.VegetationClumpDensity(d,lateral)*(middle?region.middleDensity:region.treeDensity);
                    if(Next()>density||!forestRoadSamples.AllowsLandscape(position,radius,road)||
                        forestRoadSamples.WithinClearance(position,road.roadWidth*.5f+radius+1))continue;
                    bool blocked=false;
                    foreach(var other in cell.trees)
                    {
                        Vector3 delta=other.matrix.GetColumn(3);delta-=position;delta.y=0;
                        // Shrubs can grow beneath tree crowns; retain real trunk/plant clearance.
                        bool otherMiddle=forestSpecies[other.species].model.middleLayer;
                        float separation=(radius+other.radius)*.72f+entry.spacing;
                        if(middle!=otherMiddle)separation=radius*.65f+.6f+entry.spacing;
                        if(delta.sqrMagnitude<separation*separation){blocked=true;break;}
                    }
                    if(blocked)continue;
                    var matrix=Matrix4x4.TRS(position,Quaternion.Euler(0,entry.randomRotation?Next()*360:0,0),Vector3.one*scale);
                    var bounds=species.model.detailedMesh.bounds;var e=bounds.extents;
                    Vector3 a=matrix.MultiplyVector(new Vector3(e.x,0,0)),b=matrix.MultiplyVector(new Vector3(0,e.y,0)),c=matrix.MultiplyVector(new Vector3(0,0,e.z));
                    Vector3 extent=new(Mathf.Abs(a.x)+Mathf.Abs(b.x)+Mathf.Abs(c.x),Mathf.Abs(a.y)+Mathf.Abs(b.y)+Mathf.Abs(c.y),Mathf.Abs(a.z)+Mathf.Abs(b.z)+Mathf.Abs(c.z));
                    var worldBounds=new Bounds(matrix.MultiplyPoint3x4(bounds.center),extent*2+Vector3.one*.4f);
                    cell.trees.Add(new ForestTree{matrix=matrix,bounds=worldBounds,species=chosen,radius=radius,distance=d,lateral=lateral});
                    if(accepted==0&&cell.trees.Count==1)cell.bounds=worldBounds;else cell.bounds.Encapsulate(worldBounds);
                    accepted++;
                }
            }
            return cell;
        }

        private int ChooseForestSpecies(float sample,bool middle,Vector4 region,bool regional)
        {
            float total=0;
            foreach(var species in forestSpecies)if(species.model.middleLayer==middle)
                total+=species.source.weight*(regional?Mathf.Max(0,Vector4.Dot(region,species.model.regionWeights)):1);
            if(total<=0)return -1;
            float roll=sample*total;int last=-1;
            for(int i=0;i<forestSpecies.Count;i++)
            {
                var species=forestSpecies[i];if(species.model.middleLayer!=middle)continue;
                float weight=species.source.weight*(regional?Mathf.Max(0,Vector4.Dot(region,species.model.regionWeights)):1);
                if(weight<=0)continue;last=i;roll-=weight;if(roll<=0)return i;
            }
            return last;
        }

        private void SubmitTropicalForest(Camera camera)
        {
            foreach(var group in forestBatches)
            for(int start=0;start<group.Value.Count;start+=1023)
            {
                int count=Mathf.Min(1023,group.Value.Count-start);group.Value.CopyTo(start,drawBuffer,0,count);
                var block=group.Key.middle?(group.Key.canopy?middleCanopyProperties:middleDetailProperties):
                    group.Key.canopy?forestCanopyProperties:forestDetailProperties;
                if(SystemInfo.supportsInstancing&&group.Key.material.enableInstancing)
                    Graphics.DrawMeshInstanced(group.Key.mesh,0,group.Key.material,drawBuffer,count,block,ShadowCastingMode.Off,false,gameObject.layer,camera,LightProbeUsage.Off);
                else for(int i=0;i<count;i++)Graphics.DrawMesh(group.Key.mesh,drawBuffer[i],group.Key.material,gameObject.layer,camera,0,block,ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
            }
        }
        private void ClearTropicalForest()
        {
            forestCells.Clear();forestQueue.Clear();forestExpired.Clear();forestSpecies.Clear();forestBatches.Clear();
            forestProfile=null;forestSet=null;forestPalette=null;forestFocus=int.MinValue;forestCursor=0;
            CachedForestTreeCount=VisibleForestDetailCount=VisibleForestCanopyCount=ForestTriangleCount=ForestDrawCallCount=0;
            VisibleMiddlePlantCount=0;
        }
    }
}
