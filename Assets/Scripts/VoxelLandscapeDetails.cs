using System;
using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class VoxelLandscapeProfile
    {
        [Header("Ground Details")]
        public bool groundDetails;
        [Tooltip("Near-road meshes combined into existing ground-cover sections. They replace fern placements; the section cap and distance stay unchanged.")]
        public Mesh[] groundDetailMeshes = Array.Empty<Mesh>();
        [Range(0, 1)] public float groundDetailFraction = .32f;
        [Header("Scenic Landmarks")]
        public bool scenicLandmarks;
        public GameObject fishingShelter;
        public GameObject jungleRuin;
        [Min(400), InspectorName("Landmark Spacing (m)")] public float scenicLandmarkSpacing = 800;
        [Range(0, 1)] public float scenicLandmarkChance = .7f;
        [Tooltip("Clamped to at least half the road width plus 12m for the complete building and bend clearance.")]
        [Min(12), InspectorName("Landmark Setback From Centre (m)")] public float scenicLandmarkOffset = 20;
        public float ScenicCellLength => Mathf.Max(400, scenicLandmarkSpacing);

        // Separate keys leave the existing waterfall/cliff route and its seed sequence unchanged.
        public bool TryGetScenicLandmark(int cell, float roadWidth, out VoxelLandscapeFeature feature)
        {
            feature = default;
            if (!scenicLandmarks || cell < 0 || RouteValue(cell, 0x5ce1u) >= scenicLandmarkChance) return false;
            float offset = Mathf.Max(roadWidth * .5f + 12, scenicLandmarkOffset);
            float distance = (cell + .25f + RouteValue(cell, 0x5ce2u) * .5f) * ScenicCellLength;
            bool coastal = false;
            // Seek a genuinely wide coastal bank, with the complete building footprint on land.
            for (int i = 0; i < 8; i++)
            {
                float d = distance + (i - 3.5f) * 18;
                if (fishingShelter != null && CoastAmount(d) > .8f &&
                    LeftExtent(d - 8, roadWidth) > offset + 7 && LeftExtent(d, roadWidth) > offset + 7 &&
                    LeftExtent(d + 8, roadWidth) > offset + 7)
                { distance = d; coastal = true; break; }
            }
            var prefab = coastal ? fishingShelter : jungleRuin;
            if (prefab == null) return false;
            if (!coastal)
                for (int kind = 0; kind < (variableRoute ? 2 : 1); kind++)
                {
                    float period = variableRoute ? (kind == 0 ? WaterfallCellLength : RightCellLength) : Mathf.Max(600, repeatDistance);
                    int index = Mathf.FloorToInt(distance / period);
                    for (int j = Mathf.Max(0, index - 1); j <= index + 1; j++)
                        if (TryGetFeature(j * 2 + kind, out var other) &&
                            Mathf.Abs(other.distance - distance) < other.halfSize.y + 45) return false;
                }
            feature = new VoxelLandscapeFeature(cell, coastal ? VoxelLandscapeFeatureKind.FishingShelter : VoxelLandscapeFeatureKind.Ruin,
                prefab, distance, coastal ? -offset : offset, new Vector2(6, 8), 6, Vector3.one);
            return true;
        }

        public bool AllowsScenicVegetation(Vector3 position, float radius, float distance,
            Func<float, VoxelTrackPose> evaluate, float roadWidth, float lateral = float.NaN)
        {
            if (!scenicLandmarks) return true;
            // Most forest candidates are nowhere near the narrow building strip. Avoid querying
            // coast/feature recipes for them; the generous margin includes local bend projection.
            float offset=Mathf.Max(roadWidth*.5f+12,scenicLandmarkOffset);
            if(!float.IsNaN(lateral)&&Mathf.Abs(Mathf.Abs(lateral)-offset)>radius+16)return true;
            int cell = Mathf.FloorToInt(distance / ScenicCellLength);
            for (int i = Mathf.Max(0, cell - 1); i <= cell + 1; i++)
            {
                if(distance+radius<i*ScenicCellLength+ScenicCellLength*.25f-164||
                    distance-radius>i*ScenicCellLength+ScenicCellLength*.75f+164)continue;
                if (!TryGetScenicLandmark(i, roadWidth, out var f) || Mathf.Abs(f.distance-distance)>100+radius) continue;
                var pose = evaluate(f.distance);
                var delta = position - pose.position - pose.right * f.offset;
                if (Mathf.Abs(Vector3.Dot(delta, pose.right)) < f.halfSize.x + radius + 1.5f &&
                    Mathf.Abs(Vector3.Dot(delta, pose.forward)) < f.halfSize.y + radius + 1.5f) return false;
            }
            return true;
        }
    }
}
