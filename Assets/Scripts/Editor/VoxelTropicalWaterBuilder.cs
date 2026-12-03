using System;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace VoxelRacer.Editor
{
    public static partial class VoxelTropicalBuilder
    {
        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Update Shore and Waterfall")]
        public static void UpdateWater()
        {
            if (Application.isPlaying) throw new InvalidOperationException("Author water in Edit Mode.");
            var profile=AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder+"/TropicalLandscape.asset");
            if(profile==null)throw new InvalidOperationException("Build the tropical prototype first.");
            var landmark=BuildWaterfall(Material("BasaltAndMoss","Voxel Racer/Tropical Surface",Color.white,0),
                Material("Waterfall","Voxel Racer/Tropical Surface",new Color(.26f,.73f,.76f),2),
                Material("ShoreFoam","Voxel Racer/Tropical Foam",new Color(.94f,.99f,.97f),0),
                Material("TropicalVegetation","Voxel Racer/Tropical Vegetation",Color.white,0));
            if(profile.landmark==null)profile.landmark=landmark;
            profile.landmarkHalfSize.x=Mathf.Max(profile.landmarkHalfSize.x,30);
            profile.foamMaterial=AssetDatabase.LoadAssetAtPath<Material>(ResourceFolder+"/ShoreFoam.mat");
            EditorUtility.SetDirty(profile);AssetDatabase.SaveAssets();
            Debug.Log("Updated irregular shore, animated wash and waterfall assets. Track, mission, forest and driving tuning retained.");
        }

        private static GameObject BuildWaterfall(Material rock,Material falls,Material shore,Material vegetation)
        {
            // An incremental rebuild updates the existing mesh/prefab GUIDs without rebuilding the forest or route.
            var foamShader=Shader.Find("Voxel Racer/Tropical Foam");
            if(shore.shader!=foamShader){shore.shader=foamShader;shore.SetFloat("_Mode",0);shore.SetFloat("_Speed",.6f);}
            EditorUtility.SetDirty(shore);
            var poolMaterial=Material("WaterfallPoolWater","Voxel Racer/Tropical Surface",new Color(.035f,.46f,.45f),4);
            var frothMaterial=Material("WaterfallPoolFoam","Voxel Racer/Tropical Foam",new Color(.94f,.99f,.97f),1);
            var mistMaterial=Material("WaterfallMist","Voxel Racer/Tropical Foam",new Color(.94f,.99f,.98f,.52f),2);
            var cliff=new Draft();var falling=new Draft();var pool=new Draft();var froth=new Draft();var plants=new Draft();
            var random=new System.Random(871);
            float Rand(float a,float b)=>Mathf.Lerp(a,b,(float)random.NextDouble());
            Color Stone()=>Color.Lerp(new Color(.17f,.22f,.215f,1),new Color(.38f,.40f,.33f,1),Rand(0,1));
            // A continuous wall behind the fall. Its central chute stays vertical and within 35cm of the water.
            var face=new Vector3[17,6];
            float[] heights={-.25f,1.2f,6,12,18,24};
            for(int z=0;z<17;z++)for(int level=0;level<6;level++)
            {
                float along=(z-8)*5;
                float x=Mathf.Abs(along)<=7.5f?-13.7f:-12.5f+Rand(-2.2f,2)+(level%2)*.65f;
                float crest=Mathf.Abs(along)<8?24:24-5*Mathf.Pow(Mathf.Abs(along)/40,2)+Mathf.Sin(along*.27f)*1.5f;
                float y=level==0?-.25f:heights[level]*crest/24+(Mathf.Abs(along)<8?0:Rand(-.5f,.5f));
                face[z,level]=new Vector3(x,y,along+(level==0||Mathf.Abs(along)<8?0:Rand(-.6f,.6f)));
            }
            for(int z=0;z<16;z++)
            {
                for(int level=0;level<5;level++)
                {
                    var c=Stone();
                    cliff.Tri(face[z,level],face[z+1,level],face[z,level+1],c);
                    cliff.Tri(face[z+1,level],face[z+1,level+1],face[z,level+1],c*.91f);
                }
                // Deep, uneven upper terraces slope down inland instead of ending as a thin facade.
                Vector3 a=face[z,5],b=face[z+1,5];
                var previousA=a;var previousB=b;
                for(int depth=0;depth<4;depth++)
                {
                    float x=depth==0?5:depth==1?23:depth==2?44:70;
                    float y=depth==0?25:depth==1?29:depth==2?19:1.1f;
                    float Top(int index)=>depth==0&&Mathf.Abs(index-8)<2?23.9f:y+Mathf.Sin(index*1.8f+depth)*2-3*Mathf.Pow(Mathf.Abs(index-8)/8f,2);
                    var backA=new Vector3(x,Top(z),z*5-40);
                    var backB=new Vector3(x,Top(z+1),(z+1)*5-40);
                    cliff.Quad(previousA,previousB,backB,backA,depth==0?new Color(.23f,.31f,.19f,1):Stone());
                    if(depth<3 && z%2==0 && Mathf.Abs(z-8)>1)
                    {
                        var centre=(previousA+previousB+backA+backB)*.25f+Vector3.up*.2f;
                        for(int bush=0;bush<3;bush++)
                            plants.Ellipsoid(centre+new Vector3(Rand(-4,4),Rand(0,.8f),Rand(-2,2)),
                                new Vector3(Rand(2,3.2f),Rand(.9f,1.6f),Rand(1.7f,2.6f)),bush%2==0?DarkLeaf:Leaf,6,3);
                        if(depth==1&&z%4==0)
                        {
                            var crown=centre+new Vector3(.5f,Rand(5,8),.6f);
                            plants.Tube(centre,crown,.23f,.12f,6,Bark);
                            for(int frond=0;frond<8;frond++)Blade(plants,crown,Quaternion.Euler(0,frond*137+z*20,0)*Vector3.forward,3,.4f,frond%2==0?Leaf:YoungLeaf);
                        }
                    }
                    // End caps close each terrace down to the terrain, including rear/debrief views.
                    if(z==0)cliff.Quad(previousA,backA,new Vector3(backA.x,-.2f,backA.z),new Vector3(previousA.x,-.2f,previousA.z),Stone());
                    if(z==15)cliff.Quad(previousB,new Vector3(previousB.x,-.2f,previousB.z),new Vector3(backB.x,-.2f,backB.z),backB,Stone());
                    previousA=backA;previousB=backB;
                }
                cliff.Quad(previousA,previousB,new Vector3(previousB.x,-.2f,previousB.z),new Vector3(previousA.x,-.2f,previousA.z),Stone());
                // Fractured buttresses, ledges and scree; keep the central water channel clear.
                float along=(z-7.5f)*5;
                if(Mathf.Abs(along)>7)
                {
                    for(int tier=0;tier<2;tier++)
                    {
                        float y=Rand(3,7)+tier*Rand(6,9);
                        int level=tier==0?2:3;
                        float faceX=Mathf.Lerp(face[z,level].x,face[z+1,level].x,.5f);
                        cliff.Boulder(new Vector3(faceX+1.8f,y,along+Rand(-1,1)),new Vector3(Rand(2.2f,3.2f),Rand(3,5),Rand(2.1f,3.7f)),Stone(),z*17+tier);
                    }
                    cliff.Boulder(new Vector3(-14.6f,Rand(.7f,1.2f),along+Rand(-1,1)),new Vector3(Rand(2.3f,3.6f),Rand(1.6f,2.7f),Rand(2.4f,3.4f)),Stone(),z*31);
                    if(z%3==0)plants.Ellipsoid(new Vector3(-14,2,along),new Vector3(1.8f,1,1.5f),DarkLeaf,6,3);
                }
            }
            // Dark wet rock seam and upper lip make the river-to-fall contact readable.
            cliff.Quad(new Vector3(-13.76f,.05f,-6.4f),new Vector3(-13.76f,24,-6.4f),new Vector3(-13.76f,24,6.4f),new Vector3(-13.76f,.05f,6.4f),new Color(.115f,.18f,.17f,1));
            for(int stream=0;stream<3;stream++)
            {
                float z=(stream-1)*4.05f,width=stream==1?3.0f:1.15f;
                for(int step=0;step<12;step++)
                {
                    float top=24-step*2,bottom=Mathf.Max(.10f,top-2);
                    float w=width*(1+.035f*Mathf.Sin(step*2+stream)),nw=width*(1+.035f*Mathf.Sin((step+1)*2+stream));
                    falling.QuadUv(new Vector3(-14.05f,top,z-w),new Vector3(-14.05f,bottom,z-nw),
                        new Vector3(-14.05f,bottom,z+nw),new Vector3(-14.05f,top,z+w),Color.white);
                }
                // Feed water is level on top and meets the lip exactly.
                falling.QuadUv(new Vector3(-14.05f,24,z-width),new Vector3(-14.05f,24,z+width),
                    new Vector3(3,24.12f,z+width*.7f),new Vector3(3,24.12f,z-width*.7f),new Color(.70f,.87f,.84f,1));
            }
            pool.Disc(new Vector3(-18,.035f,0),new Vector2(9.5f,15),Color.white,56);
            froth.Disc(new Vector3(-18,.067f,0),new Vector2(9.5f,15),Color.white,56);
            // An irregular multi-size rim, embedded pebbles, wet boulders and bank vegetation.
            for(int i=0;i<46;i++)
            {
                float angle=i*Mathf.PI*2/46;
                var position=new Vector3(-18+Mathf.Cos(angle)*Rand(9,9.8f),Rand(-.05f,.28f),Mathf.Sin(angle)*Rand(14.3f,15.6f));
                if(position.x>-14.6f && Mathf.Abs(position.z)<6.5f)continue;
                float size=i%5==0?Rand(1.5f,2.3f):Rand(.45f,1.15f);
                cliff.Boulder(position,new Vector3(size*1.2f,size*.65f,size),Stone(),i+351);
                if(i%3==0)
                {
                    var foliage=position+new Vector3(-.35f,size*.55f,.2f);
                    for(int leaf=0;leaf<5;leaf++)Blade(plants,foliage,Quaternion.Euler(0,leaf*137+i*20,0)*Vector3.forward,1.3f,.24f,leaf%2==0?DarkLeaf:Leaf);
                }
                for(int pebble=0;pebble<2;pebble++)
                    cliff.Ellipsoid(position+new Vector3(Rand(-1.6f,1.6f),-.15f,Rand(-1.5f,1.5f)),new Vector3(.36f,.20f,.28f),Stone(),5,2);
            }
            for(int i=0;i<12;i++)
            {
                float side=i%2==0?-1:1;
                cliff.Boulder(new Vector3(-15.7f+Rand(-1,1),.05f,side*Rand(6.2f,10.8f)),new Vector3(Rand(.4f,1.1f),Rand(.3f,.8f),Rand(.5f,1.1f)),new Color(.15f,.23f,.22f,1),i+71);
            }
            AddFeatureGrounding(cliff,plants,true);
            var root=new GameObject("CoastalCliffWaterfall");
            try
            {
                Child(root,"BasaltCliff",cliff,rock);Child(root,"WaterfallRibbons",falling,falls);
                Child(root,"WaterfallPool",pool,poolMaterial);Child(root,"WaterfallFoam",froth,frothMaterial);Child(root,"CliffVegetation",plants,vegetation);
                BuildSpray(root,mistMaterial);
                return PrefabUtility.SaveAsPrefabAsset(root,Folder+"/CoastalCliffWaterfall.prefab");
            }
            finally {Object.DestroyImmediate(root);}
        }

        private static void BuildSpray(GameObject root,Material material)
        {
            var child=new GameObject("Impact Mist and Spray");child.transform.SetParent(root.transform,false);
            child.transform.localPosition=new Vector3(-15.1f,.25f,0);child.transform.localRotation=Quaternion.Euler(-90,0,0);
            var particles=child.AddComponent<ParticleSystem>();particles.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.useAutoRandomSeed=false;particles.randomSeed=871;
            var main=particles.main;main.loop=true;main.playOnAwake=false;main.maxParticles=64;
            main.startLifetime=new ParticleSystem.MinMaxCurve(1.2f,2.2f);main.startSpeed=new ParticleSystem.MinMaxCurve(1.1f,2.9f);
            main.startSize=new ParticleSystem.MinMaxCurve(.5f,1.6f);main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);
            main.simulationSpace=ParticleSystemSimulationSpace.Local;main.cullingMode=ParticleSystemCullingMode.PauseAndCatchup;
            main.gravityModifier=-.035f;
            var emission=particles.emission;emission.rateOverTime=24;
            var shape=particles.shape;shape.shapeType=ParticleSystemShapeType.Box;shape.scale=new Vector3(1.3f,9,.15f);
            var colour=particles.colorOverLifetime;colour.enabled=true;
            var gradient=new Gradient();gradient.SetKeys(new[]{new GradientColorKey(Color.white,0),new GradientColorKey(new Color(.84f,.96f,.94f),1)},
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.60f,.15f),new GradientAlphaKey(.25f,.6f),new GradientAlphaKey(0,1)});
            colour.color=gradient;
            var size=particles.sizeOverLifetime;size.enabled=true;size.size=new ParticleSystem.MinMaxCurve(1,AnimationCurve.Linear(0,.6f,1,2.5f));
            var renderer=particles.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=material;renderer.renderMode=ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;renderer.lightProbeUsage=LightProbeUsage.Off;renderer.reflectionProbeUsage=ReflectionProbeUsage.Off;
            root.AddComponent<VoxelWaterfallEffects>().spray=particles;
        }
    }
}
