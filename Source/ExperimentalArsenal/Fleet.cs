using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public static partial class Fleet
    {
        public static readonly string[] Models = {
            "HeavyForge","HeavyRhino","HeavyDawn","TitanLeviathan","TitanSky",
            "VIKAnt","VIKGhost","VIKArchitect","VIKValkyrie","VIKPaladin","VIKPrometheus","VIKArk","VIKEye"
        };
        public static string Model(ThingDef chassis)
        {
            const string prefix = "EA_DroneChassis_";
            if (chassis?.defName?.StartsWith(prefix) != true) return null;
            var id = chassis.defName.Substring(prefix.Length);
            return Models.Contains(id) ? id : null;
        }
        public static string T(string ru,string en) =>
            LanguageDatabase.activeLanguage?.folderName?.StartsWith("Russian") == true ? ru : en;
        public static IEnumerable<string> DockModels(ThingDef dock) =>
            (dock.defName == "EA_TitanDock" ? Models.Skip(3).Take(2) :
                new[]{"HeavyBison","HeavyTempest"}.Concat(Models.Take(3))).Select(k=>"EA_DroneChassis_"+k);
        static ThingDef Part(int i) => DefDatabase<ThingDef>.GetNamed("EA_DroneChassis_"+Models[i]);
        public static Thing SealedCargo(bool station)
        {
            int tier = station ? (Rand.Chance(.12f) ? 3 : Rand.RangeInclusive(1,2)) : Rand.RangeInclusive(0,1);
            return ThingMaker.MakeThing(Part(5+2*tier+Rand.RangeInclusive(0,1)));
        }
        public static void Loot(Map map,IntVec3 center)
        {
            var cargo=SealedCargo(true);
            if(GenPlace.TryPlaceThing(cargo,center,map,ThingPlaceMode.Near)) cargo.SetForbidden(true,false);
        }
        static readonly int[] ranks={0,0,20,20,45,45,100,100};
        static bool Allowed(Building_MECAccessTerminal terminal,int index)
        {
            Faction faction=MECReputationUtility.Faction;
            return terminal?.Spawned==true && terminal.Powered && faction!=null && !faction.defeated &&
                !faction.HostileTo(Faction.OfPlayer) && MECReputationUtility.Reputation>=ranks[index-5] &&
                (index<9 || faction.PlayerRelationKind==FactionRelationKind.Ally);
        }
        static List<Thing> Payment(Map map) => map.listerThings.ThingsOfDef(ThingDefOf.Silver)
            .Where(s=>s.Spawned && !s.IsForbidden(Faction.OfPlayer) && s.Position.InAllowedAreaForPayment(map)).ToList();
        static bool InAllowedAreaForPayment(this IntVec3 p,Map map) => p.GetSlotGroup(map)!=null;
        public static void Catalogue(Rect r,Building_MECAccessTerminal terminal,ref Vector2 scroll)
        {
            int balance=Payment(terminal.Map).Sum(s=>s.stackCount);
            Widgets.Label(new Rect(r.x+8,r.y+4,r.width-12,32), T("Корпуса ВИК   •   Серебро на складах ","MEC frames   •   Stored silver ")+balance+
                T("   •   Репутация ","   •   Reputation ")+MECReputationUtility.Reputation);
            var view=new Rect(0,0,r.width-22,(8+CorporateStock.Count)*72);
            Widgets.BeginScrollView(new Rect(r.x,r.y+39,r.width,r.height-42),ref scroll,view);
            for(int i=5;i<Models.Length;i++)
            {
                int index=i;
                var def=Part(i);
                int price=Mathf.RoundToInt(def.BaseMarketValue);
                float y=(i-5)*72;
                Rect line=new Rect(0,y,view.width,68);
                if(i%2==1) Widgets.DrawLightHighlight(line);
                Widgets.ThingIcon(new Rect(6,y+5,56,56),def);
                Widgets.Label(new Rect(74,y+5,view.width-226,30),def.LabelCap);
                Widgets.Label(new Rect(74,y+33,view.width-226,30),T("Репутация ","Reputation ")+ranks[i-5]+(i>=9?T(" • Союз"," • Alliance"):""));
                TooltipHandler.TipRegion(line,def.description);
                bool on=GUI.enabled;
                GUI.enabled=on && Allowed(terminal,i) && balance>=price;
                if(Widgets.ButtonText(new Rect(view.width-143,y+13,138,42),price+" $"))
                    Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(T("Заказать ","Order ")+def.label+" — "+price+" $?",()=>Buy(terminal,index)));
                GUI.enabled=on;
            }
            MatrixRows(view,terminal,balance);
            Widgets.EndScrollView();
        }
        public static bool Buy(Building_MECAccessTerminal terminal,int index)
        {
            if(index<5 || index>=Models.Length || !Allowed(terminal,index)) return false;
            var def=Part(index);
            var stacks=Payment(terminal.Map);
            int price=Mathf.RoundToInt(def.BaseMarketValue);
            if(stacks.Sum(t=>t.stackCount)<price) return false;
            var item=ThingMaker.MakeThing(def);
            item.TryGetComp<CompCorporateSeal>().Locked=false;
            if(!GenPlace.TryPlaceThing(item,terminal.Position,terminal.Map,ThingPlaceMode.Near)) return false;
            foreach(var s in stacks){
                int take=Math.Min(price,s.stackCount);
                s.SplitOff(take).Destroy();
                price-=take;
                if(price==0) break;
            }
            MECReputationUtility.AddReputation(new[]{10,10,15,15,20,20,25,25}[index-5],item.LabelCap,false);
            Messages.Message(T("Доставлен ","Delivered ")+item.Label,item,MessageTypeDefOf.PositiveEvent);
            return true;
        }
    }

    public class CompProperties_CorporateSeal:CompProperties
    {
        public CompProperties_CorporateSeal(){compClass=typeof(CompCorporateSeal);}
    }
    public class CompCorporateSeal:ThingComp
    {
        public bool Locked=true;
        int progress;
        bool requested;
        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref Locked,"eaSeal",true);
            Scribe_Values.Look(ref requested,"eaFlash");
            Scribe_Values.Look(ref progress,"eaProgress");
        }
        public override string CompInspectStringExtra()=>Locked?
            Fleet.T("Блокировка ВИК. Нужен запитанный стенд программирования в радиусе 5 клеток. ","MEC lock. Requires a powered programming bench within 5 cells. ")+progress+"/60":Fleet.T("Блокировка снята","Unlocked");
        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if(!Locked || !parent.Spawned || !parent.Map.IsPlayerHome) yield break;
            yield return new Command_Toggle{defaultLabel=Fleet.T("Перепрошивка","Reflash"),defaultDesc=CompInspectStringExtra(),
                icon=parent.def.uiIcon,isActive=()=>requested,toggleAction=()=>requested=!requested};
        }
        public override void CompTickRare()
        {
            if(!requested || !Locked || !parent.Spawned || !parent.Map.IsPlayerHome) return;
            if(!parent.Map.listerBuildings.allBuildingsColonist.OfType<Building_DroneProgrammingCenter>()
               .Any(b=>b.Position.InHorDistOf(parent.Position,5f) && b.GetComp<CompPowerTrader>()?.PowerOn==true)) return;
            if(++progress<60) return;
            Locked=requested=false;
            Messages.Message(Fleet.T("Перепрошивка завершена. ","Reflash complete. ")+parent.Label,parent,MessageTypeDefOf.PositiveEvent);
        }
    }
}

