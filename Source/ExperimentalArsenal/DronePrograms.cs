using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public class CompProperties_DroneProgramModule : CompProperties
    {
        public DroneProgramDef program;
        public CompProperties_DroneProgramModule() { compClass = typeof(CompDroneProgramModule); }
    }

    public class CompDroneProgramModule : ThingComp
    {
        public DroneProgramDef Program => ((CompProperties_DroneProgramModule)props).program;
        public override string CompInspectStringExtra() => Program == null ? null : "EA_Drone_ModuleContains".Translate(Program.LabelCap);
    }

    public static class DroneProgramGraphics
    {
        private static readonly Dictionary<DroneProgramDef, Graphic> cache = new Dictionary<DroneProgramDef, Graphic>();

        public static Graphic GraphicFor(DroneProgramDef program)
        {
            if (program == null || program.overlayPath.NullOrEmpty()) return BaseContent.BadGraphic;
            if (!cache.TryGetValue(program, out Graphic graphic))
            {
                graphic = GraphicDatabase.Get<Graphic_Single>(program.overlayPath, ShaderDatabase.Cutout, program.overlaySize, Color.white);
                cache.Add(program, graphic);
            }
            return graphic;
        }

        public static Vector3 SlotOffset(Pawn drone, int slot)
        {
            Rot4 rotation = drone?.Rotation ?? Rot4.South;
            CompDroneUnit unit = drone?.GetComp<CompDroneUnit>();
            int slots = unit?.SlotCount ?? 2;
            bool mediumChassis = unit?.IsMediumChassis == true;
            float spacing = mediumChassis ? 0.34f : (slots >= 3 ? 0.235f : (drone?.def?.defName == "EA_Drone_GroundSmall" ? 0.245f : 0.22f));
            Vector2 local;
            if (slot == 0) local = new Vector2(-spacing, 0.01f);
            else if (slot == 1) local = new Vector2(spacing, 0.01f);
            else local = new Vector2(0f, mediumChassis ? 0.25f : 0.225f);
            if (rotation == Rot4.North) return new Vector3(-local.x, 0f, -local.y);
            if (rotation == Rot4.East) return new Vector3(-local.y, 0f, local.x);
            if (rotation == Rot4.West) return new Vector3(local.y, 0f, -local.x);
            return new Vector3(local.x, 0f, local.y);
        }
    }

    public class Window_DroneProgramming : Window
    {
        private readonly Building_DroneProgrammingCenter center;
        private readonly Pawn drone;
        private int selectedSlot;
        private Vector2 scroll;
        public override Vector2 InitialSize => new Vector2(920f, 620f);

        public Window_DroneProgramming(Building_DroneProgrammingCenter center, Pawn drone)
        {
            this.center = center;
            this.drone = drone;
            doCloseX = true;
            absorbInputAroundWindow = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (center == null || center.Destroyed || drone == null || drone.DestroyedOrNull()) { Close(); return; }
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width, 34f), "EA_Drone_ProgrammingTitle".Translate(drone.LabelShortCap));
            Text.Font = GameFont.Small;

            Rect left = new Rect(0f, 42f, 330f, inRect.height - 42f);
            Rect right = new Rect(344f, 42f, inRect.width - 344f, inRect.height - 42f);
            Widgets.DrawMenuSection(left);
            Widgets.DrawMenuSection(right);
            DrawDrone(left.ContractedBy(12f));
            DrawModules(right.ContractedBy(12f));
        }

        private void DrawDrone(Rect rect)
        {
            Rect portraitRect = new Rect(rect.x + 54f, rect.y + 4f, rect.width - 108f, 132f);
            Texture portrait = PortraitsCache.Get(drone, portraitRect.size, Rot4.South, default(Vector3), 1f, true, true, true, true);
            GUI.DrawTexture(portraitRect, portrait, ScaleMode.ScaleToFit, true);
            CompDroneUnit unit = drone.GetComp<CompDroneUnit>();
            float y = portraitRect.yMax + 8f;
            if (unit?.SlotCount > 5) Text.Font = GameFont.Tiny;
            for (int i = 0; i < (unit?.SlotCount ?? 2); i++)
            {
                DroneProgramDef program = unit?.ProgramAt(i);
                bool mediumSlot = unit?.IsMediumSlot(i) == true;
                bool largeSlot = unit?.IsLargeSlot(i) == true;
                Rect slot = new Rect(rect.x + 8f, y, rect.width - 16f, unit.SlotCount > 5 ? 39f : 54f);
                Widgets.DrawBoxSolid(slot, selectedSlot == i ? new Color(0.19f, 0.34f, 0.38f) : largeSlot ? new Color(0.16f, 0.10f, 0.20f) : mediumSlot ? new Color(0.18f, 0.15f, 0.09f) : new Color(0.12f, 0.14f, 0.16f));
                Widgets.DrawBox(slot, largeSlot ? 4 : mediumSlot ? 3 : 1);
                if (program != null)
                {
                    Texture2D icon = ContentFinder<Texture2D>.Get(program.iconPath, false) ?? BaseContent.BadTex;
                    Widgets.DrawTextureFitted(new Rect(slot.x + 8f, slot.y + 6f, 30f, 30f), icon, 0.92f);
                }
                string slotKey = unit?.IsTitanSlot(i) == true ? "EA_TitanSlot" : largeSlot ? "EA_Drone_LargeProgramSlot" : mediumSlot ? "EA_Drone_MediumProgramSlot" : "EA_Drone_ProgramSlot";
                Widgets.Label(new Rect(slot.x + 58f, slot.y + 1f, slot.width - 68f, 38f), slotKey.Translate(i + 1, program?.LabelCap ?? "EA_Drone_ProgramEmpty".Translate()));
                if (Widgets.ButtonInvisible(slot)) selectedSlot = i;
                if (program != null && Event.current.type == EventType.MouseDown && Event.current.button == 1 && Mouse.IsOver(slot))
                {
                    if (center.RequestRemoval(drone, i, out string reason)) Close();
                    else Messages.Message(reason, center, MessageTypeDefOf.RejectInput, false);
                    Event.current.Use();
                }
                y += unit.SlotCount > 5 ? 41f : 60f;
            }
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 8f, y + 4f, rect.width - 16f, 36f), "EA_Drone_RemoveProgramHint".Translate());
            Text.Font = GameFont.Small;
        }

        private void DrawModules(Rect rect)
        {
            Widgets.Label(new Rect(rect.x, rect.y, rect.width, 28f), "EA_Drone_AvailableModules".Translate(selectedSlot + 1));
            List<Thing> modules = center.AvailableModules().OrderBy(t => t.LabelCap).ToList();
            float viewHeight = Mathf.Max(rect.height - 36f, modules.Count * 82f + 8f);
            Rect outRect = new Rect(rect.x, rect.y + 34f, rect.width, rect.height - 34f);
            Rect view = new Rect(0f, 0f, outRect.width - 18f, viewHeight);
            Widgets.BeginScrollView(outRect, ref scroll, view);
            if (modules.Count == 0) Widgets.Label(new Rect(8f, 8f, view.width - 16f, 60f), "EA_Drone_NoProgramModules".Translate());
            for (int i = 0; i < modules.Count; i++)
            {
                Thing module = modules[i];
                DroneProgramDef program = module.TryGetComp<CompDroneProgramModule>()?.Program;
                Rect card = new Rect(4f, 4f + i * 82f, view.width - 8f, 74f);
                Widgets.DrawBoxSolid(card, i % 2 == 0 ? new Color(0.105f, 0.12f, 0.135f) : new Color(0.125f, 0.14f, 0.155f));
                if (program?.largeProgram == true) Widgets.DrawBox(card, 4);
                else if (program?.mediumProgram == true) Widgets.DrawBox(card, 3);
                Widgets.DrawTextureFitted(new Rect(card.x + 8f, card.y + 6f, 62f, 62f), module.def.uiIcon ?? BaseContent.BadTex, 0.9f);
                Widgets.Label(new Rect(card.x + 80f, card.y + 8f, card.width - 90f, 24f), program?.LabelCap ?? module.LabelCap);
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(card.x + 80f, card.y + 32f, card.width - 90f, 38f), program?.description ?? module.def.description);
                Text.Font = GameFont.Small;
                if (Widgets.ButtonInvisible(card))
                {
                    if (center.RequestInstall(drone, module, selectedSlot, out string reason)) Close();
                    else Messages.Message(reason, center, MessageTypeDefOf.RejectInput, false);
                }
            }
            Widgets.EndScrollView();
        }
    }

    public class WorkGiver_DroneProgramming : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);
        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Building_DroneProgrammingCenter center = t as Building_DroneProgrammingCenter;
            return center != null && center.Faction == pawn.Faction && !center.IsForbidden(pawn) && center.TryGetProgrammingRequest(pawn, out _, out _);
        }
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Building_DroneProgrammingCenter center = (Building_DroneProgrammingCenter)t;
            if (!center.TryGetProgrammingRequest(pawn, out _, out Thing module)) return null;
            Job job = module == null ? JobMaker.MakeJob(DroneDefOf.EA_ProgramDrone, center) : JobMaker.MakeJob(DroneDefOf.EA_ProgramDrone, center, module);
            if (module != null) job.count = 1;
            return job;
        }
    }

    public class JobDriver_ProgramDrone : JobDriver
    {
        private Building_DroneProgrammingCenter Center => TargetThingA as Building_DroneProgrammingCenter;
        private Thing Module => TargetThingB;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            if (!pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed)) return false;
            return Module == null || pawn.Reserve(TargetB, job, 1, 1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOn(() => Center == null || !Center.HasProgrammingRequest || !Center.Powered);
            if (Module != null)
            {
                this.FailOnDestroyedOrNull(TargetIndex.B);
                yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch);
                yield return Toils_Haul.StartCarryThing(TargetIndex.B, false, true);
                yield return Toils_General.Do(delegate
                {
                    Center.NotifyProgrammingModuleCarried(pawn.carryTracker.CarriedThing);
                });
            }
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            Toil waitForDrone = ToilMaker.MakeToil("WaitForDroneAtProgrammingCenter");
            waitForDrone.defaultCompleteMode = ToilCompleteMode.Never;
            waitForDrone.tickAction = delegate
            {
                pawn.rotationTracker.FaceCell(Center.Position);
                if (Center.RequestedDroneReady) ReadyForNextToil();
            };
            yield return waitForDrone;
            Toil program = Toils_General.WaitWith(TargetIndex.A, 420, true, true);
            program.WithProgressBarToilDelay(TargetIndex.A);
            yield return program;
            yield return Toils_General.Do(delegate
            {
                if (!Center.CompleteProgramming())
                    Messages.Message("EA_Drone_ProgrammingFailed".Translate(), Center, MessageTypeDefOf.RejectInput, false);
            });
        }
    }

    public class JobDriver_DroneAwaitProgramming : JobDriver
    {
        private Building_DroneProgrammingCenter Center => TargetThingA as Building_DroneProgrammingCenter;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOn(() => Center == null || !Center.IsRequestedDrone(pawn));
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
            Toil docked = ToilMaker.MakeToil("DroneDockedForProgramming");
            docked.defaultCompleteMode = ToilCompleteMode.Never;
            docked.tickAction = delegate
            {
                pawn.pather.StopDead();
                pawn.rotationTracker.FaceCell(Center.InteractionCell);
            };
            yield return docked;
        }
    }

    public class JobDriver_DroneRangedAttack : JobDriver
    {
        private Thing Target => job.targetA.Thing;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => true;

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedOrNull(TargetIndex.A);
            Toil attack = ToilMaker.MakeToil("ExperimentalDroneRangedAttack");
            attack.defaultCompleteMode = ToilCompleteMode.Never;
            attack.tickAction = delegate
            {
                Thing target = Target;
                CompDroneUnit unit = pawn.GetComp<CompDroneUnit>();
                // Hunt only while the same wild animal is still designated.
                bool hunting = target is Pawn prey && prey.Spawned && prey.Map == pawn.Map &&
                    prey.RaceProps.Animal && prey.Faction == null && !prey.Dead &&
                    unit?.HasProgram("EA_DroneProgram_Hunting") == true && unit.CellAllowed(prey.Position) &&
                    pawn.Map.designationManager.DesignationOn(prey, DesignationDefOf.Hunt) != null;
                if (target == null || target.Destroyed || !target.Spawned || (!hunting && !target.HostileTo(pawn)))
                {
                    EndJobWith(JobCondition.Succeeded);
                    return;
                }
                bool autonomousPlatformAttack = !job.playerForced && (unit?.Operational == true || pawn.GetComp<CompVIKCombatAI>()?.Armed == true);
                if (unit == null || !unit.CanUseWeapon || (!autonomousPlatformAttack && !DroneNetworkUtility.InCommandNetwork(unit, target.Position)))
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                Verb ranged = DroneCombatUtility.RangedVerb(pawn);
                if (ranged == null)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }
                // Finish off a downed animal that is still designated for hunting.
                if (hunting && target is Pawn downedPrey && downedPrey.Downed)
                {
                    if (!pawn.Position.AdjacentTo8WayOrInside(downedPrey.Position))
                    {
                        if (!pawn.CanReach(downedPrey, PathEndMode.Touch, Danger.Some)) EndJobWith(JobCondition.Incompletable);
                        else if (!pawn.pather.Moving) pawn.pather.StartPath(downedPrey, PathEndMode.Touch);
                        return;
                    }
                    pawn.pather.StopDead();
                    downedPrey.Kill(new DamageInfo(DamageDefOf.ExecutionCut, 99999f, 999f, -1f, pawn));
                    downedPrey.Corpse?.SetForbidden(false, false);
                    EndJobWith(JobCondition.Succeeded);
                    return;
                }
                pawn.rotationTracker.FaceTarget(target);
                // Do not restart the warmup or bypass the weapon cooldown on subsequent ticks.
                if (!pawn.stances.FullBodyBusy && !ranged.Bursting && ranged.Available())
                {
                    if (!ranged.CanHitTarget(target))
                    {
                        EndJobWith(JobCondition.Incompletable);
                        return;
                    }
                    ranged.TryStartCastOn(target, false, true, false, false);
                }
            };
            yield return attack;
        }
    }

    public class ThinkNode_JobGiver_DronePrograms : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            CompDroneUnit unit = pawn.GetComp<CompDroneUnit>();
            if (unit == null || !unit.Operational || pawn.Downed) return null;
            // The emergency reserve permits only a trip to a powered charger.
            Job recharge = DroneEnergyUtility.TryMakeRechargeJob(pawn, unit);
            if (recharge != null) return recharge;
            if (unit.EmergencyShutdown)
            {
                Job shutdown = JobMaker.MakeJob(JobDefOf.Wait);
                shutdown.expiryInterval = 600;
                return shutdown;
            }
            if (pawn.Drafted)
            {
                Job combatWait = JobMaker.MakeJob(JobDefOf.Wait);
                combatWait.expiryInterval = 600;
                return combatWait;
            }

            Job escort=unit.EscortJob(); if(escort!=null) return escort;
            if (unit.HasProgram("EA_DroneProgram_Firefighting"))
            {
                Job fire = TryMakeWorkJob(pawn, "FightFires");
                if (fire != null) return fire;
            }
            if (unit.HasProgram("EA_DroneProgram_Guard"))
            {
                Pawn hostile = pawn.Map.mapPawns.AllPawnsSpawned
                    .Where(p => p != pawn && !p.Dead && !p.Downed && unit.CellAllowed(p.Position) && p.HostileTo(pawn) && p.Position.DistanceTo(pawn.Position) <= 24f && GenSight.LineOfSight(pawn.Position, p.Position, pawn.Map))
                    .OrderBy(p => p.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
                if (hostile != null) return AttackJob(hostile);
            }
            if (unit.HasProgram("EA_DroneProgram_Assault") || unit.HasProgram("EA_DroneProgram_Suppression") ||
                unit.HasProgram("EA_DroneProgram_MediumAssault") || unit.HasProgram("EA_DroneProgram_MediumFireSupport") ||
                unit.HasProgram("EA_DroneProgram_VIKCerberus"))
            {
                IEnumerable<Pawn> candidates = pawn.Map.mapPawns.AllPawnsSpawned
                    .Where(p => p != pawn && !p.Dead && !p.Downed && unit.CellAllowed(p.Position) && p.HostileTo(pawn) &&
                                p.Position.DistanceTo(pawn.Position) <= 34f && GenSight.LineOfSight(pawn.Position, p.Position, pawn.Map));
                Pawn hostile = unit.HasProgram("EA_DroneProgram_VIKCerberus")
                    ? candidates.OrderByDescending(p => p.kindDef?.combatPower ?? p.MarketValue).ThenBy(p => p.Position.DistanceToSquared(pawn.Position)).FirstOrDefault()
                    : candidates.OrderBy(p => p.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
                if (hostile != null) return AttackJob(hostile);
            }
            if (unit.HasProgram("EA_DroneProgram_Hunting"))
            {
                Pawn prey = pawn.Map.mapPawns.AllPawnsSpawned
                    .Where(p => p.RaceProps.Animal && p.Faction == null && !p.Dead && unit.CellAllowed(p.Position) && pawn.Map.designationManager.DesignationOn(p, DesignationDefOf.Hunt) != null && pawn.CanReach(p, PathEndMode.Touch, Danger.Some))
                    .OrderBy(p => p.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
                if (prey != null) return AttackJob(prey);
            }
            if (unit.HighFlight)
            {
                Job airborneWait = JobMaker.MakeJob(JobDefOf.Wait);
                airborneWait.expiryInterval = 300;
                return airborneWait;
            }
            if (unit.HasEvacuationProgram)
            {
                Job rescue = TryMakeWorkJob(pawn, "DoctorRescue");
                if (rescue != null) return rescue;
            }
            if (unit.HasMedicProgram)
            {
                Pawn patient = pawn.Map.mapPawns.AllPawnsSpawned
                    .Where(p => p != pawn && !p.Dead && p.Faction == pawn.Faction && unit.CellAllowed(p.Position) &&
                                p.health?.hediffSet?.hediffs.Any(h => h.TendableNow()) == true)
                    .OrderByDescending(p => p.Downed).ThenBy(p => p.Position.DistanceToSquared(pawn.Position)).FirstOrDefault();
                Job fieldTend = TryMakeFieldTendJob(pawn, patient, false);
                if (fieldTend != null) return fieldTend;
                foreach (string giver in new[] { "DoctorTendEmergency", "DoctorTendToHumanlikes", "DoctorTendToAnimals" })
                {
                    Job tend = TryMakeWorkJob(pawn, giver);
                    if (tend != null) return tend;
                }
            }
            if (unit.HasMiningProgram)
            {
                Job mining = TryMakeWorkJob(pawn, "Mine");
                if (mining != null) return mining;
            }
            if (unit.HasAgronomyProgram)
            {
                foreach (string giver in new[] { "GrowerHarvest", "GrowerSow", "PlantsCut" })
                {
                    Job plants = TryMakeWorkJob(pawn, giver);
                    if (plants != null) return plants;
                }
            }
            if (unit.HasCraftingProgram)
            {
                foreach (string giver in new[] { "EA_DoDroneBills", "DoBillsFabricationBench", "DoBillsMachiningTable", "DoBillsMakeWeapons", "DoBillsMakeApparel" })
                {
                    Job crafting = TryMakeWorkJob(pawn, giver);
                    if (crafting != null) return crafting;
                }
            }
            if (unit.HasConstructionProgram)
            {
                if (unit.HasHaulingProgram)
                {
                    foreach (string giver in new[] { "ConstructDeliverResourcesToFrames", "ConstructDeliverResourcesToBlueprints" })
                    {
                        Job delivery = TryMakeWorkJob(pawn, giver);
                        if (delivery != null) return delivery;
                    }
                }
                foreach (string giver in new[] { "Repair", "ConstructFinishFrames" })
                {
                    Job construction = TryMakeWorkJob(pawn, giver);
                    if (construction != null) return construction;
                }
            }
            if (unit.HasHaulingProgram)
            {
                Job hauling = TryMakeWorkJob(pawn, "HaulGeneral");
                if (hauling != null) return hauling;
            }
            if (unit.HasProgram("EA_DroneProgram_Cleaning"))
            {
                Job cleaning = TryMakeWorkJob(pawn, "CleanFilth");
                if (cleaning != null) return cleaning;
            }
            return null;
        }

        public static Job TryMakeFieldTendJob(Pawn doctor, Pawn patient, bool forced)
        {
            if (doctor == null || patient == null || patient.Dead || !patient.Spawned || patient.Faction != doctor.Faction ||
                patient.health?.hediffSet?.hediffs.Any(h => h.TendableNow()) != true ||
                !doctor.CanReach(patient, PathEndMode.Touch, forced ? Danger.Deadly : Danger.Some) || !doctor.CanReserve(patient)) return null;
            Job job = JobMaker.MakeJob(JobDefOf.TendPatient, patient);
            job.count = 1;
            job.playerForced = forced;
            return job;
        }

        private static Job AttackJob(Pawn target)
        {
            Job job = JobMaker.MakeJob(DroneDefOf.EA_DroneGuardAttack, target);
            job.expiryInterval = 900;
            job.checkOverrideOnExpire = true;
            return job;
        }

        public static Job TryMakeWorkJob(Pawn pawn, string workGiverDefName, Thing requestedThing = null, bool forced = false)
        {
            try
            {
                WorkGiverDef def = DefDatabase<WorkGiverDef>.GetNamedSilentFail(workGiverDefName);
                WorkGiver_Scanner scanner = def?.Worker as WorkGiver_Scanner;
                if (scanner == null || scanner.ShouldSkip(pawn, false)) return null;
                IEnumerable<Thing> candidates = scanner.PotentialWorkThingsGlobal(pawn);
                if (candidates == null && !scanner.PotentialWorkThingRequest.IsUndefined)
                    candidates = pawn.Map.listerThings.ThingsMatching(scanner.PotentialWorkThingRequest);
                if (candidates == null) return null;
                CompDroneUnit unit = pawn.GetComp<CompDroneUnit>();
                IEnumerable<Thing> ordered = requestedThing != null ? new[] { requestedThing } : candidates.Where(t => t != null && t.Spawned && (unit == null || unit.CellAllowed(t.Position))).OrderBy(t => t.Position.DistanceToSquared(pawn.Position)).Take(160);
                foreach (Thing thing in ordered)
                    if ((forced || !thing.IsForbidden(pawn)) && scanner.HasJobOnThing(pawn, thing, forced)) return scanner.JobOnThing(pawn, thing, forced);
            }
            catch (Exception exception)
            {
                Log.ErrorOnce("Experimental Arsenal drone work error (" + workGiverDefName + "): " + exception, workGiverDefName.GetHashCode());
            }
            return null;
        }
    }

    [DefOf]
    public static class DroneProgramDefOf
    {
        public static DroneProgramDef EA_DroneProgram_Cleaning;
        public static DroneProgramDef EA_DroneProgram_Hauling;
        public static DroneProgramDef EA_DroneProgram_Construction;
        public static DroneProgramDef EA_DroneProgram_Firefighting;
        public static DroneProgramDef EA_DroneProgram_Guard;
        public static DroneProgramDef EA_DroneProgram_Hunting;
        public static DroneProgramDef EA_DroneProgram_Mining;
        public static DroneProgramDef EA_DroneProgram_PrecisionAssembly;
        public static DroneProgramDef EA_DroneProgram_Agronomy;
        public static DroneProgramDef EA_DroneProgram_Evacuation;
        public static DroneProgramDef EA_DroneProgram_FieldMedic;
        static DroneProgramDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(DroneProgramDefOf)); }
    }
}
