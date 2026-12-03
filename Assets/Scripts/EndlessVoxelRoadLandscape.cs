using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class EndlessVoxelRoad
    {
        internal Transform SceneryTarget => target;
        internal bool HasNaturalRoadEdges => trackDefinition != null && trackDefinition.roadMaterial != null &&
            trackDefinition.roadMaterial.HasProperty("_SandColor");
        internal bool IsSceneryPresentation => recyclingSuspended || keepFinishRearCoverage || finishSceneryDistance.HasValue;
        internal int AppendRoadsideInstances(Dictionary<(Mesh, Material), List<Matrix4x4>> batches, Plane[] planes, Camera camera)
        {
            if (trackDefinition == null || trackDefinition.landscape == null) return 0;
            int count=0;
            foreach (var segment in visibleSegments)
                if (segment.visual != null && segment.visual.TryGetComponent<VoxelRoadsideInstances>(out var instances))
                    count+=instances.Append(batches, planes, camera);
            return count;
        }
        /// <summary>Never extends the path: safe while initial segment visuals are being built.
        /// Current roads are monotonic in world Z (heading is restricted below 90 degrees).</summary>
        private System.Func<float,VoxelTrackPose> landscapeExistingFrame;
        internal bool AllowsLandscapePlacement(Vector3 position,float radius)=>AllowsLandscapeVegetation(position,radius,false);
        internal bool AllowsLandscapeGroundCover(Vector3 position,float radius)=>AllowsLandscapeVegetation(position,radius,true);
        private bool AllowsLandscapeVegetation(Vector3 position, float radius,bool lowCover)
        {
            var profile = trackDefinition != null ? trackDefinition.landscape : null;
            if (profile == null || pathSegments.Count == 0) return true;
            var pose = LandscapeFrameAtZ(position.z, out float distance);
            float lateral = (position.x - pose.position.x) * Mathf.Max(.1f, pose.right.x);
            if (lateral - radius < -profile.BeachInnerExtent(distance, roadWidth) + .3f) return false;
            landscapeExistingFrame??=ExistingLandscapeFrame;
            if(!profile.AllowsScenicVegetation(position,radius,distance,landscapeExistingFrame,roadWidth,lateral))return false;
            if(!profile.integratedScenery)return !profile.IsReserved(distance, lateral, radius);
            if(lateral+radius<0)return true;
            return profile.AllowsFeatureVegetation(position,radius,distance,landscapeExistingFrame,lowCover);
        }

        private VoxelTrackPose ExistingLandscapeFrame(float distance)
        {
            // Do not append path-only chunks from CreateSegmentVisual/ground-cover construction.
            var first=pathSegments[0];
            if(distance<first.startDistance)return new VoxelTrackPose(first.startPosition+HeadingForward(first.startHeading)*(distance-first.startDistance),first.startHeading);
            int index=Mathf.Clamp(Mathf.FloorToInt((distance-first.startDistance)/Mathf.Max(.01f,segmentLength)),0,pathSegments.Count-1);
            var segment=pathSegments[index];
            if(distance>segment.startDistance+segmentLength)
            {
                var end=EvaluateSegment(segment,segmentLength);
                return new VoxelTrackPose(end.position+end.forward*(distance-segment.startDistance-segmentLength),Mathf.Atan2(end.forward.x,end.forward.z)*Mathf.Rad2Deg);
            }
            return EvaluateSegment(segment,distance-segment.startDistance);
        }

        internal VoxelTrackPose LandscapeFrameAtZ(float z, out float distance)
        {
            int lo = 0, hi = pathSegments.Count - 1;
            while (lo < hi)
            {
                int middle = (lo + hi + 1) / 2;
                if (pathSegments[middle].startPosition.z <= z) lo = middle; else hi = middle - 1;
            }
            var segment = pathSegments[lo];
            float local = (z - segment.startPosition.z) / Mathf.Max(.1f, HeadingForward(segment.startHeading).z);
            if (lo == 0 && local < 0)
            {
                distance = segment.startDistance + local;
                return new VoxelTrackPose(segment.startPosition + HeadingForward(segment.startHeading) * local, segment.startHeading);
            }
            VoxelTrackPose pose = EvaluateSegment(segment, local);
            for (int i = 0; i < 3; i++)
            {
                local = Mathf.Clamp(local + (z - pose.position.z) / Mathf.Max(.1f, pose.forward.z), 0, segmentLength);
                pose = EvaluateSegment(segment, local);
            }
            distance = segment.startDistance + local;
            return pose;
        }

        private void RefreshLandscape()
        {
            var profile = trackDefinition != null ? trackDefinition.landscape : null;
            var landscape = GetComponent<VoxelRoadLandscape>();
            if (profile != null)
            {
                if (landscape == null) landscape = gameObject.AddComponent<VoxelRoadLandscape>();
                landscape.Refresh(this, profile);
            }
            else if (landscape != null) landscape.Clear();
            if (continuousGround != null)
                continuousGround.GetComponent<MeshRenderer>().enabled = profile == null;
        }
    }
}
