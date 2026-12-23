using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;
using Verse.AI;
using RimWorld;
using static ExperimentalArsenal.Fleet;

namespace ExperimentalArsenal
{
    public partial class CompDroneUnit
    {
        public int SwarmLimit=>(MX("Swarm")?4:0)+(MX("Hive")?12:0)+(MX("VIKOverlord")?8:0)+(MX("VIKLegion")?24:0);
        public int SwarmCount=>micros.Count;
        public bool IsWorkshop=>MX("Smith")||MX("Factory")||MX("VIKForge")||MX("VIKGenesis");
        bool IsIndustrial=>IsWorkshop||MX("Vulcan")||MX("Driller")||MX("Quarry");
        bool InReach(Thing t)=>t.Spawned && t.Map==Drone.Map && t.Position.InHorDistOf(Drone.Position,5)
            && !t.IsForbidden(Drone.Faction) && GenSight.LineOfSight(Drone.Position,t.Position,Drone.Map);
        IEnumerable<Thing> Nearby(ThingDef def)=> Drone.Map.listerThings.ThingsOfDef(def).Where(InReach);
        public bool Spend(params (ThingDef def,int count)[] costs)
        {
            var payment=new List<(Thing t,int n)>();
            foreach(var pair in costs.GroupBy(c=>c.def)){
                if(pair.Key==null)return false;
                int left=pair.Sum(c=>c.count);
                foreach(var t in Nearby(pair.Key)){
                    int n=Math.Min(t.stackCount,left);
                    payment.Add((t,n));left-=n;
                    if(left==0)break;
                }
                if(left>0)return false;
            }
            foreach(var (t,n) in payment)t.SplitOff(n).Destroy();
            return true;
        }
        void Output(ThingDef def,int count){
            var thing=ThingMaker.MakeThing(def);thing.stackCount=count;
            if(!GenPlace.TryPlaceThing(thing,Drone.Position,Drone.Map,ThingPlaceMode.Near))
                Drone.inventory?.innerContainer.TryAdd(thing);
        }
        public bool Craft(string id)
        {
            if(!IsWorkshop)return false;
            var def=ThingDef.Named(id);
            bool ok=id switch{
                "ComponentIndustrial"=>Spend((ThingDefOf.Steel,12)),
                "ComponentSpacer"=>Spend((ThingDefOf.ComponentIndustrial,1),(ThingDefOf.Steel,20),(ThingDefOf.Plasteel,10),(ThingDefOf.Gold,3)),
                "MedicineIndustrial"=>Spend((ThingDef.Named("MedicineHerbal"),1),(ThingDef.Named("Neutroamine"),1),(ThingDefOf.Cloth,3)),
                "EA_DroneChassis_Ground" or "EA_DroneChassis_Air" when MX("Factory")||MX("VIKGenesis")=>
                    Spend(def.costList.Select(c=>(c.thingDef,c.count)).ToArray()),
                _=>false
            };
            if(ok){Output(def,1);AddEnergy(-.02f);heat+=9;}
            return ok;
        }
        public void WorkPulse(){
            if(!Drone.Spawned || Drone.pather.MovingNow || Energy<.16f || cooling || !Operational || Drone.Downed)return;
            var map=Drone.Map;
            if(MX("Vulcan") && Spend((ThingDef.Named("ChunkSlagSteel"),1))){Output(ThingDefOf.Steel,12);AddEnergy(-.01f);heat+=6;}
            if(MX("Driller")||MX("Quarry")||MX("VIKGenesis")){
                int heads=MX("Quarry")?3:1;
                foreach(var c in GenRadial.RadialCellsAround(Drone.Position,MX("Driller") && !MX("Quarry") && !MX("VIKGenesis")?0:5,true)){
                    if(!c.InBounds(map)||c.Fogged(map))continue;
                    var def=map.deepResourceGrid.ThingDefAt(c);
                    if(def==null)continue;
                    int count=Math.Min(map.deepResourceGrid.CountAt(c),Math.Max(1,def.deepCountPerPortion));
                    if(count<=0)continue;
                    int left=map.deepResourceGrid.CountAt(c)-count;
                    map.deepResourceGrid.SetAt(c,left==0?null:def,left);
                    Output(def,count);AddEnergy(-.018f);heat+=8;
                    if(--heads==0)break;
                }
            }
            if(MX("VIKGenesis") && queue.Count==0){
                if(!Craft("EA_DroneChassis_Ground") && Nearby(ThingDefOf.ComponentIndustrial).Sum(t=>t.stackCount)<3)Craft("ComponentIndustrial");
            }
            for(int i=0;i<(MX("Factory")?3:1) && queue.Count>0 && Energy>.15f;i++){
                if(!Craft(queue[0]))break;
                queue.RemoveAt(0);
            }
        }
        public void TrimSwarm(){
            micros.RemoveAll(p=>p==null || p.Destroyed || p.Dead);
            int keep=SwarmLimit;
            for(int i=micros.Count-1;i>=keep;i--){
                var p=micros[i];
                if(p.GetComp<CompDroneUnit>()?.decoyUntil>0)continue;
                micros.RemoveAt(i);p.Destroy();
            }
        }
        public Pawn SpawnMicro(int selected,bool decoy=false)
        {
            if(!Drone.Spawned || !Operational || !decoy && micros.Count>=SwarmLimit)return null;
            var cell=CellFinder.RandomClosewalkCellNear(Drone.Position,Drone.Map,3);
            if(!cell.IsValid || !cell.Standable(Drone.Map))return null;
            if(!decoy && !FactionAutonomous && !Spend((ThingDefOf.Steel,12),(ThingDefOf.ComponentIndustrial,1)))return null;
            var child=PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed("EA_MicroDrone"),Drone.Faction);
            var u=child.GetComp<CompDroneUnit>();u.Mother=Drone;
            if(decoy)u.decoyUntil=Find.TickManager.TicksGame+900;
            GenSpawn.Spawn(child,cell,Drone.Map);
            u.Bind(Controller);
            if(!decoy){
                string id=selected switch{1=>"Hauling",2=>"Construction",3=>"Interceptor",4=>"TargetDesignation",_=>"Guard"};
                u.ReplaceProgram(0,Program(id));
                if(MX("VIKLegion") && selected==0)u.ReplaceProgram(1,Program("TargetDesignation"));
                micros.Add(child);
                AddEnergy(-.012f);heat+=4;
            }
            return child;
        }
        public void ResearchPulse(){
            var map=Drone.Map;
            var c=GenRadial.RadialCellsAround(Drone.Position,24,true).FirstOrDefault(x=>x.InBounds(map) &&
                map.deepResourceGrid.ThingDefAt(x)!=null && !x.Fogged(map));
            if(c==default)return;
            map.deepResourceGrid.MarkForDraw();
            FleckMaker.ThrowLightningGlow(c.ToVector3Shifted(),map,1.4f);
        }
        static void Mend(Pawn target,float amount)
        {
            var injury=target.health.hediffSet.hediffs.OfType<Hediff_Injury>().OrderByDescending(h=>h.Severity).FirstOrDefault();
            injury?.Heal(amount);
        }
        void SupportPulse(){
            var map=Drone.Map;
            if(MX("VIKRegen") && Drone.health.summaryHealth.SummaryHealthPercent<1){Mend(Drone,.65f);AddEnergy(-.002f);}
            if(MX("VIKGeologist") || MX("Quarry") || MX("VIKGenesis"))ResearchPulse();
            if(MX("Convoy") || MX("Colony")) {
                if(Drone.inventory!=null) foreach(var item in Drone.inventory.innerContainer)
                    if(item.TryGetComp<CompRottable>() is { } rot)rot.RotProgress=Math.Max(0,rot.RotProgress-610);
            }
            if(MX("Colony") || MX("VIKAbsorb")){
                var battery=map.listerBuildings.allBuildingsColonist.Where(b=>b.Faction==Drone.Faction && b.Position.InHorDistOf(Drone.Position,8))
                    .Select(b=>b.GetComp<CompPowerBattery>()).FirstOrDefault(b=>b!=null);
                if(MX("VIKAbsorb") && battery?.StoredEnergy>=25 && Energy<.97f){battery.DrawPower(25);AddEnergy(.015f);}
                else if(MX("Colony") && battery?.AmountCanAccept>=20 && Energy>.35f){battery.AddEnergy(20);AddEnergy(-.018f);}
            }
            if(MX("Demeter") || MX("Rescuer")){
                foreach(var c in GenRadial.RadialCellsAround(Drone.Position,6,true)){
                    if(!c.InBounds(map))continue;
                    if(MX("Demeter") && c.GetPlant(map) is Plant plant && plant.def.plant.Sowable && !plant.Blighted)
                        plant.Growth=Math.Min(1,plant.Growth+.0015f);
                    if(MX("Rescuer") && c.GetEdifice(map) is Building b && b.Faction==Drone.Faction && b.def.useHitPoints && b.HitPoints<b.MaxHitPoints)
                        b.HitPoints=Math.Min(b.MaxHitPoints,b.HitPoints+4);
                }
            }
            int patients=MX("Hospital")?4:1;
            bool medic=MX("Hospital")||MX("Hippocrates")||MX("VIKAngel")||MX("VIKOrderly");
            bool repair=MX("Mechanic")||MX("VIKForge") || (IsMicro && HasConstructionProgram);
            if(!medic && !repair && !MX("VIKNemesis"))return;
            foreach(var p in map.mapPawns.AllPawnsSpawned.Where(p=>p.Faction==Drone.Faction && !p.Dead && p.Position.InHorDistOf(Drone.Position,8)).OrderByDescending(p=>p.health.hediffSet.BleedRateTotal).ToList()){
                if(Energy<.14f)break;
                if(MX("VIKNemesis") && p.GetComp<CompDroneUnit>()!=null) Buff(p,"EA_EyeLink");
                if(p.RaceProps.IsMechanoid && repair){
                    Mend(p,2);
                    var lost=p.health.hediffSet.GetMissingPartsCommonAncestors().FirstOrDefault(h=>h.Part.depth==BodyPartDepth.Outside && h.Part!=p.RaceProps.body.corePart);
                    if(!IsMicro && lost!=null && Spend((ThingDefOf.ComponentIndustrial,1)))p.health.RestorePart(lost.Part);
                }
                if(!medic || patients<=0 || !p.RaceProps.Humanlike)continue;
                var wound=p.health.hediffSet.hediffs.Where(h=>h.TendableNow()).OrderByDescending(h=>h.BleedRate).FirstOrDefault();
                if(wound==null)continue;
                bool med=Spend((ThingDefOf.MedicineIndustrial,1));
                wound.Tended(med?1f:.46f,1f,0);patients--;AddEnergy(-.004f);
            }
        }
    }
}
