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
    public static partial class Fleet
    {
        static bool IsCorporate(DroneProgramDef def)=>def.corporate || def.defName.StartsWith("EA_DroneProgram_VIK");
        static List<DroneProgramDef> stock;
        public static List<DroneProgramDef> CorporateStock => stock ??= DefDatabase<DroneProgramDef>.AllDefs
            .Where(IsCorporate).OrderBy(Rank).ThenBy(p=>p.defName).ToList();
        static int Rank(DroneProgramDef p)=>p.titanProgram?100:p.largeProgram?45:p.mediumProgram?20:0;
        static bool CanOrder(Building_MECAccessTerminal t,DroneProgramDef p)=>IsCorporate(p) &&
            Allowed(t,p.titanProgram?11:p.largeProgram?9:p.mediumProgram?7:5);
        static void MatrixRows(Rect view,Building_MECAccessTerminal terminal,int balance)
        {
            for(int i=0;i<CorporateStock.Count;i++){
                var p=CorporateStock[i];
                float y=(i+8)*72;
                int price=Mathf.RoundToInt(p.moduleDef.BaseMarketValue);
                var line=new Rect(0,y,view.width,68);
                if(i%2==0) Widgets.DrawLightHighlight(line);
                Widgets.ThingIcon(new Rect(6,y+5,56,56),p.moduleDef);
                Text.Font=GameFont.Tiny;
                Widgets.Label(new Rect(70,y+6,view.width-215,34),p.LabelCap);
                Widgets.Label(new Rect(70,y+40,view.width-215,25),T("Репутация ","Reputation ")+Rank(p)+(Rank(p)>=45?T(" • Союз"," • Alliance"):""));
                Text.Font=GameFont.Small;
                TooltipHandler.TipRegion(line,p.description);
                bool enabled=GUI.enabled;
                GUI.enabled=enabled && CanOrder(terminal,p) && balance>=price;
                if(Widgets.ButtonText(new Rect(view.width-143,y+13,138,42),price+" $"))
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(T("Заказать ","Order ")+p.label+" — "+price+" $?",()=>BuyMatrix(terminal,p)));
                GUI.enabled=enabled;
            }
        }
        public static bool BuyMatrix(Building_MECAccessTerminal t,DroneProgramDef p)
        {
            if(!CanOrder(t,p))return false;
            var coins=Payment(t.Map);
            int price=Mathf.RoundToInt(p.moduleDef.BaseMarketValue);
            if(coins.Sum(s=>s.stackCount)<price)return false;
            var module=ThingMaker.MakeThing(p.moduleDef);
            if(!GenPlace.TryPlaceThing(module,t.Position,t.Map,ThingPlaceMode.Near))return false;
            foreach(var stack in coins){
                int n=Math.Min(price,stack.stackCount);
                stack.SplitOff(n).Destroy();
                price-=n;
                if(price==0)break;
            }
            MECReputationUtility.AddReputation(2+Rank(p)/10,p.LabelCap,false);
            Messages.Message(T("Доставлена ","Delivered ")+p.LabelCap,module,MessageTypeDefOf.PositiveEvent);
            return true;
        }
    }

    public partial class CompDroneUnit
    {
        public const string Prefix="EA_DroneProgram_";
        static readonly Dictionary<string,string> Kit=new(){
            ["VIKAnt"]="VIKAntHill VIKMaster VIKEconomy VIKIndustrialCoordinator",
            ["VIKGhost"]="VIKFalcon VIKBoost VIKCapacitor VIKVector",
            ["VIKArchitect"]="VIKGeologist VIKEconomy VIKHeavyLogistics VIKFieldDispatcher",
            ["VIKValkyrie"]="VIKReserve VIKBoost VIKAegis VIKSentinel",
            ["VIKPaladin"]="VIKCapacitor VIKRegen VIKUmbrellaDefense VIKChameleon VIKAngel VIKNemesis",
            ["VIKPrometheus"]="VIKEconomy VIKReserve VIKSymbiont VIKAegis VIKAbsorb VIKReplica",
            ["VIKArk"]="VIKMaster VIKAntHill VIKIndustrialCoordinator VIKHeavyLogistics VIKForge VIKAtlas VIKGenesis VIKCreator",
            ["VIKEye"]="VIKFalcon VIKMarksman VIKFieldDispatcher VIKMirror VIKNemesis VIKOverlord VIKLegion VIKOmni"
        };
        bool factoryLoaded,recovered,reserveSpent,production,swarmOn;
        int learnedTicks,cooldown,replicaUntil,adaptHits,mode,role,copyUntil,decoyUntil,workClock;
        float heat,buffer;
        bool cooling;
        DamageDef adapted;
        DroneProgramDef replica,stolen;
        List<DroneProgramDef> profile=new();
        List<string> queue=new();
        Pawn linkedMate,escort,hijacked;
        public Pawn Mother;
        List<Pawn> micros=new();
        public bool IsMicro=>parent?.def?.defName=="EA_Drone_Micro";
        public bool HasNewMatrix=>programs!=null && programs.Any(p=>p?.matrixId!=null);
        static DroneProgramDef Program(string id)=>DefDatabase<DroneProgramDef>.GetNamed(Prefix+id);
        public bool MX(string id)
        {
            if(programs==null)return false;
            foreach(var p in programs)if(p?.matrixId==id)return true;
            return false;
        }
        static readonly Dictionary<string,string> keys=new();
        static string Key(string id){
            if(!keys.TryGetValue(id,out var name)) keys[id]=name=Prefix+id;
            return name;
        }
        static bool Matches(DroneProgramDef p,string name)
        {
            if(p==null)return false;
            if(p.defName==name)return true;
            if(p.functions==null)return false;
            p.functionKeys??=p.functions.Split(' ').Select(Key).ToArray();
            return Array.IndexOf(p.functionKeys,name)>=0;
        }
        bool MatrixFunction(string name){
            if(programs==null)return false;
            foreach(var p in programs)if(Matches(p,name))return true;
            if(Matches(stolen,name)||Matches(replica,name))return true;
            if(profile!=null)foreach(var p in profile)if(Matches(p,name))return true;
            if(linkedMate?.Spawned==true && linkedMate.Map==Drone.Map && linkedMate.Faction==Drone.Faction && linkedMate.Position.InHorDistOf(Drone.Position,15)){
                var other=linkedMate.GetComp<CompDroneUnit>();
                if(other!=null)for(int i=0;i<other.SmallSlotCount;i++)if(Matches(other.ProgramAt(i),name))return true;
            }
            return false;
        }
        IEnumerable<DroneProgramDef> EffectiveSkills(){
            foreach(var p in programs)if(p!=null)yield return p;
            if(profile!=null)foreach(var p in profile)if(p!=null)yield return p;
            if(stolen!=null)yield return stolen;
            if(replica!=null)yield return replica;
            if(linkedMate?.Spawned==true && linkedMate.GetComp<CompDroneUnit>() is CompDroneUnit mate)
                for(int i=0;i<mate.SmallSlotCount;i++)if(mate.ProgramAt(i) is DroneProgramDef def)yield return def;
        }
        public void EquipFactory()
        {
            if(Drone.Faction?.def.defName!="EA_VIKFaction" || Model==null || !Kit.TryGetValue(Model,out var list))return;
            factoryLoaded=true;
            foreach(var id in list.Split(' ')){
                var p=Program(id);
                for(int i=0;i<SlotCount;i++){
                    if(ProgramAt(i)!=null || !CanInstall(p,i,out _))continue;
                    while(programs.Count<SlotCount)programs.Add(null);
                    programs[i]=p;break;
                }
            }
            swarmOn=true;
        }
        public void RecoverMatrices()
        {
            if(recovered || !factoryLoaded || !Drone.Spawned || IsMicro)return;
            recovered=true;
            var set=Drone.health.hediffSet;
            var bay=Drone.RaceProps.body.AllParts.FirstOrDefault(b=>b.def.defName=="EA_DroneProgramBay");
            float integrity=bay==null ? .5f:Mathf.Clamp01(set.GetPartHealth(bay)/bay.def.GetMaxHealth(Drone));
            foreach(var p in programs){
                if(p?.moduleDef==null || !Rand.Chance(.75f*integrity))continue;
                var module=ThingMaker.MakeThing(p.moduleDef);
                module.HitPoints=Math.Max(1,Mathf.RoundToInt(module.MaxHitPoints*integrity));
                GenPlace.TryPlaceThing(module,Drone.Position,Drone.Map,ThingPlaceMode.Near);
            }
            programs.Clear();
        }
        void ExposeMatrices()
        {
            Scribe_Values.Look(ref factoryLoaded,"mxFactory");Scribe_Values.Look(ref recovered,"mxRecovered");
            Scribe_Values.Look(ref learnedTicks,"mxExperience");Scribe_Values.Look(ref cooldown,"mxCooldown");
            Scribe_Values.Look(ref heat,"mxHeat");Scribe_Values.Look(ref cooling,"mxCooling");
            Scribe_Values.Look(ref buffer,"mxBuffer");Scribe_Values.Look(ref reserveSpent,"mxReserve");
            Scribe_Values.Look(ref workClock,"mxClock");Scribe_Values.Look(ref production,"mxProduction");
            Scribe_Values.Look(ref swarmOn,"mxSwarm");Scribe_Values.Look(ref mode,"mxMode");Scribe_Values.Look(ref role,"mxRole");
            Scribe_Values.Look(ref replicaUntil,"mxReplicaTime");Scribe_Values.Look(ref adaptHits,"mxAdapt");
            Scribe_Values.Look(ref copyUntil,"mxHijack");Scribe_Values.Look(ref decoyUntil,"mxDecoy");
            Scribe_Defs.Look(ref adapted,"mxDamage");Scribe_Defs.Look(ref replica,"mxReplica");Scribe_Defs.Look(ref stolen,"mxPandora");
            Scribe_References.Look(ref linkedMate,"mxMate");Scribe_References.Look(ref escort,"mxEscort");
            Scribe_References.Look(ref hijacked,"mxTarget");Scribe_References.Look(ref Mother,"mxMother");
            Scribe_Collections.Look(ref micros,"mxChildren",LookMode.Reference);
            Scribe_Collections.Look(ref queue,"mxQueue",LookMode.Value);
            Scribe_Collections.Look(ref profile,"mxProfile",LookMode.Def);
            if(Scribe.mode==LoadSaveMode.PostLoadInit){queue??=new();profile??=new();micros??=new();}
        }
        void MatrixChanged(DroneProgramDef old){
            if(old==null)return;
            switch(old.matrixId){
                case "VIKCreator":profile.Clear();break;
                case "VIKPandora":stolen=null;break;
                case "VIKReplica":replica=null;break;
                case "VIKSymbiont":Pair(null);break;
                case "VIKParasite":hijacked=null;break;
                case "VIKSentinel":escort=null;break;
                case "VIKCapacitor":buffer=0;break;
                case "Bastion":case "Colony":Deployed=false;break;
                case "Smith":case "Factory":case "VIKForge":case "VIKGenesis":if(old.matrixId=="Factory")Deployed=false;queue.Clear();break;
            }
            if(!HasNewMatrix){production=swarmOn=false;heat=0;cooling=false;}
            if(micros.Count>SwarmLimit) TrimSwarm();
        }
        string MatrixStatus(){
            if(!HasNewMatrix)return "";
            var s="\n"+T("Нагрев ","Heat ")+Mathf.RoundToInt(heat)+"%"+(cooling?T(" • охлаждение"," • cooling"):"");
            if(SwarmLimit>0)s+="   "+T("Рой ","Swarm ")+micros.Count+"/"+SwarmLimit;
            if(MX("VIKCapacitor"))s+="   +"+buffer.ToStringPercent();
            if(queue.Count>0)s+="\n"+T("Очередь ","Queue ")+queue.Count;
            if(MX("VIKOmni"))s+="   XP +"+Math.Min(5,learnedTicks/15000);
            if(profile.Count>0)s+="\n"+string.Join(", ",profile.Where(p=>p!=null).Select(p=>p.label));
            return s;
        }
        public Job EscortJob(){
            Pawn p=IsMicro?Mother:escort;
            if(p?.Spawned!=true || Drone.Map!=p.Map || Drone.Faction!=p.Faction || Drone.Position.InHorDistOf(p.Position,IsMicro?13:5))return null;
            var j=JobMaker.MakeJob(JobDefOf.Goto,CellFinder.RandomClosewalkCellNear(p.Position,p.Map,3));
            j.expiryInterval=240;return j;
        }
        public bool MatrixDamage(ref DamageInfo hit){
            if(!Drone.Spawned || !hit.Def.harmsHealth || !HasNewMatrix)return false;
            if(MX("VIKChameleon")){
                adaptHits=adapted==hit.Def?Math.Min(5,adaptHits+1):0;adapted=hit.Def;
                hit.SetAmount(hit.Amount*(1f-.09f*adaptHits));
            }
            if(!MX("VIKPhoenix"))return false;
            var part=hit.HitPart??Drone.RaceProps.body.corePart;
            if((part!=Drone.RaceProps.body.corePart || hit.Amount<Drone.health.hediffSet.GetPartHealth(part)) &&
                Drone.health.summaryHealth.SummaryHealthPercent>.24f)return false;
            int slot=programs.FindIndex(p=>p?.matrixId=="VIKPhoenix");
            ReplaceProgram(slot,null);
            foreach(var h in Drone.health.hediffSet.hediffs.OfType<Hediff_Injury>().ToList())h.Heal(h.Severity*.75f);
            AddEnergy(.3f);
            FleckMaker.ThrowLightningGlow(Drone.DrawPos,Drone.Map,2);
            return true;
        }
    }
}
