using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace ExperimentalArsenal
{
    public partial class CompDroneUnit
    {
        private const int VectorCooldownTicks = 1800;
        private const int HarpoonCooldownTicks = 900;
        private const int AegisCooldownTicks = 120000;
        private const int AegisDurationTicks = 180;
        private const float AegisCapacity = 100f;

        private int vectorReadyTick;
        private int harpoonReadyTick;
        private int aegisReadyTick;
        private int aegisUntilTick;
        private float aegisRemaining;
        private int mirageStationaryTicks;
        private int mirageRevealedUntil;
        private IntVec3 mirageLastPosition = IntVec3.Invalid;

        public bool MirageConcealed =>
            HasProgram("EA_DroneProgram_VIKMirage") && Drone?.Spawned == true &&
            Find.TickManager.TicksGame >= mirageRevealedUntil && (Model == "VIKGhost" || mirageStationaryTicks >= 180) &&
            !Drone.Downed && Energy > 0.05f;

        private bool AegisActive => Find.TickManager.TicksGame < aegisUntilTick && aegisRemaining > 0.01f;

        private void ExposeAdaptiveMatrixData()
        {
            Scribe_Values.Look(ref vectorReadyTick, "eaVectorReadyTick");
            Scribe_Values.Look(ref harpoonReadyTick, "eaHarpoonReadyTick");
            Scribe_Values.Look(ref aegisReadyTick, "eaAegisReadyTick");
            Scribe_Values.Look(ref aegisUntilTick, "eaAegisUntilTick");
            Scribe_Values.Look(ref aegisRemaining, "eaAegisRemaining");
            Scribe_Values.Look(ref mirageStationaryTicks, "eaMirageStationaryTicks");
            Scribe_Values.Look(ref mirageRevealedUntil, "eaMirageRevealedUntil");
            Scribe_Values.Look(ref mirageLastPosition, "eaMirageLastPosition");
        }

        private void TickAdaptiveMatrices()
        {
            Pawn drone = Drone;
            int now = Find.TickManager.TicksGame;
            if (HasProgram("EA_DroneProgram_VIKMirage"))
            {
                bool moved = !mirageLastPosition.IsValid || drone.Position != mirageLastPosition ||
                             drone.pather?.MovingNow == true;
                bool acting = drone.CurJob != null &&
                              (drone.CurJobDef == JobDefOf.AttackMelee || drone.CurJobDef == JobDefOf.AttackStatic ||
                               drone.CurJobDef.defName.IndexOf("Hunt", StringComparison.OrdinalIgnoreCase) >= 0);
                if (moved || acting)
                {
                    mirageStationaryTicks = 0;
                    if (acting) mirageRevealedUntil = Mathf.Max(mirageRevealedUntil, now + 600);
                }
                else mirageStationaryTicks = Mathf.Min(180, mirageStationaryTicks + 1);
                mirageLastPosition = drone.Position;
                if (MirageConcealed && now % 90 == parent.thingIDNumber % 90)
                    FleckMaker.ThrowLightningGlow(drone.DrawPos, drone.Map, 0.32f);
            }
            else mirageStationaryTicks = 0;

            if (AegisActive && now % 12 == parent.thingIDNumber % 12)
                FleckMaker.ThrowLightningGlow(drone.DrawPos, drone.Map, 1.05f + drone.BodySize * 0.25f);
            if (now >= aegisUntilTick) aegisRemaining = 0f;
        }

        private bool TryAbsorbWithAdaptiveMatrices(ref DamageInfo dinfo, ref bool absorbed)
        {
            Pawn drone = Drone;
            if (absorbed || drone == null || drone.Dead) return absorbed;
            int now = Find.TickManager.TicksGame;

            if (MirageConcealed)
            {
                mirageStationaryTicks = 0;
                mirageRevealedUntil = now + 600;
            }

            if (AegisActive)
            {
                float blocked = Mathf.Min(aegisRemaining, dinfo.Amount);
                aegisRemaining -= blocked;
                if (blocked >= dinfo.Amount - 0.01f) absorbed = true;
                else dinfo.SetAmount(dinfo.Amount - blocked);
                SoundDefOf.EnergyShield_AbsorbDamage.PlayOneShot(new TargetInfo(drone.Position, drone.Map));
                FleckMaker.ThrowLightningGlow(drone.DrawPos, drone.Map, 1.4f);
                if (aegisRemaining <= 0.01f) aegisUntilTick = now;
                return absorbed;
            }

            if (!HasProgram("EA_DroneProgram_VIKAegis") || now < aegisReadyTick) return false;
            float integrity = drone.health?.summaryHealth?.SummaryHealthPercent ?? 1f;
            bool coreHit = dinfo.HitPart != null && dinfo.HitPart == drone.RaceProps.body.corePart &&
                           dinfo.Amount >= drone.health.hediffSet.GetPartHealth(dinfo.HitPart);
            bool likelyFatal = integrity <= 0.24f || dinfo.Amount >= 45f || coreHit;
            if (!likelyFatal) return false;

            absorbed = true;
            aegisReadyTick = now + AegisCooldownTicks;
            aegisUntilTick = now + AegisDurationTicks;
            aegisRemaining = AegisCapacity;
            AddEnergy(-0.25f);
            SoundDefOf.EnergyShield_AbsorbDamage.PlayOneShot(new TargetInfo(drone.Position, drone.Map));
            FleckMaker.ThrowLightningGlow(drone.DrawPos, drone.Map, 1.8f);
            MoteMaker.ThrowText(drone.DrawPos, drone.Map, "EA_Drone_AegisTriggered".Translate(), 3.1f);
            return true;
        }

        private void DrawAdaptiveMatrixEffects()
        {
            if (Drone?.Spawned != true) return;
            if (AegisActive && Find.Selector.IsSelected(Drone))
                GenDraw.DrawRadiusRing(Drone.Position, 1.15f + Drone.BodySize * 0.2f, Color.cyan);
            else if (MirageConcealed && Find.Selector.IsSelected(Drone))
                GenDraw.DrawRadiusRing(Drone.Position, 0.72f + Drone.BodySize * 0.15f, new Color(0.25f, 0.9f, 0.95f, 0.55f));
        }

        private string AdaptiveMatrixInspectString()
        {
            int now = Find.TickManager?.TicksGame ?? 0;
            string result = string.Empty;
            if (HasProgram("EA_DroneProgram_VIKMirage"))
                result += "\n" + (MirageConcealed ? "EA_Drone_MirageConcealed".Translate() : "EA_Drone_MirageVisible".Translate());
            if (HasProgram("EA_DroneProgram_VIKAegis"))
            {
                string state = AegisActive
                    ? "EA_Drone_AegisActive".Translate(Mathf.CeilToInt(aegisRemaining))
                    : now >= aegisReadyTick ? "EA_Drone_AegisReady".Translate()
                    : "EA_Drone_AegisCooldown".Translate((aegisReadyTick - now).ToStringTicksToPeriod());
                result += "\n" + state;
            }
            return result;
        }

        private IEnumerable<Gizmo> AdaptiveMatrixGizmos()
        {
            if (HasProgram("EA_DroneProgram_VIKVector"))
            {
                Command_Action vector = new Command_Action
                {
                    defaultLabel = "EA_Drone_VectorCommand".Translate(),
                    defaultDesc = "EA_Drone_VectorCommandDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("Things/Item/Resource/EA_DroneProgram_VIKVector", false) ?? BaseContent.BadTex,
                    action = BeginVectorTargeting
                };
                DisableSpecialCommand(vector, vectorReadyTick, 0.15f);
                yield return vector;
            }
            if (HasProgram("EA_DroneProgram_VIKHarpoon"))
            {
                Command_Action harpoon = new Command_Action
                {
                    defaultLabel = "EA_Drone_HarpoonCommand".Translate(),
                    defaultDesc = "EA_Drone_HarpoonCommandDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("Things/Item/Resource/EA_DroneProgram_VIKHarpoon", false) ?? BaseContent.BadTex,
                    action = BeginHarpoonTargeting
                };
                DisableSpecialCommand(harpoon, harpoonReadyTick, 0.10f);
                yield return harpoon;
            }
        }

        private void DisableSpecialCommand(Command_Action command, int readyTick, float requiredEnergy)
        {
            int now = Find.TickManager.TicksGame;
            if (!DirectControlAvailable || !(Drone?.Drafted ?? false))
                command.Disable("EA_Drone_DirectControlRequired".Translate());
            else if (now < readyTick)
                command.Disable("EA_Drone_SpecialCooldown".Translate((readyTick - now).ToStringTicksToPeriod()));
            else if (Energy < requiredEnergy)
                command.Disable("EA_Drone_SpecialLowEnergy".Translate(requiredEnergy.ToStringPercent()));
        }

        private void BeginVectorTargeting()
        {
            Pawn drone = Drone;
            if (drone?.Spawned != true) return;
            float range = IsAirDrone ? 28f : 14f;
            TargetingParameters parms = TargetingParameters.ForCell();
            Find.Targeter.BeginTargeting(parms, target => TryVectorJump(target.Cell, range), null, null,
                ContentFinder<Texture2D>.Get("Things/Item/Resource/EA_DroneProgram_VIKVector", false));
        }

        private void TryVectorJump(IntVec3 cell, float range)
        {
            Pawn drone = Drone;
            Map map = drone?.Map;
            if (drone?.Spawned != true || !cell.InBounds(map) || drone.Position.DistanceTo(cell) > range ||
                drone.Position.DistanceTo(cell) < 2f || !cell.Standable(map) || cell.GetFirstPawn(map) != null ||
                map.roofGrid.Roofed(cell))
            {
                Messages.Message("EA_Drone_VectorInvalidTarget".Translate(range.ToString("0")), drone, MessageTypeDefOf.RejectInput, false);
                return;
            }
            Vector3 start = drone.DrawPos;
            drone.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            drone.pather?.StopDead();
            drone.Position = cell;
            drone.Notify_Teleported(false, false);
            AddEnergy(-0.15f);
            vectorReadyTick = Find.TickManager.TicksGame + VectorCooldownTicks;
            mirageRevealedUntil = Find.TickManager.TicksGame + 600;
            mirageStationaryTicks = 0;
            FleckMaker.ThrowMicroSparks(start, map);
            FleckMaker.ThrowMicroSparks(drone.DrawPos, map);
            FleckMaker.ThrowLightningGlow(drone.DrawPos, map, 0.85f);
            drone.stances?.stunner?.StunFor(60, drone, false, false);
            NotifyDirectActivity();
        }

        private void BeginHarpoonTargeting()
        {
            Pawn drone = Drone;
            if (drone?.Spawned != true) return;
            TargetingParameters parms = TargetingParameters.ForAttackAny();
            parms.canTargetBuildings = false;
            parms.canTargetLocations = false;
            Find.Targeter.BeginTargeting(parms, target => TryHarpoon(target.Pawn), null, null,
                ContentFinder<Texture2D>.Get("Things/Item/Resource/EA_DroneProgram_VIKHarpoon", false));
        }

        private void TryHarpoon(Pawn target)
        {
            Pawn drone = Drone;
            Map map = drone?.Map;
            if (target == null || target.DestroyedOrNull() || !target.Spawned || !target.HostileTo(drone) ||
                target.Position.DistanceTo(drone.Position) > 15f || target.Position.DistanceTo(drone.Position) < 2f ||
                target.RaceProps.baseBodySize > 1.5f || target.GetComp<CompDroneUnit>()?.HighFlight == true ||
                !GenSight.LineOfSight(drone.Position, target.Position, map))
            {
                Messages.Message("EA_Drone_HarpoonInvalidTarget".Translate(), drone, MessageTypeDefOf.RejectInput, false);
                return;
            }
            IntVec3 destination = GenAdj.CellsAdjacent8Way(drone)
                .Where(c => c.InBounds(map) && c.Standable(map) && c.GetFirstPawn(map) == null)
                .OrderBy(c => c.DistanceToSquared(target.Position)).FirstOrDefault();
            if (!destination.IsValid)
            {
                Messages.Message("EA_Drone_HarpoonNoLandingCell".Translate(), drone, MessageTypeDefOf.RejectInput, false);
                return;
            }
            Vector3 from = target.DrawPos;
            Vector3 to = destination.ToVector3Shifted();
            target.jobs?.EndCurrentJob(JobCondition.InterruptForced);
            target.pather?.StopDead();
            target.Position = destination;
            target.Notify_Teleported(false, false);
            for (int i = 1; i <= 7; i++)
                FleckMaker.ThrowMicroSparks(Vector3.Lerp(from, to, i / 8f), map);
            harpoonReadyTick = Find.TickManager.TicksGame + HarpoonCooldownTicks;
            AddEnergy(-0.10f);
            mirageRevealedUntil = Find.TickManager.TicksGame + 600;
            mirageStationaryTicks = 0;
            target.stances?.stunner?.StunFor(45, drone, false, false);
            NotifyDirectActivity();
        }
    }

    [HarmonyPatch(typeof(Pawn), nameof(Pawn.ThreatDisabled), new[] { typeof(IAttackTargetSearcher) })]
    public static class Patch_VIKMirageThreatDisabled
    {
        public static void Postfix(Pawn __instance, IAttackTargetSearcher disabledFor, ref bool __result)
        {
            if (__result || __instance?.Spawned != true || disabledFor?.Thing?.Spawned != true) return;
            CompDroneUnit unit = __instance.GetComp<CompDroneUnit>();
            if (unit?.MirageConcealed != true) return;
            if (disabledFor.Thing.Position.DistanceTo(__instance.Position) > 6f) __result = true;
        }
    }

    public class Thing_VIKAdaptiveResearchUnlock : Thing
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("EA_VIKAdaptiveMatrices");
            if (project != null && !project.IsFinished)
            {
                Find.ResearchManager.FinishProject(project, true, null);
                Find.LetterStack.ReceiveLetter("EA_VIKAdaptiveResearchUnlockedTitle".Translate(),
                    "EA_VIKAdaptiveResearchUnlockedText".Translate(), LetterDefOf.PositiveEvent);
            }
            Destroy(DestroyMode.Vanish);
        }
    }
}
