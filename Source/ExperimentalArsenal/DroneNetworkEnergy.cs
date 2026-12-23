using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    [HarmonyPatch(typeof(BiomeDef), nameof(BiomeDef.IsPackAnimalAllowed))]
    public static class Patch_VIKCaravanCarrierBiome
    {
        public static void Postfix(ThingDef pawn, ref bool __result)
        {
            if (pawn?.defName == "EA_Drone_VIKCaravanBison") __result = true;
        }
    }

    [StaticConstructorOnStartup]
    public static class ExperimentalArsenalDronePatches
    {
        static ExperimentalArsenalDronePatches()
        {
            new Harmony("aefa.experimentalarsenal.drones").PatchAll(typeof(ExperimentalArsenalDronePatches).Assembly);
        }
    }

    public static class DroneNetworkUtility
    {
        public const float CenterRadius = 80f;
        public const float RelayRadius = 45f;
        public const float MobileCoordinatorRadius = 35f;

        public static bool InCommandNetwork(CompDroneUnit unit, IntVec3 target)
        {
            if (unit?.Linked != true || !unit.DirectControlAvailable || !target.IsValid) return false;
            Building_DroneControlCenter center = unit.Controller;
            if (center.Map == null || unit.Drone?.Map != center.Map) return false;
            if (!CellCovered(center, unit.Drone.Position) || !CellCovered(center, target)) return false;
            return true;
        }

        public static bool CellCovered(Building_DroneControlCenter center, IntVec3 cell)
        {
            if (center == null || !center.Spawned || !center.Powered) return false;
            if (center.Position.DistanceTo(cell) <= CenterRadius) return true;
            foreach (Building_DroneRelay relay in ConnectedRelays(center))
                if (relay.Position.DistanceTo(cell) <= RelayRadius) return true;
            foreach (Pawn drone in center.Map.mapPawns.AllPawnsSpawned)
            {
                CompDroneUnit unit = drone.GetComp<CompDroneUnit>();
                if (unit?.Operational == true && unit.Energy > .12f && unit.Drone.Faction == center.Faction && unit.RelayRange > 0 && drone.Position.DistanceTo(cell) <= unit.RelayRange) return true;
                bool vikDispatcher = unit?.HasProgram("EA_DroneProgram_VIKFieldDispatcher") == true;
                bool tempestRelay = unit?.Controller == center && drone.def.defName == "EA_Drone_HeavyTempest" && unit.HighFlight;
                if (unit?.Controller != center || (!unit.HasProgram("EA_DroneProgram_MediumCoordination") && !vikDispatcher && !tempestRelay) || unit.Energy <= 0.12f) continue;
                float radius = tempestRelay ? 80f : vikDispatcher ? 65f : drone.def.defName == "EA_Drone_MediumBeacon" ? 45f : MobileCoordinatorRadius;
                if (drone.Position.DistanceTo(cell) <= radius) return true;
            }
            return false;
        }

        public static List<Building_DroneRelay> ConnectedRelays(Building_DroneControlCenter center)
        {
            List<Building_DroneRelay> all = center.Map.listerBuildings.allBuildingsColonist.OfType<Building_DroneRelay>().Where(r => r.Powered).ToList();
            List<Building_DroneRelay> connected = new List<Building_DroneRelay>();
            bool changed;
            do
            {
                changed = false;
                foreach (Building_DroneRelay relay in all)
                {
                    if (connected.Contains(relay)) continue;
                    if (relay.Position.DistanceTo(center.Position) <= CenterRadius || connected.Any(r => r.Position.DistanceTo(relay.Position) <= RelayRadius))
                    {
                        connected.Add(relay);
                        changed = true;
                    }
                }
            } while (changed);
            return connected;
        }
    }

    [HarmonyPatch(typeof(RimWorld.Planet.Caravan), "TickInterval")]
    public static class Patch_HeavyMammothCaravanSolar
    {
        public static void Postfix(RimWorld.Planet.Caravan __instance, int delta)
        {
            foreach (Pawn pawn in __instance.PawnsListForReading)
                pawn.GetComp<CompDroneUnit>()?.TickCaravanSolar(__instance, delta);
        }
    }

    public static class DroneCombatUtility
    {
        public static Verb RangedVerb(Pawn pawn)
        {
            Verb equipped = pawn?.equipment?.Primary?.GetComp<CompEquippable>()?.PrimaryVerb;
            if (equipped != null && !equipped.IsMeleeAttack && equipped.verbProps.range > 1.9f)
                return equipped;
            return pawn?.VerbTracker?.AllVerbs?.FirstOrDefault(v => !v.IsMeleeAttack && v.verbProps.range > 1.9f);
        }
    }

    [HarmonyPatch(typeof(MechanitorUtility), nameof(MechanitorUtility.InMechanitorCommandRange))]
    public static class Patch_DroneCommandRange
    {
        public static bool Prefix(Pawn mech, LocalTargetInfo target, ref bool __result)
        {
            CompDroneUnit unit = mech?.GetComp<CompDroneUnit>();
            if (unit == null) return true;
            __result = DroneNetworkUtility.InCommandNetwork(unit, target.Cell);
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_JobTracker), nameof(Pawn_JobTracker.TryTakeOrderedJob), new[] { typeof(Job), typeof(JobTag?), typeof(bool) })]
    public static class Patch_DroneOrderedJobActivity
    {
        public static void Postfix(Pawn ___pawn, bool __result)
        {
            if (__result) ___pawn?.GetComp<CompDroneUnit>()?.NotifyDirectActivity();
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.TryGetAttackVerb))]
    public static class Patch_DroneAttackVerb
    {
        public static bool Prefix(Pawn __instance, ref Verb __result)
        {
            CompDroneUnit unit = __instance?.GetComp<CompDroneUnit>();
            if (unit == null) return true;
            if (!unit.CanUseWeapon)
            {
                __result = null;
                return false;
            }
            if (!unit.HighFlight) return true;
            __result = DroneCombatUtility.RangedVerb(__instance);
            return false;
        }
    }

    [HarmonyPatch(typeof(Pawn_MeleeVerbs), nameof(Pawn_MeleeVerbs.TryGetMeleeVerb))]
    public static class Patch_HighFlightMeleeTarget
    {
        public static bool Prefix(Thing target, ref Verb __result)
        {
            if (target?.TryGetComp<CompDroneUnit>()?.HighFlight != true) return true;
            __result = null;
            return false;
        }
    }

    public class Building_DroneRelay : Building
    {
        private CompPowerTrader power;
        public bool Powered => (power ?? (power = GetComp<CompPowerTrader>()))?.PowerOn == true;
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            yield return new Command_Action
            {
                defaultLabel = "EA_Drone_ShowNetwork".Translate(),
                defaultDesc = "EA_Drone_ShowNetworkDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/TogglePower", false) ?? BaseContent.BadTex,
                action = delegate { Find.Selector.Select(this); }
            };
        }
        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            GenDraw.DrawRadiusRing(Position, DroneNetworkUtility.RelayRadius, Color.cyan);
        }
    }

    public static class DroneEnergyUtility
    {
        public static Job TryMakeRechargeJob(Pawn pawn, CompDroneUnit unit)
        {
            if (pawn == null || unit == null || !unit.NeedsCharge || pawn.Drafted || pawn.Map == null) return null;
            if (unit.HighFlight) unit.SetHighFlight(false, false);
            Building_DroneCharger charger = pawn.Map.listerBuildings.allBuildingsColonist.OfType<Building_DroneCharger>()
                .Where(c => c.Powered &&
                    (unit.IsLargeChassis ? c is Building_HeavyDroneCharger :
                     unit.IsMediumChassis ? c is Building_MediumDroneCharger : true) &&
                    pawn.CanReserveAndReach(c, PathEndMode.OnCell, Danger.Some))
                .OrderBy(c => c.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
            if (charger == null) return null;
            Job job = JobMaker.MakeJob(DroneEnergyDefOf.EA_RechargeDrone, charger);
            job.expiryInterval = 12000;
            return job;
        }
    }

    public class Building_DroneCharger : Building
    {
        private CompPowerTrader power;
        public bool Powered => (power ?? (power = GetComp<CompPowerTrader>()))?.PowerOn == true;
    }

    public class Building_MediumDroneCharger : Building_DroneCharger { }
    public class Building_HeavyDroneCharger : Building_MediumDroneCharger { }

    public class JobDriver_RechargeDrone : JobDriver
    {
        private Building_DroneCharger Charger => TargetThingA as Building_DroneCharger;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(Charger, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOn(() => Charger == null || !Charger.Powered);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.OnCell);
            Toil charge = ToilMaker.MakeToil("RechargeExperimentalDrone");
            charge.defaultCompleteMode = ToilCompleteMode.Never;
            charge.tickAction = delegate
            {
                CompDroneUnit unit = pawn.GetComp<CompDroneUnit>();
                if (unit == null) { EndJobWith(JobCondition.Incompletable); return; }
                pawn.pather.StopDead();
                pawn.Position = Charger.Position;
                float chargeRate = Charger is Building_HeavyDroneCharger ? 1.65f :
                    Charger is Building_MediumDroneCharger ? 1.35f : 1f;
                unit.AddEnergy(chargeRate / 6250f);
                if (Find.TickManager.TicksGame % 50 == 0) FleckMaker.ThrowMicroSparks(pawn.DrawPos, pawn.Map);
                if (unit.Energy >= 0.999f) EndJobWith(JobCondition.Succeeded);
            };
            charge.WithProgressBar(TargetIndex.A, () => pawn.GetComp<CompDroneUnit>()?.Energy ?? 0f);
            yield return charge;
        }
    }

    [StaticConstructorOnStartup]
    public class Gizmo_EADroneEnergy : Gizmo
    {
        public static readonly Texture2D EnergyBarTexture = SolidColorMaterials.NewSolidColorTexture(new Color(0.15f, 0.8f, 0.95f));
        private readonly CompDroneUnit unit;
        public Gizmo_EADroneEnergy(CompDroneUnit unit) { this.unit = unit; }
        public override float GetWidth(float maxWidth) => 140f;
        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect rect = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), 75f);
            Widgets.DrawWindowBackground(rect);
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 8f, rect.y + 7f, rect.width - 16f, 20f), "EA_Drone_Energy".Translate());
            Rect bar = new Rect(rect.x + 8f, rect.y + 31f, rect.width - 16f, 24f);
            Widgets.FillableBar(bar, unit.Energy, EnergyBarTexture, BaseContent.BlackTex, true);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, unit.Energy.ToStringPercent());
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            return new GizmoResult(GizmoState.Clear);
        }
    }

    [DefOf]
    public static class DroneEnergyDefOf
    {
        public static JobDef EA_RechargeDrone;
        static DroneEnergyDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(DroneEnergyDefOf)); }
    }
}

