using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using Verse;
using Verse.AI;
using UnityEngine;

namespace ExperimentalArsenal
{
    public partial class CompDroneUnit : IThingHolder
    {
        public string Model => Props.fleetModel;
        public bool Deployed;
        ThingOwner<Pawn> hangar;
        bool feedGrid;
        int supplies=12;
        public bool HangarWorking => !Drone.health.hediffSet.GetMissingPartsCommonAncestors().Any(h=>h.Part.def.defName=="EA_FleetHangar");
        public int Berths => Model switch { "TitanSky" => 6, "VIKArk"=>8,"TitanLeviathan"=>4,_=>0 };
        public float RelayRange => MX("Citadel") || MX("Colony") ? Math.Max(85,BaseRange) : BaseRange;
        float BaseRange => Model switch { "VIKEye"=>10000,"VIKArk"=>110,"TitanSky"=>95,"TitanLeviathan" when Deployed=>70,_=>0 };
        public bool BuiltIn(string program) => Model switch {
            "VIKGhost"=>program=="EA_DroneProgram_VIKMirage",
            "VIKArchitect"=>program=="EA_DroneProgram_MediumEngineering",
            "VIKValkyrie"=>program=="EA_DroneProgram_VIKEmergencyMedical",
            "VIKEye"=>program=="EA_DroneProgram_TargetDesignation",
            "TitanLeviathan" or "VIKArk"=>program=="EA_DroneProgram_Hauling",
            _=>false
        };
        public ThingOwner GetDirectlyHeldThings()=> hangar ??=new ThingOwner<Pawn>(this,false,LookMode.Deep);
        public void GetChildHolders(List<IThingHolder> list)
        {
            if(hangar!=null) ThingOwnerUtility.AppendThingHoldersFromThings(list,hangar);
        }
        void ExposeFleet()
        {
            Scribe_Values.Look(ref Deployed,"eaDeployed");
            Scribe_Values.Look(ref feedGrid,"eaFeedGrid");
            Scribe_Values.Look(ref supplies,"eaMedStock",12);
            if(Berths>0) Scribe_Deep.Look(ref hangar,"eaHangar",this);
        }
        public bool Embark(Pawn p)
        {
            if(Berths==0 || !HangarWorking || p==null || !Drone.Spawned || !p.Spawned || p.Map!=Drone.Map || p.Faction!=Drone.Faction ||
               !p.Position.InHorDistOf(Drone.Position,6) || p.GetComp<CompDroneUnit>()?.ControllerCapacityCost!=1 || p.GetComp<CompDroneUnit>().IsMicro ||
               GetDirectlyHeldThings().Count>=Berths || !GenSight.LineOfSight(Drone.Position,p.Position,Drone.Map)) return false;
            var cell=p.Position;
            p.jobs?.StopAll();
            p.DeSpawn();
            if(hangar.TryAdd(p)) return true;
            GenSpawn.Spawn(p,cell,Drone.Map);
            return false;
        }
        public void Unload(Map map,IntVec3 pos)
        {
            if(map!=null && hangar!=null) hangar.TryDropAll(pos,map,ThingPlaceMode.Near);
        }
        public override void PostDestroy(DestroyMode mode,Map previousMap)
        {
            Unload(previousMap,parent.Position);
            base.PostDestroy(mode,previousMap);
        }
        IEnumerable<Gizmo> FleetCommands()
        {
            if(Model==null || Drone?.Spawned!=true || Drone.Faction!=Faction.OfPlayer) yield break;
            var icon=Drone.def.uiIcon;
            if((Model is "HeavyForge" or "HeavyRhino" or "TitanLeviathan") || MX("Bastion") || MX("Factory") || MX("Colony"))
                yield return new Command_Toggle {defaultLabel=Fleet.T("Развернуть","Deploy"),defaultDesc=Drone.def.description,icon=icon,
                    isActive=()=>Deployed,toggleAction=()=>{Deployed=!Deployed;if(Deployed){Drone.jobs.StopAll();Drone.pather.StopDead();}}};
            if(Model is "HeavyDawn" or "VIKPrometheus" or "VIKArk")
                yield return new Command_Toggle{defaultLabel=Fleet.T("Питать сеть","Feed grid"),defaultDesc=Fleet.T("Передача энергии аккумулятору в пределах 6 клеток.","Supply a battery within 6 cells."),icon=icon,isActive=()=>feedGrid,toggleAction=()=>feedGrid=!feedGrid};
            if(Model=="VIKValkyrie" && supplies<12)
                yield return new Command_Action{defaultLabel=Fleet.T("Пополнить аптечку","Restock medicine"),defaultDesc=Fleet.T("Одна единица медикаментов в радиусе 3 клеток даёт 4 дозы.","One nearby medicine provides four charges."),icon=icon,action=()=>{
                    var med=Drone.Map.listerThings.ThingsOfDef(ThingDefOf.MedicineIndustrial).FirstOrDefault(t=>t.Position.InHorDistOf(Drone.Position,3) && !t.IsForbidden(Faction.OfPlayer));
                    if(med==null){Messages.Message(Fleet.T("Нужны медикаменты рядом","Bring medicine closer"),Drone,MessageTypeDefOf.RejectInput,false);return;}
                    med.SplitOff(1).Destroy();
                    supplies=Math.Min(12,supplies+4);
                }};
            if(Berths==0) yield break;
            yield return new Command_Action{defaultLabel=Fleet.T("Принять ","Embark ")+GetDirectlyHeldThings().Count+"/"+Berths,
                defaultDesc=Fleet.T("Выберите малого дрона в радиусе 6 клеток.","Select a small drone within 6 cells."),icon=icon,
                action=()=>Find.Targeter.BeginTargeting(TargetingParameters.ForPawns(),t=>{
                    if(!Embark(t.Pawn)) Messages.Message(Fleet.T("Приём невозможен","Cannot embark"),Drone,MessageTypeDefOf.RejectInput,false);
                })};
            if(hangar.Count>0) yield return new Command_Action{defaultLabel=Fleet.T("Выпустить","Launch"),defaultDesc=string.Join(", ",hangar.InnerListForReading.Select(p=>p.LabelShort.ToString())),icon=icon,action=()=>Unload(Drone.Map,Drone.Position)};
        }
        public void RhinoArmour(ref DamageInfo hit)
        {
            if(!Drone.Spawned || hit.Instigator?.Map!=Drone.Map) return;
            var offset=hit.Instigator.Position-Drone.Position;
            var dir=Drone.Rotation.FacingCell;
            if((offset.x*dir.x+offset.z*dir.z)>.65f*offset.LengthHorizontal) hit.SetAmount(hit.Amount*.50f);
        }
        void Transfer(CompDroneUnit other)
        {
            if(other==null || other==this || Energy<.22f || other.Energy>=.99f) return;
            float amount=Mathf.Min(.009f,1-other.Energy);
            other.AddEnergy(amount);
            AddEnergy(-amount*1.1f*other.ControllerCapacityCost/ControllerCapacityCost);
        }
        void Grid()
        {
            var battery=Drone.Map.listerBuildings.allBuildingsColonist
                .Where(b=>b.Position.InHorDistOf(Drone.Position,6)).Select(b=>b.GetComp<CompPowerBattery>())
                .FirstOrDefault(b=>b!=null && (feedGrid?b.AmountCanAccept>1:b.StoredEnergy>10));
            if(battery==null) return;
            if(feedGrid && Energy>.30f){
                float watts=Mathf.Min(4,battery.AmountCanAccept);
                battery.AddEnergy(watts);AddEnergy(-watts/1500f);
            } else if(!feedGrid && Model=="HeavyDawn" && Energy<.99f){
                battery.DrawPower(5);AddEnergy(4f/1500f);
            }
        }
        static void Buff(Pawn p,string id)
        {
            var def=DefDatabase<HediffDef>.GetNamed(id);
            var h=p.health.hediffSet.GetFirstHediffOfDef(def) ?? p.health.AddHediff(def);
            h.TryGetComp<HediffComp_Disappears>().ticksToDisappear=160;
        }
        public void FleetTick()
        {
            if(Drone.Downed || EmergencyShutdown || !Operational) Deployed=false;
            if(!Drone.IsHashIntervalTick(120) || Drone.Downed || !Operational) return;
            if(Model is "VIKPrometheus" or "VIKArk") AddEnergy(.018f);
            if(EmergencyShutdown) return;
            if(Model is "HeavyDawn" or "VIKPrometheus" or "VIKArk") Grid();
            if(hangar!=null && hangar.Count>0 && !HangarWorking) Unload(Drone.Map,Drone.Position);
            if(hangar!=null) foreach(var p in hangar) Transfer(p.GetComp<CompDroneUnit>());
            if(Model=="HeavyRhino" && Deployed) Buff(Drone,"EA_RhinoStance");
            if(Model is "HeavyRhino" or "VIKAnt" or "TitanSky") return;
            if(!Deployed && (Model is "TitanLeviathan" or "HeavyForge")) return;
            foreach(var p in Drone.Map.mapPawns.AllPawnsSpawned)
            {
                if(p.Dead || (Model!="VIKEye" && !p.Position.InHorDistOf(Drone.Position,Model=="VIKGhost"?20:9))) continue;
                if(p.Faction!=Drone.Faction){
                    if((Model is "VIKGhost" or "VIKEye") && p.HostileTo(Drone) && p.IsPsychologicallyInvisible())
                        FleckMaker.ThrowLightningGlow(p.DrawPos,p.Map,1.3f);
                    continue;
                }
                var unit=p.GetComp<CompDroneUnit>();
                if(Model=="HeavyForge" && Energy>.15f){Buff(p,"EA_ForgeAssist");AddEnergy(-.0006f);}
                if(Model=="VIKEye" && unit!=null) Buff(p,"EA_EyeLink");
                if(Model=="VIKValkyrie" && p.health.hediffSet.BleedRateTotal>0 && supplies>0){
                    var wound=p.health.hediffSet.hediffs.Where(h=>h.TendableNow()).OrderByDescending(h=>h.BleedRate).FirstOrDefault();
                    if(wound!=null){wound.Tended(.9f,1f,0);supplies--;}
                }
                if(unit==null || unit==this) continue;
                if(Model is "HeavyDawn" or "VIKPrometheus" or "VIKArk" or "TitanLeviathan") Transfer(unit);
                if((Model is "VIKArchitect" or "VIKArk") && Energy>.2f){
                    var injury=p.health.hediffSet.hediffs.OfType<Hediff_Injury>().FirstOrDefault();
                    if(injury!=null){injury.Heal(.8f);AddEnergy(-.004f);}
                }
            }
        }
    }

