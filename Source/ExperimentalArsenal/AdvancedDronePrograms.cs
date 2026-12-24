using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ExperimentalArsenal
{
    public static class AdvancedDroneProgramUtility
    {
        private const float InterceptRadius = 6.5f;
        private const float MediumInterceptRadius = 10f;

        public static void TickPrograms(CompDroneUnit unit)
        {
            Pawn drone = unit?.Drone;
            if (drone == null || !drone.Spawned || drone.Downed || unit.EmergencyShutdown) return;
            if (unit.HasProgram("EA_DroneProgram_TargetDesignation")) TryDesignate(unit);
            if (unit.HasProgram("EA_DroneProgram_MediumCoordination")) TryDesignate(unit, true);
            if (unit.HasProgram("EA_DroneProgram_VIKFieldDispatcher")) TryDesignate(unit, true, true);
            if (unit.HasProgram("EA_DroneProgram_MobileCharging")) TryTransferCharge(unit);
            if (unit.HasProgram("EA_DroneProgram_MediumCoordination")) TryTransferCharge(unit, true);
            if (unit.HasProgram("EA_DroneProgram_VIKFieldDispatcher")) TryTransferCharge(unit, true, true);
            if (unit.HasProgram("EA_DroneProgram_Evacuation") || unit.HasProgram("EA_DroneProgram_MediumMedicalEvacuation") || unit.HasProgram("EA_DroneProgram_VIKEmergencyMedical")) TryEvacuationSmoke(unit);
        }

        // Projectiles live for a few dozen ticks, so they are checked far more often than other programs.
        public const int InterceptCheckTicks = 5;
        private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Projectile, HashSet<int>> Rolled = new();

        public static void TickInterceptors(CompDroneUnit unit)
        {
            Pawn drone = unit?.Drone;
            if (drone == null || !drone.Spawned || drone.Downed || unit.EmergencyShutdown) return;
            if (unit.HasProgram("EA_DroneProgram_Interceptor")) TryIntercept(unit);
            if (unit.HasProgram("EA_DroneProgram_MediumActiveDefense")) TryIntercept(unit, true);
            if (unit.HasProgram("EA_DroneProgram_VIKUmbrellaDefense")) TryIntercept(unit, true, true);
        }

        private static void TryIntercept(CompDroneUnit unit, bool medium = false, bool vik = false)
        {
            Pawn drone = unit.Drone;
            int tier = vik ? 2 : medium ? 1 : 0;
            int now = Find.TickManager.TicksGame;
            if (unit.Energy < 0.12f || now < unit.nextInterceptTick[tier]) return;
            int rollKey = drone.thingIDNumber * 3 + tier;
            float radius = vik ? 14f : medium ? MediumInterceptRadius : InterceptRadius;
            Projectile projectile = drone.Map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile).OfType<Projectile>()
                .Where(p => p.Spawned && p.Launcher != null && p.Launcher.HostileTo(drone) &&
                            p.Position.DistanceToSquared(drone.Position) <= radius * radius &&
                            !(Rolled.TryGetValue(p, out HashSet<int> done) && done.Contains(rollKey)))
                .OrderBy(p => p.Position.DistanceToSquared(drone.Position)).FirstOrDefault();
            if (projectile == null) return;
            // One roll per projectile, and at most one attempt per second as before.
            Rolled.GetValue(projectile, _ => new HashSet<int>()).Add(rollKey);
            unit.nextInterceptTick[tier] = now + 60;
            if (!Rand.Chance(vik ? 0.92f : medium ? 0.84f : 0.68f)) return;
            Vector3 point = projectile.DrawPos;
            projectile.Destroy(DestroyMode.Vanish);
            unit.AddEnergy(vik ? -0.007f : medium ? -0.009f : -0.012f);
            FleckMaker.ThrowMicroSparks(point, drone.Map);
            FleckMaker.ThrowLightningGlow(point, drone.Map, 0.65f);
            SoundDefOf.EnergyShield_AbsorbDamage.PlayOneShot(new TargetInfo(point.ToIntVec3(), drone.Map));
        }

        private static void TryDesignate(CompDroneUnit unit, bool medium = false, bool vik = false)
        {
            Pawn drone = unit.Drone;
            if ((Find.TickManager.TicksGame / 60) % 3 != drone.thingIDNumber % 3 || unit.Energy < 0.08f) return;
            Pawn target = drone.Map.mapPawns.AllPawnsSpawned
                .Where(p => p != drone && !p.Dead && p.HostileTo(drone) && p.Position.DistanceToSquared(drone.Position) <= (vik ? 3600f : medium ? 2500f : 1225f) &&
                            GenSight.LineOfSight(drone.Position, p.Position, drone.Map))
                .OrderByDescending(p => p.MarketValue).FirstOrDefault();
            if (target == null) return;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("EA_DroneTargetDesignated");
            if (def == null) return;
            Hediff hediff = target.health.hediffSet.GetFirstHediffOfDef(def) ?? target.health.AddHediff(def);
            HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappears != null) disappears.ticksToDisappear = vik ? 900 : medium ? 720 : 420;
            unit.AddEnergy(vik ? -0.0015f : medium ? -0.002f : -0.0025f);
            FleckMaker.ThrowLightningGlow(target.DrawPos, drone.Map, 0.42f);
        }

        private static void TryTransferCharge(CompDroneUnit unit, bool medium = false, bool vik = false)
        {
            Pawn drone = unit.Drone;
            if (unit.Energy < 0.38f) return;
            CompDroneUnit receiver = drone.Map.mapPawns.SpawnedPawnsInFaction(drone.Faction)
                .Select(p => p.GetComp<CompDroneUnit>()).Where(c => c != null && c != unit && c.Linked && c.Energy < 0.65f &&
                            c.Drone.Position.DistanceToSquared(drone.Position) <= (vik ? 64f : medium ? 36f : 9f))
                .OrderBy(c => c.Energy).FirstOrDefault();
            if (receiver == null) return;
            float amount = Mathf.Min(vik ? 0.026f : medium ? 0.020f : 0.012f, Mathf.Min(unit.Energy - 0.35f, 1f - receiver.Energy));
            if (amount <= 0f) return;
            unit.AddEnergy(-amount);
            receiver.AddEnergy(amount * (vik ? 0.97f : medium ? 0.92f : 0.82f));
            FleckMaker.ThrowLightningGlow((drone.DrawPos + receiver.Drone.DrawPos) * 0.5f, drone.Map, 0.34f);
        }

        private static void TryEvacuationSmoke(CompDroneUnit unit)
        {
            Pawn drone = unit.Drone;
            if (drone.CurJobDef != JobDefOf.Rescue || Find.TickManager.TicksGame < unit.nextSmokeTick || unit.Energy < 0.15f) return;
            bool threatened = drone.Map.mapPawns.AllPawnsSpawned.Any(p => p.HostileTo(drone) && !p.Dead && p.Position.DistanceToSquared(drone.Position) <= 225f);
            if (!threatened) return;
            GenExplosion.DoExplosion(drone.Position, drone.Map, 2.4f, DamageDefOf.Smoke, drone, 0);
            unit.AddEnergy(-0.025f);
            unit.nextSmokeTick = Find.TickManager.TicksGame + 600;
        }
    }

    public class Projectile_DroneSuppression : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            base.Impact(hitThing, blockedByShield);
            Pawn pawn = hitThing as Pawn;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("EA_DroneSuppressed");
            if (pawn == null || pawn.Dead || def == null) return;
            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(def) ?? pawn.health.AddHediff(def);
            HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappears != null) disappears.ticksToDisappear = 240;
        }
    }
}
