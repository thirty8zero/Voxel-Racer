using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    public enum VoxelParachutePhase { Gliding, WaitingForLane, Falling, Landed, AligningForRelease }

    /// <summary>Presentation-only until touchdown: no enemy, collider or weapon target exists in the air.</summary>
    [DefaultExecutionOrder(500)]
    public sealed class VoxelParachuteArrival : MonoBehaviour
    {
        private static readonly List<VoxelParachuteArrival> active=new();
        public static IReadOnlyList<VoxelParachuteArrival> Active => active;
        public VoxelParachutePhase Phase {get;private set;}
        public float Height {get;private set;}
        public int CentreLane {get;private set;}
        public float LandingOffset {get;private set;}
        public bool HasReservation {get;private set;}
        public float TrackDistance => player!=null?player.TrackDistance+settings.touchdownDistanceAhead:0;
        public float AirTrackDistance
        {
            get
            {
                float gap=Phase==VoxelParachutePhase.Falling?settings.touchdownDistanceAhead:
                    Mathf.Lerp(settings.touchdownDistanceAhead,Mathf.Max(settings.touchdownDistanceAhead,settings.startingDistanceAhead),
                        Mathf.InverseLerp(Mathf.Max(.5f,settings.releaseHeight),Mathf.Max(settings.startingHeight,settings.releaseHeight+.1f),Height));
                return player.TrackDistance+gap;
            }
        }
        public VoxelEnemyVehicleTuning Vehicle {get;private set;}
        public VoxelObstacleSpawner Spawner {get;private set;}
        public EndlessVoxelRoad Road {get;private set;}
        public float CentreOffset => (CentreLane-(Spawner.laneCount-1)*.5f)*Spawner.laneWidth;
        private VoxelCarController player;
        private VoxelParachuteArrivalTuning settings;
        private GameObject model,canopy;
        private VoxelParachuteRig rig;
        private Transform[] ropes;
        private float age,phaseSeed,nextCheck,fallTime,fallStartHeight;
        private float fallStartYaw,fallTargetYaw,fallYawTangent,fallStartRoll;
        private float swingOffset,swingVelocity,yaw,roll;
        private float alignmentTime,alignmentOffset,alignmentVelocity,alignmentYaw,alignmentRoll;
        private float nextLandingCheck;
        private bool landingLaneClear;
        private bool configured;
        public VoxelEnemyCar LandedEnemy {get;private set;}

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)] private static void ResetRegistry()=>active.Clear();
        private void OnEnable(){if(!active.Contains(this))active.Add(this);}
        private void OnDisable(){active.Remove(this);HasReservation=false;}
        public static bool CanSpawn(VoxelObstacleSpawner spawner,VoxelEnemyVehicleTuning tuning)
        {
            if(tuning.parachuteArrival==null||!tuning.parachuteArrival.enabled||tuning.parachuteArrival.parachutePrefab==null)return false;
            int count=0;foreach(var a in active)if(a!=null&&a.configured&&a.Spawner==spawner&&a.Vehicle==tuning&&a.Phase!=VoxelParachutePhase.Landed)count++;
            return count<Mathf.Max(1,tuning.parachuteArrival.maximumConcurrentArrivals);
        }
        public void Configure(VoxelObstacleSpawner spawner,VoxelCarController target,EndlessVoxelRoad road,VoxelEnemyVehicleTuning tuning,int lane)
        {
            Spawner=spawner;player=target;Road=road;Vehicle=tuning;settings=tuning.parachuteArrival;
            CentreLane=Mathf.Clamp(lane,0,Mathf.Max(0,spawner.laneCount-1));LandingOffset=CentreOffset;
            Height=Mathf.Max(settings.startingHeight,settings.releaseHeight+.1f);Phase=VoxelParachutePhase.Gliding;
            phaseSeed=Random.Range(0,Mathf.PI*2);model=Instantiate(tuning.modelPrefab,transform,false);
            swingOffset=CentreOffset+Swing*SwayAmplitude;
            roll=SwingRoll;
            canopy=Instantiate(settings.parachutePrefab,transform,false);
            rig=canopy.GetComponent<VoxelParachuteRig>();
            ropes=rig.ropes;
            configured=true;Pose();
        }
        private bool RunEnded => player==null||player.IsDestroyed||Spawner==null||
            VoxelMissionProgress.Active!=null&&(VoxelMissionProgress.Active.IsComplete||VoxelMissionProgress.Active.IsFailed);
        private void LateUpdate()
        {
            if(!configured)return;
            if(RunEnded){Destroy(gameObject);return;}
            if(VoxelPauseMenu.IsPaused||VoxelStartCountdown.Active!=null&&!VoxelStartCountdown.Active.IsComplete)return;
            Advance(Time.deltaTime);
        }
        public void Advance(float seconds)
        {
            if(!configured||seconds<=0||Phase==VoxelParachutePhase.Landed)return;
            age+=seconds;nextCheck-=seconds;
            if(Phase==VoxelParachutePhase.AligningForRelease)
            {
                alignmentTime+=seconds;
                float duration=Mathf.Max(.1f,settings.releaseAlignmentDuration),t=Mathf.Clamp01(alignmentTime/duration);
                float t2=t*t,t3=t2*t;
                swingOffset=(2*t3-3*t2+1)*alignmentOffset+(t3-2*t2+t)*alignmentVelocity*duration+(-2*t3+3*t2)*LandingOffset;
                swingVelocity=((6*t2-6*t)*alignmentOffset+(3*t2-4*t+1)*alignmentVelocity*duration+(-6*t2+6*t)*LandingOffset)/duration;
                yaw=alignmentYaw+settings.spinDegreesPerSecond*alignmentTime;
                roll=Mathf.MoveTowards(roll,SwingRoll,90*seconds);
                if(nextCheck<=0||t>=1)
                {
                    nextCheck=Mathf.Max(.02f,settings.laneCheckInterval);
                    if(!Spawner.IsParachuteLandingClear(this,LandingOffset))
                    {HasReservation=false;Phase=VoxelParachutePhase.WaitingForLane;}
                    else if(t>=1){swingOffset=LandingOffset;swingVelocity=0;CutRopes();}
                }
            }
            else if(Phase!=VoxelParachutePhase.Falling)
            {
                float release=Mathf.Max(.5f,settings.releaseHeight);
                if(Height<=release+Mathf.Max(0,settings.reservationHeightMargin)&&nextCheck<=0)
                {
                    nextCheck=Mathf.Max(.02f,settings.laneCheckInterval);
                    if(HasReservation&&!Spawner.IsParachuteLandingClear(this,LandingOffset))HasReservation=false;
                    if(!HasReservation&&Spawner.TryChooseParachuteLanding(this,out float offset)){LandingOffset=offset;HasReservation=true;}
                }
                float previousOffset=swingOffset;
                swingOffset=Mathf.SmoothDamp(swingOffset,CentreOffset+Swing*SwayAmplitude,ref swingVelocity,.18f,float.PositiveInfinity,seconds);
                roll=Mathf.MoveTowards(roll,SwingRoll,90*seconds);
                yaw+=settings.spinDegreesPerSecond*seconds;
                Height=Mathf.Max(release,Height-Mathf.Max(.1f,settings.descentSpeed)*seconds);
                if(Height<=release+.001f)
                {
                    Phase=VoxelParachutePhase.WaitingForLane;
                    bool crossed=(previousOffset-LandingOffset)*(swingOffset-LandingOffset)<=0;
                    if(HasReservation&&(Mathf.Abs(swingOffset-LandingOffset)<=Mathf.Max(.05f,settings.releaseCaptureDistance)||crossed))
                    {
                        if(Spawner.IsParachuteLandingClear(this,LandingOffset))
                        {
                            Phase=VoxelParachutePhase.AligningForRelease;alignmentTime=0;
                            alignmentOffset=swingOffset;alignmentVelocity=swingVelocity;alignmentYaw=yaw;alignmentRoll=roll;
                        }
                        else HasReservation=false;
                    }
                }
            }
            else
            {
                fallTime+=seconds;
                nextLandingCheck-=seconds;
                Height=Mathf.Max(0,fallStartHeight-.5f*Mathf.Max(.1f,settings.fallAcceleration)*fallTime*fallTime);
                // Late external changes (e.g. a rammed car entering the corridor) must
                // never turn into an overlapping ground spawn. Hold above traffic and retry.
                if(Height<4&&(nextLandingCheck<=0||Height<=0))
                {
                    landingLaneClear=Spawner.IsParachuteLandingClear(this,LandingOffset);
                    nextLandingCheck=Mathf.Max(.02f,settings.laneCheckInterval);
                }
                if(Height<4&&!landingLaneClear)
                {Height=4;fallTime=Mathf.Sqrt(Mathf.Max(0,2*(fallStartHeight-4)/Mathf.Max(.1f,settings.fallAcceleration)));}
                if(Height<=0){Pose();Land();return;}
            }
            Pose();
        }
        private float Swing => Mathf.Sin(age*Mathf.Max(.01f,settings.swayCyclesPerSecond)*Mathf.PI*2+phaseSeed);
        private float SwayAmplitude => Mathf.Max(settings.swayDistance,Spawner.laneWidth*1.15f);
        private float SwingRoll => Mathf.Clamp((swingOffset-CentreOffset)/SwayAmplitude,-1,1)*settings.swayRollDegrees;
        private void CutRopes()
        {
            Pose(); // Bring canopy and rope endpoints to the exact release pose before detaching.
            Phase=VoxelParachutePhase.Falling;fallTime=0;fallStartHeight=Height;
            fallStartYaw=Mathf.Repeat(yaw,360);
            fallStartRoll=roll;
            float turn=Mathf.DeltaAngle(fallStartYaw,0),spin=settings.spinDegreesPerSecond;
            if(spin>0&&turn<0)turn+=360;else if(spin<0&&turn>0)turn-=360;
            fallTargetYaw=fallStartYaw+turn;
            float duration=Mathf.Sqrt(2*fallStartHeight/Mathf.Max(.1f,settings.fallAcceleration));
            // Carry the spin into the fall, then decelerate into a forward heading.
            // Limit the tangent near an already-forward pose to avoid a last-second reversal.
            fallYawTangent=Mathf.Clamp(spin*duration,-3*Mathf.Abs(turn),3*Mathf.Abs(turn));
            foreach(var rope in ropes)if(rope!=null)rope.gameObject.SetActive(false);
            canopy.transform.SetParent(Spawner.transform,true);
            canopy.AddComponent<VoxelDetachedParachute>().Configure(player,Road,settings,AirTrackDistance);
            canopy=null;
        }
        private void Pose()
        {
            Vector3 roadPosition;Quaternion rotation;
            if(Road!=null){Road.EnsurePathCovers(AirTrackDistance+20);var pose=Road.Evaluate(AirTrackDistance);roadPosition=pose.position;rotation=pose.rotation;}
            else{roadPosition=Vector3.forward*AirTrackDistance;rotation=Quaternion.identity;}
            bool falling=Phase==VoxelParachutePhase.Falling;
            float offset=falling?LandingOffset:swingOffset;
            transform.SetPositionAndRotation(roadPosition+rotation*new Vector3(offset,Height,0),rotation);
            if(falling)
            {
                float duration=Mathf.Sqrt(2*fallStartHeight/Mathf.Max(.1f,settings.fallAcceleration));
                float t=Mathf.Clamp01(fallTime/Mathf.Max(.001f,duration)),t2=t*t,t3=t2*t;
                float facing=fallStartYaw+(t3-2*t2+t)*fallYawTangent+(-2*t3+3*t2)*(fallTargetYaw-fallStartYaw);
                model.transform.localRotation=Quaternion.Euler(0,facing,fallStartRoll*(1-Mathf.SmoothStep(0,1,t)));
            }
            else model.transform.localRotation=Quaternion.Euler(0,yaw,roll);
            if(canopy==null)return;
            canopy.transform.SetPositionAndRotation(roadPosition+rotation*new Vector3(CentreOffset,Height+settings.canopyHeightAboveVehicle,0),rotation*Quaternion.Euler(0,0,roll*.4f));
            for(int i=0;i<ropes.Length;i++)
            {
                Vector3 top=rig.attachments[i].position;
                Vector3 foot=model.transform.TransformPoint(new Vector3((i%2==0?-1:1)*.72f,2.50f,(i<2?1:-1)*.85f));
                var rope=ropes[i];rope.SetPositionAndRotation((top+foot)*.5f,Quaternion.FromToRotation(Vector3.up,top-foot));
                rope.localScale=new Vector3(.035f,Vector3.Distance(top,foot),.035f);
            }
        }
        private void Land()
        {
            HasReservation=false;Phase=VoxelParachutePhase.Landed;
            var host=new GameObject(Vehicle.displayName);host.transform.SetParent(Spawner.transform,false);
            var visual=model;
            LandedEnemy=host.AddComponent<VoxelEnemyCar>();LandedEnemy.AdoptArrivalVisual(model);model=null;
            LandedEnemy.Configure(player,Spawner.obstacleCarTuning,Vehicle,Road,TrackDistance,LandingOffset);
            VoxelLandingBounce.Play(LandedEnemy,visual.transform,settings);
            configured=false;Destroy(gameObject);
        }
        public static bool BlocksLane(Transform owner,EndlessVoxelRoad road,float offset,float halfWidth,VoxelParachuteArrival ignore=null)
        {
            foreach(var a in active)
                if(a!=null&&a!=ignore&&a.HasReservation&&a.Spawner!=null&&a.Spawner.transform==owner&&a.Road==road&&
                    Mathf.Abs(a.LandingOffset-offset)<a.Vehicle.collisionHalfWidth+halfWidth)return true;
            return false;
        }
    }
}
