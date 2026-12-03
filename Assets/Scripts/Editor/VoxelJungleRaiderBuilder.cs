using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static class VoxelJungleRaiderBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/Cars/JungleRaiderEnemy.prefab";
        public const string TuningPath = "Assets/Resources/EnemyVehicles/JungleRaiderTuning.asset";
        public const string BehaviourPath = "Assets/Resources/EnemyVehicles/JungleRaiderBehaviour.asset";
        public const float WheelTrackHalf = 1.45f;
        private const string Art = "Assets/Resources/EnemyVehicles/JungleRaiderArt";
        private const string TrackPath = "Assets/Resources/Tracks/TropicalParadise1.asset";
        private static Mesh cube, library;
        private static Dictionary<string, Mesh> meshes;
        private static int paintedIndex;
        private static Transform body;
        private static readonly Transform[] shotgunWindows = new Transform[2];
        private static Material camo, trim, rubber, steel, glass, red, amber, lamp;

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Build or Update Enemy")]
        public static void Build()
        {
            if (EditorApplication.isPlaying) throw new InvalidOperationException("Build outside Play Mode.");
            Directory.CreateDirectory(Art);
            BuildShotgunBlastMesh();
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            library = AssetDatabase.LoadAssetAtPath<Mesh>(Art + "/Geometry.asset");
            if (library == null) { library = new Mesh { name = "Jungle Raider Geometry" }; AssetDatabase.CreateAsset(library, Art + "/Geometry.asset"); }
            meshes = AssetDatabase.LoadAllAssetsAtPath(Art + "/Geometry.asset").OfType<Mesh>().ToDictionary(m => m.name);
            paintedIndex = 0;
            camo = Mat("Jungle Camouflage", new Color(.52f,.58f,.24f), .08f, .24f);
            if (camo.mainTexture == null) { camo.mainTexture = CamoTexture(); camo.color = Color.white; EditorUtility.SetDirty(camo); }
            trim = Mat("Charcoal Trim", new Color(.035f,.044f,.036f), .12f, .22f);
            rubber = Mat("Mud Tyres", new Color(.026f,.029f,.023f), 0, .08f);
            steel = Mat("Exposed Steel", new Color(.26f,.29f,.25f), .65f, .32f);
            glass = Mat("Smoked Jungle Glass", new Color(.075f,.15f,.16f), .35f, .72f);
            red = Mat("Rear Lenses", new Color(.65f,.035f,.025f), .12f, .45f);
            amber = Mat("Amber Indicators", new Color(.94f,.36f,.035f), .08f, .4f);
            lamp = Mat("Headlights", new Color(.83f,.85f,.67f), .1f, .5f);
            var root = new GameObject("Jungle Raider Enemy");
            try
            {
                body = Group(root.transform, "Sprung Body", new Vector3(0,1.12f,0));
                var structure = Group(root.transform, VoxelVehicleDriveline.StructureName);
                structure.gameObject.AddComponent<VoxelIndestructiblePart>();
                var rig = root.AddComponent<VoxelJungleRaiderSuspension>(); rig.body = body;
                BuildShell(); BuildDetails(); BuildRunningGear(structure, rig); BuildWindowShotguns(root);
                PrefabUtility.SaveAsPrefabAsset(root, PrefabPath);
                foreach(var unused in meshes.Values.Where(m=>m.name.StartsWith("Paint panel ") &&
                    int.TryParse(m.name.Substring("Paint panel ".Length),out int index) && index>=paintedIndex).ToArray())
                    Object.DestroyImmediate(unused,true);
            }
            finally { Object.DestroyImmediate(root); body = null; }
            var behaviour = AssetDatabase.LoadAssetAtPath<VoxelPsychoBugTuning>(BehaviourPath);
            if (behaviour == null)
            {
                behaviour = Object.Instantiate(Resources.Load<VoxelPsychoBugTuning>("EnemyVehicles/PsychoBugBehaviour"));
                behaviour.name = "JungleRaiderBehaviour";
                behaviour.decisionInterval = 1.25f; behaviour.acceleration = 14; behaviour.braking = 20;
                behaviour.maximumSpeedMultiplier = 1.16f;
                behaviour.minimumCruiseSpeedMultiplier = behaviour.maximumCruiseSpeedMultiplier = .98f;
                behaviour.minimumDrivingSpeed = 12; behaviour.laneChangeSpeed = 4;
                behaviour.positioningSpeed = 12; behaviour.positioningResponse = 1.3f;
                behaviour.weaveChance = 0; behaviour.allowReverse = false; behaviour.fastRamReturn = false;
                behaviour.maximumReverseSpeed = 0; behaviour.ramReturnSpeedFraction = .78f;
                behaviour.ramReturnBraking = 24; behaviour.ramReturnAcceleration = 18;
                behaviour.ramReturnClosingSpeed = 15; behaviour.positioningTimeout = 6;
                behaviour.sideRamChance = .12f; behaviour.initialRamChance = .08f; behaviour.initialRamDelay = 6;
                behaviour.ramOnPassingAlignment = false; behaviour.minimumAttackCooldown = 7; behaviour.maximumAttackCooldown = 11;
                behaviour.warningDuration = .85f; behaviour.slamSpeed = 7; behaviour.slamTimeout = 1.1f;
                behaviour.sideRamDamageMin = 5; behaviour.sideRamDamageMax = 9;
                behaviour.recoveryDuration = 1.4f; behaviour.recoveryDistanceAhead = 12; behaviour.repositionDistanceAhead = 18;
                behaviour.minimumShootingDuration = 1.4f; behaviour.maximumShootingDuration = 2.2f;
                behaviour.maximumTimeBetweenShootingWindows = 16; behaviour.shootingDistanceAhead = 20;
                behaviour.shootingPositioningTimeout = 4; behaviour.staggerDuration = 1.7f; behaviour.feintChance = 0;
                behaviour.damageEvasionChance = .75f; behaviour.damageReactionDelay = .3f; behaviour.damageEvasionCooldown = 3.5f;
                behaviour.damageEscapeDuration = 1.25f; behaviour.damageEscapeSpeedMultiplier = 1.14f;
                behaviour.damageEscapeHoldLaneChance = .8f;
                behaviour.sideAttack = VoxelEnemySideAttack.WindowShotgun;
                behaviour.initialRamDelay = 5; behaviour.minimumAttackCooldown = 5; behaviour.maximumAttackCooldown = 8;
                behaviour.alignmentHoldDuration = .1f; behaviour.positioningTimeout = 4;
                behaviour.warningDuration = .55f; behaviour.recoveryDuration = .65f; behaviour.staggerDuration = 1;
                behaviour.behindPlayerEscape = true; behaviour.behindPlayerEscapeDistance = 1;
                behaviour.ignoreRoadSurfaceHazards = true;
                AssetDatabase.CreateAsset(behaviour, BehaviourPath);
            }
            var tuning = AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(TuningPath);
            if (tuning == null)
            {
                tuning = Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/PsychoBugEnemyTuning"));
                tuning.name = "JungleRaiderTuning"; tuning.displayName = "Jungle Raider"; tuning.mineLayer = null;
                tuning.vehicleHealth = 110; tuning.voxelHealth = 1.5f; tuning.destructionScore = 45;
                tuning.collisionHalfWidth = 1.90f; tuning.collisionHalfLength = 2.75f;
                tuning.explosionVoxelCount = 64;
                tuning.healthBarHeightOffset = 3.15f; tuning.healthBarWidth = 2.6f;
                tuning.playerDamageVoxelsMin = 5; tuning.playerDamageVoxelsMax = 8;
                AssetDatabase.CreateAsset(tuning, TuningPath);
            }
            tuning.modelPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); tuning.psychoBug = behaviour;
            EditorUtility.SetDirty(tuning);
            var traffic = AssetDatabase.LoadAllAssetsAtPath(TrackPath).OfType<VoxelObstacleCarTuning>().Single();
            if (!(traffic.enemyVehicleSpawns ?? Array.Empty<VoxelEnemyVehicleSpawnEntry>()).Any(e => e != null && e.vehicle == tuning))
            {
                traffic.enemyVehicleSpawns = (traffic.enemyVehicleSpawns ?? Array.Empty<VoxelEnemyVehicleSpawnEntry>())
                    .Concat(new[] { new VoxelEnemyVehicleSpawnEntry { vehicle = tuning, spawnWeight = 1f } }).ToArray();
                EditorUtility.SetDirty(traffic);
            }
            AssetDatabase.SaveAssets();
            VoxelJungleRaiderDigitalCamouflage.Apply(false);
            VoxelJungleRaiderPanelOverlapValidation.Run();
            BuildPreviewCard();
            Debug.Log("Jungle Raider built; registered only in Tropical Paradise 1. Existing behaviour, materials, weights and tuning edits preserved.");
        }

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Rebuild Enemy Preview Card")]
        public static void BuildPreviewCard()
        {
            var tuning = AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(TuningPath);
            VoxelMissionBriefingBuilder.BuildEnemyPreview(tuning);
            var settings = VoxelMissionBriefingSettings.Load();
            var record = settings.PreviewRecordFor(tuning);
            if (record.portrait == null)
            {
                const string path = "Assets/Images/MissionBriefing/Portraits/JungleRaider.png";
                AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
                var importer = (TextureImporter)AssetImporter.GetAtPath(path);
                if (importer == null) throw new InvalidOperationException("Missing Jungle Raider portrait.");
                importer.textureType = TextureImporterType.Default; importer.mipmapEnabled = false;
                importer.npotScale = TextureImporterNPOTScale.None; importer.wrapMode = TextureWrapMode.Clamp;
                importer.maxTextureSize = 1024; importer.filterMode = FilterMode.Bilinear;
                importer.textureCompression = TextureImporterCompression.CompressedHQ; importer.SaveAndReimport();
                record.portrait = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
                EditorUtility.SetDirty(settings); AssetDatabase.SaveAssetIfDirty(settings);
            }
        }

        private static void BuildShell()
        {
            // Shared boundaries: outside x=+/-1.04, belt top=1.82, glass top/roof bottom=2.42.
            Plane("Hood", new Vector3(0,1.75f,1.48f), new Vector3(2.08f,.12f,1.62f));
            Plane("Roof", new Vector3(0,2.48f,-.90f), new Vector3(2.08f,.12f,2.80f));
            Plane("Rear tailgate", new Vector3(0,1.45f,-2.24f), new Vector3(2.08f,.74f,.12f));
            Plane("Front panel", new Vector3(0,1.45f,2.27f), new Vector3(2.08f,.48f,.12f));
            for (int side = -1; side <= 1; side += 2)
            {
                // Stepped, modest wheel openings end at y=1.46. Above them the quarter
                // panels are continuous blocks; no separate guards or oversized circular cutouts.
                const int columns=23, rows=5;
                const float z0=-2.30f,z1=2.33f,y0=1.08f,y1=1.82f;
                float dz=(z1-z0)/columns,dy=(y1-y0)/rows;
                for(int col=0;col<columns;col++)for(int row=0;row<rows;row++)
                {
                    float za=z0+col*dz,zb=za+dz;
                    float lower=y0+row*dy,upper=lower+dy;
                    foreach(float axle in new[]{-1.48f,1.51f})
                    {
                        float nearest=Mathf.Max(0,Mathf.Abs((za+zb)*.5f-axle)-dz*.5f);
                        if(nearest<.78f)
                        {
                            float opening=nearest<.43f?1.46f:nearest<.63f?1.32f:1.18f;
                            lower=Mathf.Max(lower,opening);
                        }
                    }
                    if(upper>lower+.001f)
                        Paint("Quarter panel voxel",new Vector3(side*.98f,(lower+upper)*.5f,(za+zb)*.5f),new Vector3(.12f,upper-lower,dz));
                }
                var frontWindow=Group(body,side<0?"Left opening front window":"Right opening front window");
                shotgunWindows[side<0?0:1]=frontWindow;
                // Each opening and frame uses exactly the same edges in all six window rows.
                for(int row=0;row<6;row++)
                {
                    float y=1.87f+row*.10f,front=.78f-row*.06f;
                    Paint("Rear corner pillar voxel",new Vector3(side*.98f,y,-2.24f),new Vector3(.12f,.10f,.12f));
                    Paint("C pillar voxel",new Vector3(side*.98f,y,-1.30f),new Vector3(.12f,.10f,.12f));
                    Paint("B pillar voxel",new Vector3(side*.98f,y,-.28f),new Vector3(.12f,.10f,.12f));
                    Paint("Stepped A pillar voxel",new Vector3(side*.98f,y,front),new Vector3(.12f,.10f,.16f));
                    SideGlass("Rear quarter glass voxel",side,y,-2.18f,-1.36f);
                    SideGlass("Rear door glass voxel",side,y,-1.24f,-.34f);
                    SideGlass("Front door glass voxel",side,y,-.22f,front-.07f,frontWindow);
                }
                foreach(float z in new[]{-.28f,-1.30f})
                {
                    var door=Paint("Door handle mounting voxel",new Vector3(side*1.015f,1.72f,z+.18f),new Vector3(.06f,.10f,.24f));
                    var handle=Part(body,"Door handle",new Vector3(side*1.062f,1.73f,z+.18f),new Vector3(.055f,.045f,.18f),trim);
                    handle.SetParent(door,true);
                }
                var mirrorMount=Paint("Mirror mount",new Vector3(side*1.015f,1.90f,.67f),new Vector3(.09f,.14f,.16f));
                var mirror=Part(body,"Wing mirror",new Vector3(side*1.16f,1.96f,.59f),new Vector3(.24f,.16f,.24f),trim);
                mirror.SetParent(mirrorMount,true);
                Part(body,"Rock slider",new Vector3(side*1.035f,1.05f,-.02f),new Vector3(.16f,.12f,1.48f),trim);
            }
            for(int row=0;row<6;row++)
            {
                float y=1.87f+row*.10f,z=.78f-row*.06f;
                for(int column=0;column<8;column++)
                    Part(body,"Stepped windscreen voxel",new Vector3(-.805f+column*.23f,y,z),new Vector3(.23f,.10f,.16f),glass);
                // The rear screen meets the very same corner pillars and roof as the side panes.
                for(int column=0;column<8;column++)
                    Part(body,"Rear window voxel",new Vector3(-.805f+column*.23f,y,-2.24f),new Vector3(.23f,.10f,.08f),glass);
            }
            Plane("Windscreen scuttle voxel",new Vector3(0,1.795f,.78f),new Vector3(2.08f,.05f,.24f));
            // Roof extends to z=.50; the highest stepped row extends forward to .56.
            Plane("Windscreen header voxel",new Vector3(0,2.45f,.51f),new Vector3(2.08f,.06f,.10f));
        }

        private static void SideGlass(string name,int side,float y,float start,float end,Transform pane=null)
        {
            int count=Mathf.CeilToInt((end-start)/.23f);float length=(end-start)/count;
            for(int i=0;i<count;i++)
            {
                var position=new Vector3(side*.98f,y,start+(i+.5f)*length);var size=new Vector3(.08f,.10f,length);
                VoxelJungleRaiderPanelFit.FitVoxel(name,ref position,ref size);
                var part=Part(body,name,position,size,glass);
                if(pane!=null)part.SetParent(pane,true);
            }
        }

        private static void BuildWindowShotguns(GameObject root)
        {
            var rig=root.AddComponent<VoxelWindowShotgun>();
            for(int i=0;i<2;i++)
            {
                int side=i==0?-1:1;
                rig.windows[i]=shotgunWindows[i];
                var mount=Group(body,side<0?"Left window shotgun mount":"Right window shotgun mount",
                    new Vector3(side*.45f,2.13f,.12f)-body.localPosition);
                mount.localRotation=Quaternion.Euler(0,side*90,0);
                var bracket=Part(mount,"Shotgun sill bracket",new Vector3(0,-.21f,.40f),new Vector3(.18f,.40f,.12f),steel,false);
                bracket.gameObject.AddComponent<VoxelIndestructiblePart>();
                var foot=Part(mount,"Shotgun sill foot",new Vector3(0,-.37f,.47f),new Vector3(.18f,.08f,.20f),steel,false);
                foot.gameObject.AddComponent<VoxelIndestructiblePart>();
                var rail=Part(mount,"Shotgun window rail",new Vector3(0,-.05f,.22f),new Vector3(.18f,.09f,.50f),steel,false);
                rail.gameObject.AddComponent<VoxelIndestructiblePart>();
                var slide=Group(mount,"Extending shotgun carriage");rig.slides[i]=slide;
                var aim=Group(slide,"Shotgun aim pivot");rig.aims[i]=aim;
                rig.receivers[i]=Part(aim,"Shotgun receiver",Vector3.zero,new Vector3(.14f,.14f,.22f),trim,false);
                Part(aim,"Shotgun stock",new Vector3(0,-.015f,-.22f),new Vector3(.105f,.12f,.22f),rubber,false);
                Part(aim,"Shotgun pistol grip",new Vector3(0,-.11f,-.06f),new Vector3(.085f,.16f,.08f),trim,false);
                Part(aim,"Shotgun bolt",new Vector3(.075f,.015f,.015f),new Vector3(.025f,.04f,.09f),steel,false);
                Part(aim,"Shotgun pump",new Vector3(0,-.07f,.20f),new Vector3(.12f,.085f,.17f),trim,false);
                Part(aim,"Shotgun magazine tube",new Vector3(0,-.065f,.30f),new Vector3(.055f,.055f,.20f),steel,false);
                Transform barrelTop=null;
                foreach(int edge in new[]{-1,1})
                {
                    var strip=Part(aim,"Open shotgun barrel wall",new Vector3(0,edge*.034f,.26f),new Vector3(.085f,.017f,.30f),steel,false);
                    if(edge>0)barrelTop=strip;
                    Part(aim,"Open shotgun barrel side",new Vector3(edge*.034f,0,.26f),new Vector3(.017f,.051f,.30f),steel,false);
                }
                Part(aim,"Shotgun front bead",new Vector3(0,.057f,.37f),new Vector3(.024f,.025f,.025f),amber,false);
                var muzzle=Group(aim,"Window shotgun muzzle",new Vector3(0,0,.415f));
                muzzle.SetParent(barrelTop,true);rig.muzzles[i]=muzzle;
                var flash=Part(muzzle,"Shotgun muzzle flash",new Vector3(0,0,.06f),new Vector3(.16f,.16f,.16f),amber,false);
                flash.gameObject.AddComponent<VoxelIndestructiblePart>();flash.gameObject.SetActive(false);rig.flashes[i]=flash;
            }
        }

        [MenuItem("Tools/Voxel Racer/Jungle Raider/Build Angular Shotgun Blast Mesh")]
        public static void BuildShotgunBlastMesh()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new InvalidOperationException("Build effect assets outside Play Mode.");
            const string path="Assets/Resources/Effects/ShotgunAngularBurstMesh.asset";
            // A star-shaped diamond/triangle profile around z=.70. The long
            // forward tip and shorter side tongues keep the muzzle blast angular.
            var profile=new[]{new Vector2(0,2.7f),new Vector2(.15f,1.5f),new Vector2(.43f,1.95f),
                new Vector2(.30f,1.22f),new Vector2(.72f,1.55f),new Vector2(.45f,1.03f),new Vector2(.9f,.9f),
                new Vector2(.5f,.71f),new Vector2(.78f,.48f),new Vector2(.31f,.30f),new Vector2(0,0),
                new Vector2(-.31f,.30f),new Vector2(-.78f,.48f),new Vector2(-.5f,.71f),new Vector2(-.9f,.9f),
                new Vector2(-.45f,1.03f),new Vector2(-.72f,1.55f),new Vector2(-.30f,1.22f),new Vector2(-.43f,1.95f),new Vector2(-.15f,1.5f)};
            // Mesh-particle colour streams use packed vertex colours.
            var vertices=new List<Vector3>();var colours=new List<Color32>();var uv=new List<Vector2>();var triangles=new List<int>();
            // Crossed profiles read as a pointed horizontal blast from either
            // chase side. Nested rings supply orange edges, yellow and a pale core.
            foreach(float angle in new[]{0f,90f})
            {
                Vector3 across=Quaternion.Euler(0,0,angle)*Vector3.right;
                int start=vertices.Count;
                for(int ring=0;ring<3;ring++)
                {
                    float width=ring==0?1:ring==1?.65f:.25f,length=ring==0?1:ring==1?.83f:.52f;
                    Color colour=ring==0?new Color(1,.55f,.015f,.9f):ring==1?new Color(1,.94f,.08f,1):new Color(1,1,.8f,1);
                    foreach(var point in profile)
                    {
                        vertices.Add(across*(point.x*width)+Vector3.forward*(point.y*length));colours.Add(colour);
                        // The shared puff shader clips using UV; this mesh's
                        // actual edges provide its silhouette instead.
                        uv.Add(new Vector2(.5f,.5f));
                    }
                }
                int count=profile.Length,core=vertices.Count;
                vertices.Add(Vector3.forward*.4f);colours.Add(Color.white);uv.Add(new Vector2(.5f,.5f));
                for(int i=0;i<count;i++)
                {
                    int next=(i+1)%count;
                    for(int ring=0;ring<2;ring++)
                    {
                        int a=start+ring*count+i,b=start+ring*count+next,c=a+count,d=b+count;
                        triangles.Add(a);triangles.Add(b);triangles.Add(c);triangles.Add(b);triangles.Add(d);triangles.Add(c);
                    }
                    triangles.Add(core);triangles.Add(start+2*count+i);triangles.Add(start+2*count+next);
                }
            }
            var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(mesh==null){mesh=new Mesh();AssetDatabase.CreateAsset(mesh,path);}else mesh.Clear(false);
            mesh.name="ShotgunAngularBurstMesh";mesh.SetVertices(vertices);mesh.SetColors(colours);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);
            mesh.RecalculateNormals();mesh.RecalculateBounds();EditorUtility.SetDirty(mesh);AssetDatabase.SaveAssetIfDirty(mesh);
        }

        private static void BuildDetails()
        {
            var bumper=Part(body,"Front steel bumper",new Vector3(0,1.19f,2.37f),new Vector3(2.32f,.20f,.24f),trim);
            Part(body,"Rear steel bumper",new Vector3(0,1.10f,-2.40f),new Vector3(2.26f,.19f,.24f),trim);
            Part(body,"Grille recess",new Vector3(0,1.49f,2.342f),new Vector3(1.30f,.30f,.045f),trim);
            for(int i=0;i<7;i++) Part(body,"Seven slot grille divider",new Vector3((i-3)*.17f,1.49f,2.372f),new Vector3(.065f,.31f,.06f),steel);
            foreach(int side in new[]{-1,1})
            {
                var housing=Paint("Headlamp surround",new Vector3(side*.85f,1.49f,2.33f),new Vector3(.36f,.34f,.14f));
                var lens=Part(body,"Headlamp lens",new Vector3(side*.85f,1.51f,2.41f),new Vector3(.25f,.22f,.045f),lamp); lens.SetParent(housing,true);
                var indicator=Part(body,"Front indicator",new Vector3(side*.86f,1.32f,2.41f),new Vector3(.24f,.07f,.045f),amber); indicator.SetParent(housing,true);
                var tail=Paint("Tail lamp housing",new Vector3(side*.89f,1.50f,-2.34f),new Vector3(.25f,.43f,.12f));
                var tailLens=Part(body,"Rear red lens",new Vector3(side*.89f,1.54f,-2.41f),new Vector3(.18f,.22f,.045f),red);tailLens.SetParent(tail,true);
                var tailAmber=Part(body,"Rear indicator",new Vector3(side*.89f,1.36f,-2.41f),new Vector3(.18f,.10f,.045f),amber);tailAmber.SetParent(tail,true);
                var bar=Part(body,"Bull bar upright",new Vector3(side*.61f,1.51f,2.52f),new Vector3(.10f,.60f,.10f),trim);bar.SetParent(bumper,true);
            }
            var cross=Part(body,"Bull bar cross tube",new Vector3(0,1.80f,2.52f),new Vector3(1.32f,.10f,.10f),trim);cross.SetParent(bumper,true);
            var winch=Part(body,"Winch housing",new Vector3(0,1.31f,2.51f),new Vector3(.48f,.19f,.22f),steel);winch.SetParent(bumper,true);
            Part(body,"Rear registration plate",new Vector3(0,1.31f,-2.332f),new Vector3(.43f,.17f,.035f),trim);
            Part(body,"Tailgate handle",new Vector3(0,1.72f,-2.34f),new Vector3(.28f,.065f,.055f),trim);
            // Low fitted roof rails keep the reference's long, flat wagon roof readable.
            foreach(int side in new[]{-1,1})
                Part(body,"Roof rail",new Vector3(side*.77f,2.59f,-.87f),new Vector3(.06f,.10f,2.10f),trim);
            foreach(float z in new[]{-1.71f,.0f}) Part(body,"Roof cross rail",new Vector3(0,2.60f,z),new Vector3(1.59f,.06f,.07f),trim);
        }

        private static void BuildRunningGear(Transform structure,VoxelJungleRaiderSuspension rig)
        {
            var sprung=Group(body,"Protected Sprung Chassis");sprung.gameObject.AddComponent<VoxelIndestructiblePart>();
            // Narrow end sections leave real wheel wells; the centre wings meet the cabin sills.
            Part(sprung,"Cabin floor pan",new Vector3(0,1.08f,-.63f),new Vector3(1.40f,.10f,3.18f),trim);
            foreach(int side in new[]{-1,1})
                Part(sprung,"Floor side wing",new Vector3(side*.845f,1.08f,-.05f),new Vector3(.29f,.10f,1.15f),trim);
            foreach(int side in new[]{-1,1})
                Part(sprung,"Frame rail",new Vector3(side*.65f,.94f,0),new Vector3(.15f,.20f,4.12f),trim);
            Part(sprung,"Engine sump",new Vector3(0,1.00f,1.26f),new Vector3(.63f,.25f,.70f),steel);
            Part(sprung,"Transfer case",new Vector3(0,.93f,.19f),new Vector3(.36f,.26f,.43f),steel);
            Part(sprung,"Fuel tank",new Vector3(0,1.00f,-1.83f),new Vector3(.89f,.20f,.45f),trim);
            var exhaust=Part(sprung,"Exhaust outlet",new Vector3(.76f,.95f,-2.22f),new Vector3(.11f,.11f,.51f),steel);
            var outlet=Group(exhaust,"Exhaust smoke outlet");outlet.localPosition=new Vector3(0,0,-.5f);outlet.localRotation=Quaternion.Euler(0,180,0);
            outlet.gameObject.AddComponent<VoxelEngineExhaustOutlet>();
            var springs=new List<Transform>();var mounts=new List<Vector3>();var feet=new List<Vector3>();var steering=new List<Transform>();
            var upperMounts=new List<Transform>();var lowerMounts=new List<Transform>();
            Mesh tyre=SaveMesh("Faceted Tyre",Drum(.62f,.205f)); Mesh rim=SaveMesh("Steel Rim",Drum(.34f,.03f));
            Mesh spring=SaveMesh("Coil Spring",Coil());
            var caseMount=Part(sprung,"Transfer case universal joint",new Vector3(0,.87f,.19f),new Vector3(.16f,.16f,.20f),steel);
            foreach(float z in new[]{-1.48f,1.51f})
            {
                Part(structure,z>0?"Front Axle":"Rear Axle",new Vector3(0,.71f,z),new Vector3(WheelTrackHalf*2,.16f,.18f),steel,false);
                Part(structure,"Differential",new Vector3(0,.71f,z),new Vector3(.33f,.28f,.30f),trim,false);
                foreach(int side in new[]{-1,1})
                {
                    var pivot=Group(rig.transform,z>0?"Suspension Steering Pivot":"Rear Wheel Pivot",new Vector3(side*WheelTrackHalf,.71f,z));
                    if(z>0)steering.Add(pivot);
                    var wheel=Group(pivot,VoxelVehicleDriveline.WheelName);
                    MeshPart(wheel,"Mud tyre",Vector3.zero,Vector3.one,tyre,rubber);
                    MeshPart(wheel,"Steel rim",new Vector3(side*.215f,0,0),Vector3.one,rim,steel);
                    Part(wheel,"Hub cap",new Vector3(side*.257f,0,0),new Vector3(.07f,.19f,.19f),trim,false);
                    for(int i=0;i<12;i++)
                    {
                        float a=i*30*Mathf.Deg2Rad;
                        foreach(int half in new[]{-1,1})
                        {
                            var tread=Part(wheel,"Chevron tread",new Vector3(half*.11f,Mathf.Sin(a)*.619f,Mathf.Cos(a)*.619f),new Vector3(.21f,.095f,.17f),rubber,false);
                            tread.localRotation=Quaternion.Euler(-i*30,half*20,0);
                        }
                    }
                    for(int bolt=0;bolt<5;bolt++)
                    {
                        float a=bolt*Mathf.PI*2/5;
                        Part(wheel,"Wheel bolt",new Vector3(side*.26f,Mathf.Sin(a)*.23f,Mathf.Cos(a)*.23f),new Vector3(.035f,.055f,.055f),trim,false);
                    }
                    Part(sprung,"Spring tower",new Vector3(side*.77f,1.08f,z),new Vector3(.25f,.32f,.27f),trim);
                    var springTop=Part(sprung,"Upper spring seat",new Vector3(side*.77f,1.16f,z),new Vector3(.27f,.12f,.27f),steel);
                    var springBottom=Part(structure,"Lower spring seat",new Vector3(side*.94f,.82f,z),new Vector3(.27f,.10f,.27f),steel,false);
                    AddLink("Coil spring",springTop,springBottom,spring,.25f);
                    var damperTop=Part(sprung,"Upper damper bracket",new Vector3(side*.65f,1.07f,z-.24f),new Vector3(.17f,.30f,.19f),steel);
                    var damperBottom=Part(structure,"Axle damper clevis",new Vector3(side*.99f,.75f,z+.12f),new Vector3(.17f,.16f,.30f),steel,false);
                    AddLink("Suspension damper",damperTop,damperBottom,cube,.065f);
                    var armTop=Part(sprung,"Frame control arm bracket",new Vector3(side*.65f,.92f,z-Mathf.Sign(z)*.58f),new Vector3(.18f,.18f,.20f),steel);
                    var armBottom=Part(structure,"Axle control arm bracket",new Vector3(side*.99f,.71f,z),new Vector3(.18f,.20f,.20f),steel,false);
                    AddLink("Lower control arm",armTop,armBottom,cube,.085f);
                    Part(structure,"Axle steering knuckle",new Vector3(side*(WheelTrackHalf-.12f),.71f,z),new Vector3(.23f,.25f,.23f),steel,false);
                }
                var diffMount=Part(structure,"Differential universal joint",new Vector3(0,.71f,z),new Vector3(.16f,.16f,.20f),steel,false);
                AddLink(z>0?"Front driveshaft":"Rear driveshaft",caseMount,diffMount,cube,.10f);
            }
            rig.links=springs.ToArray();rig.bodyAnchors=mounts.ToArray();rig.axleAnchors=feet.ToArray();rig.steering=steering.ToArray();
            rig.upperMounts=upperMounts.ToArray();rig.lowerMounts=lowerMounts.ToArray();
            rig.Advance(.001f,0,0,0);

            void AddLink(string name,Transform upper,Transform lower,Mesh mesh,float width)
            {
                var link=MeshPart(structure,name,Vector3.zero,new Vector3(width,1,width),mesh,steel);
                springs.Add(link);mounts.Add(body.InverseTransformPoint(upper.position));feet.Add(rig.transform.InverseTransformPoint(lower.position));
                upperMounts.Add(upper);lowerMounts.Add(lower);
            }
        }

        private static Transform Group(Transform parent,string name,Vector3 position=default)
        {
            var t=new GameObject(name).transform;t.SetParent(parent,false);t.localPosition=position;return t;
        }
        private static Transform Part(Transform parent,string name,Vector3 p,Vector3 size,Material mat,bool bodySpace=true)
            => MeshPart(parent,name,bodySpace?p-body.localPosition:p,size,cube,mat);
        private static Transform Paint(string name,Vector3 p,Vector3 size)
        {
            VoxelJungleRaiderPanelFit.FitVoxel(name,ref p,ref size);
            var generated=Object.Instantiate(cube);var uv=new Vector2[generated.vertexCount];
            Vector2 sample=VoxelJungleRaiderDigitalCamouflage.VoxelUV(name,p,camo);
            for(int i=0;i<uv.Length;i++)uv[i]=sample;
            generated.uv=uv;Mesh mesh=SaveMesh("Paint panel "+paintedIndex++,generated);
            return MeshPart(body,name,p-body.localPosition,size,mesh,camo);
        }
        private static void Plane(string name,Vector3 p,Vector3 size)
        {
            int axis=size.y<.2f?1:2;int a=0,b=axis==1?2:1;
            int na=Mathf.CeilToInt(size[a]/.28f),nb=Mathf.CeilToInt(size[b]/.28f);
            for(int x=0;x<na;x++)for(int y=0;y<nb;y++)
            {
                var s=size;s[a]/=na;s[b]/=nb;var at=p;
                at[a]+=(x+.5f)*s[a]-size[a]*.5f;at[b]+=(y+.5f)*s[b]-size[b]*.5f;
                Paint(name,at,s);
            }
        }
        private static Transform MeshPart(Transform parent,string name,Vector3 p,Vector3 size,Mesh mesh,Material mat)
        {
            var t=Group(parent,name,p);t.localScale=size;t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=mat;return t;
        }
        private static Material Mat(string name,Color colour,float metallic,float smoothness)
        {
            string path=Art+"/"+name+".mat";var mat=AssetDatabase.LoadAssetAtPath<Material>(path);if(mat!=null)return mat;
            mat=new Material(Shader.Find("Universal Render Pipeline/Lit")){name="Jungle Raider "+name,color=colour,enableInstancing=true};
            mat.SetFloat("_Metallic",metallic);mat.SetFloat("_Smoothness",smoothness);AssetDatabase.CreateAsset(mat,path);return mat;
        }
        [MenuItem("Tools/Voxel Racer/Jungle Raider/Update Camouflage Pattern")]
        public static void UpdateCamouflage()
        {
            var texture=CamoTexture(true);AssetDatabase.SaveAssetIfDirty(texture);
            VoxelJungleRaiderDigitalCamouflage.Apply();
        }

        private static Texture2D CamoTexture(bool regenerate=false)
        {
            string path=Art+"/JungleBlotches.asset";var texture=AssetDatabase.LoadAssetAtPath<Texture2D>(path);if(texture!=null && !regenerate)return texture;
            bool created=texture==null;
            if(created) texture=new Texture2D(512,512,TextureFormat.RGB24,true){name="Jungle camouflage blotches",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Trilinear,anisoLevel=2};
            var colours=new[]{new Color(.075f,.10f,.055f),new Color(.23f,.32f,.105f),new Color(.46f,.53f,.18f),new Color(.72f,.66f,.36f)};
            var pixels=new Color[512*512];
            for(int y=0;y<512;y++)for(int x=0;x<512;x++)
            {
                float u=x/512f*7,v=y/512f*7;
                float warp=PeriodicNoise(u,v,1.9f,17,31)*.7f;
                float value=PeriodicNoise(u+warp,v-warp,1,4,9)*.8f+PeriodicNoise(u,v,2.5f,37,81)*.2f;
                pixels[y*512+x]=colours[value<.36f?0:value<.48f?1:value<.58f?2:3];
            }
            texture.SetPixels(pixels);texture.Apply(true,false);
            if(created)AssetDatabase.CreateAsset(texture,path);else EditorUtility.SetDirty(texture);
            return texture;
        }
        private static float PeriodicNoise(float u,float v,float frequency,float ox,float oy)
        {
            u=Mathf.Repeat(u,7);v=Mathf.Repeat(v,7);float tx=u/7,ty=v/7;
            return Mathf.Lerp(Mathf.Lerp(Mathf.PerlinNoise(u*frequency+ox,v*frequency+oy),Mathf.PerlinNoise((u-7)*frequency+ox,v*frequency+oy),tx),
                Mathf.Lerp(Mathf.PerlinNoise(u*frequency+ox,(v-7)*frequency+oy),Mathf.PerlinNoise((u-7)*frequency+ox,(v-7)*frequency+oy),tx),ty);
        }
        private static Mesh SaveMesh(string name,Mesh generated)
        {
            if(!meshes.TryGetValue(name,out var mesh)){mesh=generated;mesh.name=name;AssetDatabase.AddObjectToAsset(mesh,library);meshes[name]=mesh;}
            else {mesh.Clear();mesh.vertices=generated.vertices;mesh.triangles=generated.triangles;mesh.normals=generated.normals;mesh.uv=generated.uv;mesh.RecalculateBounds();Object.DestroyImmediate(generated);EditorUtility.SetDirty(mesh);}
            return mesh;
        }
        private static Mesh Drum(float radius,float halfWidth)
        {
            var vertices=new List<Vector3>();var triangles=new List<int>();const int segments=12;
            for(int side=-1;side<=1;side+=2)
            {
                int start=vertices.Count;vertices.Add(new Vector3(side*halfWidth,0,0));
                for(int i=0;i<segments;i++){float a=i*Mathf.PI*2/segments;vertices.Add(new Vector3(side*halfWidth,Mathf.Sin(a)*radius,Mathf.Cos(a)*radius));}
                for(int i=0;i<segments;i++)triangles.AddRange(side>0?new[]{start,start+1+(i+1)%segments,start+1+i}:new[]{start,start+1+i,start+1+(i+1)%segments});
            }
            for(int i=0;i<segments;i++)
            {
                int next=(i+1)%segments,start=vertices.Count;
                vertices.Add(vertices[1+i]);vertices.Add(vertices[1+next]);vertices.Add(vertices[segments+2+next]);vertices.Add(vertices[segments+2+i]);
                triangles.AddRange(new[]{start,start+2,start+1,start,start+3,start+2});
            }
            var mesh=new Mesh();mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        private static Mesh Coil()
        {
            var vertices=new List<Vector3>();var triangles=new List<int>();const int steps=64,sides=5;
            for(int i=0;i<=steps;i++)for(int j=0;j<sides;j++)
            {
                float a=i/(float)steps*Mathf.PI*12,b=j*Mathf.PI*2/sides;
                vertices.Add(new Vector3(Mathf.Cos(a)*(.38f+Mathf.Cos(b)*.09f),i/(float)steps-.5f+Mathf.Sin(b)*.035f,Mathf.Sin(a)*(.38f+Mathf.Cos(b)*.09f)));
            }
            for(int i=0;i<steps;i++)for(int j=0;j<sides;j++){int a=i*sides+j,b=i*sides+(j+1)%sides,c=a+sides,d=b+sides;triangles.AddRange(new[]{a,b,c,b,d,c});}
            var mesh=new Mesh();mesh.SetVertices(vertices);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
    }
}
