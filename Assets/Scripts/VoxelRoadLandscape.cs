using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Unity.Profiling;

namespace VoxelRacer
{
    /// <summary>Bounded coastal terrain and prebuilt landmarks. All detail remains in the base scenery system.</summary>
    [DisallowMultipleComponent]
    public sealed partial class VoxelRoadLandscape : MonoBehaviour
    {
        private static readonly ProfilerMarker marker = new("VoxelLandscape.Refresh");
        private readonly List<Vector3> vertices = new(4096);
        private readonly List<Vector2> uv = new(4096);
        private readonly List<int> triangles = new(8192);
        private readonly Dictionary<int, GameObject> landmarks = new();
        private readonly Dictionary<int, Vector2Int> featureBudgets = new();
        private readonly List<int> expired = new();
        private VoxelLandscapeMesh land, sand, bank, foam, sea;
        private VoxelLandscapeProfile lastProfile;
        private float lastFocus = float.NaN;
        private uint lastRevision;
        public int ActiveLandmarks => landmarks.Count;
        public int ActiveFeatureTriangles { get; private set; }
        public int ActiveFeatureRenderers { get; private set; }
        public int TerrainVertexCount => land != null && land.Mesh != null ? land.Mesh.vertexCount : 0;

        public void Refresh(EndlessVoxelRoad road, VoxelLandscapeProfile profile)
        {
            float focus = Mathf.Floor(road.SceneryTrackDistance / 30f) * 30f;
            if (lastProfile == profile && lastFocus == focus && lastRevision == road.PathRevision && land != null) return;
            using var sample = marker.Auto();
            if (lastProfile != profile) Clear();
            float reach = Mathf.Max(road.horizonRoadDistance + 400f, 1200f);
            // Coverage includes rear-facing finish/death shots and the entire visible ocean horizon.
            float start = Mathf.Floor((focus - reach) / 6f) * 6f;
            float end = Mathf.Ceil((focus + reach) / 6f) * 6f;
            road.EnsurePathCovers(end + Mathf.Max(90,profile.MaximumFeatureHalfLength+30));
            land = Ensure(land, "Tropical Land", profile.terrainMaterial);
            sand = Ensure(sand, "Tropical Shore", profile.sandMaterial);
            bank = Ensure(bank, "Tropical Embankment", profile.sandMaterial);
            foam = Ensure(foam, "Tropical Shore Foam", profile.foamMaterial);
            sea = Ensure(sea, "Tropical Ocean", profile.seaMaterial);
            BuildRibbon(land, road, profile, start, end, 0);
            BuildRibbon(sand, road, profile, start, end, 1);
            BuildRibbon(bank, road, profile, start, end, 2);
            BuildRibbon(foam, road, profile, start, end, 3);
            Vector3 centre = road.Evaluate(focus).position;
            vertices.Clear(); uv.Clear(); triangles.Clear();
            Add(new Vector3(centre.x - 2400, -.82f, centre.z - 2400), Vector2.zero);
            Add(new Vector3(centre.x + 2400, -.82f, centre.z - 2400), Vector2.right);
            Add(new Vector3(centre.x - 2400, -.82f, centre.z + 2400), Vector2.up);
            Add(new Vector3(centre.x + 2400, -.82f, centre.z + 2400), Vector2.one);
            Quad(0); sea.UpdateMesh(vertices, uv, triangles);
            RefreshLandmarks(road, profile, focus, reach);
            RefreshScenicLandmarks(road, profile, focus, reach);
            lastProfile = profile; lastFocus = focus; lastRevision = road.PathRevision;
        }

        private VoxelLandscapeMesh Ensure(VoxelLandscapeMesh current, string label, Material material)
        {
            if (current == null)
            {
                var existing = transform.Find(label);
                if (existing != null) current = existing.GetComponent<VoxelLandscapeMesh>();
                if (current == null)
                {
                    var go = new GameObject(label, typeof(MeshFilter), typeof(MeshRenderer), typeof(VoxelLandscapeMesh));
                    go.transform.SetParent(transform, false); current = go.GetComponent<VoxelLandscapeMesh>();
                }
            }
            current.gameObject.SetActive(true);
            var renderer = current.GetComponent<MeshRenderer>(); renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            return current;
        }

