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
        int now=>Find.TickManager.TicksGame;
        string MatrixWeapon=> MX("Armory") ? (mode==1?"EA_Weapon_DroneMediumSupportGun":"EA_Weapon_DroneMediumAssaultGun") :
            MX("Predator") ? (mode==1?"EA_Weapon_DroneMediumSupportGun":"EA_Weapon_DroneVIKCerberusGun"):null;
        void Pair(Pawn pawn){
            var other=linkedMate?.GetComp<CompDroneUnit>();
            if(other?.linkedMate==Drone){other.linkedMate=null;other.ApplyProgramSkills();}
            linkedMate=pawn;
            if(pawn!=null){
                other=pawn.GetComp<CompDroneUnit>();
                if(other.linkedMate!=null)other.Pair(null);
                other.linkedMate=Drone;other.ApplyProgramSkills();
            }
            ApplyProgramSkills();
        }
        void TickMatrices()
        {
            if(IsMicro){
                if(Drone.IsHashIntervalTick(60)){
                    if(Mother==null || Mother.Destroyed || Mother.Dead || (decoyUntil>0 && now>=decoyUntil)){
                        Drone.Destroy();return;
                    }
                    if(Mother.Spawned && Mother.Map==Drone.Map && Energy<.85f)Mother.GetComp<CompDroneUnit>().Transfer(this);
                    if(decoyUntil==0 && HasConstructionProgram)SupportPulse();
                }
                return;
            }
            if(!Drone.IsHashIntervalTick(120) || (!HasNewMatrix && linkedMate==null))return;
            if(escort!=null && (escort.Dead || escort.Faction!=Drone.Faction))escort=null;
            if(replica!=null && now>=replicaUntil){replica=null;ApplyProgramSkills();}
            if(linkedMate!=null && (linkedMate.Dead || !linkedMate.Spawned || linkedMate.Map!=Drone.Map ||
                linkedMate.Faction!=Drone.Faction || !linkedMate.Position.InHorDistOf(Drone.Position,15)))Pair(null);
            if(!Operational || Drone.Downed)return;
            if(MX("VIKReserve")){
                if(Energy>.97f)reserveSpent=false;
                if(Energy<.08f && !reserveSpent){AddEnergy(.27f);reserveSpent=true;}
            }
            if(MX("VIKCapacitor")){
                if(Energy>.95f && buffer<.60f){float n=Math.Min(.60f-buffer,.009f);AddEnergy(-n);buffer+=n;}
                else if(Energy<.5f && buffer>0){float n=Math.Min(buffer,.02f);buffer-=n;AddEnergy(n);}
            }
            if(linkedMate!=null){
                var mate=linkedMate.GetComp<CompDroneUnit>();
                if(mate!=null && Energy>mate.Energy+.06f)Transfer(mate);
            }
            heat=Math.Min(125,heat);
            if(heat>=100)cooling=true;
            heat=Math.Max(0,heat-(cooling?5f:1.55f));
            if(cooling && heat<=32)cooling=false;
            if(heat>=98)cooling=true;
            if(EmergencyShutdown || cooling)return;
            if(MX("VIKBoost") && Drone.pather.MovingNow)AddEnergy(-.0025f);
            if(MX("VIKOmni") && Drone.CurJob!=null && Drone.CurJobDef!=JobDefOf.Wait && learnedTicks<75000){
                int before=learnedTicks/15000;learnedTicks+=120;
                if(before!=learnedTicks/15000) ApplyProgramSkills();
            }
            if(MX("VIKParasite") && hijacked?.Spawned==true && hijacked.Map==Drone.Map && now<copyUntil && !hijacked.Downed){
                Pawn victim=NearestEnemy(hijacked.Position,18,hijacked);
                if(victim!=null){
                    Job job=JobMaker.MakeJob(JobDefOf.AttackMelee,victim);
                    job.expiryInterval=150;hijacked.jobs.StartJob(job,JobCondition.InterruptForced);
                }
            }
            if(Energy<.12f)return;
            if(MX("Predator")){
                int desired=NearestEnemy(Drone.Position,11)==null?1:0;
                if(mode!=desired){mode=desired;SyncInternalWeapon();}
            }
            if(MX("Bastion") && Deployed || MX("Armory") && mode==2) BatteryFire();
            if(++workClock%5==0){
                SupportPulse();
                if(SwarmLimit>0){
                    TrimSwarm();
                    if(swarmOn && micros.Count<SwarmLimit && (!FactionAutonomous || micros.Count<4))SpawnMicro(role);
                }
            }
            if(workClock>=21){workClock=0;if(production && IsIndustrial)WorkPulse();}
        }
        Pawn NearestEnemy(IntVec3 pos,int radius,Pawn exclude=null)=>Drone.Map.mapPawns.AllPawnsSpawned
            .Where(p=>p!=exclude && !p.Dead && !p.Downed && p.HostileTo(Drone) && p.Position.InHorDistOf(pos,radius)
                && GenSight.LineOfSight(pos,p.Position,Drone.Map)).OrderBy(p=>p.Position.DistanceToSquared(pos)).FirstOrDefault();
        void BatteryFire(){
            bool gun=MX("Armory") && mode==2;
            var target=NearestEnemy(Drone.Position,26);
            if(target==null || gun && !Spend((ThingDefOf.Steel,1)))return;
            var bullet=ThingDef.Named("Bullet_AssaultRifle");
            for(int i=0;i<(gun?6:4);i++){
                var projectile=(Projectile)GenSpawn.Spawn(bullet,Drone.Position,Drone.Map);
                projectile.Launch(Drone,Drone.DrawPos,target,target,ProjectileHitFlags.IntendedTarget,false);
            }
            heat+=12;AddEnergy(-.009f);
        }
        Command_Action ActionFor(string id,string label,Action action){
            var p=Program(id);
            return new Command_Action{defaultLabel=label,defaultDesc=p.description,icon=p.moduleDef.uiIcon,action=action};
        }
        Command_Action Aim(string id,TargetingParameters parms,int range,Func<LocalTargetInfo,bool> act)
        {
            var cmd=ActionFor(id,Program(id).LabelCap,()=>Find.Targeter.BeginTargeting(parms,t=>{
                if(!Drone.Spawned || !Operational || !MX(id) || cooling || Energy<.12f || now<cooldown ||
                    !t.Cell.InBounds(Drone.Map) || !Drone.Position.InHorDistOf(t.Cell,range) || !act(t)){
                    Messages.Message(T("Проверьте цель, дальность и ресурсы.","Check target, range and supplies."),Drone,MessageTypeDefOf.RejectInput,false);
                    return;
                }
                cooldown=Math.Max(cooldown,now+900);AddEnergy(-.055f);heat+=16;
            }));
            if(cooling || now<cooldown || Energy<.12f || Drone.Downed || !Operational)cmd.Disable(T("Нет готовности","Not ready"));
            return cmd;
        }
        public bool Teleport(Thing t,IntVec3 dest){
            if(t==null || !t.Spawned || t.Map!=Drone.Map || !dest.InBounds(Drone.Map) || !dest.Standable(Drone.Map) || dest.Fogged(Drone.Map))return false;
            if(t is Pawn pawn){
                if(pawn.Dead || pawn.InMentalState)return false;
                pawn.Position=dest;pawn.Notify_Teleported(false,false);return true;
            }
            if(t.def.category!=ThingCategory.Item)return false;
            var old=t.Position;t.DeSpawn();
            if(GenPlace.TryPlaceThing(t,dest,Drone.Map,ThingPlaceMode.Near))return true;
            GenSpawn.Spawn(t,old,Drone.Map);return false;
        }
        public IEnumerable<Gizmo> MatrixCommands(){
            if(!HasNewMatrix || !Drone.Spawned || Drone.Faction!=Faction.OfPlayer)yield break;
            if(IsIndustrial){
                yield return new Command_Toggle{defaultLabel=T("Переработка","Production"),defaultDesc=T("Остановите дрон и сложите ресурсы в радиусе 5 клеток. Цикл 2520 тиков.","Stop and place supplies within 5 cells. Cycle 2520 ticks."),icon=Program("Factory").moduleDef.uiIcon,isActive=()=>production,toggleAction=()=>production=!production};
            }
            if(IsWorkshop)yield return ActionFor("Factory",T("Заказы ","Orders ")+queue.Count,()=>{
                var options=new List<FloatMenuOption>();
                var items=new List<string>{"ComponentIndustrial","ComponentSpacer","MedicineIndustrial"};
                if(MX("Factory")||MX("VIKGenesis"))items.AddRange(new[]{"EA_DroneChassis_Ground","EA_DroneChassis_Air"});
                foreach(string id in items)options.Add(new FloatMenuOption("+ "+ThingDef.Named(id).LabelCap+" ×"+queue.Count(x=>x==id),()=>{if(queue.Count<50)queue.Add(id);production=true;}));
                options.Add(new FloatMenuOption(T("Очистить очередь","Clear queue"),()=>queue.Clear()));
                Find.WindowStack.Add(new FloatMenu(options));
            });
            if(SwarmLimit>0){
                yield return new Command_Toggle{defaultLabel=T("Сборка роя","Build swarm"),defaultDesc=T("12 стали и 1 компонент на аппарат в радиусе 5 клеток.","12 steel and 1 component per unit within 5 cells."),icon=Program("Swarm").moduleDef.uiIcon,isActive=()=>swarmOn,toggleAction=()=>swarmOn=!swarmOn};
                if(SwarmLimit>4)yield return ActionFor("Hive",T("Роль роя","Swarm role"),()=>{
                    var roles=T("Боец|Грузчик|Ремонтник|Перехватчик|Разведчик","Combat|Haul|Repair|Intercept|Scout").Split('|');
                    Find.WindowStack.Add(new FloatMenu(roles.Select((s,i)=>new FloatMenuOption((i==role?"✓ ":"")+s,()=>role=i)).ToList()));
                });
            }
            if(MX("Armory"))yield return ActionFor("Armory",T("Вооружение ","Weapons ")+(mode+1),()=>{mode=(mode+1)%3;SyncInternalWeapon();});
            if(MX("Thunder"))yield return Aim("Thunder",TargetingParameters.ForCell(),60,t=>{
                if(t.Cell.Fogged(Drone.Map) || Drone.Position.InHorDistOf(t.Cell,7) || !Spend((ThingDef.Named("Shell_HighExplosive"),1)))return false;
                var shell=(Projectile)GenSpawn.Spawn(ThingDef.Named("Bullet_Shell_HighExplosive"),Drone.Position,Drone.Map);
                shell.Launch(Drone,Drone.DrawPos,t,t,ProjectileHitFlags.IntendedTarget,false);return true;
            });
            if(MX("VIKMole"))yield return Aim("VIKMole",TargetingParameters.ForCell(),18,t=>!IsAirDrone && Teleport(Drone,t.Cell));
            if(MX("VIKMirror")){
                var cmd=ActionFor("VIKMirror",T("Приманки","Decoys"),()=>{
                    SpawnMicro(0,true);SpawnMicro(0,true);AddEnergy(-.06f);cooldown=now+1800;heat+=15;});
                if(now<cooldown || Energy<.1f || !Operational || cooling || Drone.Downed)cmd.Disable(T("Нет готовности","Not ready"));
                yield return cmd;
            }
            if(MX("VIKSentinel"))yield return Aim("VIKSentinel",TargetingParameters.ForPawns(),25,t=>{
                if(t.Pawn==null || t.Pawn==Drone || t.Pawn.Faction!=Drone.Faction)return false;
                escort=t.Pawn;return true;});
            if(MX("VIKSymbiont"))yield return Aim("VIKSymbiont",TargetingParameters.ForPawns(),15,t=>{
                if(t.Pawn==null || t.Pawn==Drone || t.Pawn.Faction!=Drone.Faction || t.Pawn.GetComp<CompDroneUnit>()?.IsMicro!=false)return false;
                Pair(t.Pawn);return true;});
            if(MX("VIKParasite"))yield return Aim("VIKParasite",TargetingParameters.ForPawns(),16,t=>{
                if(t.Pawn==null || !t.Pawn.HostileTo(Drone) || !t.Pawn.RaceProps.IsMechanoid || t.Pawn.Downed)return false;
                hijacked=t.Pawn;copyUntil=now+1800;cooldown=now+1800;return true;});
            var both=new TargetingParameters{canTargetItems=true,canTargetPawns=true,canTargetBuildings=false};
            if(MX("VIKGravity"))yield return Aim("VIKGravity",both,16,t=>t.Thing!=Drone && GenSight.LineOfSight(Drone.Position,t.Cell,Drone.Map) && Teleport(t.Thing,CellFinder.RandomClosewalkCellNear(Drone.Position,Drone.Map,2)));
            if(MX("VIKAtlas"))yield return Aim("VIKAtlas",both,6,t=>{
                if(t.Thing==Drone || t.Thing is Pawn p && (p.Faction!=Drone.Faction || p.GetComp<CompDroneUnit>()==null))return false;
                var dest=Drone.Map.mapPawns.AllPawnsSpawned.FirstOrDefault(q=>q!=Drone && q!=t.Thing && !q.Downed && q.Faction==Drone.Faction && q.GetComp<CompDroneUnit>() is CompDroneUnit mate && mate.Operational && mate.Energy>.12f && mate.MX("VIKAtlas"));
                return dest!=null && Teleport(t.Thing,CellFinder.RandomClosewalkCellNear(dest.Position,Drone.Map,3));});
            if(MX("VIKPandora"))yield return Aim("VIKPandora",both,5,t=>{
                if(t.Thing is not Corpse corpse || !corpse.InnerPawn.RaceProps.IsMechanoid || corpse.InnerPawn.Faction==Drone.Faction)return false;
                stolen=Program(corpse.InnerPawn.BodySize>1.3f?"MediumFireSupport":"Assault");corpse.Destroy();ApplyProgramSkills();return true;});
            if(MX("VIKReplica"))yield return Aim("VIKReplica",TargetingParameters.ForPawns(),12,t=>{
                var u=t.Pawn?.GetComp<CompDroneUnit>();
                if(u==null || u==this || u.IsMicro || u.Drone.Faction!=Drone.Faction)return false;
                var list=u.programs.Where(Copyable).ToList();
                if(list.Count==0)return false;
                replica=list.RandomElement();replicaUntil=now+6000;ApplyProgramSkills();return true;});
            if(MX("VIKCreator"))yield return ActionFor("VIKCreator",T("Собрать профиль","Edit profile"),()=>{
                var list=Drone.Map.listerThings.AllThings.Where(t=>t.def.category==ThingCategory.Item && InReach(t))
                    .Select(t=>t.TryGetComp<CompDroneProgramModule>()?.Program).Where(Copyable).Distinct().Where(p=>!profile.Contains(p)).ToList();
                var options=new List<FloatMenuOption>{new FloatMenuOption(T("Сбросить профиль","Clear profile"),()=>{profile.Clear();ApplyProgramSkills();})};
                if(profile.Count<3)foreach(var p in list)options.Add(new FloatMenuOption(p.LabelCap,()=>{profile.Add(p);ApplyProgramSkills();}));
                Find.WindowStack.Add(new FloatMenu(options));
            });
        }
        static bool Copyable(DroneProgramDef p)=>p!=null && !p.largeProgram && !p.titanProgram &&
            (p.functions!=null || p.matrixId==null && !p.defName.Contains("VIKHarpoon") && !p.defName.Contains("VIKAegis"));
    }
}
