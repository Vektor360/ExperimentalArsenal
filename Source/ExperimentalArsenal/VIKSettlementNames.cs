using System;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;

namespace ExperimentalArsenal
{
    [HarmonyPatch(typeof(Game), nameof(Game.FinalizeInit))]
    public static class Patch_LocalizeVIKSettlementNames
    {
        public static void Postfix()
        {
            try
            {
                bool russian=string.Equals(LanguageDatabase.activeLanguage?.folderName,"Russian",StringComparison.OrdinalIgnoreCase);
                Faction faction=Find.FactionManager?.AllFactionsListForReading.FirstOrDefault(f=>f.def?.defName=="EA_VIKFaction");
                if(faction==null)return;
                faction.Name=russian?"Военно-инженерная коалиция":"Military Engineering Coalition";
                string[] ru={"Инженерная станция «Каппа»","Укреплённый узел «Бастион»","Секторный центр «Вектор»","Испытательный комплекс «Сигма»","Опорная база «Эгида»","Промышленный узел № 12"};
                string[] en={"Engineering Station Kappa","Fortified Node Bastion","Vector Sector Center","Sigma Test Complex","Aegis Strongpoint","Industrial Node 12"};
                foreach(Settlement settlement in Find.WorldObjects.Settlements.Where(s=>s.Faction==faction))
                {
                    string name=settlement.Name??string.Empty;
                    bool legacy=name.StartsWith("VIK Sector",StringComparison.OrdinalIgnoreCase)||name.StartsWith("MEC Sector",StringComparison.OrdinalIgnoreCase)
                        ||name.StartsWith("Engineering Station",StringComparison.OrdinalIgnoreCase)||name.StartsWith("Coalition Facility",StringComparison.OrdinalIgnoreCase)
                        ||ru.Contains(name)||en.Contains(name);
                    if(!legacy)continue;
                    int index=Math.Abs(settlement.Tile.GetHashCode())%ru.Length; settlement.Name=russian?ru[index]:en[index];
                }
            }
            catch(Exception ex){Log.Warning("Experimental Arsenal: could not localize saved MEC settlement names: "+ex.Message);}
        }
    }
}
