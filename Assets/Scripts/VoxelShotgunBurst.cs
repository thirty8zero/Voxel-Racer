using UnityEngine;
using UnityEngine.Rendering;

namespace VoxelRacer
{
    /// <summary>Two reusable visual emitters: a large yellow blast followed by a white puff.</summary>
    public sealed class VoxelShotgunBurst : MonoBehaviour
    {
        private ParticleSystem fire, smoke;
        private static Mesh angularFireMesh;
        private uint shotSequence;

        public void Play(Vector3 muzzle, Vector3 direction, Vector3 vehicleVelocity)
        {
            if(fire==null) { fire=Create("Shotgun Yellow Fire",true);smoke=Create("Shotgun White Smoke",false); }
            Clear();
            Vector3 forward=direction.sqrMagnitude>.001f?direction.normalized:transform.forward;
            transform.SetPositionAndRotation(muzzle+forward*.08f,Quaternion.LookRotation(forward));
            // Particle seeds never consume gameplay random draws used for damage/AI.
            shotSequence++;
            fire.randomSeed=9173u+shotSequence*17u;smoke.randomSeed=3911u+shotSequence*31u;
            var drift=smoke.velocityOverLifetime;drift.enabled=true;drift.space=ParticleSystemSimulationSpace.World;
            Vector3 velocity=vehicleVelocity*.75f+Vector3.up*.7f;
            drift.x=velocity.x;drift.y=velocity.y;drift.z=velocity.z;
            fire.Play(false);smoke.Play(false);fire.Emit(3);smoke.Emit(16);
        }

        private ParticleSystem Create(string name,bool flame)
        {
            var go=new GameObject(name);go.transform.SetParent(transform,false);
            var ps=go.AddComponent<ParticleSystem>();ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            ps.useAutoRandomSeed=false;
            var main=ps.main;main.playOnAwake=false;main.loop=false;main.duration=flame?.4f:1.1f;
            main.useUnscaledTime=false;main.stopAction=ParticleSystemStopAction.None;
            // Short fire follows the moving vehicle; smoke retains most of the
            // car's momentum in world space and leaves a brief readable trail.
            main.simulationSpace=flame?ParticleSystemSimulationSpace.Local:ParticleSystemSimulationSpace.World;
            main.cullingMode=ParticleSystemCullingMode.AlwaysSimulate;main.maxParticles=flame?3:16;
            main.startLifetime=flame?new ParticleSystem.MinMaxCurve(.18f,.30f):new ParticleSystem.MinMaxCurve(.6f,.95f);
            main.startSpeed=flame?new ParticleSystem.MinMaxCurve(.3f,1.2f):new ParticleSystem.MinMaxCurve(1.5f,3f);
            main.startSize=flame?new ParticleSystem.MinMaxCurve(.9f,1.1f):new ParticleSystem.MinMaxCurve(.7f,1f);
            main.startRotation=new ParticleSystem.MinMaxCurve(0,Mathf.PI*2);main.startColor=Color.white;
            if(flame)
            {
                // Mesh +Z is the muzzle axis. Only twist around that axis;
                // camera-facing rotation would turn the pointed blast upright.
                main.startRotation3D=true;main.startRotationX=0;main.startRotationY=0;
                main.startRotationZ=new ParticleSystem.MinMaxCurve(-.35f,.35f);
            }
            var emission=ps.emission;emission.enabled=false;
            var shape=ps.shape;shape.enabled=!flame;shape.shapeType=ParticleSystemShapeType.Cone;
            shape.angle=flame?28:36;shape.radius=flame?.14f:.20f;
            var size=ps.sizeOverLifetime;size.enabled=true;
            size.size=new ParticleSystem.MinMaxCurve(1,flame?
                new AnimationCurve(new Keyframe(0,.3f),new Keyframe(.18f,1.05f),new Keyframe(.6f,.9f),new Keyframe(1,.1f)):
                new AnimationCurve(new Keyframe(0,.55f),new Keyframe(.2f,1),new Keyframe(.7f,2.2f),new Keyframe(1,2.8f)));
            var gradient=new Gradient();
            gradient.SetKeys(flame?new[]{new GradientColorKey(Color.white,0),new GradientColorKey(Color.white,.5f),new GradientColorKey(new Color(1,.85f,.35f),1)}:
                new[]{new GradientColorKey(Color.white,0),new GradientColorKey(new Color(.88f,.91f,.95f),1)},
                flame?new[]{new GradientAlphaKey(1,0),new GradientAlphaKey(.9f,.45f),new GradientAlphaKey(0,1)}:
                new[]{new GradientAlphaKey(0,0),new GradientAlphaKey(.75f,.22f),new GradientAlphaKey(.5f,.65f),new GradientAlphaKey(0,1)});
            var colour=ps.colorOverLifetime;colour.enabled=true;colour.color=gradient;
            var noise=ps.noise;noise.enabled=!flame;noise.strength=.3f;noise.frequency=1.1f;noise.quality=ParticleSystemNoiseQuality.Low;
            var renderer=go.GetComponent<ParticleSystemRenderer>();renderer.sharedMaterial=VoxelVehicleDamageEffects.SharedParticleMaterial;
            if(flame)
            {
                if(angularFireMesh==null)angularFireMesh=Resources.Load<Mesh>("Effects/ShotgunAngularBurstMesh");
                renderer.renderMode=ParticleSystemRenderMode.Mesh;renderer.mesh=angularFireMesh;
                renderer.alignment=ParticleSystemRenderSpace.Local;
                renderer.enableGPUInstancing=false;
                renderer.SetActiveVertexStreams(new System.Collections.Generic.List<ParticleSystemVertexStream>
                    {ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Color,ParticleSystemVertexStream.UV});
            }
            else renderer.renderMode=ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode=ShadowCastingMode.Off;renderer.receiveShadows=false;
            return ps;
        }

        public void Clear()
        {
            if(fire!=null)fire.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            if(smoke!=null)smoke.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        }
        private void OnDisable()=>Clear();
    }
}
