using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    /// <summary>Generates and recycles a road measured along a shared centreline path.</summary>
    [ExecuteAlways]
    public sealed partial class EndlessVoxelRoad : MonoBehaviour
    {
        [Header("Persistent Tuning")]
        [Tooltip("This road reads from the shared asset. Edit the asset itself to make persistent changes.")]
        public VoxelRoadTuning tuning;
        [Tooltip("Supplies this road's cactus palette and optional decorative scenery prefabs.")]
        public VoxelTrackDefinition trackDefinition;

        [Header("Road")]
        [Min(1)] public int laneCount = 4;
        [Min(1f)] public float roadWidth = 12f;
        [Min(1f)] public float groundWidth = 80f;
        [Min(0f)] public float finishRoadBehindDistance = 150f;
        [Header("Cacti")]
        [Min(0)] public int minimumCactiPerSegment = 3;
        [Min(0)] public int maximumCactiPerSegment = 8;
        [Min(0.1f)] public float minimumCactusHeightScale = 0.75f;
        [Min(0.1f)] public float maximumCactusHeightScale = 1.5f;
        [Min(0.1f)] public float minimumCactusWidthScale = 0.8f;
        [Min(0.1f)] public float maximumCactusWidthScale = 1.25f;
        [Header("Segments")]
        [Min(5f)] public float segmentLength = 30f;
        [Min(3)] public int segmentCount = 8;
        [Header("Road Horizon")]
        public bool horizonRoadEnabled = true;
        [Tooltip("Distance ahead covered by a lightweight road/shoulder/marking mesh. No extra scenery, traffic or colliders are generated.")]
        [Range(100f, 1000f)] public float horizonRoadDistance = 760f;
        [Min(0f)] public float recycleBehindDistance = 45f;
        [Header("Turning Road Pieces")]
        [Range(0f, 1f)] public float turnChancePerSegment = 0.35f;
        [Min(1f)] public float minimumTurnAngle = 12f;
        [Min(1f)] public float maximumTurnAngle = 32f;
        [Min(0)] public int minimumStraightSegmentsBetweenTurns = 1;
        [Min(1f)] public float maximumTrackHeading = 65f;
        [Range(1f, 15f)] public float curveDegreesPerSlice = 5f;
        [Tooltip("Choose a fresh turn seed when a race starts. The chosen seed stays fixed for the entire run, including road rebuilds.")]
        public bool randomizeTurnSeedEachRun;
        public int turnSeed = 173;

        private sealed class RoadSegment
        {
            public int index;
            public float startDistance;
            public Vector3 startPosition;
            public float startHeading;
            public float turnAngle;
            public float openingTurnAngle;
            public Vector3 openingStartPosition;
            public float openingStartHeading;
            public Transform visual;
            public OpeningSegmentVisual openingVisual;
            public VoxelCreekCrossing creek;
            public bool? hasCreek;
            public float EndDistance(float length) => startDistance + length;
        }

        private readonly List<RoadSegment> pathSegments = new();
        private readonly List<RoadSegment> visibleSegments = new();
        private Transform target;
        private VoxelCarController targetController;
        private Transform continuousGround;
        private System.Random turnRandom;
        private int straightSegmentsSinceTurn;
        private bool isRebuilding;
        private bool isApplyingTuning;
        private bool rebuildQueued;
        private bool editorRebuildQueued;
        private bool recyclingSuspended;
        private bool keepFinishRearCoverage;
        private float? finishSceneryDistance;
        private bool straightOpening;
        private bool hasRandomizedTurnSeedForRun;
        private int randomizedTurnSeedForRun;

        private float appliedGroundWidth;
        private int appliedLaneCount;
        private float appliedRoadWidth;
        private float appliedSegmentLength;
        private int appliedSegmentCount;
        private int appliedMinimumCacti;
        private int appliedMaximumCacti;
        private float appliedMinimumCactusHeightScale;
        private float appliedMaximumCactusHeightScale;
        private float appliedMinimumCactusWidthScale;
        private float appliedMaximumCactusWidthScale;
        private float appliedTurnChance;
        private float appliedMinimumTurnAngle;
        private float appliedMaximumTurnAngle;
        private int appliedStraightSegmentsBetweenTurns;
        private float appliedMaximumTrackHeading;
        private float appliedCurveDegreesPerSlice;
        private bool appliedRandomizeTurnSeedEachRun;
        private int appliedTurnSeed;

        private static readonly Color[] CactusShades =
        {
            new(0.09f, 0.28f, 0.10f), new(0.12f, 0.34f, 0.12f),
            new(0.16f, 0.40f, 0.14f), new(0.18f, 0.33f, 0.10f)
        };

        public void SetTarget(Transform player)
        {
            target = player;
            targetController = player != null ? player.GetComponent<VoxelCarController>() : null;
            EnsureContinuousGround();
            if (targetController != null)
                targetController.SetTrack(this, FindClosestDistance(player.position));
            UpdateContinuousGroundPosition();
            SyncLaneLayout();
            if (Application.isPlaying && GetComponent<VoxelDistantScenery>() == null)
                gameObject.AddComponent<VoxelDistantScenery>();
        }

        internal float SceneryTrackDistance => finishSceneryDistance ??
            (targetController != null ? targetController.TrackDistance : 0f);
        internal void SetFinishSceneryDistance(float distance)
        {
            finishSceneryDistance = distance;
            keepFinishRearCoverage = false;
        }
        internal uint PathRevision { get; private set; }

        internal void BeginStraightOpening() => straightOpening = true;

        internal void EndStraightOpening()
        {
            if (!straightOpening)
                return;

            straightOpening = false;
            // Keep every road chunk the player has already driven on or seen up close.
            // The horizon is rebuilt from that same boundary with the authored turns.
            if (visibleSegments.Count == 0)
                return;
            ExcludeStagedCreekSections();
            int keep = visibleSegments[^1].index + 1;
            if (pathSegments.Count > keep)
                pathSegments.RemoveRange(keep, pathSegments.Count - keep);
            straightSegmentsSinceTurn = minimumStraightSegmentsBetweenTurns;
            PathRevision++;
            horizonStart = float.NaN;
            RefreshHorizonRoad();
        }

        public void SetTuning(VoxelRoadTuning value)
        {
            tuning = value;
            if (tuning == null)
                return;
            isApplyingTuning = true;
            tuning.ApplyTo(this);
            isApplyingTuning = false;
            SanitizeValues();
            SyncLaneLayout();
            if (!Application.isPlaying && transform.Find("Road Segment") != null)
                QueueEditorRebuild();
        }

        public void BuildInitialRoad()
        {
            if (pathSegments.Count > 0)
                return;
            PathRevision++;
            EnsureContinuousGround();
            if (Application.isPlaying && randomizeTurnSeedEachRun && !hasRandomizedTurnSeedForRun)
            {
                randomizedTurnSeedForRun = System.Guid.NewGuid().GetHashCode();
                hasRandomizedTurnSeedForRun = true;
            }
            int seedForThisBuild = Application.isPlaying && randomizeTurnSeedEachRun
                ? randomizedTurnSeedForRun
                : turnSeed;
            turnRandom = new System.Random(seedForThisBuild);
            straightSegmentsSinceTurn = minimumStraightSegmentsBetweenTurns;
            openingTargetHeading = 0f;
            for (int index = 0; index < Mathf.Max(3, segmentCount); index++)
                AppendSegment(true);
            CaptureAppliedValues();
            RefreshHorizonRoad();
            RefreshCreekGround();
        }

        /// <summary>Compatibility hook used by the generated-scene bootstrap.</summary>
        public void RebuildSegmentCache()
        {
            if (pathSegments.Count > 0)
                return;

            // Runtime path data is intentionally non-serialized. Recreate it after a
            // domain reload and replace any now-untracked generated visuals.
            for (int index = transform.childCount - 1; index >= 0; index--)
            {
                Transform child = transform.GetChild(index);
                if (child.name != "Road Segment")
                    continue;
                child.gameObject.SetActive(false);
                if (Application.isPlaying) Destroy(child.gameObject); else DestroyImmediate(child.gameObject);
            }
            horizonStart = float.NaN;
            BuildInitialRoad();
        }

        public float GetLaneOffset(int lane)
        {
            float width = roadWidth / Mathf.Max(1, laneCount);
            return (Mathf.Clamp(lane, 0, Mathf.Max(0, laneCount - 1)) - (laneCount - 1) * 0.5f) * width;
        }

        public void EnsurePathCovers(float distance)
        {
            if (pathSegments.Count == 0)
                BuildInitialRoad();
            while (pathSegments.Count > 0 && pathSegments[^1].EndDistance(segmentLength) < distance)
                AppendSegment(false);
        }

        public VoxelTrackPose Evaluate(float distance) => Evaluate(distance, false);

        private VoxelTrackPose Evaluate(float distance, bool openingTarget)
        {
            EnsurePathCovers(distance + segmentLength);
            if (pathSegments.Count == 0)
                return new VoxelTrackPose(new Vector3(0f, 0f, distance), 0f);
            RoadSegment first = pathSegments[0];
            if (distance < first.startDistance)
                return new VoxelTrackPose(first.startPosition + HeadingForward(first.startHeading) * (distance - first.startDistance), first.startHeading);

            int index = Mathf.Clamp(Mathf.FloorToInt((distance - first.startDistance) / Mathf.Max(0.01f, segmentLength)), 0, pathSegments.Count - 1);
            RoadSegment segment = pathSegments[index];
            float localDistance = Mathf.Clamp(distance - segment.startDistance, 0f, segmentLength);
            return openingTarget && openingTurnIndex >= 0 && index >= openingTurnIndex
                ? EvaluateArc(segment.openingStartPosition, segment.openingStartHeading, segment.openingTurnAngle, localDistance)
                : EvaluateSegment(segment, localDistance);
        }

        public float FindClosestDistance(Vector3 worldPosition)
        {
            if (pathSegments.Count == 0)
                BuildInitialRoad();
            float bestDistance = pathSegments.Count > 0 ? pathSegments[0].startDistance : worldPosition.z;
            float bestSqrDistance = float.PositiveInfinity;
            int searchCount = Mathf.Min(pathSegments.Count, Mathf.Max(3, segmentCount));
            for (int segmentIndex = 0; segmentIndex < searchCount; segmentIndex++)
            for (int sample = 0; sample <= 8; sample++)
            {
                RoadSegment segment = pathSegments[segmentIndex];
                float localDistance = segmentLength * sample / 8f;
                float sqrDistance = (EvaluateSegment(segment, localDistance).position - worldPosition).sqrMagnitude;
                if (sqrDistance < bestSqrDistance)
                {
                    bestSqrDistance = sqrDistance;
                    bestDistance = segment.startDistance + localDistance;
                }
            }

            float refinementStep = segmentLength / 8f;
            for (int refinement = 0; refinement < 10; refinement++)
            {
                float lowerDistance = bestDistance - refinementStep;
                float upperDistance = bestDistance + refinementStep;
                float lowerSqr = (Evaluate(lowerDistance).position - worldPosition).sqrMagnitude;
                float upperSqr = (Evaluate(upperDistance).position - worldPosition).sqrMagnitude;
                if (lowerSqr < bestSqrDistance)
                {
                    bestSqrDistance = lowerSqr;
                    bestDistance = lowerDistance;
                }
                if (upperSqr < bestSqrDistance)
                {
                    bestSqrDistance = upperSqr;
                    bestDistance = upperDistance;
                }
                refinementStep *= 0.5f;
            }
            return bestDistance;
        }

        private void OnValidate()
        {
            if (isApplyingTuning)
                return;
            SanitizeValues();
            SyncLaneLayout();
            if (!Application.isPlaying && !isRebuilding && isActiveAndEnabled)
                QueueEditorRebuild();
        }

        private void SanitizeValues()
        {
            maximumCactiPerSegment = Mathf.Max(minimumCactiPerSegment, maximumCactiPerSegment);
            minimumCactusHeightScale = Mathf.Max(0.1f, minimumCactusHeightScale);
            maximumCactusHeightScale = Mathf.Max(minimumCactusHeightScale, maximumCactusHeightScale);
            minimumCactusWidthScale = Mathf.Max(0.1f, minimumCactusWidthScale);
            maximumCactusWidthScale = Mathf.Max(minimumCactusWidthScale, maximumCactusWidthScale);
            maximumTurnAngle = Mathf.Max(minimumTurnAngle, maximumTurnAngle);
            maximumTrackHeading = Mathf.Max(maximumTurnAngle, maximumTrackHeading);
            curveDegreesPerSlice = Mathf.Max(1f, curveDegreesPerSlice);
            horizonRoadDistance = Mathf.Clamp(horizonRoadDistance, 100f, 1000f);
        }

        private void RebuildRoadVisuals()
        {
            isRebuilding = true;
            horizonStart = float.NaN;
            DestroyRoadSegments(true);
            creekGroundDirty = true;
            pathSegments.Clear();
            visibleSegments.Clear();
            BuildInitialRoad();
            ReapplyTargetToPath();
            isRebuilding = false;
        }

        private void QueueEditorRebuild()
        {
#if UNITY_EDITOR
            if (editorRebuildQueued)
                return;
            editorRebuildQueued = true;
            UnityEditor.EditorApplication.delayCall += RebuildInEditorWhenSafe;
#endif
        }

#if UNITY_EDITOR
        private void RebuildInEditorWhenSafe()
        {
            editorRebuildQueued = false;
            if (this == null || Application.isPlaying || !isActiveAndEnabled || isRebuilding)
                return;
            RebuildRoadVisuals();
        }
#endif

        private void SyncLaneLayout()
        {
            if (targetController != null)
                targetController.SetLaneLayout(laneCount, roadWidth / Mathf.Max(1, laneCount));
            var spawner = GetComponent<VoxelObstacleSpawner>();
            if (spawner != null)
            {
                spawner.laneCount = laneCount;
                spawner.laneWidth = roadWidth / Mathf.Max(1, laneCount);
            }
        }

        private void Update()
        {
            EnsureContinuousGround();
            UpdateContinuousGroundPosition();
            if (AppliedLayoutChanged() && !rebuildQueued)
            {
                if (Application.isPlaying)
                    StartCoroutine(RebuildAfterCurrentFrame());
                else
                    QueueEditorRebuild();
            }
            if (!Application.isPlaying || targetController == null || visibleSegments.Count == 0)
                return;

            if (recyclingSuspended)
                return;

            float behind = keepFinishRearCoverage ? Mathf.Max(recycleBehindDistance, finishRoadBehindDistance) : recycleBehindDistance;
            while (visibleSegments.Count > 0 && SceneryTrackDistance > visibleSegments[0].EndDistance(segmentLength) + behind)
            {
                RoadSegment oldest = visibleSegments[0];
                visibleSegments.RemoveAt(0);
                if (oldest.creek != null) creekGroundDirty = true;
                if (oldest.visual != null)
                    Destroy(oldest.visual.gameObject);
                if (!keepFinishRearCoverage && visibleSegments.Count >= Mathf.Max(3, segmentCount))
                    break;
                int nextIndex = visibleSegments.Count > 0 ? visibleSegments[^1].index + 1 : oldest.index + 1;
                EnsurePathCovers(pathSegments[0].startDistance + (nextIndex + 1) * segmentLength);
                RoadSegment next = pathSegments[Mathf.Clamp(nextIndex, 0, pathSegments.Count - 1)];
                next.visual = CreateSegmentVisual(next, revealCreek: true);
                visibleSegments.Add(next);
            }
            RefreshHorizonRoad();
            RefreshCreekGround();
        }

        /// <summary>Restores recently recycled road for the rear-facing finish shot.</summary>
        public void PreserveRoadForFinish(bool moving = false)
        {
            if (!Application.isPlaying || targetController == null)
                return;

            recyclingSuspended = !moving;
            keepFinishRearCoverage = moving;
            float minimumDistance = targetController.TrackDistance - Mathf.Max(0f, finishRoadBehindDistance);
            foreach (RoadSegment segment in pathSegments)
            {
                if (segment.EndDistance(segmentLength) < minimumDistance ||
                    segment.startDistance > targetController.TrackDistance || segment.visual != null)
                    continue;

                segment.visual = CreateSegmentVisual(segment);
                visibleSegments.Add(segment);
            }

            visibleSegments.Sort((first, second) => first.index.CompareTo(second.index));
            RefreshCreekGround();
        }

        private IEnumerator RebuildAfterCurrentFrame()
        {
            rebuildQueued = true;
            isRebuilding = true;
            horizonStart = float.NaN;
            DestroyRoadSegments(false);
            creekGroundDirty = true;
            pathSegments.Clear();
            visibleSegments.Clear();
            yield return null;
            BuildInitialRoad();
            ReapplyTargetToPath();
            isRebuilding = false;
            rebuildQueued = false;
        }

        private void DestroyRoadSegments(bool immediate)
        {
            for (int index = transform.childCount - 1; index >= 0; index--)
            {
                Transform child = transform.GetChild(index);
                if (child.name != "Road Segment")
                    continue;
                if (immediate) DestroyImmediate(child.gameObject); else Destroy(child.gameObject);
            }
        }

        private void ReapplyTargetToPath()
        {
            if (targetController != null)
                targetController.SetTrack(this, targetController.TrackDistance);
        }

        private void AppendSegment(bool buildVisual)
        {
            int index = pathSegments.Count;
            var segment = new RoadSegment { index = index, startDistance = -segmentLength * 1.5f + index * segmentLength };
            if (index == 0)
            {
                segment.startPosition = new Vector3(0f, 0f, segment.startDistance);
                segment.startHeading = 0f;
            }
            else
            {
                RoadSegment previous = pathSegments[^1];
                VoxelTrackPose end = EvaluateSegment(previous, segmentLength);
                segment.startPosition = end.position;
                segment.startHeading = previous.startHeading + previous.turnAngle;
            }
            if (!straightOpening)
                segment.turnAngle = ChooseTurnAngle(index, segment.startHeading);
            else if (openingTurnIndex >= 0 && index >= openingTurnIndex)
            {
                PlanOpeningTurn(segment);
                segment.turnAngle = segment.openingTurnAngle * openingTurnBlend;
            }
            pathSegments.Add(segment);
            if (buildVisual)
            {
                segment.visual = CreateSegmentVisual(segment);
                visibleSegments.Add(segment);
            }
        }

        private float ChooseTurnAngle(int index, float startHeading)
        {
            if (index < 3 || straightSegmentsSinceTurn < minimumStraightSegmentsBetweenTurns || turnRandom.NextDouble() > turnChancePerSegment)
            {
                straightSegmentsSinceTurn++;
                return 0f;
            }
            float magnitude = Mathf.Lerp(minimumTurnAngle, maximumTurnAngle, (float)turnRandom.NextDouble());
            float candidate = (turnRandom.NextDouble() < 0.5 ? -1f : 1f) * magnitude;
            if (Mathf.Abs(startHeading + candidate) > maximumTrackHeading)
                candidate = -candidate;
            if (Mathf.Abs(startHeading + candidate) > maximumTrackHeading)
            {
                straightSegmentsSinceTurn++;
                return 0f;
            }
            straightSegmentsSinceTurn = 0;
            return candidate;
        }

        private VoxelTrackPose EvaluateSegment(RoadSegment segment, float localDistance) =>
            EvaluateArc(segment.startPosition, segment.startHeading, segment.turnAngle, localDistance);

        private VoxelTrackPose EvaluateArc(Vector3 startPosition, float startHeading, float turnAngle, float localDistance)
        {
            float distance = Mathf.Clamp(localDistance, 0f, segmentLength);
            if (Mathf.Abs(turnAngle) < 0.001f)
                return new VoxelTrackPose(startPosition + HeadingForward(startHeading) * distance, startHeading);
            float curvature = turnAngle * Mathf.Deg2Rad / segmentLength;
            float startRadians = startHeading * Mathf.Deg2Rad;
            float halfTurn = curvature * distance * .5f;
            float headingRadians = startRadians + halfTurn * 2f;
            // Chord form stays stable while a countdown turn is still close to straight.
            float chord = Mathf.Abs(halfTurn) < .0001f ? distance : distance * Mathf.Sin(halfTurn) / halfTurn;
            float middle = startRadians + halfTurn;
            Vector3 position = startPosition + new Vector3(Mathf.Sin(middle), 0f, Mathf.Cos(middle)) * chord;
            return new VoxelTrackPose(position, headingRadians * Mathf.Rad2Deg);
        }

        private static Vector3 HeadingForward(float headingDegrees) => Quaternion.Euler(0f, headingDegrees, 0f) * Vector3.forward;

        private Transform CreateSegmentVisual(RoadSegment data, bool revealCreek = false)
        {
            RoadSegment path = data;
            bool blending = openingTurnIndex >= 0 && data.index >= openingTurnIndex && openingTurnBlend > 0f;
            if (blending)
                data = new RoadSegment { startDistance = data.startDistance, startPosition = Vector3.forward * data.startDistance };

            var segment = new GameObject("Road Segment").transform;
            segment.SetParent(transform, false);
            path.creek = CreateCreekCrossing(segment, path);
            if (revealCreek && path.creek != null)
                path.creek.BeginReveal();
            int slices = Mathf.Abs(data.turnAngle) < 0.001f ? 1 : Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(data.turnAngle) / curveDegreesPerSlice));
            if (straightOpening)
                slices = Mathf.Max(slices, OpeningStripSlices);
            float sliceLength = segmentLength / slices;
            var frames = new VoxelTrackPose[slices + 1];
            for (int slice = 0; slice <= slices; slice++)
                frames[slice] = EvaluateSegment(data, slice * sliceLength);
            // All three strips use identical boundary frames, including the next chunk's start.
            // Rectangular slices left gaps on the outside of a bend and overlapped on the inside.
            float halfWidth = roadWidth * .5f;
            var asphalt = VoxelRoadStripMesh.Create("Road", segment, frames, data.startDistance, sliceLength,
                -halfWidth, halfWidth, -.28f, 0f, VoxelRacerBootstrap.RoadMaterial);
            var roadProperties = new MaterialPropertyBlock();
            roadProperties.SetFloat("_UseRoadUV", 1f);
            roadProperties.SetFloat("_RoadHalfWidth", halfWidth);
            asphalt.GetComponent<MeshRenderer>().SetPropertyBlock(roadProperties);
            var leftShoulder = VoxelRoadStripMesh.Create("Left Shoulder", segment, frames, data.startDistance, sliceLength,
                -halfWidth - .55f, -halfWidth, -.17f, .01f, VoxelRacerBootstrap.ShoulderMaterial);
            var rightShoulder = VoxelRoadStripMesh.Create("Right Shoulder", segment, frames, data.startDistance, sliceLength,
                halfWidth, halfWidth + .55f, -.17f, .01f, VoxelRacerBootstrap.ShoulderMaterial);
            if (HasNaturalRoadEdges)
            {
                roadProperties.SetFloat("_Shoulder", 1f);
                leftShoulder.GetComponent<MeshRenderer>().SetPropertyBlock(roadProperties);
                rightShoulder.GetComponent<MeshRenderer>().SetPropertyBlock(roadProperties);
            }
            float laneWidth = roadWidth / Mathf.Max(1, laneCount);
            for (int line = 1; line < laneCount; line++)
            {
                float offset = -roadWidth * 0.5f + laneWidth * line;
                for (float distance = 3f; distance < segmentLength; distance += 6f)
                    CreatePlacedBlock("Lane Dash", segment, EvaluateSegment(data, distance), offset, 0.02f, new Vector3(0.16f, 0.035f, 2.8f), VoxelRacerBootstrap.LineMaterial);
            }
            // White shoulders already define the road edge; coloured shoulders retain dashes.
            if (!HasNaturalRoadEdges && VoxelRacerBootstrap.ShoulderMaterial.color != Color.white)
            {
                float edgeOffset = roadWidth * 0.5f - 0.12f;
                for (float distance = 2.5f; distance < segmentLength; distance += 5f)
                {
                    VoxelTrackPose pose = EvaluateSegment(data, distance);
                    CreatePlacedBlock("Left Road Marker", segment, pose, -edgeOffset, 0.03f, new Vector3(0.18f, 0.06f, 1.6f), VoxelRacerBootstrap.LineMaterial);
                    CreatePlacedBlock("Right Road Marker", segment, pose, edgeOffset, 0.03f, new Vector3(0.18f, 0.06f, 1.6f), VoxelRacerBootstrap.LineMaterial);
                }
            }
            int cactusCount = trackDefinition != null && trackDefinition.scenerySet != null ? 0 : Random.Range(Mathf.Min(minimumCactiPerSegment, maximumCactiPerSegment), Mathf.Max(minimumCactiPerSegment, maximumCactiPerSegment) + 1);
            for (int cactus = 0; cactus < cactusCount; cactus++)
                CreateCactus(segment, data);
            CreateAdditionalScenery(segment, data);
            CreateScenerySet(segment, data);
            if (trackDefinition != null && trackDefinition.landscape != null)
                segment.gameObject.AddComponent<VoxelRoadsideInstances>().Capture();
            // Sampling this chunk directly avoids Evaluate's look-ahead appending path-only
            // chunks during the initial visual build, which would leave gaps in the road.
            VoxelDesertGroundCover.Build(segment, this, data.startDistance, distance => EvaluateSegment(data, distance), path.creek);
            segment.gameObject.AddComponent<VoxelFadeIn>();
            if (blending)
            {
                path.openingVisual = new OpeningSegmentVisual(segment);
                path.openingVisual.Update(this, path, false);
            }
            return segment;
        }

        private void EnsureContinuousGround()
        {
            if (continuousGround == null)
                continuousGround = transform.Find("Continuous Brown Ground");
            if (continuousGround == null)
            {
                continuousGround = VoxelRacerBootstrap.CreateBlock("Continuous Brown Ground", transform,
                    new Vector3(0f, -0.27f, 0f), new Vector3(groundWidth, 0.25f, groundWidth),
                    VoxelRacerBootstrap.GroundMaterial).transform;
                continuousGround.SetAsFirstSibling();
            }

            // The extension must have ground beneath it beyond the old 350m edge.
            // This only enlarges the existing single box; scenery coverage/density
            // still use the authored groundWidth and retain their current budgets.
            float groundCoverage = horizonRoadEnabled
                ? Mathf.Max(groundWidth, (horizonRoadDistance + segmentLength * 2f) * 2f) : groundWidth;
            var scale = new Vector3(groundCoverage, 0.25f, groundCoverage);
            if (continuousGround.localScale != scale)
            {
                continuousGround.localScale = scale;
                creekGroundDirty = true;
            }
            var renderer = continuousGround.GetComponent<MeshRenderer>();
            if (renderer != null)
                renderer.sharedMaterial = VoxelRacerBootstrap.GroundMaterial;
        }

        private void UpdateContinuousGroundPosition()
        {
            if (continuousGround == null)
                return;
            Vector3 position = finishSceneryDistance.HasValue ? Evaluate(finishSceneryDistance.Value).position :
                target != null ? target.position : continuousGround.position;
            position.y = -0.27f;
            continuousGround.rotation = Quaternion.identity;
            RefreshCreekGround(position);
            RefreshLandscape();
        }

        private static GameObject CreatePlacedBlock(string name, Transform parent, VoxelTrackPose pose,
            float lateralOffset, float height, Vector3 scale, Material material)
        {
            GameObject block = VoxelRacerBootstrap.CreateBlock(name, parent, Vector3.zero, scale, material);
            block.transform.position = pose.position + pose.right * lateralOffset + Vector3.up * height;
            block.transform.rotation = pose.rotation;
            return block;
        }

        private void CreateCactus(Transform segment, RoadSegment data)
        {
            float minimumOffset = roadWidth * 0.5f + 2f;
            float maximumOffset = groundWidth * 0.5f - 1.5f;
            if (maximumOffset <= minimumOffset)
                return;
            float side = Random.value < 0.5f ? -1f : 1f;
            VoxelTrackPose pose = EvaluateSegment(data, Random.Range(segmentLength * 0.05f, segmentLength * 0.95f));
            Vector3 position = pose.position + pose.right * side * Random.Range(minimumOffset, maximumOffset) - Vector3.up * 0.1f;
            if (data.creek != null && data.creek.Overlaps(position, 1.2f))
                return;
            var cactus = new GameObject("Voxel Cactus").transform;
            cactus.SetParent(segment);
            cactus.position = position;
            cactus.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
            BuildRandomCactusVisual(cactus, minimumCactusHeightScale, maximumCactusHeightScale, minimumCactusWidthScale, maximumCactusWidthScale,
                trackDefinition != null ? trackDefinition.cactusShades : null);
            VoxelSpawnScaleIn.Play(cactus.gameObject);
        }

        internal static void BuildRandomCactusVisual(Transform cactus, float minimumHeightScale,
            float maximumHeightScale, float minimumWidthScale, float maximumWidthScale, Color[] shades = null)
        {
            if (cactus == null) return;
            float widthScale = Random.Range(Mathf.Min(minimumWidthScale, maximumWidthScale), Mathf.Max(minimumWidthScale, maximumWidthScale));
            float heightScale = Random.Range(Mathf.Min(minimumHeightScale, maximumHeightScale), Mathf.Max(minimumHeightScale, maximumHeightScale));
            cactus.localScale = new Vector3(widthScale, heightScale, widthScale);
            Color[] availableShades = shades != null && shades.Length > 0 ? shades : CactusShades;
            Color shade = availableShades[Random.Range(0, availableShades.Length)];
            int shape = Random.Range(0, 4);
            CreateCactusBlock("Cactus Trunk", cactus, new Vector3(0f, 0.75f, 0f),
                new Vector3(shape == 3 ? 0.46f : 0.36f, shape == 3 ? 1.3f : 1.6f, shape == 3 ? 0.46f : 0.36f), shade);
            switch (shape)
            {
                case 0: CreateCactusArm(cactus, -1f, 0.85f, 1.08f, 0.60f, shade); CreateCactusArm(cactus, 1f, 0.55f, 0.75f, 0.50f, shade); break;
                case 1: CreateCactusArm(cactus, Random.value < 0.5f ? -1f : 1f, 1.05f, 1.30f, 0.72f, shade); break;
                case 2: CreateCactusArm(cactus, -1f, 0.62f, 0.82f, 0.44f, shade); CreateCactusArm(cactus, 1f, 1.02f, 1.30f, 0.68f, shade); break;
                default: CreateCactusArm(cactus, Random.value < 0.5f ? -1f : 1f, 0.48f, 0.63f, 0.34f, shade, 0.38f); break;
            }
        }

        private static void CreateCactusArm(Transform cactus, float side, float horizontalY,
            float uprightY, float uprightHeight, Color shade, float reach = 0.42f)
        {
            CreateCactusBlock("Cactus Arm", cactus, new Vector3(side * 0.33f, horizontalY, 0f), new Vector3(reach, 0.28f, 0.30f), shade);
            CreateCactusBlock("Cactus Arm Up", cactus, new Vector3(side * 0.53f, uprightY, 0f), new Vector3(0.28f, uprightHeight, 0.30f), shade);
        }

        private static void CreateCactusBlock(string name, Transform cactus, Vector3 position, Vector3 scale, Color shade)
        {
            GameObject block = VoxelRacerBootstrap.CreateBlock(name, cactus, position, scale, VoxelRacerBootstrap.CactusMaterial);
            var properties = new MaterialPropertyBlock();
            properties.SetColor("_BaseColor", shade);
            block.GetComponent<MeshRenderer>().SetPropertyBlock(properties);
        }

        private void CreateScenerySet(Transform segment, RoadSegment data)
        {
            var profile = trackDefinition != null ? trackDefinition.landscape : null;
            // The coordinated forest owns all tree distances so a plant cannot change position at a chunk/LOD handoff.
            if (profile != null && profile.forestPalette != null) return;
            if (profile == null) { CreateScenerySetContents(segment, data); return; }
            var saved = Random.state;
            try
            {
                Random.InitState(unchecked(profile.scenerySeed ^ data.index * 73856093));
                CreateScenerySetContents(segment, data);
            }
            finally { Random.state = saved; }
        }

        private void CreateScenerySetContents(Transform segment, RoadSegment data)
        {
            var set = trackDefinition != null ? trackDefinition.scenerySet : null;
            if (set == null) return;
            var occupied = new List<VoxelSceneryInstance>(GetComponentsInChildren<VoxelSceneryInstance>(true));
            int count = Random.Range(Mathf.Max(0, Mathf.Min(set.minimumPerSegment, set.maximumPerSegment)),
                Mathf.Max(0, Mathf.Max(set.minimumPerSegment, set.maximumPerSegment)) + 1);
            for (int index = 0; index < count; index++)
            {
                var entry = set.Choose();
                if (entry == null) break;
                float scale = VoxelScenerySet.ChooseScale(entry);
                float radius = entry.radius * scale;
                float min = roadWidth * .5f + Mathf.Max(0, entry.roadClearance) + radius;
                float max = Mathf.Min(groundWidth * .5f - radius, roadWidth * .5f + entry.maximumRoadDistance);
                if (max <= min) continue;
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    var pose = EvaluateSegment(data, Random.Range(segmentLength * .05f, segmentLength * .95f));
                    Vector3 position = pose.position + pose.right * (Random.value < .5f ? -1 : 1) * Random.Range(min, max);
                    if (!AllowsLandscapePlacement(position, radius)) continue;
                    if (data.creek != null && data.creek.Overlaps(position, radius)) continue;
                    if (Random.value > set.PlacementDensity(position)) continue;
                    bool overlaps = false;
                    foreach (var other in occupied)
                    {
                        Vector3 delta = other.transform.position - position; delta.y = 0;
                        if (delta.magnitude < radius + entry.spacing * .5f + other.radius) { overlaps = true; break; }
                    }
                    if (overlaps) continue;
                    var instance = VoxelScenerySet.Spawn(entry, segment, position, scale);
                    occupied.Add(instance.GetComponent<VoxelSceneryInstance>());
                    if (trackDefinition.landscape == null) VoxelSpawnScaleIn.Play(instance);
                    break;
                }
            }
        }

        private void CreateAdditionalScenery(Transform segment, RoadSegment data)
        {
            if (trackDefinition == null || trackDefinition.sceneryPrefabs == null || trackDefinition.sceneryPrefabs.Length == 0) return;
            float minimumOffset = roadWidth * 0.5f + 2f;
            float maximumOffset = groundWidth * 0.5f - 1.5f;
            if (maximumOffset <= minimumOffset) return;
            int count = Random.Range(Mathf.Min(trackDefinition.minimumSceneryPerSegment, trackDefinition.maximumSceneryPerSegment),
                Mathf.Max(trackDefinition.minimumSceneryPerSegment, trackDefinition.maximumSceneryPerSegment) + 1);
            for (int index = 0; index < count; index++)
            {
                GameObject prefab = trackDefinition.sceneryPrefabs[Random.Range(0, trackDefinition.sceneryPrefabs.Length)];
                if (prefab == null) continue;
                GameObject scenery = Instantiate(prefab, segment);
                scenery.name = prefab.name + " Scenery";
                float side = Random.value < 0.5f ? -1f : 1f;
                VoxelTrackPose pose = EvaluateSegment(data, Random.Range(segmentLength * 0.05f, segmentLength * 0.95f));
                scenery.transform.position = pose.position + pose.right * side * Random.Range(minimumOffset, maximumOffset);
                if (!AllowsLandscapePlacement(scenery.transform.position, 1.5f))
                {
                    scenery.SetActive(false);
                    if (Application.isPlaying) Destroy(scenery); else DestroyImmediate(scenery);
                    continue;
                }
                scenery.transform.localRotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);
                scenery.transform.localScale *= Random.Range(trackDefinition.minimumSceneryScale, trackDefinition.maximumSceneryScale);
                if (data.creek != null && data.creek.Overlaps(scenery.transform.position, 1.5f))
                {
                    scenery.SetActive(false);
                    if (Application.isPlaying) Destroy(scenery); else DestroyImmediate(scenery);
                    continue;
                }
                VoxelSpawnScaleIn.Play(scenery);
            }
        }

        private bool AppliedLayoutChanged()
        {
            return appliedLaneCount != laneCount || !Mathf.Approximately(appliedRoadWidth, roadWidth) || !Mathf.Approximately(appliedGroundWidth, groundWidth) ||
                !Mathf.Approximately(appliedSegmentLength, segmentLength) || appliedSegmentCount != segmentCount || appliedMinimumCacti != minimumCactiPerSegment ||
                appliedMaximumCacti != maximumCactiPerSegment || !Mathf.Approximately(appliedMinimumCactusHeightScale, minimumCactusHeightScale) ||
                !Mathf.Approximately(appliedMaximumCactusHeightScale, maximumCactusHeightScale) || !Mathf.Approximately(appliedMinimumCactusWidthScale, minimumCactusWidthScale) ||
                !Mathf.Approximately(appliedMaximumCactusWidthScale, maximumCactusWidthScale) || !Mathf.Approximately(appliedTurnChance, turnChancePerSegment) ||
                !Mathf.Approximately(appliedMinimumTurnAngle, minimumTurnAngle) || !Mathf.Approximately(appliedMaximumTurnAngle, maximumTurnAngle) ||
                appliedStraightSegmentsBetweenTurns != minimumStraightSegmentsBetweenTurns || !Mathf.Approximately(appliedMaximumTrackHeading, maximumTrackHeading) ||
                !Mathf.Approximately(appliedCurveDegreesPerSlice, curveDegreesPerSlice) ||
                appliedRandomizeTurnSeedEachRun != randomizeTurnSeedEachRun || appliedTurnSeed != turnSeed ||
                !Mathf.Approximately(appliedCreekChance, CreekChance);
        }

        private void CaptureAppliedValues()
        {
            appliedGroundWidth = groundWidth; appliedLaneCount = laneCount; appliedRoadWidth = roadWidth;
            appliedSegmentLength = segmentLength; appliedSegmentCount = segmentCount; appliedMinimumCacti = minimumCactiPerSegment;
            appliedMaximumCacti = maximumCactiPerSegment; appliedMinimumCactusHeightScale = minimumCactusHeightScale;
            appliedMaximumCactusHeightScale = maximumCactusHeightScale; appliedMinimumCactusWidthScale = minimumCactusWidthScale;
            appliedMaximumCactusWidthScale = maximumCactusWidthScale; appliedTurnChance = turnChancePerSegment;
            appliedMinimumTurnAngle = minimumTurnAngle; appliedMaximumTurnAngle = maximumTurnAngle;
            appliedStraightSegmentsBetweenTurns = minimumStraightSegmentsBetweenTurns; appliedMaximumTrackHeading = maximumTrackHeading;
            appliedCurveDegreesPerSlice = curveDegreesPerSlice;
            appliedRandomizeTurnSeedEachRun = randomizeTurnSeedEachRun;
            appliedTurnSeed = turnSeed;
            appliedCreekChance = CreekChance;
        }
    }
}
