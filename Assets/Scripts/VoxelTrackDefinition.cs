using UnityEngine;

namespace VoxelRacer
{
    /// <summary>All data needed to present and generate one race track in the shared race scene.</summary>
    [CreateAssetMenu(menuName = "Voxel Racer/Track Definition", fileName = "VoxelTrackDefinition")]
    public sealed class VoxelTrackDefinition : ScriptableObject
    {
        [Header("Identity")]
        public string displayName = "Desert Track";
        public string raceSceneName = "SampleScene";
        [Tooltip("Optional independent pre-mission background. Empty uses MissionBriefingSettings' day/night image.")]
        public Texture2D briefingBackgroundOverride;

        public static string ResolveDisplayName(VoxelTrackDefinition track, VoxelMissionTuning mission = null)
        {
            if (track != null && !string.IsNullOrWhiteSpace(track.displayName)) return track.displayName.Trim();
            mission ??= track != null ? track.missionTuning : null;
            return mission != null && !string.IsNullOrWhiteSpace(mission.displayName) ? mission.displayName.Trim() : "Mission";
        }

        [Header("Gameplay")]
        public VoxelRoadTuning roadTuning;
        public VoxelObstacleCarTuning obstacleCarTuning;
        public VoxelMissionTuning missionTuning;
        [Tooltip("Assign a boss definition to enable a boss encounter on this track.")]
        public VoxelBossDefinition boss;
        [Tooltip("Track-specific traffic and timing before the selected boss appears.")]
        public VoxelBossEncounterSettings bossEncounter = new VoxelBossEncounterSettings();
        public bool isBossLevel => boss != null;

        // Legacy storage, migrated into this track's embedded traffic tuning by
        // VoxelTrackDefinitionEditor. Keeping it prevents existing tracks losing their list.
        [HideInInspector]
        public VoxelStaticObstacleSpawnEntry[] staticObstacleSpawns;

        [Header("Time Of Day")]
        [Tooltip("Use the matching blue/black pixel sky, pale blue moon and cooler, darker lighting for this track.")]
        public bool nightTime;
        [Tooltip("Optional night sky override. Empty uses Scenery/DesertNightPixelSky; the daytime sky is preserved.")]
        public Material nightSkyboxMaterial;
        public Color moonColour = new(.65f, .82f, 1f);
        [Tooltip("Moon centre above the horizon, in metres. Uses the sun's distance, heading and diameter.")]
        public float moonHorizonHeight = 20f;
        public Color nightLightColour = new(.55f, .70f, 1f);
        [Min(0f)] public float nightLightIntensity = .65f;
        public Color nightAmbientColour = new(.24f, .32f, .48f);
        public Color nightFogColour = new(.055f, .09f, .17f);
        [Tooltip("Multiplies the unlit mountain artwork at night without changing its source material.")]
        public Color nightMountainTint = new(.24f, .36f, .65f);

        [Header("Optional Material Overrides")]
        [Tooltip("Leave an override empty to use its generated colour below.")]
        public Material skyboxMaterial;
        public Material roadMaterial;
        public Material groundMaterial;
        public Material shoulderMaterial;
        public Material roadLineMaterial;
        public Material cactusMaterial;
        public Material obstacleMaterial;

        [Header("Generated Material Colours")]
        public Color roadColour = new(0.29f, 0.29f, 0.32f);
        public Color groundColour = new(0.31f, 0.18f, 0.07f);
        public Color shoulderColour = Color.white;
        public Color roadLineColour = new(1f, 0.78f, 0.16f);
        public Color cactusColour = new(0.12f, 0.34f, 0.12f);
        public Color obstacleColour = new(0.34f, 0.17f, 0.07f);

        [Header("Road Texture")]
        public bool roadTextureEnabled = true;
        [Range(0f, .35f)] public float roadTextureVariation = .14f;
        [Tooltip("Width of the subtle longitudinal asphalt patches, in metres.")]
        [Min(.1f)] public float roadTexturePatchWidth = .65f;
        [Tooltip("Average patch length along the road, in metres.")]
        [Min(.5f)] public float roadTexturePatchLength = 7f;

        [Header("Ground Pixel Noise")]
        public bool groundPixelNoiseEnabled = true;
        [Min(0.05f)] public float groundNoisePixelSize = 0.75f;
        [Range(0f, 1f)] public float groundNoiseDensity = 0.6f;
        [Range(0f, 0.5f)] public float groundNoiseColourVariation = 0.1f;
        public int groundNoiseSeed = 317;

