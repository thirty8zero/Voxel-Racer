using System;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace VoxelRacer.Editor
{
    public static partial class VoxelTropicalBuilder
    {
        internal static readonly string[] GroundDetailNames={"LeafLitter","PalmDebris","MossyStones","FallenBranch"};

        [MenuItem("Tools/Voxel Racer/Tropical Paradise/Update Ground Details and Landmarks")]
        public static void UpdateGroundDetailsAndLandmarks()
        {
            if(Application.isPlaying)throw new InvalidOperationException("Author tropical details in Edit Mode.");
            var p=AssetDatabase.LoadAssetAtPath<VoxelLandscapeProfile>(ResourceFolder+"/TropicalLandscape.asset");
            if(p==null)throw new InvalidOperationException("Build the tropical prototype first.");
            bool newDetails=p.groundDetailMeshes.Length==0, newLandmarks=p.fishingShelter==null&&p.jungleRuin==null;
            var details=Enumerable.Range(0,4).Select(i=>SaveMesh(GroundDetailNames[i],GroundDetail(i))).ToArray();
            if(newDetails){p.groundDetailMeshes=details;p.groundDetails=true;}
            // Solid colour alpha=0 disables vegetation wind on wood/stone in the existing shared shader.
            var mat=AssetDatabase.LoadAssetAtPath<Material>(ResourceFolder+"/TropicalVegetation.mat");
            var hut=SaveModel("CoastalFishingShelter",FishingShelter(),mat);
            var ruin=SaveModel("OvergrownRuin",JungleRuin(),mat);
            if(p.fishingShelter==null)p.fishingShelter=hut;
            if(p.jungleRuin==null)p.jungleRuin=ruin;
            if(newLandmarks)p.scenicLandmarks=true;
            EditorUtility.SetDirty(p);AssetDatabase.SaveAssets();
            Debug.Log("Tropical ground details and sparse scenic landmarks updated. Existing cover cap/distances, road, route, vegetation, materials and authored tuning retained. Restart the race to refresh.");
        }

        private static Draft GroundDetail(int variant)
        {
            var m=new Draft();var brown=new Color(.43f,.30f,.13f,0);
            if(variant==0)
                for(int i=0;i<7;i++)
                {
                    var dir=Quaternion.Euler(0,i*137.5f,0)*Vector3.forward;
                    var centre=dir*(.18f+i*.065f)+Vector3.up*(.025f+(i%3)*.014f);
                    var across=Vector3.Cross(Vector3.up,dir)*.17f;
                    var colour=Color.Lerp(brown,new Color(.68f,.53f,.22f,0),i%3*.23f);
                    m.Tri(centre-dir*.35f,centre+across,centre+Vector3.up*.05f,colour);
                    m.Tri(centre+across,centre+dir*.45f,centre+Vector3.up*.05f,colour*.92f);
                    m.Tri(centre+dir*.45f,centre-across,centre+Vector3.up*.05f,colour);
                    m.Tri(centre-across,centre-dir*.35f,centre+Vector3.up*.05f,colour*.85f);
                }
            else if(variant==1)
            {
                var a=new Vector3(0,.07f,-1.3f);var b=new Vector3(.1f,.09f,1.3f);
                m.Tube(a,b,.035f,.018f,4,brown);
                for(int i=0;i<8;i++)for(int side=-1;side<=1;side+=2)
                {
                    var c=Vector3.Lerp(a,b,(i+1)/10f);float width=Mathf.Sin((i+1)/9f*Mathf.PI)*.65f;
                    m.Tri(c,c+new Vector3(width*side,.035f,.25f),c+Vector3.forward*.22f,new Color(.50f,.43f,.19f,0));
                }
            }
            else if(variant==2)
                for(int i=0;i<3;i++)
                {
                    var c=new Vector3((i-1)*.5f,.12f+(i%2)*.07f,(i%2)*.36f);
                    m.Boulder(c,new Vector3(.37f,.22f,.31f),new Color(.34f,.38f,.25f,0),i+431);
                }
            else
            {
                m.Tube(new Vector3(-1,.12f,-.3f),new Vector3(1,.18f,.3f),.13f,.08f,5,brown);
                m.Tube(new Vector3(-.15f,.15f,-.05f),new Vector3(.2f,.28f,.7f),.07f,.025f,4,brown*.83f);
            }
            return m;
        }

        private static void DetailBox(Draft m,Vector3 c,Vector3 size,Color colour)
        {
            var e=size*.5f;Vector3 P(int x,int y,int z)=>c+Vector3.Scale(e,new Vector3(x,y,z));
            m.Quad(P(-1,-1,-1),P(-1,1,-1),P(1,1,-1),P(1,-1,-1),colour);
            m.Quad(P(1,-1,1),P(1,1,1),P(-1,1,1),P(-1,-1,1),colour*.9f);
            m.Quad(P(-1,-1,1),P(-1,1,1),P(-1,1,-1),P(-1,-1,-1),colour*.85f);
            m.Quad(P(1,-1,-1),P(1,1,-1),P(1,1,1),P(1,-1,1),colour*.95f);
            m.Quad(P(-1,1,-1),P(-1,1,1),P(1,1,1),P(1,1,-1),colour*1.07f);
            m.Quad(P(-1,-1,1),P(-1,-1,-1),P(1,-1,-1),P(1,-1,1),colour*.8f);
        }

        private static Draft FishingShelter()
        {
            var m=new Draft();var wood=new Color(.43f,.29f,.15f,0);var straw=new Color(.66f,.55f,.30f,0);
            // Raised open-sided bamboo shelter; its long axis follows the road, roof faces the sea.
            for(int x=-1;x<=1;x+=2)for(int z=-1;z<=1;z+=2)
                m.Tube(new Vector3(x*2.6f,-.18f,z*3.5f),new Vector3(x*2.6f,3.5f,z*3.5f),.16f,.13f,5,wood);
            for(int i=0;i<16;i++)DetailBox(m,new Vector3(0,.48f,(i-7.5f)*.45f),new Vector3(5.5f,.16f,.42f),wood*(i%3==0?1.1f:.9f));
            for(int side=-1;side<=1;side+=2)
            {
                m.Quad(new Vector3(0,4.9f,-4.3f),new Vector3(0,4.9f,4.3f),new Vector3(side*3.5f,3.25f,4.3f),new Vector3(side*3.5f,3.25f,-4.3f),straw);
                for(int i=0;i<18;i++)
                {
                    float z=(i-8.5f)*.48f;
                    m.Tube(new Vector3(0,4.94f,z),new Vector3(side*3.55f,3.22f,z),.065f,.04f,4,straw*(i%3==0?.8f:1.1f));
                }
            }
            for(int z=-1;z<=1;z+=2)m.Tube(new Vector3(-2.6f,3.45f,z*3.5f),new Vector3(2.6f,3.45f,z*3.5f),.14f,.14f,5,wood);
            // Slatted back wall, bench, stacked fishing crates and a small moored canoe on dry bank.
            for(int i=0;i<11;i++)DetailBox(m,new Vector3(2.62f,1.6f,(i-5)*.63f),new Vector3(.12f,2.05f,.42f),wood*.88f);
            DetailBox(m,new Vector3(1.9f,1.05f,0),new Vector3(.75f,.16f,5),wood);
            for(int i=0;i<3;i++)DetailBox(m,new Vector3(.3f+(i%2)*.9f,.85f+(i/2)*.6f,2.4f),new Vector3(.8f,.6f,.8f),wood*(.8f+i*.1f));
            var boat=new Color(.20f,.38f,.38f,0);
            for(int side=-1;side<=1;side+=2)
                m.Quad(new Vector3(-4.4f,.05f,-2.7f),new Vector3(-4.4f+side*.55f,.55f,-1.8f),new Vector3(-4.4f+side*.55f,.55f,1.8f),new Vector3(-4.4f,.05f,2.7f),boat);
            DetailBox(m,new Vector3(-4.4f,.31f,0),new Vector3(1.05f,.12f,.5f),wood);
            return m;
        }

        private static Draft JungleRuin()
        {
            var m=new Draft();var stone=new Color(.46f,.48f,.35f,0);
            DetailBox(m,new Vector3(0,0,0),new Vector3(9,.28f,8),stone*.85f);
            DetailBox(m,new Vector3(0,.3f,0),new Vector3(7.5f,.35f,6.5f),stone);
            // Broken stepped gateway rather than a solid block; visible openings and uneven masonry.
            for(int side=-1;side<=1;side+=2)for(int row=0;row<6;row++)
                DetailBox(m,new Vector3(side*2.3f,.7f+row*.7f,0),new Vector3(1.5f+(row%2)*.15f,.65f,1.65f),stone*(.85f+(row%3)*.09f));
            DetailBox(m,new Vector3(0,4.8f,0),new Vector3(6.4f,.8f,2.1f),stone*.92f);
            DetailBox(m,new Vector3(.3f,5.4f,0),new Vector3(5.1f,.4f,1.8f),stone);
            for(int i=0;i<7;i++)
            {
                float z=(i-3)*.95f;
                DetailBox(m,new Vector3(3.3f,.7f+(i%3)*.25f,z),new Vector3(1.1f,.9f+(i%3)*.5f,.86f),stone*(.88f+(i%2)*.12f));
                if(i%2==0)m.Boulder(new Vector3(-3.3f,.36f,z),new Vector3(.75f,.55f,.65f),stone*.82f,i+763);
            }
            for(int i=0;i<5;i++)
            {
                float x=(i-2)*1.1f;
                m.Tube(new Vector3(x,5.65f,-.8f),new Vector3(x+.25f,3.2f+(i%2)*.7f,-1.1f),.055f,.025f,4,DarkLeaf);
                for(int j=0;j<4;j++)SimpleLeaf(m,new Vector3(x,5.4f-j*.5f,-1.13f),new Vector3(.2f,.07f,0),.65f,.2f,j%2==0?Leaf:YoungLeaf);
            }
            return m;
        }
    }
}
