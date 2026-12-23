using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    // A faction's chosen spectrum colour is saved in existing games.  Returning
    // white here keeps the authored world icon readable in old and new saves.
    [HarmonyPatch(typeof(Faction), nameof(Faction.Color), MethodType.Getter)]
    public static class Patch_VIKFactionReadableColor
    {
        public static void Postfix(Faction __instance, ref Color __result)
        {
            if (__instance?.def?.defName == "EA_VIKFaction")
                __result = Color.white;
        }
    }

    // VIK delegations are deliberately small, but their individual units are
    // expensive. Vanilla point filtering can otherwise leave only the trader.
    [HarmonyPatch(typeof(PawnGroupKindWorker_Trader), "GeneratePawns")]
    public static class Patch_VIKTraderCaravanComposition
    {
        public static void Postfix(PawnGroupMakerParms parms, List<Pawn> outPawns)
        {
            if (parms.faction?.def?.defName != "EA_VIKFaction" || outPawns == null)
                return;

            PawnKindDef security = DefDatabase<PawnKindDef>.GetNamedSilentFail("EA_VIK_Security");
            PawnKindDef carrierKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("EA_VIK_LogisticsDrone");
            PawnKindDef combatKind = DefDatabase<PawnKindDef>.GetNamedSilentFail("EA_VIK_CombatDrone");

            if(!outPawns.Any(p=>p.def.defName=="EA_Drone_VIKAnt"))
                outPawns.Add(PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed("EA_VIKAntDrone"),parms.faction));
            int humanSecurity = outPawns.Count(p => p?.kindDef == security);
            while (security != null && humanSecurity++ < 2)
                outPawns.Add(PawnGenerator.GeneratePawn(security, parms.faction));

            if (combatKind != null && !outPawns.Any(p => p?.kindDef == combatKind))
                outPawns.Add(PawnGenerator.GeneratePawn(combatKind, parms.faction));

            Pawn carrier = outPawns.FirstOrDefault(p => p?.kindDef == carrierKind);
            if (carrier == null && carrierKind != null)
            {
                carrier = PawnGenerator.GeneratePawn(carrierKind, parms.faction);
                outPawns.Add(carrier);
            }

            // Normally the vanilla worker has already generated and distributed
            // the stock. Only create a fallback assortment when every inventory
            // is empty, which also avoids duplicating wares.
            bool hasStock = outPawns.Any(p => p?.inventory?.innerContainer?.Count > 0);
            if (carrier?.inventory != null) carrier.inventory.innerContainer.TryAdd(Fleet.SealedCargo(false));
            if (!hasStock && carrier?.inventory != null)
            {
                TraderKindDef traderDef = parms.traderKind
                    ?? DefDatabase<TraderKindDef>.GetNamedSilentFail("EA_VIK_EngineeringCaravan");
                if (traderDef != null)
                {
                    ThingSetMakerParams stockParms = default;
                    stockParms.traderDef = traderDef;
                    stockParms.tile = parms.tile;
                    stockParms.makingFaction = parms.faction;
                    foreach (Thing thing in ThingSetMakerDefOf.TraderStock.root.Generate(stockParms))
                    {
                        if (!(thing is Pawn))
                            carrier.inventory.innerContainer.TryAdd(thing, true);
                    }
                }
            }
        }
    }
}