        [Header("Creek Crossings")]
        [Range(0f, 100f)]
        [Tooltip("Chance per eligible straight road section. Five road sections must separate crossings. Set to 0 to disable.")]
        public float creekCrossingChancePercent = 12f;

        [Header("Cactus Palette")]
        public Color[] cactusShades =
        {
            new Color(0.09f, 0.28f, 0.10f),
            new Color(0.12f, 0.34f, 0.12f),
            new Color(0.16f, 0.40f, 0.14f),
            new Color(0.18f, 0.33f, 0.10f)
        };

        [Header("Sky And Fog")]
        public Color skyTint = new(0.36f, 0.18f, 0.56f);
        public Color skyGroundColour = new(0.46f, 0.12f, 0.08f);
        [Min(0f)] public float atmosphereThickness = 1.25f;
        public bool fogEnabled = true;
        public Color fogColour = new(0.58f, 0.20f, 0.18f);
        [Min(0f)] public float fogStartDistance = 90f;
        [Min(0f)] public float fogEndDistance = 320f;

        [Header("Horizon Sun")]
        public bool horizonSunEnabled = true;
        [Min(1f)] public float sunDistanceAhead = 220f;
        [Tooltip("World heading in degrees. Fixed relative to the mountain artwork, even as the road or car turns.")]
        [Range(0f, 360f)] public float sunAzimuthDegrees = 45f;
        public float sunHorizontalOffset;
        [Tooltip("Sun centre above the horizon, in metres. Lower this on later missions for a setting sun.")]
        public float sunHorizonHeight = 14f;
        [Min(1f)] public float sunDiameter = 24f;
        public Color sunColour = new(1f, .84f, .12f);

        [Header("Horizon Mountains")]
        public bool horizonMountainsEnabled = true;
        public Material mountainCardMaterial;
        [Tooltip("Vertical UV range containing the mountain artwork, excluding empty sky and borders.")]
        public Vector2 mountainCardVerticalUV = new(.035f,.33f);
        [Min(20f)] public float mountainDistance = 170f;
        [Min(0.1f)] public float mountainScale = 1f;
        public float mountainBaseHeight = -45f;
        public float minimumMountainPeakHeight = 14f;
        public float maximumMountainPeakHeight = 42f;
        public Color mountainColour = new(0.20f, 0.08f, 0.07f);
        public int mountainSeed = 481;

        [Header("Additional Scenery")]
        [Tooltip("Optional coordinated coastline and landmark layout. Empty retains the existing scenery behaviour.")]
        public VoxelLandscapeProfile landscape;
        [Tooltip("Replaces legacy procedural cacti with a weighted scenery collection. Extra legacy prefabs remain supported.")]
        public VoxelScenerySet scenerySet;
        [Tooltip("Optional decorative prefabs randomly placed beside generated road segments.")]
        public GameObject[] sceneryPrefabs;
        [Min(0)] public int minimumSceneryPerSegment;
        [Min(0)] public int maximumSceneryPerSegment;
        [Min(0.1f)] public float minimumSceneryScale = 0.8f;
        [Min(0.1f)] public float maximumSceneryScale = 1.25f;

#if UNITY_EDITOR
        private bool environmentRefreshQueued;

        private void OnValidate()
        {
            maximumSceneryPerSegment = Mathf.Max(minimumSceneryPerSegment, maximumSceneryPerSegment);
            maximumSceneryScale = Mathf.Max(minimumSceneryScale, maximumSceneryScale);
            fogEndDistance = Mathf.Max(fogStartDistance, fogEndDistance);
            maximumMountainPeakHeight = Mathf.Max(minimumMountainPeakHeight, maximumMountainPeakHeight);
            mountainDistance = Mathf.Max(20f, Mathf.Min(mountainDistance, sunDistanceAhead - 5f));
            mountainScale = Mathf.Max(0.1f, mountainScale);
            groundNoisePixelSize = Mathf.Max(0.05f, groundNoisePixelSize);
            VoxelAssetSaveQueue.Request(this);
            if (!environmentRefreshQueued)
            {
                environmentRefreshQueued = true;
                UnityEditor.EditorApplication.delayCall += RefreshLiveEnvironment;
            }
        }

        private void RefreshLiveEnvironment()
        {
            environmentRefreshQueued = false;
            if (this == null) return;
            foreach (var road in FindObjectsByType<EndlessVoxelRoad>(FindObjectsSortMode.None))
            {
                if (road.trackDefinition != this) continue;
                var car = road.transform.Find("Player Voxel Car");
                if (car != null) VoxelRacerBootstrap.SetupSky(car, this);
            }
            UnityEditor.SceneView.RepaintAll();
        }
#endif
    }
}
