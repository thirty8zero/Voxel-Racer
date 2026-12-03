using System.Collections.Generic;
using UnityEngine;

namespace VoxelRacer
{
    public sealed partial class VoxelObstacleSpawner
    {
        private readonly List<float> parachuteChoices=new(3);
        private readonly List<VoxelRoadMine> parachuteMines=new();
        public bool TryChooseParachuteLanding(VoxelParachuteArrival arrival,out float offset)
        {
            RefreshLaneOccupants();GetComponentsInChildren(false,parachuteMines);parachuteChoices.Clear();
            for(int i=Mathf.Max(0,arrival.CentreLane-1);i<=Mathf.Min(laneCount-1,arrival.CentreLane+1);i++)
            {
                float candidate=GetLaneOffset(i);
                if(ParachuteLaneClear(arrival,candidate))parachuteChoices.Add(candidate);
            }
            offset=arrival.CentreOffset;
            if(parachuteChoices.Count==0)return false;
            offset=parachuteChoices[Random.Range(0,parachuteChoices.Count)];return true;
        }
        public bool IsParachuteLandingClear(VoxelParachuteArrival arrival,float offset)
        {
            RefreshLaneOccupants();GetComponentsInChildren(false,parachuteMines);
            return ParachuteLaneClear(arrival,offset);
        }
        private bool ParachuteLaneClear(VoxelParachuteArrival arrival,float offset)
        {
            var tuning=arrival.Vehicle;var parachute=tuning.parachuteArrival;
            float width=tuning.collisionHalfWidth,length=tuning.collisionHalfLength+Mathf.Max(0,parachute.landingClearance);
            bool InLane(float x,float w)=>Mathf.Abs(x-offset)<width+w;
            if(VoxelParachuteArrival.BlocksLane(transform,arrival.Road,offset,width,arrival))return false;
            // Select an empty traffic corridor, rather than guessing that a moving/
            // stopped oncoming car will have passed before touchdown. Once selected,
            // spawns and enemy merges respect the reservation until the hand-off.
            foreach(var car in laneTraffic)
                if(car!=null&&InLane(car.LaneOffset,car.TrafficHalfWidth)&&
                    (car.IsDrivingTraffic||Mathf.Abs(car.TrackDistance-arrival.TrackDistance)<length+car.TrafficHalfLength))return false;
            foreach(var enemy in laneEnemies)
                if(enemy!=null&&enemy.IsDrivingTraffic&&enemy.OccupiesLane(offset,laneWidth))return false;
            float fall=Mathf.Sqrt(2*Mathf.Max(.5f,parachute.releaseHeight)/Mathf.Max(.1f,parachute.fallAcceleration));
            float remainingDescent=Mathf.Max(0,arrival.Height-parachute.releaseHeight)/Mathf.Max(.1f,parachute.descentSpeed);
            float forward=length+Mathf.Max(target.CurrentSpeed,target.EffectiveTopSpeed)*(fall+remainingDescent+1);
            bool Hazard(float x,float d,float w,float l)=>InLane(x,w)&&d>=arrival.TrackDistance-length-l&&d<=arrival.TrackDistance+forward+l;
            foreach(var x in laneCrates)if(x.IsRoadHazard&&Hazard(x.LaneOffset,x.TrackDistance,1,1))return false;
            foreach(var x in laneDrums)if(x.IsRoadHazard&&Hazard(x.LaneOffset,x.TrackDistance,2.2f,2.4f))return false;
            foreach(var x in lanePotholes)if(Hazard(x.LaneOffset,x.TrackDistance,laneWidth*.42f,1.6f))return false;
            foreach(var x in laneOil)if(!x.HasTriggered&&Hazard(x.LaneOffset,x.TrackDistance,laneWidth*.4f,1.85f))return false;
            foreach(var x in parachuteMines)if(Hazard(x.LaneOffset,x.TrackDistance,.6f,.6f))return false;
            return true;
        }
    }
}
