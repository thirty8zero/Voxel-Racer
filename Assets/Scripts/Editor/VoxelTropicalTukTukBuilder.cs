using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    /// <summary>Owned, repeatable three-wheel enclosed tuk tuk authoring. +Z is forward.</summary>
    public static class VoxelTropicalTukTukBuilder
    {
        public const string PrefabPath = "Assets/Prefabs/Cars/TropicalTukTukEnemy.prefab";
        public const string TuningPath = "Assets/Resources/EnemyVehicles/TropicalTukTukTuning.asset";
        private const string Art = "Assets/Resources/EnemyVehicles/TropicalTukTukArt";
        private const string RaiderArt = "Assets/Resources/EnemyVehicles/JungleRaiderArt/";
        private static Mesh cube, library;
        private static Dictionary<string, Mesh> meshes;
        private static int paintIndex;
        private static Transform body, structure, frontSteering;
        private static Material paint, trim, rubber, steel, wheelGrey, glass, lamp, red, amber;

        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Build or Update Enemy")]
        public static void Build()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Build in Edit Mode.");
            Directory.CreateDirectory(Art); AssetDatabase.Refresh();
            cube = Resources.GetBuiltinResource<Mesh>("Cube.fbx");
            library = AssetDatabase.LoadAssetAtPath<Mesh>(Art + "/Geometry.asset");
            if (library == null) { library = new Mesh { name = "Tropical Tuk Tuk Geometry" }; AssetDatabase.CreateAsset(library, Art + "/Geometry.asset"); }
            meshes = AssetDatabase.LoadAllAssetsAtPath(Art + "/Geometry.asset").OfType<Mesh>().ToDictionary(m => m.name);
            Material Mat(string name) => AssetDatabase.LoadAssetAtPath<Material>(RaiderArt + name + ".mat") ?? throw new InvalidOperationException("Missing shared Raider material: " + name);
            paint=Mat("Jungle Camouflage"); trim=Mat("Charcoal Trim"); rubber=Mat("Mud Tyres"); steel=Mat("Exposed Steel");
            wheelGrey=AssetDatabase.LoadAssetAtPath<Material>(Art+"/Recessed Wheel Grey.mat");
            if(wheelGrey==null)
            {
                wheelGrey=new Material(steel){name="Tuk Tuk Recessed Wheel Grey",color=new Color(.20f,.22f,.21f),enableInstancing=true};
                AssetDatabase.CreateAsset(wheelGrey,Art+"/Recessed Wheel Grey.mat");
            }
            glass=Mat("Smoked Jungle Glass"); lamp=Mat("Headlights"); red=Mat("Rear Lenses"); amber=Mat("Amber Indicators");
            paintIndex=0;
            var root=new GameObject("Tropical Tuk Tuk Enemy");
            try
            {
                body=Group(root.transform,"Destructible Enclosed Cabin");
                structure=Group(root.transform,VoxelVehicleDriveline.StructureName);
                structure.gameObject.AddComponent<VoxelIndestructiblePart>();
                Shell(); RunningGear(root.transform); Details();
                VoxelTukTukRoofMissileBuilder.Install(root);
                PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);
                foreach(var unused in meshes.Values.Where(m=>m.name.StartsWith("Paint panel ") && int.TryParse(m.name.Substring(12),out int n) && n>=paintIndex).ToArray()) Object.DestroyImmediate(unused,true);
            }
            finally { Object.DestroyImmediate(root); body=null; structure=null; frontSteering=null; }
            var tuning=AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(TuningPath);
            if(tuning==null)
            {
                tuning=Object.Instantiate(Resources.Load<VoxelEnemyVehicleTuning>("EnemyVehicles/BlackInterceptorTuning"));
                tuning.name="TropicalTukTukTuning"; tuning.displayName="Tropical Tuk Tuk";
                // Ordinary driving remains independent of the roof missile attack.
                tuning.psychoBug=null; tuning.mineLayer=null;
                tuning.vehicleHealth=65; tuning.voxelHealth=1; tuning.destructionScore=25;
                tuning.minimumDrivingSpeed=12;
                tuning.minimumSpawnSpeedMultiplier=.40f; tuning.maximumSpawnSpeedMultiplier=.60f;
                tuning.approachSpeedDistance=80; tuning.minimumApproachSpeedMultiplier=.50f; tuning.maximumApproachSpeedMultiplier=.65f;
                tuning.engageSpeedDistance=20; tuning.minimumEngageSpeedMultiplier=.55f; tuning.maximumEngageSpeedMultiplier=.70f;
                tuning.laneChangeChance=.50f; tuning.laneChangeSpeed=3.5f;
                tuning.laneChangeSpeedBoostChance=.5f; tuning.laneChangeSpeedBoostMultiplier=.20f;
                tuning.collisionHalfWidth=1.15f; tuning.collisionHalfLength=2.00f;
                tuning.playerDamageVoxelsMin=5; tuning.playerDamageVoxelsMax=8; tuning.playerRamDamage=30;
                tuning.healthBarHeightOffset=2.9f; tuning.healthBarWidth=2;
                tuning.explosionVoxelCount=64;
                AssetDatabase.CreateAsset(tuning,TuningPath);
            }
            tuning.modelPrefab=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath); EditorUtility.SetDirty(tuning);
            VoxelTukTukParachuteBuilder.Ensure(tuning);
            VoxelTukTukRoofMissileBuilder.EnsureSettings(tuning);
            // Only tropical ordinary-enemy pools. Keep every existing entry and relative weight.
            foreach(var track in Resources.LoadAll<VoxelTrackDefinition>("Tracks").Where(t=>t.name=="TropicalParadise1"))
            {
                var traffic=track.obstacleCarTuning; if(traffic==null)continue;
                if((traffic.enemyVehicleSpawns??Array.Empty<VoxelEnemyVehicleSpawnEntry>()).Any(e=>e!=null&&e.vehicle==tuning))continue;
                traffic.enemyVehicleSpawns=(traffic.enemyVehicleSpawns??Array.Empty<VoxelEnemyVehicleSpawnEntry>()).Concat(new[]{new VoxelEnemyVehicleSpawnEntry{vehicle=tuning,spawnWeight=1}}).ToArray();
                EditorUtility.SetDirty(traffic);
            }
            AssetDatabase.SaveAssets(); BuildPreviewCard(); VoxelTropicalTukTukValidation.Run();
            Debug.Log($"Tropical Tuk Tuk built: {paintIndex} digital-camouflage body voxels; independent driving and roof missile tuning; three wheels.");
        }

        [MenuItem("Tools/Voxel Racer/Tropical Tuk Tuk/Rebuild Enemy Preview Card")]
        public static void BuildPreviewCard()
        {
            var tuning=AssetDatabase.LoadAssetAtPath<VoxelEnemyVehicleTuning>(TuningPath);
            VoxelMissionBriefingBuilder.BuildEnemyPreview(tuning);
            const string path="Assets/Images/MissionBriefing/Portraits/TropicalTukTuk.png";
            if(!File.Exists(path))return;
            var settings=VoxelMissionBriefingSettings.Load(); var record=settings.PreviewRecordFor(tuning);
            if(record.portrait!=null)return;
            AssetDatabase.ImportAsset(path,ImportAssetOptions.ForceSynchronousImport);
            var importer=(TextureImporter)AssetImporter.GetAtPath(path);
            importer.textureType=TextureImporterType.Default; importer.mipmapEnabled=false; importer.npotScale=TextureImporterNPOTScale.None;
            importer.wrapMode=TextureWrapMode.Clamp; importer.maxTextureSize=1024; importer.textureCompression=TextureImporterCompression.CompressedHQ; importer.SaveAndReimport();
            record.portrait=AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            EditorUtility.SetDirty(settings); AssetDatabase.SaveAssetIfDirty(settings);
        }

        private static void Shell()
        {
            // Shared edges: side skins x=.80..90; rear z=-1.80..-1.70;
            // belt y=1.56, glass/roof joint y=2.40. Every adjoining grid uses these edges.
            foreach(int side in new[]{-1,1})
            {
                const int rows=8; const float dy=.96f/rows;
                var edges=Enumerable.Range(0,17).Select(c=>-1.80f+c*2.98f/16).Concat(new[]{-1.65f,-1.56f,-1.45f,-.79f,-.68f,-.59f}).OrderBy(z=>z).ToArray();
                for(int c=0;c<edges.Length-1;c++)for(int r=0;r<rows;r++)
                {
                    float a=edges[c],b=edges[c+1],dz=b-a,low=.60f+r*dy,high=low+dy;
                    float nearest=Mathf.Max(0,Mathf.Abs((a+b)*.5f+1.12f)-dz*.5f);
                    if(nearest<.5299f)low=Mathf.Max(low,nearest<.3299f?1.04f:nearest<.4399f?.94f:.82f);
                    if(high>low+.001f)Paint("Side body voxel",new Vector3(side*.85f,(low+high)/2,(a+b)/2),new Vector3(.10f,high-low,dz));
                }
                for(int row=0;row<7;row++)
                {
                    float y=1.62f+row*.12f,front=1.18f-(row+.5f)*.095f;
                    Paint("Rear corner pillar",new Vector3(side*.85f,y,-1.75f),new Vector3(.10f,.12f,.10f));
                    Paint("C pillar",new Vector3(side*.85f,y,-.99f),new Vector3(.10f,.12f,.10f));
                    Paint("B pillar",new Vector3(side*.85f,y,-.17f),new Vector3(.10f,.12f,.10f));
                    Paint("Raked A pillar",new Vector3(side*.85f,y,front),new Vector3(.10f,.12f,.12f));
                    SidePane(side,y,-1.70f,-1.04f); SidePane(side,y,-.94f,-.22f); SidePane(side,y,-.12f,front-.06f);
                    if(side==1)Grid("Windscreen glass",new Vector3(0,y,front),new Vector3(1.60f,.12f,.12f),0,1,glass);
                }
                foreach(float z in new[]{-.17f,-.99f})
                {
                    var owner=Paint("Door handle base",new Vector3(side*.914f,1.43f,z+.15f),new Vector3(.028f,.10f,.20f));
                    var h=Part(body,"Door handle",new Vector3(side*.946f,1.44f,z+.15f),new Vector3(.036f,.045f,.15f),trim); h.SetParent(owner,true);
                    // Split at the existing door voxels so each strip disappears with
                    // its backing panel. Rear seams stop above the wheel opening.
                    foreach(var panel in body.GetComponentsInChildren<MeshRenderer>().Where(r=>r.name=="Side body voxel").ToArray())
                    {
                        var bounds=panel.bounds;
                        if(Mathf.Sign(panel.transform.position.x)!=side || z<bounds.min.z || z>bounds.max.z)continue;
                        float low=Mathf.Max(bounds.min.y,z<-.5f?1.08f:.64f),high=Mathf.Min(bounds.max.y,1.54f);
                        if(high<=low+.001f)continue;
                        var seam=Part(body,"Door seam",new Vector3(side*.905f,(low+high)/2,z),new Vector3(.010f,high-low,.036f),trim);
                        seam.SetParent(panel.transform,true);
                    }
                }
                Part(body,"Lower sill",new Vector3(side*.85f,.57f,.13f),new Vector3(.10f,.06f,1.48f),trim);
            }
            Grid("Rear body",new Vector3(0,1.08f,-1.75f),new Vector3(1.60f,.96f,.10f),0,1);
            for(int r=0;r<7;r++)
            {
                float y=1.62f+r*.12f;
                Paint("Rear window frame",new Vector3(-.735f,y,-1.75f),new Vector3(.13f,.12f,.10f),2);
                Paint("Rear window frame",new Vector3(.735f,y,-1.75f),new Vector3(.13f,.12f,.10f),2);
                Grid("Rear glass",new Vector3(0,y,-1.75f),new Vector3(1.34f,.12f,.10f),0,1,glass);
            }
            Grid("Roof",new Vector3(0,2.46f,-.59f),new Vector3(1.80f,.12f,2.42f),0,2);
            // The front face is three joined steps, rounded across its width. A high centre
            // leaves a real open wheel tunnel instead of a hidden four-wheel undercarriage.
            Grid("Front panel",new Vector3(0,1.26f,1.35f),new Vector3(1.04f,.54f,.10f),0,1);
            foreach(int side in new[]{-1,1})
            {
                Grid("Nose cheek",new Vector3(side*.66f,1.065f,1.23f),new Vector3(.28f,.93f,.10f),0,1);
                Grid("Nose return",new Vector3(side*.54f,1.26f,1.34f),new Vector3(.04f,.54f,.12f),1,2);
                Grid("Nose shoulder return",new Vector3(side*.82f,1.065f,1.23f),new Vector3(.04f,.93f,.10f),1,2);
                // Caps connect the lower nose to the exact first windscreen-row edge.
                Grid("Nose top",new Vector3(side*.66f,1.545f,1.17625f),new Vector3(.28f,.03f,.2075f),0,2);
                Grid("Nose top outer",new Vector3(side*.82f,1.545f,1.23f),new Vector3(.04f,.03f,.10f),0,2);
            }
            Grid("Nose top",new Vector3(0,1.545f,1.23625f),new Vector3(1.04f,.03f,.3275f),0,2);
        }

        private static void SidePane(int side,float y,float rear,float front)
            => Grid("Side glass",new Vector3(side*.85f,y,(rear+front)/2),new Vector3(.10f,.12f,front-rear),1,2,glass);

        private static void RunningGear(Transform root)
        {
            foreach(int side in new[]{-1,1})Part(structure,"Chassis rail",new Vector3(side*.51f,.49f,-.43f),new Vector3(.12f,.13f,2.58f),trim);
            Part(structure,"Cabin floor",new Vector3(0,.55f,-.40f),new Vector3(1.58f,.10f,2.60f),trim);
            Part(structure,"Rear Axle",new Vector3(0,.45f,-1.12f),new Vector3(1.70f,.12f,.14f),steel);
            Part(structure,"Rear differential",new Vector3(0,.45f,-1.12f),new Vector3(.28f,.24f,.30f),trim);
            Part(structure,"Rear motor casing",new Vector3(0,.69f,-1.32f),new Vector3(.64f,.20f,.52f),steel);
            Part(structure,"Driveline",new Vector3(0,.47f,-.76f),new Vector3(.10f,.10f,.70f),steel);
            Part(structure,"Front steering head",new Vector3(0,.80f,.94f),new Vector3(.26f,.45f,.24f),steel);
            // Reuse the controller's steering-pivot convention. Fork, wheel and guard turn
            // together during rear-ram recovery; the wheel child alone owns axle spin.
            frontSteering=Group(root,"Rear Recovery Front Steering",new Vector3(0,.91f,.97f));
            var crown=Part(structure,"Front fork crown",new Vector3(0,.91f,.97f),new Vector3(.46f,.10f,.16f),steel);
            crown.SetParent(frontSteering,true);crown.gameObject.AddComponent<VoxelIndestructiblePart>();
            // Fork struts genuinely touch steering head and wheel axle.
            foreach(int side in new[]{-1,1})
            {
                var fork=Part(structure,"Front fork",new Vector3(side*.19f,.68f,1.22f),new Vector3(.065f,.075f,.65f),steel);
                fork.localRotation=Quaternion.Euler(40,0,0);fork.SetParent(frontSteering,true);fork.gameObject.AddComponent<VoxelIndestructiblePart>();
            }
            var frontAxle=Part(structure,"Front Axle",new Vector3(0,.45f,1.46f),new Vector3(.44f,.10f,.10f),steel);
            frontAxle.SetParent(frontSteering,true);frontAxle.gameObject.AddComponent<VoxelIndestructiblePart>();
            var tyre=Save("Faceted tyre",SteppedTyre()); var rim=Save("Alloy rim",Drum(.255f,.018f));
            foreach(var p in new[]{new Vector3(0,.45f,1.46f),new Vector3(-.85f,.45f,-1.12f),new Vector3(.85f,.45f,-1.12f)})
            {
                var wheel=Group(p.z>0?frontSteering:root,VoxelVehicleDriveline.WheelName,p.z>0?p-frontSteering.localPosition:p);
                MeshPart(wheel,"Road tyre",Vector3.zero,Vector3.one,tyre,rubber);
                foreach(int side in new[]{-1,1})
                {
                    MeshPart(wheel,"Alloy rim",new Vector3(side*.075f,0,0),Vector3.one,rim,wheelGrey);
                    Part(wheel,"Wheel hub",new Vector3(side*.095f,0,0),new Vector3(.025f,.13f,.13f),trim);
                    for(int i=0;i<6;i++)
                    {
                        float a=i*Mathf.PI/3;
                        var spoke=Part(wheel,"Alloy spoke",new Vector3(side*.095f,Mathf.Cos(a)*.16f,Mathf.Sin(a)*.16f),new Vector3(.025f,.13f,.045f),wheelGrey);
                        spoke.localRotation=Quaternion.Euler(i*60,0,0);
                    }
                }
            }
            // Rear leaf springs, connected to the rail over each axle end.
            foreach(int side in new[]{-1,1})Part(structure,"Rear leaf spring",new Vector3(side*.58f,.55f,-1.12f),new Vector3(.07f,.04f,.78f),steel);
            var outlet=Part(structure,"Exhaust outlet pipe",new Vector3(.53f,.43f,-1.64f),new Vector3(.08f,.08f,.43f),steel);
            var marker=Group(outlet,"Exhaust smoke outlet",new Vector3(0,0,-.5f)); marker.localRotation=Quaternion.Euler(0,180,0);
            marker.gameObject.AddComponent<VoxelEngineExhaustOutlet>();
            // Low, simple interior explains the enclosed passenger shell when panels are damaged.
            Part(body,"Driver seat cushion",new Vector3(0,.90f,.30f),new Vector3(.58f,.12f,.46f),trim);
            Part(body,"Driver seat back",new Vector3(0,1.20f,.04f),new Vector3(.58f,.54f,.10f),trim);
            Part(body,"Rear passenger bench",new Vector3(0,.89f,-1.10f),new Vector3(1.30f,.12f,.50f),trim);
            Part(body,"Rear bench back",new Vector3(0,1.18f,-1.42f),new Vector3(1.30f,.55f,.10f),trim);
            Part(body,"Dashboard",new Vector3(0,1.46f,.91f),new Vector3(1.36f,.12f,.23f),trim);
            Part(body,"Handlebar stem",new Vector3(0,1.17f,.70f),new Vector3(.07f,.53f,.07f),steel);
            Part(body,"Handlebar",new Vector3(0,1.43f,.70f),new Vector3(.51f,.055f,.06f),trim);
        }

        private static void Details()
        {
            foreach(int side in new[]{-1,1})
            {
                var housing=Part(body,"Headlamp housing",new Vector3(side*.68f,1.36f,1.303f),new Vector3(.22f,.24f,.046f),trim);
                var lens=Part(body,"Headlamp lens",new Vector3(side*.68f,1.38f,1.337f),new Vector3(.18f,.15f,.022f),lamp); lens.SetParent(housing,true);
                var indicator=Part(body,"Front amber lens",new Vector3(side*.68f,1.28f,1.337f),new Vector3(.18f,.035f,.022f),amber); indicator.SetParent(housing,true);
                var tail=Part(body,"Tail lamp housing",new Vector3(side*.64f,1.24f,-1.831f),new Vector3(.16f,.39f,.062f),trim);
                var tl=Part(body,"Rear red lens",new Vector3(side*.64f,1.30f,-1.872f),new Vector3(.12f,.20f,.02f),red); tl.SetParent(tail,true);
                var ta=Part(body,"Rear amber lens",new Vector3(side*.64f,1.15f,-1.872f),new Vector3(.12f,.07f,.02f),amber); ta.SetParent(tail,true);
                var mount=Part(body,"Mirror stalk",new Vector3(side*.94f,1.75f,.79f),new Vector3(.12f,.035f,.04f),trim);
                var mirror=Part(body,"Wing mirror",new Vector3(side*1.04f,1.79f,.79f),new Vector3(.12f,.15f,.19f),trim); mirror.SetParent(mount,true);
                Part(body,"Roof drip rail",new Vector3(side*.92f,2.43f,-.59f),new Vector3(.04f,.055f,2.42f),trim);
                Part(body,"Bull bar side",new Vector3(side*.49f,.94f,1.53f),new Vector3(.065f,.45f,.065f),trim);
                Part(body,"Bull bar mount",new Vector3(side*.49f,.73f,1.29f),new Vector3(.065f,.065f,.48f),trim);
            }
            Part(body,"Bull bar crossmember",new Vector3(0,1.19f,1.53f),new Vector3(1.045f,.065f,.065f),trim);
            var guardGroup=Group(body,"Front mudguard assembly");guardGroup.SetParent(frontSteering,true);
            var mudguard=Paint("Front mudguard",new Vector3(0,.94f,1.46f),new Vector3(.34f,.04f,.18f));mudguard.SetParent(guardGroup,true);
            foreach(float angle in new[]{-66f,-44f,-22f,22f,44f,66f})
            {
                float a=angle*Mathf.Deg2Rad;
                var segment=Paint("Front mudguard segment",new Vector3(0,.45f+.49f*Mathf.Cos(a),1.46f+.49f*Mathf.Sin(a)),new Vector3(.34f,.04f,.18f));
                segment.localRotation=Quaternion.Euler(angle,0,0);segment.SetParent(guardGroup,true);
            }
            Part(body,"Nose grille",new Vector3(0,1.35f,1.414f),new Vector3(.46f,.16f,.028f),trim);
            Part(body,"Grille emblem",new Vector3(0,1.36f,1.437f),new Vector3(.10f,.075f,.018f),steel);
            Part(body,"Rear bumper",new Vector3(0,.63f,-1.85f),new Vector3(1.67f,.13f,.10f),trim);
            Part(body,"Rear plate",new Vector3(0,.88f,-1.818f),new Vector3(.36f,.16f,.035f),trim);
            Part(body,"Rear hatch handle",new Vector3(0,1.44f,-1.82f),new Vector3(.25f,.04f,.04f),trim);
            for(int i=0;i<4;i++)Part(body,"Rear engine vent",new Vector3(0,.99f+i*.065f,-1.805f),new Vector3(.67f,.019f,.01f),trim);
        }

        private static Transform Group(Transform parent,string name,Vector3 p=default) { var t=new GameObject(name).transform; t.SetParent(parent,false);t.localPosition=p;return t; }
        private static Transform MeshPart(Transform parent,string name,Vector3 p,Vector3 size,Mesh mesh,Material mat)
        {var t=Group(parent,name,p);t.localScale=size;t.gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;t.gameObject.AddComponent<MeshRenderer>().sharedMaterial=mat;return t;}
        private static Transform Part(Transform parent,string name,Vector3 p,Vector3 size,Material mat)=>MeshPart(parent,name,p,size,cube,mat);
        private static Transform Paint(string name,Vector3 p,Vector3 size,int axis=0)
        {
            var mesh=Object.Instantiate(cube);
            string projection=axis==2||name=="Front panel"||name=="Rear body"||name.StartsWith("Nose")?"Front panel":name=="Roof"?"Roof":"Side";
            mesh.uv=Enumerable.Repeat(VoxelJungleRaiderDigitalCamouflage.VoxelUV(projection,p,paint),mesh.vertexCount).ToArray();
            return MeshPart(body,name,p,size,Save("Paint panel "+paintIndex++,mesh),paint);
        }
        private static void Grid(string name,Vector3 p,Vector3 size,int a,int b,Material mat=null)
        {
            int na=Mathf.Max(1,Mathf.CeilToInt(size[a]/.28f)),nb=Mathf.Max(1,Mathf.CeilToInt(size[b]/.28f));
            for(int i=0;i<na;i++)for(int j=0;j<nb;j++)
            {
                var s=size;s[a]/=na;s[b]/=nb;var at=p;at[a]+=(i+.5f)*s[a]-size[a]/2;at[b]+=(j+.5f)*s[b]-size[b]/2;
                if(mat==null)Paint(name,at,s);else Part(body,name,at,s,mat);
            }
        }
        private static Mesh Save(string name,Mesh generated)
        {
            if(!meshes.TryGetValue(name,out var mesh)){mesh=generated;mesh.name=name;AssetDatabase.AddObjectToAsset(mesh,library);meshes[name]=mesh;}
            else {mesh.Clear();mesh.vertices=generated.vertices;mesh.triangles=generated.triangles;mesh.normals=generated.normals;mesh.uv=generated.uv;mesh.RecalculateBounds();Object.DestroyImmediate(generated);EditorUtility.SetDirty(mesh);}
            return mesh;
        }
        private static Mesh Drum(float radius,float half)
        {
            var v=new List<Vector3>();var t=new List<int>();const int n=16;
            for(int side=-1;side<=1;side+=2)
            {
                int start=v.Count;v.Add(new Vector3(side*half,0,0));
                for(int i=0;i<n;i++){float a=i*Mathf.PI*2/n;v.Add(new Vector3(side*half,Mathf.Sin(a)*radius,Mathf.Cos(a)*radius));}
                for(int i=0;i<n;i++)t.AddRange(side>0?new[]{start,start+1+(i+1)%n,start+1+i}:new[]{start,start+1+i,start+1+(i+1)%n});
            }
            for(int i=0;i<n;i++){int next=(i+1)%n,start=v.Count;v.Add(v[1+i]);v.Add(v[1+next]);v.Add(v[n+2+next]);v.Add(v[n+2+i]);t.AddRange(new[]{start,start+2,start+1,start,start+3,start+2});}
            var mesh=new Mesh();mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
        private static Mesh SteppedTyre()
        {
            // Seven rectangular bands, as on the authored player/civilian tyres.
            // All corners stay inside the original .43m spin radius, preserving
            // road/fork/guard clearance throughout a complete wheel revolution.
            float[] edges={-.425f,-.36f,-.22f,-.08f,.08f,.22f,.36f,.425f};
            float[] extents={.06f,.23f,.36f,.42f,.36f,.23f,.06f};
            var outline=new List<Vector2>{new Vector2(edges[0],extents[0])};
            for(int row=0;row<extents.Length;row++)
            {
                outline.Add(new Vector2(edges[row+1],extents[row]));
                if(row+1<extents.Length)outline.Add(new Vector2(edges[row+1],extents[row+1]));
            }
            outline.Add(new Vector2(edges[edges.Length-1],-extents[extents.Length-1]));
            for(int row=extents.Length-1;row>=0;row--)
            {
                outline.Add(new Vector2(edges[row],-extents[row]));
                if(row>0)outline.Add(new Vector2(edges[row],-extents[row-1]));
            }
            // A real open centre exposes the recessed alloy face. Merely moving a
            // solid disc behind a filled tyre would hide it instead of creating a dish.
            var opening=Enumerable.Range(0,16).Select(i=>new Vector2(Mathf.Sin(i*Mathf.PI/8),Mathf.Cos(i*Mathf.PI/8))*.255f).ToList();
            var angles=outline.Concat(opening).Select(p=>Mathf.Repeat(Mathf.Atan2(p.x,p.y),Mathf.PI*2)).OrderBy(a=>a).ToList();
            for(int i=angles.Count-1;i>0;i--)if(angles[i]-angles[i-1]<.00001f)angles.RemoveAt(i);
            var v=new List<Vector3>();var t=new List<int>();
            const float half=.135f;
            void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,Vector3 normal)
            {
                int start=v.Count;v.AddRange(new[]{a,b,c,d});
                bool forward=Vector3.Dot(Vector3.Cross(b-a,c-a),normal)>0;
                t.AddRange(forward?new[]{start,start+1,start+2,start,start+2,start+3}:new[]{start,start+2,start+1,start,start+3,start+2});
            }
            Vector2 RayPoint(List<Vector2> polygon,float angle)
            {
                var d=new Vector2(Mathf.Sin(angle),Mathf.Cos(angle));float nearest=float.PositiveInfinity;Vector2 hit=default;
                float Cross(Vector2 a,Vector2 b)=>a.x*b.y-a.y*b.x;
                for(int i=0;i<polygon.Count;i++)
                {
                    Vector2 a=polygon[i],e=polygon[(i+1)%polygon.Count]-a;float denominator=Cross(d,e);
                    if(Mathf.Abs(denominator)<.000001f)continue;
                    float distance=Cross(a,e)/denominator,u=Cross(a,d)/denominator;
                    if(distance<=0||distance>=nearest||u<-.00001f||u>1.00001f)continue;
                    nearest=distance;hit=a+Mathf.Clamp01(u)*e;
                }
                if(float.IsInfinity(nearest))throw new InvalidOperationException("Cannot fit tyre recess ray.");return hit;
            }
            Vector3 Point(float x,Vector2 yz)=>new Vector3(x,yz.x,yz.y);
            for(int i=0;i<angles.Count;i++)
            {
                float a=angles[i],b=angles[(i+1)%angles.Count];var oa=RayPoint(outline,a);var ob=RayPoint(outline,b);var ia=RayPoint(opening,a);var ib=RayPoint(opening,b);
                foreach(int side in new[]{-1,1})Quad(Point(side*half,oa),Point(side*half,ob),Point(side*half,ib),Point(side*half,ia),Vector3.right*side);
            }
            void Wall(List<Vector2> polygon,bool inner)
            {
                for(int i=0;i<polygon.Count;i++)
                {
                    var a=polygon[i];var b=polygon[(i+1)%polygon.Count];var centre=(a+b)*.5f;
                    Quad(Point(-half,a),Point(half,a),Point(half,b),Point(-half,b),Point(0,centre)*(inner?-1:1));
                }
            }
            Wall(outline,false);Wall(opening,true);
            var mesh=new Mesh();mesh.SetVertices(v);mesh.SetTriangles(t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();return mesh;
        }
    }
}
