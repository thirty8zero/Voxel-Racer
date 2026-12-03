using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelRacer
{
    /// <summary>One camera-specific shader mask; no physics queries, depth texture or per-tree material instances.</summary>
    [ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(Camera))]
    public sealed class VoxelFoliageVisibility : MonoBehaviour
    {
        private static readonly int FocusA=Shader.PropertyToID("_VoxelFoliageFocusA");
        private static readonly int FocusB=Shader.PropertyToID("_VoxelFoliageFocusB");
        private static readonly int Settings=Shader.PropertyToID("_VoxelFoliageVisibility");
        private EndlessVoxelRoad road;
        private VoxelCarController car;
        public Vector4 PlayerFocus {get;private set;}
        public Vector4 RoadFocus {get;private set;}
        public Vector4 MaskSettings {get;private set;}
        public bool PreviewEnabled {get;set;}=true;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Initialize()
        {RenderPipelineManager.beginCameraRendering-=BeginCamera;RenderPipelineManager.beginCameraRendering+=BeginCamera;Shader.SetGlobalVector(Settings,Vector4.zero);}
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
        private static void InitializeEditor()=>Initialize();
#endif
        internal static void Configure(Camera camera,EndlessVoxelRoad source)
        {
            var profile=source.trackDefinition!=null?source.trackDefinition.landscape:null;
            if(profile==null||profile.forestPalette==null)return;
            if(!camera.TryGetComponent<VoxelFoliageVisibility>(out var view))view=camera.gameObject.AddComponent<VoxelFoliageVisibility>();
            if(view.road!=source||view.car==null)
            {view.road=source;view.car=source.SceneryTarget!=null?source.SceneryTarget.GetComponent<VoxelCarController>():null;}
            view.PrepareMask();
        }
        private static void BeginCamera(ScriptableRenderContext context,Camera camera)
        {
            if(camera.TryGetComponent<VoxelFoliageVisibility>(out var view)&&view.isActiveAndEnabled)
            {
                view.PrepareMask();Shader.SetGlobalVector(FocusA,view.PlayerFocus);Shader.SetGlobalVector(FocusB,view.RoadFocus);
                Shader.SetGlobalVector(Settings,view.MaskSettings);
            }
            else Shader.SetGlobalVector(Settings,Vector4.zero);
        }
        private void PrepareMask()
        {
            var profile=road!=null&&road.trackDefinition!=null?road.trackDefinition.landscape:null;
            if(profile==null||car==null||car.IsDestroyed||road.IsSceneryPresentation||!profile.clearFoliageView||!PreviewEnabled)
            {MaskSettings=Vector4.zero;return;}
            Vector3 player=car.transform.position+Vector3.up*.85f;
            Vector3 ahead=road.Evaluate(car.TrackDistance+profile.roadViewAhead).position+Vector3.up*.65f;
            PlayerFocus=new Vector4(player.x,player.y,player.z,Mathf.Max(.5f,profile.playerViewRadius));
            RoadFocus=new Vector4(ahead.x,ahead.y,ahead.z,Mathf.Max(1,profile.roadViewRadius));
            MaskSettings=new Vector4(1,Mathf.Clamp(profile.visibilitySoftness,.1f,.9f),Mathf.Clamp01(profile.foliageClearStrength),0);
        }
        internal static float RayMask(Vector3 camera,Vector3 world,Vector4 focus,float softness)
        {
            Vector3 end=new(focus.x,focus.y,focus.z),line=end-camera;
            float t=Vector3.Dot(world-camera,line)/Mathf.Max(.01f,line.sqrMagnitude);
            if(t<=.015f||t>=1)return 0;
            float radius=Mathf.Lerp(focus.w*.45f,focus.w,Mathf.Clamp01(t));
            float distance=(world-(camera+line*t)).sqrMagnitude;
            float inner=radius*(1-softness);
            return 1-Mathf.SmoothStep(0,1,Mathf.InverseLerp(inner*inner,radius*radius,distance));
        }
        private void OnDisable(){MaskSettings=Vector4.zero;Shader.SetGlobalVector(Settings,Vector4.zero);}
    }
}
