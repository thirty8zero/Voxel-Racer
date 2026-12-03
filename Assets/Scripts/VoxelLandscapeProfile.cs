using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Distance-based landscape plan, shared by terrain, all foliage layers and landmarks.</summary>
    [CreateAssetMenu(menuName = "Voxel Racer/Landscape Profile", fileName = "LandscapeProfile")]
    public sealed partial class VoxelLandscapeProfile : ScriptableObject
    {
        [Header("Route (metres)")]
        [Min(600)] public float repeatDistance = 1200;
        [Min(0)] public float coastStart = 170;
        [Min(1)] public float coastEnd = 700;
        [Min(20)] public float transitionLength = 110;
        [Min(30)] public float inlandExtent = 480;
        [Min(.6f)] public float coastalVerge = 1.4f;
        public int scenerySeed = 92417;
        [Header("Shoreline (metres)")]
        [Range(0, 8)] public float shorelineIrregularity = 4;
        [Header("Roadside Sea (metres)")]
        public bool roadsideSea = true;
        [Range(0, 1)] public float roadsideSeaChance = .55f;
        [Min(30)] public float roadsideSeaStretchLength = 110;
        [Range(.3f, 3)] public float roadsideSeaWaviness = 1.25f;
        [Range(.05f, 1)] public float roadsideSeaSetback = .08f;
        [Header("Forest Rendering (metres)")]
        public VoxelForestPalette forestPalette;
        [Min(80)] public float treeDetailStart = 170;
        [Min(100)] public float treeDetailEnd = 245;
        [Min(300)] public float forestDistance = 720;
        [Min(70)] public float forestHalfWidth = 180;
        [Range(0, 80)] public int outerTreesPerSection = 30;
        [Min(0)] public float largeTreeRoadClearance = 6;
        [Header("Foliage Visibility")]
        public bool clearFoliageView = true;
        [Min(.5f)] public float playerViewRadius = 3.2f;
        [Min(5)] public float roadViewAhead = 36;
        [Min(1)] public float roadViewRadius = 5.5f;
        [Range(.1f, .9f)] public float visibilitySoftness = .45f;
        [Range(0, 1)] public float foliageClearStrength = .96f;
        [Header("Cliff and Waterfall (metres)")]
        public GameObject landmark;
        public float landmarkDistance = 425;
        [Min(10)] public float landmarkOffset = 42;
        public Vector2 landmarkHalfSize = new(30, 43);
        [Min(0)] public float landmarkBackExtent = 72;
        [Header("Surfaces")]
        public Material terrainMaterial;
        public Material sandMaterial;
        public Material seaMaterial;
        public Material foamMaterial;

        public float CoastAmount(float distance)
        {
            if (distance < 0) return 0;
            if (variableRoute)
            {
                GetCoastInterval(Mathf.FloorToInt(distance / CoastCellLength), out var interval);
                float blend = Mathf.Max(20, transitionLength);
                return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(interval.x, interval.x + blend, distance)) *
                    (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(interval.y - blend, interval.y, distance)));
            }
            float d = Mathf.Repeat(distance, Mathf.Max(600, repeatDistance));
            float length = Mathf.Max(20, transitionLength);
            return Mathf.SmoothStep(0, 1, Mathf.InverseLerp(coastStart, coastStart + length, d)) *
                (1 - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(coastEnd - length, coastEnd, d)));
        }

        public float RoadsideSeaAmount(float distance)
        {
            if (!roadsideSea || distance < 0 || roadsideSeaChance <= 0) return 0;
            if (roadsideSeaChance >= 1) return CoastAmount(distance);
            // Absolute distance gives each coastal visit different stretches; no landmark or repeat-window anchor.
            float scale = Mathf.Max(30, roadsideSeaStretchLength);
            float drift = ShoreNoise(distance / scale, 0x68bc21efu) * .75f
                + ShoreNoise(distance / (scale * 2.37f), 0x02e5be93u) * .25f;
            float threshold = 1 - roadsideSeaChance;
            return CoastAmount(distance) * Mathf.SmoothStep(0, 1, Mathf.InverseLerp(threshold - .2f, threshold + .2f, drift));
        }

        private float ShoreNoise(float position, uint salt)
        {
            int cell = Mathf.FloorToInt(position);
            float t = position - cell;
            t = t * t * t * (t * (t * 6 - 15) + 10);
            float Value(int index)
            {
                uint bits = unchecked((uint)index * 0x9e3779b9u ^ (uint)scenerySeed ^ salt);
                bits = unchecked((bits ^ (bits >> 16)) * 0x7feb352du);
                bits = unchecked((bits ^ (bits >> 15)) * 0x846ca68bu);
                bits ^= bits >> 16;
                return (bits & 0x00ffffffu) / 16777215f;
            }
            return Mathf.Lerp(Value(cell), Value(cell + 1), t);
        }

        public float ShoreBankWidth(float distance) => Mathf.Lerp(1.2f, .12f, RoadsideSeaAmount(distance));

        public float LeftExtent(float distance, float roadWidth)
        {
            float coast = CoastAmount(distance);
            // Positive offsets keep every inlet outside the minimum road verge. All plant layers use this edge too.
            float coves = .5f + .30f * Mathf.Sin(distance * .047f + scenerySeed * .001f)
                + .14f * Mathf.Sin(distance * .139f + 1.7f) + .06f * Mathf.Sin(distance * .293f);
            float beach = roadWidth * .5f + .55f + Mathf.Lerp(Mathf.Max(30, inlandExtent), Mathf.Max(.6f, coastalVerge), coast)
                + coast * shorelineIrregularity * coves;
            // Retain metre-scale undulation even in the closest stretches, rather than flattening to a setback.
            float waves = .5f + .35f * Mathf.Sin(distance * .125f + scenerySeed * .017f)
                + .15f * Mathf.Sin(distance * .267f + scenerySeed * .003f);
            float closeSea = roadWidth * .5f + .55f + Mathf.Max(.05f, roadsideSeaSetback)
                + Mathf.Max(.3f, roadsideSeaWaviness) * waves * waves;
            return Mathf.Lerp(beach, closeSea, RoadsideSeaAmount(distance));
        }

        public float BeachInnerExtent(float distance, float roadWidth)
        {
            float shore = LeftExtent(distance, roadWidth);
            // Fit the full coastal verge and cove amplitude, with 75cm of overlap beneath the road.
            // Bound the width so the beach stays at the water's edge during the inland transitions.
            float width = Mathf.Max(4, .55f + Mathf.Max(.6f, coastalVerge) + Mathf.Max(0, shorelineIrregularity) + .75f);
            return Mathf.Min(shore - 4, Mathf.Max(roadWidth * .5f - .75f, shore - width));
        }

        public bool IsReserved(float distance, float lateral, float radius)
        {
            if (variableRoute) return IsFeatureReserved(distance, lateral, radius);
            if (landmark == null || distance < 0) return false;
            float d = Mathf.Repeat(distance, Mathf.Max(600, repeatDistance));
            return Mathf.Abs(d - landmarkDistance) < landmarkHalfSize.y + radius &&
                lateral > landmarkOffset - landmarkHalfSize.x - radius &&
                lateral < landmarkOffset + Mathf.Max(landmarkHalfSize.x, landmarkBackExtent) + radius;
        }
    }
}