        private void BuildRibbon(VoxelLandscapeMesh owner, EndlessVoxelRoad road, VoxelLandscapeProfile profile, float start, float end, int type)
        {
            vertices.Clear(); uv.Clear(); triangles.Clear();
            int row = 0;
            for (float d = start; d <= end + .1f; d += 6f, row++)
            {
                var pose = road.Evaluate(d);
                // Horizontal cross-sections avoid folded terrain on the inside of bends.
                float shore = pose.position.x - profile.LeftExtent(d, road.roadWidth) / Mathf.Max(.1f, pose.right.x);
                float beachInner = pose.position.x - profile.BeachInnerExtent(d, road.roadWidth) / Mathf.Max(.1f, pose.right.x);
                float bankWidth = profile.ShoreBankWidth(d);
                if (type == 3)
                {
                    // Follow the bank's slope before spreading over the sea. UV.x is metres offshore.
                    for (int cross = 0; cross < 6; cross++)
                    {
                        float offshore = cross == 0 ? 0 : cross == 1 ? bankWidth * .5f : cross == 2 ? bankWidth : cross == 3 ? bankWidth + 1.2f : cross == 4 ? bankWidth + 2.6f : bankWidth + 4.2f;
                        float height = Mathf.Lerp(-.14f, -.82f, Mathf.Clamp01(offshore / bankWidth)) + .028f;
                        Add(new Vector3(shore - offshore, height, pose.position.z), new Vector2(offshore, d));
                    }
                    if (row > 0)
                        for (int cross = 0; cross < 5; cross++)
                        {
                            int a = (row - 1) * 6 + cross, b = row * 6 + cross;
                            triangles.Add(a); triangles.Add(a + 1); triangles.Add(b);
                            triangles.Add(a + 1); triangles.Add(b + 1); triangles.Add(b);
                        }
                    continue;
                }
                float left, right, yl, yr;
                if (type == 0) { left = beachInner; right = pose.position.x + 1600; yl = yr = -.14f; }
                else if (type == 1) { left = shore; right = beachInner; yl = yr = -.14f; }
                else if (type == 2) { left = shore - bankWidth; right = shore; yl = -.85f; yr = -.14f; }
                else { left = shore - 2.2f; right = shore - 1.2f; yl = yr = -.80f; }
                Add(new Vector3(left, yl, pose.position.z), new Vector2(0, d * .06f));
                Add(new Vector3(right, yr, pose.position.z), new Vector2(1, d * .06f));
                if (row > 0) Quad((row - 1) * 2);
            }
            owner.UpdateMesh(vertices, uv, triangles);
        }

        private void Add(Vector3 world, Vector2 texcoord)
        { vertices.Add(transform.InverseTransformPoint(world)); uv.Add(texcoord); }
        private void Quad(int first)
        { triangles.Add(first); triangles.Add(first + 2); triangles.Add(first + 1); triangles.Add(first + 1); triangles.Add(first + 2); triangles.Add(first + 3); }

        private void RefreshLandmarks(EndlessVoxelRoad road, VoxelLandscapeProfile profile, float focus, float reach)
        {
            expired.Clear();
            foreach (var pair in landmarks)
                if (!profile.TryGetFeature(pair.Key,out var feature) ||
                    Mathf.Abs(feature.distance-focus)>reach+feature.halfSize.y)
                    expired.Add(pair.Key);
            foreach (int key in expired)
            {
                ActiveFeatureTriangles-=featureBudgets[key].x;
                ActiveFeatureRenderers-=featureBudgets[key].y;
                featureBudgets.Remove(key);Release(landmarks[key]);landmarks.Remove(key);
            }
            for(int kind=0;kind<(profile.variableRoute?2:1);kind++)
            {
                float period=profile.variableRoute?(kind==0?profile.WaterfallCellLength:profile.RightCellLength):Mathf.Max(600,profile.repeatDistance);
                int first=Mathf.Max(0,Mathf.FloorToInt((focus-reach-profile.MaximumFeatureHalfLength)/period)-1);
                int last=Mathf.CeilToInt((focus+reach+profile.MaximumFeatureHalfLength)/period)+1;
                for(int index=first;index<=last;index++)
                {
                    int key=index*2+kind;
                    if(!profile.TryGetFeature(key,out var feature)||Mathf.Abs(feature.distance-focus)>reach+feature.halfSize.y)continue;
                    if(!landmarks.TryGetValue(key,out var instance)||instance==null)
                    {
                        instance=Instantiate(feature.prefab,transform);
                        instance.name=feature.kind+" Section "+index;
                        // Full size from beyond the fog; retain enough rear coverage for finish cameras.
                        landmarks[key]=instance;
                        int triangles=0;
                        foreach(var filter in instance.GetComponentsInChildren<MeshFilter>())
                            if(filter.sharedMesh!=null)triangles+=(int)filter.sharedMesh.GetIndexCount(0)/3;
                        int renderers=instance.GetComponentsInChildren<Renderer>().Length;
                        featureBudgets[key]=new Vector2Int(triangles,renderers);
                        ActiveFeatureTriangles+=triangles;ActiveFeatureRenderers+=renderers;
                    }
                    var pose=road.Evaluate(feature.distance);
                    instance.transform.SetPositionAndRotation(pose.position+pose.right*feature.offset,pose.rotation);
                    instance.transform.localScale=feature.scale;
                }
            }
        }

        public void Clear()
        {
            ClearScenicLandmarks();
            foreach (var pair in landmarks) Release(pair.Value);
            landmarks.Clear();
            featureBudgets.Clear();
            ActiveFeatureTriangles=ActiveFeatureRenderers=0;
            foreach (var mesh in new[] { land, sand, bank, foam, sea }) if (mesh != null) Release(mesh.gameObject);
            land = sand = bank = foam = sea = null; lastProfile = null; lastFocus = float.NaN;
        }
        private static void Release(Object value)
        { if (value == null) return; if (Application.isPlaying) Destroy(value); else DestroyImmediate(value); }
    }
}
