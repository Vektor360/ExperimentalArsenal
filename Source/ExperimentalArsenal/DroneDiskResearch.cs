using System.Collections.Generic;
using HarmonyLib;
using RimWorld;
using Verse;

namespace ExperimentalArsenal
{
    public class DroneDiskResearchExtension : DefModExtension { public ResearchProjectDef project; }

    public class Thing_DroneDiskResearchUnlock : Thing
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            var project = def.GetModExtension<DroneDiskResearchExtension>()?.project;
            if(project != null && !project.IsFinished && project.PrerequisitesCompleted)
                Find.ResearchManager.FinishProject(project,false,null);
            else DroneArchives.Register(false);
            Destroy(DestroyMode.Vanish);
        }
    }

    public class DroneArchives : GameComponent
    {
        public int disks, relics;
        public DroneArchives(Game game) {}
        public override void ExposeData()
        {
            Scribe_Values.Look(ref disks,"eaDecodedDisks",0);
            Scribe_Values.Look(ref relics,"eaRecoveredArchives",0);
        }
        public static DroneArchives Active => Current.Game?.GetComponent<DroneArchives>();
        public static void Register(bool relic)
        {
            var a=Active;
            if(a==null)return;
            string msg=relic?"Архивы исчезнувшей корпорации: "+(++a.relics)+" / 5":"Расшифровано носителей ВИК: "+(++a.disks)+" / 16";
            Messages.Message(msg,MessageTypeDefOf.PositiveEvent,false);
        }
        public static readonly Dictionary<string,int> Need = new()
        {
            {"EA_Analysis",1},{"EA_Identity",2},{"EA_Service",4},{"EA_Architecture",7},
            {"EA_VIKAdaptiveMatrices",11},{"EA_VIKCombatPlatforms",16}
        };
        public static bool Done(string id)=>DefDatabase<ResearchProjectDef>.GetNamed(id).IsFinished;
        public static ResearchProjectDef ForFrame(ThingDef frame)
        {
            string key=frame.defName switch {
                "EA_DroneChassis_TitanSky"=>"Sky","EA_DroneChassis_TitanLeviathan"=>"Leviathan",
                "EA_DroneChassis_HeavyTempest" or "EA_DroneChassis_HeavyDawn"=>"HeavyAir",
                _=>"HeavyGround"};
            return DefDatabase<ResearchProjectDef>.GetNamed("EA_"+key);
        }
    }
    public class Thing_ArchiveRecord : ThingWithComps
    {
        public override void SpawnSetup(Map map,bool respawningAfterLoad)
        {
            base.SpawnSetup(map,respawningAfterLoad);
            DroneArchives.Register(def.defName=="EA_RelicRecord");
            Destroy(DestroyMode.Vanish);
        }
    }
    [HarmonyPatch(typeof(ResearchProjectDef),"get_CanStartNow")]
    public static class ArchiveGate
    {
        public static void Postfix(ResearchProjectDef __instance,ref bool __result)
        {
            if(__result && DroneArchives.Need.TryGetValue(__instance.defName,out int n))
                __result=(DroneArchives.Active?.disks??0)>=n;
            if(__result && __instance.GetModExtension<ArchiveLevel>() is ArchiveLevel level)
                __result=(DroneArchives.Active?.relics??0)>=level.count;
        }
    }
    public class ArchiveLevel : DefModExtension {public int count;}
    [HarmonyPatch(typeof(ResearchProjectDef),"get_IsHidden")]
    public static class ArchiveVisibility
    {
        public static void Postfix(ResearchProjectDef __instance,ref bool __result)
        {
            if(__instance.GetModExtension<ArchiveLevel>() is ArchiveLevel level &&
               (DroneArchives.Active?.relics??0)<level.count && !__instance.IsFinished) __result=true;
        }
    }
    [HarmonyPatch(typeof(ResearchProjectDef),nameof(ResearchProjectDef.GetTip))]
    public static class ArchiveTip
    {
        public static void Postfix(ResearchProjectDef __instance,ref string __result)
        {
            if(DroneArchives.Need.TryGetValue(__instance.defName,out int n))
                __result+="\nНосители ВИК в архиве: "+(DroneArchives.Active?.disks??0)+" / "+n;
        }
    }
}
