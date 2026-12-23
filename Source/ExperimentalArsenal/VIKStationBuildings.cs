using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public class Building_VIKChargingHub : Building
    {
        private CompPowerTrader power;

        protected override void Tick()
        {
            base.Tick();
            if (Find.TickManager.TicksGame % 30 != thingIDNumber % 30 || Map == null) return;
            power = power ?? GetComp<CompPowerTrader>();
            // Coalition stations have an internal emergency bus. Captured hubs require a live player grid.
            if (Faction == Faction.OfPlayer && power?.PowerOn != true) return;
            foreach (Pawn pawn in Map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == Faction && p.Position.DistanceToSquared(Position) <= 20f))
            {
                CompDroneUnit unit = pawn.GetComp<CompDroneUnit>();
                if (unit == null || unit.Energy >= 0.999f) continue;
                unit.AddEnergy(0.008f);
                if (Find.TickManager.TicksGame % 120 == thingIDNumber % 120)
                    FleckMaker.ThrowMicroSparks(pawn.DrawPos, Map);
            }
        }
    }

    public class Building_VIKHeavySentry : Building_TurretGun
    {
        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            // The generated sprite contains the complete armored mount and barrels.
            Graphic.Draw(drawLoc, Rotation, this);
        }
    }
}
