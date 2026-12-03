using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelRacer
{
    /// <summary>One combined crossed-card mesh per recycled road segment, with no per-plant objects.</summary>
    public sealed class VoxelDesertGroundCover : MonoBehaviour
    {
        public int ClumpCount { get; private set; }
        public int DetailCount { get; private set; }
        private Mesh generatedMesh;
        private Vector3[] straightVertices, straightNormals, curvedVertices, curvedNormals;
        private List<Vector3> straightPivots, curvedPivots;
        private struct Card
        {
            public Vector3[] vertices, normals;
            public Vector2[] uv;
            public Color[] colours;
            public int[] triangles;
            public Bounds bounds;
        }

        internal static void Build(Transform segment, EndlessVoxelRoad road, float startDistance,
            System.Func<float, VoxelTrackPose> sample, VoxelCreekCrossing creek = null)
        {
            var tuning = road.trackDefinition != null ? road.trackDefinition.scenerySet?.groundCover : null;
            if (tuning == null || !tuning.enabled || tuning.material == null || tuning.variants.Length == 0 || tuning.clumpsPerSegment <= 0) return;
            var root = new GameObject("Clustered Desert Ground Cover", typeof(MeshFilter), typeof(MeshRenderer), typeof(VoxelDesertGroundCover));
            root.transform.SetParent(segment, false);
            root.transform.position = sample(road.segmentLength * .5f).position;
            var owner = root.GetComponent<VoxelDesertGroundCover>();
            var vertices = new List<Vector3>(tuning.clumpsPerSegment * 8); var normals = new List<Vector3>(tuning.clumpsPerSegment * 8);
            var uv = new List<Vector2>(tuning.clumpsPerSegment * 8); var colours = new List<Color32>(tuning.clumpsPerSegment * 8);
            var growthPivots = new List<Vector3>(tuning.clumpsPerSegment * 8);
            var indices = new List<int>(tuning.clumpsPerSegment * 12);
            // Fetch asset arrays once per variant, not once per plant during chunk recycling.
            var landscape=road.trackDefinition!=null?road.trackDefinition.landscape:null;
            int detailVariants=landscape!=null&&landscape.groundDetails?landscape.groundDetailMeshes.Length:0;
            var cards = new Card[tuning.variants.Length+detailVariants];
            for (int i = 0; i < cards.Length; i++)
            {
                var mesh = i<tuning.variants.Length?tuning.variants[i]:landscape.groundDetailMeshes[i-tuning.variants.Length];
                if(mesh==null)continue;
                cards[i] = new Card { vertices = mesh.vertices, normals = mesh.normals, uv = mesh.uv, colours = mesh.colors, triangles = mesh.triangles, bounds = mesh.bounds };
            }
            var random = new System.Random(unchecked(tuning.seed ^ Mathf.RoundToInt(startDistance) * 73856093));
            float Next() => (float)random.NextDouble();
            int target=tuning.clumpsPerSegment;
            if(landscape!=null&&landscape.integratedScenery)
            {
                var middle=sample(road.segmentLength*.5f);
                float density=(landscape.UndergrowthDensity(middle.position-middle.right*20)+landscape.UndergrowthDensity(middle.position+middle.right*20))*.5f;
                target=Mathf.CeilToInt(target*Mathf.Lerp(.65f,1,density));
            }
            for (int attempt = 0; attempt < tuning.clumpsPerSegment * 6 && owner.ClumpCount < target; attempt++)
            {
                int cardIndex=random.Next(tuning.variants.Length);
                if(detailVariants>0&&Next()<landscape.groundDetailFraction)cardIndex=tuning.variants.Length+random.Next(detailVariants);
                var card = cards[cardIndex];
                if (card.vertices == null) continue;
                float scale = Mathf.Lerp(Mathf.Max(.1f, tuning.scaleRange.x), Mathf.Max(.1f, tuning.scaleRange.y), Next());
                float radius = card.bounds.extents.magnitude * scale;
                float min = road.roadWidth * .5f + tuning.roadClearance + radius;
                float max = Mathf.Min(road.groundWidth * .5f - radius, road.roadWidth * .5f + tuning.roadsideDistance);
                if (max <= min) continue;
                var pose = sample(Next() * road.segmentLength);
                var position = pose.position + pose.right * (Next() < .5f ? -1 : 1) * Mathf.Lerp(min, max, Next());
                if (!road.AllowsLandscapeGroundCover(position, radius)) continue;
                if (Next() > tuning.Density(position)*(landscape!=null?landscape.UndergrowthDensity(position):1)) continue;
                if (creek != null && creek.Overlaps(position, radius)) continue;
                // Curved-road clearance is checked against the nearby actual centreline, not world Z.
                bool blocked = false;
                float clearance = road.roadWidth * .5f + tuning.roadClearance + radius;
                for (float d = 0; d <= road.segmentLength; d += 4)
                {
                    var delta = sample(d).position - position; delta.y = 0;
                    if (delta.sqrMagnitude < clearance * clearance) { blocked = true; break; }
                }
                if (blocked) continue;
                var matrix = root.transform.worldToLocalMatrix * Matrix4x4.TRS(position, Quaternion.Euler(0, Next() * 360, 0), Vector3.one * scale);
                int first = vertices.Count;
                Vector3 growthPivot = matrix.MultiplyPoint3x4(Vector3.zero);
                var sourceVertices = card.vertices; var sourceNormals = card.normals; var sourceUv = card.uv;
                float shade = Mathf.Lerp(.86f, 1.08f, Next());
                for (int v = 0; v < sourceVertices.Length; v++)
                {
                    vertices.Add(matrix.MultiplyPoint3x4(sourceVertices[v]));
                    growthPivots.Add(growthPivot);
                    normals.Add(matrix.MultiplyVector(sourceNormals[v]).normalized); uv.Add(sourceUv[v]);
                    float baseShade = Mathf.Lerp(.72f, 1, Mathf.Clamp01(sourceVertices[v].y / Mathf.Max(.1f, card.bounds.max.y)));
                    Color sourceColour = card.colours.Length == sourceVertices.Length ? card.colours[v] : Color.white;
                    colours.Add(sourceColour * new Color(shade * baseShade, shade * baseShade, shade * baseShade * .97f, 1));
                }
                foreach (int index in card.triangles) indices.Add(first + index);
                owner.ClumpCount++;
                if(cardIndex>=tuning.variants.Length)owner.DetailCount++;
            }
            owner.generatedMesh = new Mesh { name = "Batched Ground Cover", indexFormat = vertices.Count > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16 };
            owner.generatedMesh.SetVertices(vertices); owner.generatedMesh.SetNormals(normals); owner.generatedMesh.SetUVs(0, uv);
            owner.generatedMesh.SetUVs(1, growthPivots);
            owner.generatedMesh.SetColors(colours); owner.generatedMesh.SetTriangles(indices, 0); owner.generatedMesh.RecalculateBounds();
            root.GetComponent<MeshFilter>().sharedMesh = owner.generatedMesh;
            var renderer = root.GetComponent<MeshRenderer>(); renderer.sharedMaterial = tuning.material;
            renderer.shadowCastingMode = ShadowCastingMode.Off; renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off; renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.SetPropertyBlock(tuning.DrawProperties());
        }

        internal void UpdateOpeningGeometry(float start, System.Func<float, VoxelTrackPose> sample, bool finished)
        {
            if (straightVertices == null)
            {
                straightVertices = generatedMesh.vertices;
                straightNormals = generatedMesh.normals;
                curvedVertices = new Vector3[straightVertices.Length];
                curvedNormals = new Vector3[straightVertices.Length];
                straightPivots = new List<Vector3>(straightVertices.Length);
                generatedMesh.GetUVs(1, straightPivots);
                curvedPivots = new List<Vector3>(straightPivots);
                generatedMesh.MarkDynamic();
            }

            Matrix4x4 world = transform.localToWorldMatrix;
            Matrix4x4 local = transform.worldToLocalMatrix;
            Vector3 previousPivot = Vector3.zero;
            Matrix4x4 moved = Matrix4x4.identity;
            for (int i = 0; i < straightVertices.Length; i++)
            {
                Vector3 pivot = straightPivots[i];
                if (i == 0 || pivot != previousPivot)
                {
                    Vector3 origin = world.MultiplyPoint3x4(pivot);
                    VoxelTrackPose pose = sample(origin.z - start);
                    Vector3 position = pose.position + pose.right * origin.x + Vector3.up * origin.y;
                    moved = local * Matrix4x4.TRS(position, pose.rotation, Vector3.one) *
                        Matrix4x4.Translate(-origin) * world;
                    previousPivot = pivot;
                }
                curvedVertices[i] = moved.MultiplyPoint3x4(straightVertices[i]);
                curvedNormals[i] = moved.MultiplyVector(straightNormals[i]);
                curvedPivots[i] = moved.MultiplyPoint3x4(pivot);
            }
            generatedMesh.SetVertices(curvedVertices);
            generatedMesh.SetNormals(curvedNormals);
            generatedMesh.SetUVs(1, curvedPivots);
            generatedMesh.RecalculateBounds();
            if (!finished)
                return;

            straightVertices = straightNormals = curvedVertices = curvedNormals = null;
            straightPivots = curvedPivots = null;
        }

        private void OnDestroy()
        {
            if (generatedMesh == null) return;
            if (Application.isPlaying) Destroy(generatedMesh); else DestroyImmediate(generatedMesh);
        }
    }
}
