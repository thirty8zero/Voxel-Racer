using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Repeatable mesh authoring. Existing track, mission and distribution edits are retained.</summary>
    public static partial class VoxelTropicalBuilder
    {
        public const string TrackPath = "Assets/Resources/Tracks/TropicalParadise1.asset";
        public const string MissionPath = "Assets/Resources/Missions/TropicalParadise1Mission.asset";
        public const string Folder = "Assets/Prefabs/Scenery/Tropical";
        public const string ResourceFolder = "Assets/Resources/Scenery/Tropical";
        private static readonly Color Bark = new(.39f,.28f,.15f,0);
        private static readonly Color Leaf = new(.20f,.46f,.105f,1);
        private static readonly Color YoungLeaf = new(.38f,.58f,.13f,1);
        private static readonly Color DarkLeaf = new(.075f,.27f,.12f,1);

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Build or Update Prototype")]
        public static void Build()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Build in Edit Mode.");
            System.IO.Directory.CreateDirectory(Folder); System.IO.Directory.CreateDirectory(ResourceFolder);
            AssetDatabase.Refresh();
            var source = AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>("Assets/Resources/Tracks/Track01.asset");
            if (source == null) throw new InvalidOperationException("Tequila Plains 1 was not found.");
            string sourceJson = EditorJsonUtility.ToJson(source), roadJson = EditorJsonUtility.ToJson(source.roadTuning),
                trafficJson = EditorJsonUtility.ToJson(source.obstacleCarTuning), missionJson = EditorJsonUtility.ToJson(source.missionTuning);
            var vegetation = Material("TropicalVegetation", "Voxel Racer/Tropical Vegetation", Color.white, 0);
            var undergrowth = Material("TropicalUndergrowth", "Voxel Racer/Tropical Vegetation", Color.white, 0);
            var terrain = Material("JungleFloor", "Voxel Racer/Tropical Surface", new Color(.24f,.32f,.12f), 0);
            var sand = Material("CoralSand", "Voxel Racer/Tropical Surface", new Color(.86f,.75f,.55f), 0);
            var sea = Material("LagoonWater", "Voxel Racer/Tropical Surface", new Color(.025f,.65f,.63f), 1);
            var falls = Material("Waterfall", "Voxel Racer/Tropical Surface", new Color(.26f,.73f,.76f), 2);
            var foam = Material("ShoreFoam", "Voxel Racer/Tropical Surface", new Color(.78f,.91f,.83f), 3);
            var cliff = Material("BasaltAndMoss", "Voxel Racer/Tropical Surface", Color.white, 0);
            var sky = AssetDatabase.LoadAssetAtPath<Material>(ResourceFolder + "/TropicalSky.mat");
            if (sky == null)
            {
                sky = new Material(Shader.Find("Skybox/Procedural")); sky.SetColor("_SkyTint", new Color(.39f,.64f,.79f));
                sky.SetColor("_GroundColor", new Color(.28f,.59f,.65f)); sky.SetFloat("_AtmosphereThickness", .8f);
                sky.SetFloat("_SunDisk", 0); AssetDatabase.CreateAsset(sky, ResourceFolder + "/TropicalSky.mat");
            }
            var prefabs = new List<GameObject>();
            for (int i = 0; i < 4; i++) prefabs.Add(SaveModel("Palm" + (i + 1), Palm(i), vegetation));
            for (int i = 0; i < 3; i++) prefabs.Add(SaveModel("JungleTree" + (i + 1), Broadleaf(i), vegetation));
            prefabs.Add(SaveModel("BananaCluster", Banana(), vegetation));
            var landmark = BuildLandmark(cliff, falls, sea, foam, vegetation);
            var groundCover = AssetDatabase.LoadAssetAtPath<VoxelDesertFoliageTuning>(ResourceFolder + "/TropicalGroundCover.asset");
            bool newCover = groundCover == null;
            if (newCover) { groundCover = ScriptableObject.CreateInstance<VoxelDesertFoliageTuning>(); AssetDatabase.CreateAsset(groundCover, ResourceFolder + "/TropicalGroundCover.asset"); }
            groundCover.variants = Enumerable.Range(0, 4).Select(i => SaveMesh("Undergrowth" + i, Undergrowth(i))).ToArray();
            groundCover.material = undergrowth;
            if (newCover)
            {
                groundCover.clumpsPerSegment = 190; groundCover.roadsideDistance = 42; groundCover.roadClearance = .65f;
                groundCover.scaleRange = new Vector2(.75f,1.5f); groundCover.patchCoverage = .88f; groundCover.patchContrast = .55f;
                groundCover.drawDistance = 160; groundCover.fadeStartDistance = 125;
                groundCover.distantClumpsPerTile = 22; groundCover.horizonClumpsPerTile = 24; groundCover.horizonGapFillClumpsPerTile = 0;
            }
            EditorUtility.SetDirty(groundCover);
            var set = AssetDatabase.LoadAssetAtPath<VoxelScenerySet>(ResourceFolder + "/TropicalScenerySet.asset");
            if (set == null)
            {
                set = ScriptableObject.CreateInstance<VoxelScenerySet>(); AssetDatabase.CreateAsset(set, ResourceFolder + "/TropicalScenerySet.asset");
                set.minimumPerSegment = 52; set.maximumPerSegment = 66; set.clustering = .18f; set.clusterSize = 38;
                set.distantPropsPerTile = 14; set.distantSceneryDistance = 330;
                set.entries = prefabs.Select((p,i) => new VoxelScenerySet.Entry {
                    prefab=p, weight=i<4?1.25f:i<7?1.7f:1.2f,
                    radius=i<4?3.1f:i<7?4.6f:2.4f, spacing=.15f, roadClearance=i<7?1.4f:.8f,
                    maximumRoadDistance=65, scaleRange=new Vector2(.80f,1.20f)
                }).ToArray();
            }
            set.groundCover = groundCover; EditorUtility.SetDirty(set);
            var profile = AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder + "/TropicalLandscape.asset");
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VoxelLandscapeProfile>();
                profile.integratedScenery=true;
                profile.landmark = landmark; profile.terrainMaterial = terrain; profile.sandMaterial = sand; profile.seaMaterial = sea; profile.foamMaterial = foam;
                AssetDatabase.CreateAsset(profile, ResourceFolder + "/TropicalLandscape.asset");
            }
            bool newTrack = AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(TrackPath) == null;
            if (AssetDatabase.LoadAssetAtPath<VoxelMissionTuning>(MissionPath) == null)
            {
                if (!AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source.missionTuning), MissionPath)) throw new InvalidOperationException("Mission copy failed.");
                var mission = AssetDatabase.LoadAssetAtPath<VoxelMissionTuning>(MissionPath);
                mission.name = "TropicalParadise1Mission"; mission.displayName = "Tropical Paradise 1"; EditorUtility.SetDirty(mission);
            }
            if (newTrack && !AssetDatabase.CopyAsset(AssetDatabase.GetAssetPath(source), TrackPath)) throw new InvalidOperationException("Track copy failed.");
            var track = AssetDatabase.LoadAssetAtPath<VoxelTrackDefinition>(TrackPath);
            if (newTrack)
            {
                track.name = "TropicalParadise1"; track.displayName = "Tropical Paradise 1";
                track.missionTuning = AssetDatabase.LoadAssetAtPath<VoxelMissionTuning>(MissionPath);
                track.landscape = profile; track.scenerySet = set; track.sceneryPrefabs = Array.Empty<GameObject>();
                track.creekCrossingChancePercent = 0; track.horizonMountainsEnabled = false; track.mountainCardMaterial = null;
                track.skyboxMaterial = sky; track.groundColour = new Color(.24f,.32f,.12f);
                track.fogColour = new Color(.55f,.76f,.76f); track.fogStartDistance = 155; track.fogEndDistance = 720;
                track.sunHorizonHeight = 100; track.sunDiameter = 15; track.sunColour = new Color(1,.96f,.77f);
                // Fixed route for comparing changes. Trees retain varied seeded placements.
                track.roadTuning.randomizeTurnSeedEachRun = false; track.roadTuning.turnSeed = 92417;
                track.roadTuning.turnChancePerSegment = .22f; track.roadTuning.minimumTurnAngle = 4; track.roadTuning.maximumTurnAngle = 9;
                track.roadTuning.maximumTrackHeading = 27; track.roadTuning.minimumStraightSegmentsBetweenTurns = 3;
                EditorUtility.SetDirty(track); EditorUtility.SetDirty(track.roadTuning);
            }
            if (AssetDatabase.GetAssetPath(track.roadTuning) != TrackPath || AssetDatabase.GetAssetPath(track.obstacleCarTuning) != TrackPath)
                throw new InvalidOperationException("The copied track must own its embedded road and traffic settings.");
            var sequence = VoxelTrackSequence.Load();
            if (sequence != null && !sequence.tracks.Contains(track))
            {
                sequence.tracks = sequence.tracks.Concat(new[] { track }).ToArray(); EditorUtility.SetDirty(sequence);
            }
            BuildForestLods();
            UpdateRegionalVegetation();
            UpdateRoadAppearance();
            UpdateSceneryIntegrationAssets();
            UpdateGroundDetailsAndLandmarks();
            AssetDatabase.SaveAssets();
            if (sourceJson != EditorJsonUtility.ToJson(source) || roadJson != EditorJsonUtility.ToJson(source.roadTuning) ||
                trafficJson != EditorJsonUtility.ToJson(source.obstacleCarTuning) || missionJson != EditorJsonUtility.ToJson(source.missionTuning))
                throw new InvalidOperationException("Source Tequila Plains 1 data changed.");
            Selection.activeObject = track;
            Debug.Log("Tropical Paradise 1 built. Original track/mission unchanged. Appended once to the campaign. Use Tropical Paradise > Play Tropical Paradise 1 for direct testing.");
        }

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Update Forest LOD Models")]
        public static void BuildForestLods()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Author forest meshes in Edit Mode.");
            var profile=AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder+"/TropicalLandscape.asset");
            var set=AssetDatabase.LoadAssetAtPath<VoxelScenerySet>(ResourceFolder+"/TropicalScenerySet.asset");
            if(profile==null||set==null)throw new InvalidOperationException("Build the tropical prototype first.");
            string path=ResourceFolder+"/TropicalForestPalette.asset";
            var palette=AssetDatabase.LoadAssetAtPath<VoxelForestPalette>(path);
            if(palette==null){palette=ScriptableObject.CreateInstance<VoxelForestPalette>();AssetDatabase.CreateAsset(palette,path);}
            var models=new List<VoxelForestPalette.Entry>();
            foreach(var entry in set.entries)
            {
                if(entry?.prefab==null)continue;
                var filter=entry.prefab.GetComponent<MeshFilter>();var renderer=entry.prefab.GetComponent<MeshRenderer>();
                if(filter==null||renderer==null||filter.sharedMesh==null)continue;
                string label=entry.prefab.name;var draft=new Draft();
                if(TryMiddlePlantDraft(label,true,out var middleDraft))draft=middleDraft;
                else if(label.StartsWith("Palm"))
                {
                    int.TryParse(label.Substring(4),out int number);float height=11.2f+Mathf.Max(0,number-1)*1.7f;
                    var crown=new Vector3((number-2)*.7f,height,0);
                    draft.Tube(Vector3.zero,crown,.30f,.15f,5,Bark);
                    for(int leaf=0;leaf<8;leaf++)
                    {
                        var direction=Quaternion.Euler(0,leaf*45+number*17,0)*Vector3.forward;
                        var across=Vector3.Cross(Vector3.up,direction)*.65f;
                        var tip=crown+direction*4.6f-Vector3.up*1.6f;
                        draft.Tri(crown,crown+direction*2.4f+across+Vector3.up*.4f,tip,Leaf);
                        draft.Tri(crown,tip,crown+direction*2.4f-across+Vector3.up*.4f,YoungLeaf);
                    }
                }
                else if(label.StartsWith("JungleTree"))
                {
                    draft.Tube(Vector3.zero,Vector3.up*9,.42f,.12f,4,Bark);
                    draft.Ellipsoid(new Vector3(-2,9,0),new Vector3(3.4f,2,3),DarkLeaf,5,2);
                    draft.Ellipsoid(new Vector3(2,10,1),new Vector3(3.7f,2.1f,3.4f),Leaf,5,2);
                    draft.Ellipsoid(new Vector3(0,11,-1.6f),new Vector3(3.2f,2,3),YoungLeaf,5,2);
                }
                else
                {
                    draft.Tube(Vector3.zero,Vector3.up*3,.18f,.1f,4,Leaf);
                    for(int leaf=0;leaf<8;leaf++)
                    {
                        var direction=Quaternion.Euler(0,leaf*45,0)*Vector3.forward;
                        var a=Vector3.up*3;var across=Vector3.Cross(Vector3.up,direction)*.6f;
                        draft.Quad(a,a+direction*1.4f+across+Vector3.up*.5f,a+direction*2.6f,a+direction*1.4f-across+Vector3.up*.5f,leaf%2==0?Leaf:YoungLeaf);
                    }
                }
                var low=SaveMesh(label+"Canopy",draft);
                var sourceBounds=filter.sharedMesh.bounds;var lowBounds=low.bounds;
                var ratio=new Vector3(sourceBounds.size.x/Mathf.Max(.01f,lowBounds.size.x),sourceBounds.size.y/Mathf.Max(.01f,lowBounds.size.y),sourceBounds.size.z/Mathf.Max(.01f,lowBounds.size.z));
                var vertices=low.vertices;
                for(int i=0;i<vertices.Length;i++)vertices[i]=sourceBounds.center+Vector3.Scale(vertices[i]-lowBounds.center,ratio);
                low.vertices=vertices;low.RecalculateBounds();low.RecalculateNormals();EditorUtility.SetDirty(low);
                var previous=palette.entries.FirstOrDefault(e=>e.prefab==entry.prefab);
                models.Add(new VoxelForestPalette.Entry{prefab=entry.prefab,detailedMesh=filter.sharedMesh,canopyMesh=low,material=renderer.sharedMaterial,
                    middleLayer=previous!=null&&previous.middleLayer,regionWeights=previous!=null?previous.regionWeights:Vector4.one});
            }
            palette.entries=models.ToArray();EditorUtility.SetDirty(palette);
            if(profile.forestPalette==null){profile.forestPalette=palette;EditorUtility.SetDirty(profile);}
            AssetDatabase.SaveAssets();
        }

        private static Material Material(string name, string shader, Color colour, float mode)
        {
            string path = ResourceFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material != null) return material;
            var source = Shader.Find(shader); if (source == null) throw new InvalidOperationException("Missing shader " + shader);
            material = new Material(source) { name=name, enableInstancing=true };
            material.SetColor("_Tint", colour); if (material.HasProperty("_Mode")) material.SetFloat("_Mode", mode);
            AssetDatabase.CreateAsset(material, path); return material;
        }

        private static Mesh SaveMesh(string name, Draft draft)
        {
            string path=Folder+"/"+name+"Mesh.asset"; var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            var built=draft.Build(name+"Mesh");
            if(mesh==null) { AssetDatabase.CreateAsset(built,path); return built; }
            // CopySerialized can leave an already-uploaded mesh drawing stale native vertex buffers.
            // Assign through the mesh API so both the asset data and renderer buffers are invalidated.
            mesh.Clear();mesh.indexFormat=built.indexFormat;mesh.vertices=built.vertices;
            mesh.colors=built.colors;mesh.uv=built.uv;mesh.triangles=built.triangles;
            mesh.RecalculateNormals();mesh.RecalculateBounds();
            Object.DestroyImmediate(built); EditorUtility.SetDirty(mesh); return mesh;
        }
        private static GameObject SaveModel(string name, Draft draft, Material material)
        {
            var go=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer));
            try
            {
                go.GetComponent<MeshFilter>().sharedMesh=SaveMesh(name,draft);
                var renderer=go.GetComponent<MeshRenderer>(); renderer.sharedMaterial=material; renderer.shadowCastingMode=ShadowCastingMode.Off;
                renderer.receiveShadows=false; renderer.lightProbeUsage=LightProbeUsage.Off; renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
                return PrefabUtility.SaveAsPrefabAsset(go,Folder+"/"+name+".prefab");
            }
            finally { Object.DestroyImmediate(go); }
        }

        private static Draft Palm(int variant)
        {
            var m=new Draft(); float height=11.2f+variant*1.7f; float lean=(variant-1.1f)*.7f;
            Vector3 Tip(float t)=>new(lean*t*t,height*t,.6f*Mathf.Sin(t*2+variant)*t);
            for(int i=0;i<15;i++)
            {
                float t=i/15f;
                m.Tube(Tip(t),Tip((i+1)/15f),Mathf.Lerp(.34f,.18f,t),Mathf.Lerp(.34f,.18f,(i+1)/15f),8,
                    Color.Lerp(Bark,new Color(.56f,.43f,.25f,0),i%3==0?.8f:.15f));
                if(i%2==0) m.Tube(Tip(t),Tip(t+.018f),.35f-t*.15f,.35f-t*.15f,8,new Color(.28f,.24f,.13f,0));
            }
            Vector3 crown=Tip(1);
            for(int frond=0;frond<10;frond++)
            {
                float angle=frond*137.5f+variant*29; var direction=Quaternion.Euler(0,angle,0)*Vector3.forward;
                float length=4.1f+(frond%3)*.35f;
                Vector3 Curve(float t)=>crown+direction*(length*t)+Vector3.up*(Mathf.Sin(t*Mathf.PI)*1.1f-t*t*1.7f);
                for(int step=0;step<8;step++)
                {
                    float t=step/8f, next=(step+1)/8f; Vector3 a=Curve(t),b=Curve(next);
                    Vector3 across=Vector3.Cross(Vector3.up,direction)*(.50f*Mathf.Sin((t+.08f)*Mathf.PI));
                    Color c=Color.Lerp(Leaf,YoungLeaf,(frond%3)*.28f);
                    m.Tri(a-across,a+Vector3.up*.10f,b,c); m.Tri(a+Vector3.up*.10f,a+across,b,c*.92f);
                    if(step>0 && step<7)
                    {
                        Vector3 side=Vector3.Cross(Vector3.up,direction)*(.78f*Mathf.Sin(t*Mathf.PI));
                        m.Tri(a,a+side-direction*.30f-Vector3.up*.25f,b,c);
                        m.Tri(a,a-side-direction*.30f-Vector3.up*.25f,b,c*.85f);
                    }
                }
            }
            for(int i=0;i<4;i++) m.Ellipsoid(crown+new Vector3((i%2-.5f)*.40f,-.3f,(i/2-.5f)*.40f),new Vector3(.20f,.27f,.20f),Bark,6,3);
            return m;
        }

        private static Draft Broadleaf(int variant)
        {
            var m=new Draft(); float height=8.5f+variant*1.8f;
            m.Tube(Vector3.zero,new Vector3(.4f,height*.78f,0),.48f,.17f,7,Bark);
            for(int i=0;i<7;i++)
            {
                Vector3 dir=Quaternion.Euler(0,i*137+variant*40,0)*Vector3.forward;
                Vector3 start=new(.3f,height*.52f,0), end=dir*(2.8f+(i%2)*.7f)+Vector3.up*(height-(i%3)*1.1f);
                m.Tube(start,end,.18f,.07f,5,Bark);
                m.Ellipsoid(end,new Vector3(2.5f,1.8f,2.2f),i%3==0?YoungLeaf:i%2==0?Leaf:DarkLeaf,7,4);
            }
            for(int i=0;i<4;i++)
            {
                Vector3 root=Quaternion.Euler(0,i*90,0)*new Vector3(1.1f,0,0);
                m.Tube(root,new Vector3(0,1.5f,0),.22f,.30f,4,Bark);
            }
            return m;
        }

        private static Draft Banana()
        {
            var m=new Draft();
            for(int stem=0;stem<3;stem++)
            {
                Vector3 root=new((stem-1)*1.15f,0,(stem%2)*.8f),top=root+Vector3.up*(3.6f+stem*.5f);
                m.Tube(root,top,.20f,.11f,6,new Color(.34f,.46f,.13f,0));
                for(int leaf=0;leaf<6;leaf++)
                {
                    Vector3 dir=Quaternion.Euler(0,leaf*60+stem*27,0)*Vector3.forward;
                    Blade(m,top,dir,2.6f,.56f,leaf%2==0?Leaf:YoungLeaf);
                }
            }
            return m;
        }
        private static void Blade(Draft m,Vector3 start,Vector3 direction,float length,float width,Color colour)
        {
            Vector3 across=Vector3.Cross(Vector3.up,direction);
            Vector3 Point(float t)=>start+direction*length*t+Vector3.up*(Mathf.Sin(t*Mathf.PI)*.7f-t*t*.65f);
            for(int i=0;i<5;i++)
            {
                float t=i/5f,n=(i+1)/5f; var a=Point(t); var b=Point(n);
                float w=width*Mathf.Sin((t+.04f)*Mathf.PI),nw=width*Mathf.Sin(n*Mathf.PI);
                m.Quad(a-across*w,b-across*nw,b+Vector3.up*.09f,a+Vector3.up*.09f,colour);
                m.Quad(a+Vector3.up*.09f,b+Vector3.up*.09f,b+across*nw,a+across*w,colour*.88f);
            }
        }
        private static Draft Undergrowth(int variant)
        {
            var m=new Draft();
            // Existing variants carry the palette in vertex colours: no extra materials or runtime shader work.
            Color mature = variant == 0 ? new Color(.16f,.37f,.125f,1) : variant == 1 ? new Color(.27f,.48f,.13f,1) :
                variant == 2 ? new Color(.13f,.40f,.17f,1) : new Color(.34f,.49f,.17f,1);
            Color young = Color.Lerp(mature,new Color(.43f,.60f,.21f,1),.35f);
            for(int i=0;i<7;i++)
            {
                Vector3 dir=Quaternion.Euler(0,i*137.5f+variant*20,0)*Vector3.forward;
                Blade(m,new Vector3(0,.3f+variant*.13f,0),dir,1.3f+variant*.18f,.23f+variant*.035f,i%2==0?mature:young);
            }
            return m;
        }

        private static GameObject BuildLandmark(Material rock,Material falls,Material water,Material foam,Material vegetation)
            => BuildWaterfall(rock, falls, foam, vegetation);
        private static void Child(GameObject parent,string name,Draft mesh,Material material)
        {
            var child=new GameObject(name,typeof(MeshFilter),typeof(MeshRenderer)); child.transform.SetParent(parent.transform,false);
            child.GetComponent<MeshFilter>().sharedMesh=SaveMesh(name,mesh); var renderer=child.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=material; renderer.shadowCastingMode=ShadowCastingMode.Off; renderer.receiveShadows=false;
        }

        internal sealed class Draft
        {
            private readonly List<Vector3> vertices=new(); private readonly List<Vector2> uv=new();
            private readonly List<Color> colours=new(); private readonly List<int> triangles=new();
            public void Tri(Vector3 a,Vector3 b,Vector3 c,Color colour)
            {
                int first=vertices.Count; vertices.Add(a);vertices.Add(b);vertices.Add(c);
                uv.Add(new Vector2(0,a.y*.07f));uv.Add(new Vector2(1,b.y*.07f));uv.Add(new Vector2(.5f,c.y*.07f));
                colours.Add(colour);colours.Add(colour);colours.Add(colour);
                triangles.Add(first);triangles.Add(first+1);triangles.Add(first+2);
            }
            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color colour) { Tri(a,b,c,colour);Tri(a,c,d,colour); }
            public void QuadUv(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Color colour)
            {
                int first=vertices.Count;
                Quad(a,b,c,d,colour);
                uv[first]=new Vector2(0,1); uv[first+1]=new Vector2(0,0); uv[first+2]=new Vector2(1,0);
                uv[first+3]=new Vector2(0,1); uv[first+4]=new Vector2(1,0); uv[first+5]=new Vector2(1,1);
            }
            public void Tube(Vector3 a,Vector3 b,float ra,float rb,int sides,Color colour)
            {
                Vector3 axis=(b-a).normalized; Vector3 across=Vector3.Cross(axis,Mathf.Abs(axis.y)>.9f?Vector3.right:Vector3.up).normalized;
                Vector3 other=Vector3.Cross(axis,across);
                for(int i=0;i<sides;i++)
                {
                    float p=i*Mathf.PI*2/sides,q=(i+1)*Mathf.PI*2/sides;
                    var x=across*Mathf.Cos(p)+other*Mathf.Sin(p);var y=across*Mathf.Cos(q)+other*Mathf.Sin(q);
                    Quad(a+x*ra,b+x*rb,b+y*rb,a+y*ra,colour*(i%3==0?.88f:1));
                }
            }
            public void Ellipsoid(Vector3 centre,Vector3 scale,Color colour,int sides,int rings)
            {
                Vector3 Point(int ring,int side)
                {
                    float p=-Mathf.PI*.5f+ring*Mathf.PI/rings,q=side*Mathf.PI*2/sides;
                    return centre+Vector3.Scale(new Vector3(Mathf.Cos(p)*Mathf.Cos(q),Mathf.Sin(p),Mathf.Cos(p)*Mathf.Sin(q)),scale);
                }
                for(int r=0;r<rings;r++) for(int s=0;s<sides;s++)
                    Quad(Point(r,s),Point(r+1,s),Point(r+1,s+1),Point(r,s+1),colour*((s+r)%4==0?.86f:1));
            }
            public void Boulder(Vector3 centre,Vector3 scale,Color colour,int seed)
            {
                const int sides=7;
                float Noise(int ring,int side)=>Mathf.Repeat(Mathf.Sin(seed*19.17f+ring*37.3f+(side%sides)*71.8f)*4375.58f,1);
                Vector3 Point(int ring,int side)
                {
                    float radial=ring==0?.22f:ring==1?.88f:ring==2?1:ring==3?.57f:.10f;
                    float y=ring==0?-.82f:ring==1?-.42f:ring==2?.15f:ring==3?.70f:1;
                    float angle=(side%sides)*Mathf.PI*2/sides+seed*.71f;
                    float jitter=.82f+Noise(ring,side)*.34f;
                    var p=new Vector3(Mathf.Cos(angle)*radial*jitter+(ring-2)*.055f,
                        y+(Noise(ring,side)-.5f)*.16f,Mathf.Sin(angle)*radial*jitter);
                    return centre+Vector3.Scale(p,scale);
                }
                for(int ring=0;ring<4;ring++)for(int side=0;side<sides;side++)
                    Quad(Point(ring,side),Point(ring+1,side),Point(ring+1,side+1),Point(ring,side+1),colour*(.88f+Noise(ring,side)*.18f));
            }
            public void Disc(Vector3 centre,Vector2 size,Color colour,int sides)
            {
                for(int i=0;i<sides;i++)
                {
                    float a=i*Mathf.PI*2/sides,b=(i+1)*Mathf.PI*2/sides;
                    Tri(centre,centre+new Vector3(Mathf.Cos(b)*size.x,0,Mathf.Sin(b)*size.y),centre+new Vector3(Mathf.Cos(a)*size.x,0,Mathf.Sin(a)*size.y),colour);
                }
            }
            public void Ring(Vector3 centre,Vector2 size,float width,Color colour,int sides)
            {
                for(int i=0;i<sides;i++)
                {
                    float a=i*Mathf.PI*2/sides,b=(i+1)*Mathf.PI*2/sides;
                    Vector3 P(float angle,float inset)=>centre+new Vector3(Mathf.Cos(angle)*(size.x-inset),0,Mathf.Sin(angle)*(size.y-inset));
                    Quad(P(a,0),P(b,0),P(b,width),P(a,width),colour);
                }
            }
            public Mesh Build(string name)
            {
                var mesh=new Mesh { name=name,indexFormat=vertices.Count>65535?IndexFormat.UInt32:IndexFormat.UInt16 };
                mesh.SetVertices(vertices);mesh.SetColors(colours);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
                mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
            }
        }
    }
}
