using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public enum VIKCombatMode
    {
        Disabled,
        Standard,
        Doctrine
    }

    public enum VIKDoctrineType
    {
        Bastion,
        Lynx,
        Peregrine,
        Corrector
    }

    public class CompProperties_VIKCombatAI : CompProperties
    {
        public VIKDoctrineType doctrine;
        public string weaponDef;
        public float preferredRange = 18f;
        public CompProperties_VIKCombatAI() { compClass = typeof(CompVIKCombatAI); }
    }

    public class CompVIKCombatAI : ThingComp
    {
        private VIKCombatMode mode;
        private Area combatArea;
        private int lastThreatTick = -999999;
        private int nextAllyDisplacementTick;

        public Pawn Drone => parent as Pawn;
        public CompProperties_VIKCombatAI Props => (CompProperties_VIKCombatAI)props;
        public VIKCombatMode Mode => mode;
        public Area CombatArea { get => combatArea; set => combatArea = value; }
        public bool Armed => mode != VIKCombatMode.Disabled;
        public bool ThreatRecentlyActive => Find.TickManager.TicksGame - lastThreatTick < 900;
        public string WeaponDefName => Props.weaponDef;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mode, "eaVIKCombatMode", VIKCombatMode.Disabled);
            Scribe_References.Look(ref combatArea, "eaVIKCombatArea");
            Scribe_Values.Look(ref lastThreatTick, "eaVIKLastThreatTick", -999999);
            Scribe_Values.Look(ref nextAllyDisplacementTick, "eaVIKNextAllyDisplacement", 0);
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (!respawningAfterLoad && Drone?.Faction != null && Drone.Faction != Faction.OfPlayer) mode = VIKCombatMode.Doctrine;
            EnsureWeapon();
        }

        public override void CompTick()
        {
            base.CompTick();
            Pawn drone = Drone;
            if (drone == null || !drone.Spawned || Find.TickManager.TicksGame % 120 != parent.thingIDNumber % 120) return;
            EnsureWeapon();
            bool threat = Armed && VIKCombatPlatformUtility.HostilesFor(drone).Any();
            if (threat) lastThreatTick = Find.TickManager.TicksGame;
            CompDroneUnit unit = drone.GetComp<CompDroneUnit>();
            if (Props.doctrine == VIKDoctrineType.Peregrine && mode == VIKCombatMode.Doctrine && threat)
                unit?.SetHighFlight(true, false);
            else if (Props.doctrine == VIKDoctrineType.Peregrine && !ThreatRecentlyActive)
                unit?.SetHighFlight(false, false);
        }

        public void EnsureWeapon()
        {
            Pawn drone = Drone;
            if (drone?.equipment == null || Props.weaponDef.NullOrEmpty()) return;
            ThingDef wanted = DefDatabase<ThingDef>.GetNamedSilentFail(Props.weaponDef);
            if (wanted == null) return;
            List<ThingWithComps> integrated = drone.equipment.AllEquipmentListForReading
                .Where(e => e.def.defName.StartsWith("EA_Weapon_Drone")).ToList();
            ThingWithComps installed = integrated.FirstOrDefault(e => e.def == wanted);
            foreach (ThingWithComps obsolete in integrated.Where(e => e != installed).ToList())
            {
                drone.equipment.Remove(obsolete);
                if (!obsolete.Destroyed) obsolete.Destroy(DestroyMode.Vanish);
            }
            if (installed == null && drone.equipment.Primary == null)
                drone.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(wanted));
        }

        public void NotifyThreat() => lastThreatTick = Find.TickManager.TicksGame;
        public bool CanDisplaceAlly => Find.TickManager.TicksGame >= nextAllyDisplacementTick;
        public void NotifyAllyDisplaced() => nextAllyDisplacementTick = Find.TickManager.TicksGame + 900;

        public bool CellInCombatArea(IntVec3 cell)
        {
            Area area = combatArea ?? Drone?.Map?.areaManager?.Home;
            return area == null || area.TrueCount == 0 || area[cell];
        }

        public override string CompInspectStringExtra()
        {
            string area = combatArea?.Label ?? "EA_VIKCombatAreaHome".Translate();
            return "EA_VIKCombatModeInspect".Translate(ModeLabel(mode)) + "\n" +
                   "EA_VIKCombatDoctrineInspect".Translate(DoctrineLabel(Props.doctrine)) + "\n" +
                   "EA_VIKCombatAreaInspect".Translate(area);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (Drone?.Faction != Faction.OfPlayer) yield break;
            yield return new Command_Action
            {
                defaultLabel = "EA_VIKCombatModeCommand".Translate(ModeLabel(mode)),
                defaultDesc = "EA_VIKCombatModeCommandDesc".Translate(),
                icon = TexCommand.Attack,
                action = delegate
                {
                    mode = (VIKCombatMode)(((int)mode + 1) % 3);
                    if (mode == VIKCombatMode.Disabled && Drone?.CurJob != null && !Drone.CurJob.playerForced)
                        Drone.jobs.EndCurrentJob(JobCondition.InterruptForced);
                    Messages.Message("EA_VIKCombatModeChanged".Translate(Drone.LabelShort, ModeLabel(mode)), Drone, MessageTypeDefOf.NeutralEvent, false);
                }
            };
            yield return new Command_Action
            {
                defaultLabel = "EA_VIKCombatAreaCommand".Translate(),
                defaultDesc = "EA_VIKCombatAreaCommandDesc".Translate(),
                icon = TexCommand.ForbidOff,
                action = delegate
                {
                    AreaUtility.MakeAllowedAreaListFloatMenu(area => combatArea = area, true, true, Drone.Map);
                }
            };
            yield return new Command_Action
            {
                defaultLabel = "EA_VIKCreateCombatArea".Translate(),
                defaultDesc = "EA_VIKCreateCombatAreaDesc".Translate(),
                icon = TexCommand.ForbidOff,
                action = CreateCombatArea
            };
        }

        private void CreateCombatArea()
        {
            Map map = Drone?.Map;
            if (map == null) return;
            if (!map.areaManager.TryMakeNewAllowed(out Area_Allowed area))
            {
                Messages.Message("EA_VIKCombatAreaLimit".Translate(), MessageTypeDefOf.RejectInput, false);
                return;
            }
            area.SetLabel("EA_VIKCombatAreaDefaultName".Translate());
            combatArea = area;
            Messages.Message("EA_VIKCombatAreaCreated".Translate(), Drone, MessageTypeDefOf.PositiveEvent, false);
        }

        public static string ModeLabel(VIKCombatMode value) => ("EA_VIKCombatMode_" + value).Translate();
        public static string DoctrineLabel(VIKDoctrineType value) => ("EA_VIKDoctrine_" + value).Translate();
    }

    public static class VIKCombatPlatformUtility
    {
        public static IEnumerable<Pawn> HostilesFor(Pawn drone)
        {
            if (drone?.Map == null) return Enumerable.Empty<Pawn>();
            return drone.Map.mapPawns.AllPawnsSpawned.Where(p => p != drone && !p.Dead && !p.Downed && p.HostileTo(drone));
        }

        public static bool IsRetreating(Pawn pawn)
        {
            string duty = pawn?.mindState?.duty?.def?.defName ?? string.Empty;
            string job = pawn?.CurJobDef?.defName ?? string.Empty;
            return duty.IndexOf("Exit", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   duty.IndexOf("Flee", StringComparison.OrdinalIgnoreCase) >= 0 ||
                   job.IndexOf("ExitMap", StringComparison.OrdinalIgnoreCase) >= 0 || pawn?.MentalStateDef == MentalStateDefOf.PanicFlee;
        }

        public static float ThreatScore(Pawn target, VIKDoctrineType doctrine)
        {
            if (target == null) return 0f;
            float score = target.kindDef?.combatPower ?? 30f;
            ThingWithComps weapon = target.equipment?.Primary;
            if (weapon != null) score += weapon.MarketValue * 0.12f + (weapon.def.IsRangedWeapon ? 45f : 12f);
            score += target.GetStatValue(StatDefOf.ArmorRating_Sharp) * 120f;
            if (target.health?.hediffSet?.HasHediff(VIKCombatPlatformDefOf.EA_VIKTargetMarked) == true) score += 350f;
            if (IsRetreating(target)) score += doctrine == VIKDoctrineType.Lynx || doctrine == VIKDoctrineType.Peregrine ? 180f : -120f;
            if (doctrine == VIKDoctrineType.Lynx && weapon != null) score += weapon.MarketValue * 0.24f;
            return score;
        }

        public static Verb RangedVerb(Pawn pawn) => DroneCombatUtility.RangedVerb(pawn);

        public static Job AttackOrApproach(Pawn drone, Pawn target, CompVIKCombatAI ai, float desiredRange, bool restrictToArea)
        {
            Verb verb = RangedVerb(drone);
            if (verb != null && verb.CanHitTarget(target) && DroneNetworkUtility.InCommandNetwork(drone.GetComp<CompDroneUnit>(), target.Position))
                return JobMaker.MakeJob(DroneDefOf.EA_DroneGuardAttack, target);
            IntVec3 cell = BestFireCell(drone, target, ai, desiredRange, restrictToArea, false);
            if (cell.IsValid)
            {
                Job move = JobMaker.MakeJob(JobDefOf.Goto, cell);
                move.expiryInterval = 900;
                return move;
            }
            return null;
        }

        public static IntVec3 BestFireCell(Pawn drone, Pawn target, CompVIKCombatAI ai, float desiredRange, bool restrictToArea, bool lowExposure)
        {
            IEnumerable<IntVec3> cells = GenRadial.RadialCellsAround(target.Position, Mathf.Clamp(desiredRange + 8f, 10f, 34f), true)
                .Where(c => c.InBounds(drone.Map) && c.Standable(drone.Map) &&
                            (!restrictToArea || ai.CellInCombatArea(c)) && drone.CanReach(c, PathEndMode.OnCell, Danger.Some));
            return cells.Take(500).OrderBy(c =>
            {
                float distancePenalty = Mathf.Abs(c.DistanceTo(target.Position) - desiredRange) * 12f;
                float travelPenalty = c.DistanceTo(drone.Position) * 0.8f;
                float exposure = lowExposure ? RangedExposureAt(c, drone) * 180f : 0f;
                float sightPenalty = GenSight.LineOfSight(c, target.Position, drone.Map) ? 0f : 500f;
                return distancePenalty + travelPenalty + exposure + sightPenalty;
            }).DefaultIfEmpty(IntVec3.Invalid).First();
        }

        public static int RangedExposureAt(IntVec3 cell, Pawn drone)
        {
            return HostilesFor(drone).Count(enemy =>
            {
                Verb verb = enemy.equipment?.PrimaryEq?.PrimaryVerb;
                float range = verb?.verbProps?.range ?? 0f;
                return range > 4f && enemy.Position.DistanceTo(cell) <= range && GenSight.LineOfSight(enemy.Position, cell, drone.Map);
            });
        }

        public static int ClusterSize(Pawn target, IEnumerable<Pawn> hostiles) => hostiles.Count(p => p.Position.DistanceTo(target.Position) <= 4.5f);

        public static Job WaitCombat(int ticks = 180)
        {
            Job wait = JobMaker.MakeJob(JobDefOf.Wait_Combat);
            wait.expiryInterval = ticks;
            return wait;
        }
    }

    public class ThinkNode_JobGiver_VIKCombatPlatform : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            CompVIKCombatAI ai = pawn.GetComp<CompVIKCombatAI>();
            CompDroneUnit unit = pawn.GetComp<CompDroneUnit>();
            if (ai == null || unit == null || !unit.Operational || !ai.Armed || pawn.Drafted || pawn.Downed || unit.Energy < 0.12f) return null;
            List<Pawn> hostiles = VIKCombatPlatformUtility.HostilesFor(pawn).ToList();
            if (hostiles.Count == 0) return null;
            ai.NotifyThreat();
            if (ai.Mode == VIKCombatMode.Standard) return StandardCombat(pawn, ai, hostiles);
            switch (ai.Props.doctrine)
            {
                case VIKDoctrineType.Bastion: return BastionDoctrine(pawn, ai, unit, hostiles);
                case VIKDoctrineType.Lynx: return LynxDoctrine(pawn, ai, hostiles);
                case VIKDoctrineType.Peregrine: return PeregrineDoctrine(pawn, ai, unit, hostiles);
                case VIKDoctrineType.Corrector: return CorrectorDoctrine(pawn, ai, unit, hostiles);
                default: return StandardCombat(pawn, ai, hostiles);
            }
        }

        private static Job StandardCombat(Pawn pawn, CompVIKCombatAI ai, List<Pawn> hostiles)
        {
            Pawn target = hostiles.OrderByDescending(p => VIKCombatPlatformUtility.ThreatScore(p, ai.Props.doctrine)).FirstOrDefault();
            return target == null ? null : VIKCombatPlatformUtility.AttackOrApproach(pawn, target, ai, ai.Props.preferredRange, false);
        }

        private static Job BastionDoctrine(Pawn pawn, CompVIKCombatAI ai, CompDroneUnit unit, List<Pawn> hostiles)
        {
            if ((unit.HasMedicProgram || unit.HasEvacuationProgram) && UrgentAlly(pawn) != null) return null;
            Pawn wounded = UrgentAlly(pawn);
            Pawn mainThreat = hostiles.OrderByDescending(p => VIKCombatPlatformUtility.ThreatScore(p, VIKDoctrineType.Bastion)).First();
            if (wounded != null && ai.CanDisplaceAlly)
            {
                IntVec3 oldCell = wounded.Position;
                IntVec3 delta = oldCell - mainThreat.Position;
                IntVec3 back = oldCell + new IntVec3(Math.Sign(delta.x), 0, Math.Sign(delta.z));
                if (back.InBounds(pawn.Map) && back.Standable(pawn.Map) && wounded.CanReach(back, PathEndMode.OnCell, Danger.Some) && ai.CellInCombatArea(back))
                {
                    Job retreat = JobMaker.MakeJob(JobDefOf.Goto, back);
                    retreat.expiryInterval = 420;
                    wounded.jobs.TryTakeOrderedJob(retreat, JobTag.Misc);
                    ai.NotifyAllyDisplaced();
                    if (pawn.CanReach(oldCell, PathEndMode.OnCell, Danger.Some)) return JobMaker.MakeJob(JobDefOf.Goto, oldCell);
                }
            }
            if (!ai.CellInCombatArea(pawn.Position))
            {
                IntVec3 hold = VIKCombatPlatformUtility.BestFireCell(pawn, mainThreat, ai, ai.Props.preferredRange, true, false);
                if (hold.IsValid) return JobMaker.MakeJob(JobDefOf.Goto, hold);
            }
            return VIKCombatPlatformUtility.AttackOrApproach(pawn, mainThreat, ai, ai.Props.preferredRange, true) ?? VIKCombatPlatformUtility.WaitCombat();
        }

        private static Job LynxDoctrine(Pawn pawn, CompVIKCombatAI ai, List<Pawn> hostiles)
        {
            Pawn target = hostiles.OrderByDescending(p => VIKCombatPlatformUtility.ThreatScore(p, VIKDoctrineType.Lynx)).First();
            bool damaged = pawn.health.summaryHealth.SummaryHealthPercent <= 0.50f;
            Area line = ai.CombatArea ?? pawn.Map.areaManager.Home;
            bool nearLine = line == null || line.TrueCount == 0 || line.ActiveCells.Any(c => c.DistanceTo(target.Position) <= 4f);
            if (!damaged && nearLine && pawn.CanReach(target, PathEndMode.Touch, Danger.Some) && pawn.Position.DistanceTo(target.Position) <= 12f)
                return JobMaker.MakeJob(JobDefOf.AttackMelee, target);
            return VIKCombatPlatformUtility.AttackOrApproach(pawn, target, ai, damaged ? 23f : 13f, damaged);
        }

        private static Job PeregrineDoctrine(Pawn pawn, CompVIKCombatAI ai, CompDroneUnit unit, List<Pawn> hostiles)
        {
            unit.SetHighFlight(true, false);
            Pawn target = hostiles.OrderByDescending(p => VIKCombatPlatformUtility.ThreatScore(p, VIKDoctrineType.Peregrine)).First();
            int exposure = VIKCombatPlatformUtility.RangedExposureAt(pawn.Position, pawn);
            if (exposure > 1 || pawn.Position.DistanceTo(target.Position) < 10f || pawn.Position.DistanceTo(target.Position) > 25f)
            {
                IntVec3 flank = VIKCombatPlatformUtility.BestFireCell(pawn, target, ai, 18f, false, true);
                if (flank.IsValid && flank != pawn.Position) return JobMaker.MakeJob(JobDefOf.Goto, flank);
            }
            return VIKCombatPlatformUtility.AttackOrApproach(pawn, target, ai, 18f, false) ?? VIKCombatPlatformUtility.WaitCombat(120);
        }

        private static Job CorrectorDoctrine(Pawn pawn, CompVIKCombatAI ai, CompDroneUnit unit, List<Pawn> hostiles)
        {
            if ((unit.HasMedicProgram || unit.HasEvacuationProgram) && UrgentAlly(pawn) != null) return null;
            Pawn target = hostiles.OrderByDescending(p => VIKCombatPlatformUtility.ThreatScore(p, VIKDoctrineType.Corrector) +
                VIKCombatPlatformUtility.ClusterSize(p, hostiles) * 65f).First();
            MarkTarget(target);
            bool armored = target.GetStatValue(StatDefOf.ArmorRating_Sharp) >= 0.55f;
            bool clustered = VIKCombatPlatformUtility.ClusterSize(target, hostiles) >= 3;
            bool exceptionalWeapon = (target.equipment?.Primary?.MarketValue ?? 0f) >= 900f;
            if (!ai.CellInCombatArea(pawn.Position))
            {
                IntVec3 hold = VIKCombatPlatformUtility.BestFireCell(pawn, target, ai, ai.Props.preferredRange, true, false);
                if (hold.IsValid) return JobMaker.MakeJob(JobDefOf.Goto, hold);
            }
            if (armored || clustered || exceptionalWeapon)
                return VIKCombatPlatformUtility.AttackOrApproach(pawn, target, ai, ai.Props.preferredRange, true) ?? VIKCombatPlatformUtility.WaitCombat();
            return VIKCombatPlatformUtility.WaitCombat(240);
        }

        private static Pawn UrgentAlly(Pawn pawn)
        {
            return pawn.Map.mapPawns.FreeColonistsSpawned.Where(p => !p.Dead && p.health.summaryHealth.SummaryHealthPercent < 0.55f &&
                p.Position.DistanceTo(pawn.Position) <= 28f).OrderBy(p => p.health.summaryHealth.SummaryHealthPercent).FirstOrDefault();
        }

        private static void MarkTarget(Pawn target)
        {
            HediffDef def = VIKCombatPlatformDefOf.EA_VIKTargetMarked;
            if (target?.health == null || def == null) return;
            Hediff existing = target.health.hediffSet.GetFirstHediffOfDef(def);
            if (existing == null) target.health.AddHediff(def);
            else if (existing.TryGetComp<HediffComp_Disappears>() is HediffComp_Disappears disappears) disappears.ticksToDisappear = 600;
            if (target.Spawned) FleckMaker.ThrowLightningGlow(target.DrawPos, target.Map, 0.65f);
        }
    }

    public class Thing_VIKResearchUnlock : Thing
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ResearchProjectDef project = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("EA_VIKCombatPlatforms");
            if (project != null && !project.IsFinished)
            {
                Find.ResearchManager.FinishProject(project, true, null);
                Find.LetterStack.ReceiveLetter("EA_VIKCombatResearchUnlockedTitle".Translate(), "EA_VIKCombatResearchUnlockedText".Translate(), LetterDefOf.PositiveEvent);
            }
            Destroy(DestroyMode.Vanish);
        }
    }

    [DefOf]
    public static class VIKCombatPlatformDefOf
    {
        public static HediffDef EA_VIKTargetMarked;
        static VIKCombatPlatformDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(VIKCombatPlatformDefOf)); }
    }
}
