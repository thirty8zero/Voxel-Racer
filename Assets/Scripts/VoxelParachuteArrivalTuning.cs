using UnityEngine;

namespace VoxelRacer
{
    [CreateAssetMenu(menuName="Voxel Racer/Enemies/Parachute Arrival",fileName="ParachuteArrivalTuning")]
    public sealed class VoxelParachuteArrivalTuning : ScriptableObject
    {
        [Header("Parachute Arrival")]
        public bool enabled=true;
        public GameObject parachutePrefab;
        [Min(1)] public int maximumConcurrentArrivals=2;
        [Header("Descent")]
        [Min(1),InspectorName("Starting Height (m)")] public float startingHeight=46;
        [Min(.1f),InspectorName("Descent Speed (m/s)")] public float descentSpeed=3.5f;
        [Tooltip("Distance ahead while entering from the top of the chase view. Interpolates toward the release approach distance during the glide.")]
        [Min(10)] public float startingDistanceAhead=340;
        [Tooltip("Height of the tuk tuk above the road when its suspension ropes cut.")]
        [Min(.5f),InspectorName("Release Height (m)")] public float releaseHeight=20;
        [Tooltip("Distance ahead of the moving player at TOUCHDOWN, including during boost or braking.")]
        [Min(10)] public float touchdownDistanceAhead=80;
        [Min(.1f),InspectorName("Fall Acceleration (m/s²)")] public float fallAcceleration=18;
        [Header("Sway & Spin")]
        [Tooltip("Sway amplitude. At least 1.15 lane widths are used so neighbouring landing lanes are always reachable.")]
        [Min(0)] public float swayDistance=6;
        [Min(.01f),InspectorName("Sway Frequency (Hz)")] public float swayCyclesPerSecond=.18f;
        [Tooltip("Maximum hanging lean, driven by the actual sideways swing. The car retains this bank at release, then levels during the fall.")]
        [Min(0),InspectorName("Sway Roll (°)")] public float swayRollDegrees=26;
        [InspectorName("Spin Speed (°/s)")] public float spinDegreesPerSecond=24;
        [Min(3),InspectorName("Canopy Height Above Vehicle (m)")] public float canopyHeightAboveVehicle=5.5f;
        [Header("Release Alignment")]
        [Tooltip("Capture the next swing passing this close to the selected lane, then smoothly settle directly above it before cutting.")]
        [Min(.05f)] public float releaseCaptureDistance=.9f;
        [Min(.1f)] public float releaseAlignmentDuration=.8f;
        [Header("Landing Bounce")]
        [Min(0),InspectorName("Bounce Height (m)")] public float bounceHeight=.65f;
        [Min(.1f)] public float bounceDuration=1.8f;
        [Range(1,5)] public int bounceCount=3;
        [Min(0),InspectorName("Bounce Pitch (°)")] public float bouncePitch=6;
        [Min(0),InspectorName("Bounce Roll (°)")] public float bounceRoll=9;
        [Header("Landing Safety")]
        [Tooltip("Begin selecting and reserving a lane this far above release height. No clear lane means holding above release height.")]
        [Min(0),InspectorName("Reservation Height Margin (m)")] public float reservationHeightMargin=12;
        [Min(.02f)] public float laneCheckInterval=.20f;
        [Min(0),InspectorName("Landing Clearance (m)")] public float landingClearance=4;
        [Header("Detached Canopy")]
        [Min(.1f),InspectorName("Canopy Rise Speed (m/s)")] public float canopyRiseSpeed=18;
        [Min(0),InspectorName("Canopy Side Drift (m/s)")] public float canopySideDrift=1.5f;
        [Min(.1f)] public float canopyLifetime=5;
    }
}
