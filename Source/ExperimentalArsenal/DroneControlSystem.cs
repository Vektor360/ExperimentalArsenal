using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public static class DroneRepairUtility
    {
        public const int SteelCost = 5;

        public static bool IsDrone(Pawn pawn) => pawn?.GetComp<CompDroneUnit>() != null;
        public static List<Hediff_MissingPart> MissingParts(Pawn drone) => drone?.health?.hediffSet?.hediffs.OfType<Hediff_MissingPart>().Where(h => h.Part != null).ToList() ?? new List<Hediff_MissingPart>();
        public static bool Damaged(Pawn drone) => IsDrone(drone) && (MissingParts(drone).Count > 0 || drone.health.hediffSet.hediffs.OfType<Hediff_Injury>().Any(h => h.Severity > 0.01f));

        public static Job TryMakeRepairJob(Pawn worker, Pawn drone, bool forced, out string reason)
        {
            reason = null;
            if (worker == null || drone == null || !Damaged(drone)) { reason = "EA_Drone_NotDamaged".Translate(); return null; }
            drone.GetComp<CompDroneUnit>()?.SetHighFlight(false, false);
            if (!forced && !(drone.GetComp<CompDroneUnit>()?.AutoRepair ?? false)) return null;
            var unlock = DefDatabase<ResearchProjectDef>.GetNamed(drone.def.defName.Contains("VIK") ? "EA_Service" : "EA_Diagnostics");
            if (!unlock.IsFinished) { reason = "Требуется исследование: " + unlock.LabelCap; return null; }
            if (!worker.CanReserveAndReach(drone, PathEndMode.Touch, Danger.Some)) { reason = "NoPath".Translate(); return null; }
            Thing steel = FindResource(worker, ThingDefOf.Steel, SteelCost);
            if (steel == null) { reason = "EA_Drone_NeedSteel".Translate(SteelCost); return null; }
            int missingCount = MissingParts(drone).Count;
            Thing component = missingCount > 0 ? FindResource(worker, ThingDefOf.ComponentIndustrial, missingCount) : null;
            if (missingCount > 0 && component == null) { reason = "EA_Drone_NeedComponents".Translate(missingCount); return null; }
            Job job = JobMaker.MakeJob(DroneControlDefOf.EA_RepairDrone, drone, steel, component ?? LocalTargetInfo.Invalid);
            job.count = missingCount;
            job.playerForced = forced;
            return job;
        }

        private static Thing FindResource(Pawn worker, ThingDef def, int count)
        {
            return GenClosest.ClosestThingReachable(worker.Position, worker.Map, ThingRequest.ForDef(def), PathEndMode.ClosestTouch,
                TraverseParms.For(worker), 9999f, thing => thing.stackCount >= count && !thing.IsForbidden(worker) && worker.CanReserve(thing));
        }

        public static void Restore(Pawn drone)
        {
            foreach (Hediff_MissingPart missing in MissingParts(drone)) drone.health.RestorePart(missing.Part);
            foreach (Hediff_Injury injury in drone.health.hediffSet.hediffs.OfType<Hediff_Injury>().ToList()) drone.health.RemoveHediff(injury);
            drone.health.Notify_HediffChanged(null);
        }
    }

    public class WorkGiver_DroneRepair : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.Pawn);
        public override PathEndMode PathEndMode => PathEndMode.Touch;
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) => t is Pawn drone && DroneRepairUtility.TryMakeRepairJob(pawn, drone, forced, out _) != null;
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => DroneRepairUtility.TryMakeRepairJob(pawn, t as Pawn, forced, out _);
    }

    public class JobDriver_RepairDrone : JobDriver
    {
        private Pawn Drone => TargetThingA as Pawn;
        private Thing Steel => TargetThingB;
        private Thing Component => TargetThingC;
        private int ComponentCost => Math.Max(0, job.count);

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(Drone, job, 1, -1, null, errorOnFailed)) return false;
            if (!pawn.Reserve(Steel, job, 1, DroneRepairUtility.SteelCost, null, errorOnFailed)) return false;
            return ComponentCost <= 0 || pawn.Reserve(Component, job, 1, ComponentCost, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDestroyedOrNull(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch);
            yield return Toils_General.Do(() => TakeResource(Steel, DroneRepairUtility.SteelCost));
            if (ComponentCost > 0)
            {
                this.FailOnDestroyedOrNull(TargetIndex.C);
                yield return Toils_Goto.GotoThing(TargetIndex.C, PathEndMode.ClosestTouch);
                yield return Toils_General.Do(() => TakeResource(Component, ComponentCost));
            }
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil repair = Toils_General.WaitWith(TargetIndex.A, 600, true, true);
            repair.WithProgressBarToilDelay(TargetIndex.A);
            repair.tickAction = delegate
            {
                pawn.rotationTracker.FaceTarget(Drone);
                if (Find.TickManager.TicksGame % 45 == 0) FleckMaker.ThrowMicroSparks(Drone.DrawPos, Drone.Map);
                pawn.skills?.Learn(SkillDefOf.Crafting, 0.08f);
            };
            yield return repair;
            yield return Toils_General.Do(delegate
            {
                if (!ConsumeInventory(ThingDefOf.Steel, DroneRepairUtility.SteelCost) || (ComponentCost > 0 && !ConsumeInventory(ThingDefOf.ComponentIndustrial, ComponentCost)))
                {
                    Messages.Message("EA_Drone_RepairResourcesLost".Translate(), Drone, MessageTypeDefOf.RejectInput, false);
                    return;
                }
                DroneRepairUtility.Restore(Drone);
                FleckMaker.ThrowLightningGlow(Drone.DrawPos, Drone.Map, 0.55f);
                Messages.Message("EA_Drone_Repaired".Translate(Drone.LabelShort), Drone, MessageTypeDefOf.PositiveEvent, false);
            });
        }

        private void TakeResource(Thing source, int count)
        {
            if (source == null || source.Destroyed || count <= 0) return;
            Thing taken = source.stackCount > count ? source.SplitOff(count) : source;
            if (taken.Spawned) taken.DeSpawn();
            if (!pawn.inventory.innerContainer.TryAdd(taken, true)) GenPlace.TryPlaceThing(taken, pawn.Position, pawn.Map, ThingPlaceMode.Near);
        }

        private bool ConsumeInventory(ThingDef def, int count)
        {
            int remaining = count;
            foreach (Thing thing in pawn.inventory.innerContainer.Where(t => t.def == def).ToList())
            {
                int take = Math.Min(remaining, thing.stackCount);
                thing.stackCount -= take;
                remaining -= take;
                if (thing.stackCount <= 0) { pawn.inventory.innerContainer.Remove(thing); thing.Destroy(); }
                if (remaining <= 0) return true;
            }
            return false;
        }
    }

    public class MainTabWindow_EADrones : MainTabWindow
    {
        private Vector2 scroll;
        public override Vector2 RequestedTabSize => new Vector2(1120f, 650f);

        public override void DoWindowContents(Rect rect)
        {
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(10f, 5f, rect.width - 20f, 32f), "EA_Drone_TabTitle".Translate());
            Text.Font = GameFont.Small;
            List<Pawn> drones = Find.CurrentMap?.mapPawns.AllPawnsSpawned.Where(DroneRepairUtility.IsDrone).OrderBy(p => p.GetComp<CompDroneUnit>()?.Controller?.thingIDNumber ?? 0).ThenBy(p => p.LabelShort).ToList() ?? new List<Pawn>();
            Rect header = new Rect(10f, 44f, rect.width - 20f, 30f);
            DrawHeader(header);
            Rect outer = new Rect(10f, 76f, rect.width - 20f, rect.height - 86f);
            Rect view = new Rect(0f, 0f, outer.width - 18f, Math.Max(outer.height, drones.Count * 54f));
            Widgets.BeginScrollView(outer, ref scroll, view);
            for (int i = 0; i < drones.Count; i++) DrawRow(new Rect(0f, i * 54f, view.width, 50f), drones[i], i % 2 == 0);
            Widgets.EndScrollView();
            if (drones.Count == 0) Widgets.Label(new Rect(22f, 100f, rect.width - 44f, 50f), "EA_Drone_TabEmpty".Translate());
        }

        private static void DrawHeader(Rect r)
        {
            Widgets.DrawMenuSection(r);
            Widgets.Label(new Rect(r.x + 8f, r.y + 5f, 195f, 24f), "EA_Drone_ColumnDrone".Translate());
            Widgets.Label(new Rect(r.x + 205f, r.y + 5f, 175f, 24f), "EA_Drone_ColumnCenter".Translate());
            Widgets.Label(new Rect(r.x + 385f, r.y + 5f, 200f, 24f), "EA_Drone_ColumnPrograms".Translate());
            Widgets.Label(new Rect(r.x + 590f, r.y + 5f, 120f, 24f), "EA_Drone_ColumnArea".Translate());
            Widgets.Label(new Rect(r.x + 715f, r.y + 5f, 80f, 24f), "EA_Drone_ColumnEnergy".Translate());
            Widgets.Label(new Rect(r.x + 800f, r.y + 5f, 100f, 24f), "EA_Drone_ColumnIntegrity".Translate());
            Widgets.Label(new Rect(r.x + 905f, r.y + 5f, 72f, 24f), "EA_Drone_ColumnRepair".Translate());
            Widgets.Label(new Rect(r.x + 985f, r.y + 5f, 72f, 24f), "EA_Drone_ColumnCombat".Translate());
        }

        private static void DrawRow(Rect r, Pawn drone, bool alternate)
        {
            Widgets.DrawBoxSolid(r, alternate ? new Color(0.115f, 0.125f, 0.135f) : new Color(0.09f, 0.10f, 0.11f));
            Rect portrait = new Rect(r.x + 4f, r.y + 3f, 44f, 44f);
            GUI.DrawTexture(portrait, PortraitsCache.Get(drone, portrait.size, Rot4.South), ScaleMode.ScaleToFit, true);
            if (Widgets.ButtonText(new Rect(r.x + 52f, r.y + 8f, 145f, 32f), drone.LabelShortCap))
            {
                Find.Selector.ClearSelection(); Find.Selector.Select(drone); CameraJumper.TryJump(drone);
            }
            CompDroneUnit unit = drone.GetComp<CompDroneUnit>();
            string controllerLabel = unit?.Linked == true ? unit.Controller.LabelShortCap.ToString() : "EA_Drone_NoControlCenter".Translate().ToString();
            Widgets.Label(new Rect(r.x + 205f, r.y + 13f, 170f, 24f), controllerLabel);
            string programs = string.Join(" / ", Enumerable.Range(0, unit?.SlotCount ?? 0).Select(i => unit.ProgramAt(i)?.LabelCap.ToString() ?? "-"));
            Widgets.Label(new Rect(r.x + 385f, r.y + 13f, 195f, 24f), programs);
            if (Widgets.ButtonText(new Rect(r.x + 590f, r.y + 9f, 118f, 30f), AreaUtility.AreaAllowedLabel(drone)))
                AreaUtility.MakeAllowedAreaListFloatMenu(area => unit.AssignedArea = area, true, true, drone.Map);
            Widgets.FillableBar(new Rect(r.x + 715f, r.y + 14f, 76f, 20f), unit?.Energy ?? 0f, Gizmo_EADroneEnergy.EnergyBarTexture, BaseContent.BlackTex, true);
            float integrity = drone.health.summaryHealth.SummaryHealthPercent;
            Widgets.FillableBar(new Rect(r.x + 800f, r.y + 14f, 96f, 20f), integrity);
            bool repair = unit?.AutoRepair ?? false;
            Widgets.Checkbox(new Vector2(r.x + 925f, r.y + 12f), ref repair, 24f);
            if (unit != null) unit.AutoRepair = repair;
            bool drafted = drone.Drafted;
            bool enabled = unit?.DirectControlAvailable ?? false;
            GUI.color = enabled ? Color.white : Color.gray;
            Widgets.Checkbox(new Vector2(r.x + 1005f, r.y + 12f), ref drafted, 24f, !enabled);
            GUI.color = Color.white;
            if (enabled && drone.drafter != null && drone.Drafted != drafted)
            {
                drone.drafter.Drafted = drafted;
                if (drafted)
                {
                    unit.NotifyDirectActivity();
                    if (drone.CurJob != null && !drone.CurJob.playerForced) drone.jobs.EndCurrentJob(JobCondition.InterruptForced);
                }
            }
        }
    }

    [DefOf]
    public static class DroneControlDefOf
    {
        public static JobDef EA_RepairDrone;
        static DroneControlDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(DroneControlDefOf)); }
    }
}