    // The programmed skills are fixed. Vanilla decay expects a human story tracker.
    [HarmonyPatch(typeof(Pawn_SkillTracker), nameof(Pawn_SkillTracker.SkillsTickInterval))]
    static class FleetFixedSkills
    {
        static bool Prefix(Pawn ___pawn) => ___pawn?.GetComp<CompDroneUnit>() == null;
    }

    [HarmonyPatch(typeof(Pawn_PathFollower),nameof(Pawn_PathFollower.StartPath),new[]{typeof(LocalTargetInfo),typeof(PathEndMode)})]
    static class FleetDeployment
    {
        static bool Prefix(Pawn ___pawn)=>___pawn?.GetComp<CompDroneUnit>()?.Deployed!=true;
    }

    [HarmonyPatch(typeof(Pawn),nameof(Pawn.PreApplyDamage))]
    static class FleetField
    {
        static void Prefix(Pawn __instance,ref DamageInfo dinfo)
        {
            var p=__instance;
            if(!p.Spawned || p.Faction==null || dinfo.Instigator==null || !dinfo.Instigator.HostileTo(p) || dinfo.Def!=DamageDefOf.Bullet) return;
            int n=0;
            foreach(var ally in p.Map.mapPawns.AllPawnsSpawned){
                if(ally.Faction!=p.Faction || ally.Downed || !ally.Position.InHorDistOf(p.Position,8)) continue;
                var u=ally.GetComp<CompDroneUnit>();
                if(u==null || (u.Model!="VIKPaladin" && !u.MX("Fortress") && !u.MX("VIKAngel") && !(u.Deployed && u.MX("Bastion"))) || u.Energy<.12f || !u.Operational) continue;
                u.AddEnergy(-.006f);
                dinfo.SetAmount(dinfo.Amount*.65f);
                FleckMaker.ThrowLightningGlow(p.DrawPos,p.Map,.6f);
                if(++n==2) break;
            }
        }
    }

    [HarmonyPatch(typeof(Pawn),nameof(Pawn.Kill))]
    static class FleetDeath
    {
        static void Prefix(Pawn __instance,out (Map map,IntVec3 pos) __state)
        {
            __state=default;
            if(!__instance.Spawned || __instance.Dead) return;
            var unit=__instance.GetComp<CompDroneUnit>();
            unit?.RecoverMatrices();
            unit?.Unload(__instance.Map,__instance.Position);
            if(unit?.Model=="VIKPrometheus") __state=(__instance.Map,__instance.Position);
        }
        static void Postfix(Pawn __instance,(Map map,IntVec3 pos) __state)
        {
            if(__state.map!=null && __instance.Dead) GenExplosion.DoExplosion(__state.pos,__state.map,3.8f,DamageDefOf.Bomb,__instance,35);
        }
    }
}


