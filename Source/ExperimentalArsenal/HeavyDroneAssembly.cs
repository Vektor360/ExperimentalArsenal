using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public class Thing_HeavyDroneResearchUnlock : ThingWithComps
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            ResearchProjectDef research = DefDatabase<ResearchProjectDef>.GetNamedSilentFail("EA_HeavyDronePlatforms");
            if (research != null && !research.IsFinished && research.PrerequisitesCompleted)
                Find.ResearchManager.FinishProject(research, false, null);
            Destroy(DestroyMode.Vanish);
        }
    }

    public class HeavyDroneAssemblyExtension : DefModExtension
    {
        public int assemblyTicks = 180000;
    }

    public class Building_HeavyDroneAssemblyDock : Building, IThingHolder, IAssemblyIntake
    {
        private ThingOwner<Thing> resources;
        private ThingDef project;
        private int workDone;
        private int nextEffectTick;

        public Building_HeavyDroneAssemblyDock()
        {
            resources = new ThingOwner<Thing>(this);
        }

        public bool HasProject => project != null;
        public bool ReadyToAssemble => HasProject && MissingRequirements().Count == 0;
        public int TotalWork => project?.GetModExtension<HeavyDroneAssemblyExtension>()?.assemblyTicks ?? 180000;
        public float Progress => HasProject ? Mathf.Clamp01(workDone / (float)Mathf.Max(1, TotalWork)) : 0f;
        public bool Powered => GetComp<CompPowerTrader>()?.PowerOn == true;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref resources, "eaHeavyDockResources", this);
            Scribe_Defs.Look(ref project, "eaHeavyDockProject");
            Scribe_Values.Look(ref workDone, "eaHeavyDockWorkDone");
            Scribe_Values.Look(ref nextEffectTick, "eaHeavyDockNextEffect");
            if (Scribe.mode == LoadSaveMode.PostLoadInit && resources == null)
                resources = new ThingOwner<Thing>(this);
        }

        protected override void Tick()
        {
            base.Tick();
            CompPowerTrader power = GetComp<CompPowerTrader>();
            if (power != null) power.PowerOutput = HasProject && ReadyToAssemble ? (def.defName == "EA_TitanDock" ? -6000f : -3000f) : -150f;
            if (!ReadyToAssemble || !Powered) return;
            workDone++;
            if (Find.TickManager.TicksGame >= nextEffectTick)
            {
                nextEffectTick = Find.TickManager.TicksGame + Rand.RangeInclusive(70, 150);
                Vector3 point = DrawPos + new Vector3(Rand.Range(-1.15f, 1.15f), 0f, Rand.Range(-0.45f, 0.45f));
                FleckMaker.ThrowMicroSparks(point, Map);
                if (Rand.Chance(0.35f)) FleckMaker.ThrowSmoke(point, Map, 0.28f);
            }
            if (workDone >= TotalWork) FinishAssembly();
        }

        public Dictionary<ThingDef, int> MissingRequirements()
        {
            Dictionary<ThingDef, int> missing = new Dictionary<ThingDef, int>();
            if (project?.costList == null) return missing;
            foreach (ThingDefCountClass cost in project.costList)
            {
                int held = resources.InnerListForReading.Where(t => t.def == cost.thingDef).Sum(t => t.stackCount);
                if (held < cost.count) missing[cost.thingDef] = cost.count - held;
            }
            return missing;
        }

        public bool AcceptResource(Thing carried)
        {
            if (carried == null || !HasProject) return false;
            Dictionary<ThingDef, int> missing = MissingRequirements();
            if (!missing.TryGetValue(carried.def, out int count) || count <= 0) return false;
            int take = Mathf.Min(count, carried.stackCount);
            Thing split = carried.SplitOff(take);
            return resources.TryAdd(split);
        }

        private void FinishAssembly()
        {
            foreach (ThingDefCountClass cost in project.costList ?? Enumerable.Empty<ThingDefCountClass>())
            {
                int remaining = cost.count;
                foreach (Thing stack in resources.InnerListForReading.Where(t => t.def == cost.thingDef).ToList())
                {
                    int take = Mathf.Min(remaining, stack.stackCount);
                    stack.SplitOff(take).Destroy();
                    remaining -= take;
                    if (remaining <= 0) break;
                }
            }
            Thing product = ThingMaker.MakeThing(project);
            GenPlace.TryPlaceThing(product, InteractionCell.InBounds(Map) ? InteractionCell : Position, Map, ThingPlaceMode.Near);
            FleckMaker.ThrowLightningGlow(DrawPos, Map, 1.35f);
            Messages.Message("EA_HeavyDockFinished".Translate(project.LabelCap), product, MessageTypeDefOf.PositiveEvent);
            project = null;
            workDone = 0;
        }

        private void ChooseProject()
        {
            List<ProductionChoice> options = new List<ProductionChoice>();
            foreach (string name in Fleet.DockModels(def))
            {
                ThingDef chassis = DefDatabase<ThingDef>.GetNamedSilentFail(name);
                if (chassis == null) continue;
                var unlock = DroneArchives.ForFrame(chassis);
                if (!unlock.IsFinished)
                {
                    options.Add(new ProductionChoice(chassis.LabelCap + " — " + unlock.LabelCap, null));
                    continue;
                }
                string parts = string.Join(", ", (chassis.costList ?? new List<ThingDefCountClass>()).Select(c => c.thingDef.LabelCap + " ×" + c.count));
                options.Add(new ProductionChoice(chassis.LabelCap + "\n" + parts, () =>
                {
                    project = chassis;
                    workDone = 0;
                }));
            }
            Find.WindowStack.Add(new ProductionWindow(this, LabelCap, options));
        }

        private void CancelProject()
        {
            foreach (Thing thing in resources.InnerListForReading.ToList())
                resources.TryDrop(thing, InteractionCell.InBounds(Map) ? InteractionCell : Position, Map, ThingPlaceMode.Near, out _);
            project = null;
            workDone = 0;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            if (!HasProject)
                yield return new Command_Action
                {
                    defaultLabel = "EA_HeavyDockChooseProject".Translate(),
                    defaultDesc = "EA_HeavyDockChooseProjectDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get("Things/Building/Production/EA_HeavyDroneAssemblyDock", false) ?? BaseContent.BadTex,
                    action = ChooseProject
                };
            else
                yield return new Command_Action
                {
                    defaultLabel = "Cancel".Translate(),
                    defaultDesc = "EA_HeavyDockCancelDesc".Translate(),
                    icon = TexCommand.ClearPrioritizedWork,
                    action = CancelProject
                };
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            if (!HasProject) return text + (text.NullOrEmpty() ? "" : "\n") + "EA_HeavyDockIdle".Translate();
            string missing = string.Join(", ", MissingRequirements().Select(p => p.Key.LabelCap + " x" + p.Value));
            string state = ReadyToAssemble
                ? "EA_HeavyDockProgress".Translate(Progress.ToStringPercent(), Mathf.Max(0, TotalWork - workDone).ToStringTicksToPeriod())
                : "EA_HeavyDockWaiting".Translate(missing);
            return text + (text.NullOrEmpty() ? "" : "\n") + "EA_HeavyDockProject".Translate(project.LabelCap) + "\n" + state;
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            if (!HasProject) return;
            Vector3 center = drawLoc + new Vector3(0f, 0f, -0.02f);
            center.y = AltitudeLayer.BuildingOnTop.AltitudeFor() + 0.02f;
            float phase = Find.TickManager.TicksGame * 0.025f;
            float activity = ReadyToAssemble && Powered ? 1f : 0f;
            DrawArm(center + new Vector3(-1.45f, 0f, 0.18f), -26f + Mathf.Sin(phase) * 18f * activity, false);
            DrawArm(center + new Vector3(1.45f, 0f, 0.18f), 206f - Mathf.Cos(phase * 0.87f) * 18f * activity, true);
            Graphic chassis = project.graphic;
            if (chassis != null)
            {
                float scale = Mathf.Lerp(0.45f, 1.05f, Mathf.Max(0.08f, Progress));
                Vector3 pos = center + new Vector3(0f, 0f, -0.05f);
                pos.y += 0.005f;
                Matrix4x4 matrix = Matrix4x4.TRS(pos, Quaternion.identity, new Vector3(scale, 1f, scale));
                Graphics.DrawMesh(MeshPool.plane10, matrix, chassis.MatSingle, 0);
            }
        }

        private static void DrawArm(Vector3 position, float angle, bool mirror)
        {
            Material material = MaterialPool.MatFrom("Things/Building/Production/EA_HeavyDroneDockArm", ShaderDatabase.Cutout);
            Vector3 scale = new Vector3(mirror ? -1.15f : 1.15f, 1f, 1.15f);
            Graphics.DrawMesh(MeshPool.plane10, Matrix4x4.TRS(position, Quaternion.AngleAxis(angle, Vector3.up), scale), material, 0);
        }

        public ThingOwner GetDirectlyHeldThings() => resources;
        public void GetChildHolders(List<IThingHolder> outChildren) => ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, resources);
    }

    public class WorkGiver_HaulToHeavyDroneDock : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);
        public override IEnumerable<Thing> PotentialWorkThingsGlobal(Pawn pawn) => pawn.Map.listerBuildings.allBuildingsColonist.Where(t => t is IAssemblyIntake);
        public override PathEndMode PathEndMode => PathEndMode.Touch;
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            IAssemblyIntake dock = t as IAssemblyIntake;
            return dock != null && t.Faction == pawn.Faction && !t.IsForbidden(pawn) && dock.HasProject && !dock.ReadyToAssemble && pawn.CanReserve(t) &&
                   FindResource(pawn, dock) != null;
        }

        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            if (t is not IAssemblyIntake dock || !dock.HasProject) return null;
            Thing resource = FindResource(pawn, dock);
            if (resource == null) return null;
            int count = Mathf.Min(resource.stackCount, dock.MissingRequirements()[resource.def]);
            Job job = JobMaker.MakeJob(HeavyDroneAssemblyDefOf.EA_HaulToHeavyDroneDock, t, resource);
            job.count = count;
            return job;
        }

        private static Thing FindResource(Pawn pawn, IAssemblyIntake dock)
        {
            HashSet<ThingDef> wanted = dock.MissingRequirements().Keys.ToHashSet();
            return GenClosest.ClosestThingReachable(pawn.Position, pawn.Map,
                ThingRequest.ForGroup(ThingRequestGroup.HaulableEver), PathEndMode.ClosestTouch,
                TraverseParms.For(pawn), 9999f,
                thing => wanted.Contains(thing.def) && !thing.IsForbidden(pawn) && pawn.CanReserve(thing));
        }
    }

    public class JobDriver_HaulToHeavyDroneDock : JobDriver
    {
        private IAssemblyIntake Dock => job.GetTarget(TargetIndex.A).Thing as IAssemblyIntake;
        public override bool TryMakePreToilReservations(bool errorOnFailed) =>
            pawn.Reserve(job.GetTarget(TargetIndex.A), job, 1, -1, null, errorOnFailed) &&
            pawn.Reserve(job.GetTarget(TargetIndex.B), job, 1, job.count, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
            this.FailOnDestroyedNullOrForbidden(TargetIndex.B);
            this.FailOn(() => Dock == null || !Dock.HasProject);
            yield return Toils_Goto.GotoThing(TargetIndex.B, PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.B);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil deliver = ToilMaker.MakeToil("DeliverHeavyDroneParts");
            deliver.initAction = () =>
            {
                Thing carried = pawn.carryTracker.CarriedThing;
                if (carried != null) Dock.AcceptResource(carried);
            };
            deliver.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return deliver;
        }
    }

    [DefOf]
    public static class HeavyDroneAssemblyDefOf
    {
        public static ThingDef EA_HeavyDroneAssemblyDock;
        public static JobDef EA_HaulToHeavyDroneDock;
        static HeavyDroneAssemblyDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(HeavyDroneAssemblyDefOf));
    }
}
