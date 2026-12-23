using System.Collections.Generic;
using RimWorld;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public class Building_ColossalArtillery : Building_FieldEmplacement
    {
        private readonly Dictionary<Pawn, int> loaderLastSeen = new Dictionary<Pawn, int>();
        private int lastAutoReloadAttemptTick = -9999;

        public const int LoaderSlots = 2;

        public int ActiveLoaderCount
        {
            get
            {
                RemoveInactiveLoaders();
                return loaderLastSeen.Count;
            }
        }

        public Pawn Gunner => GetComp<CompMannable>()?.ManningPawn;

        protected override void Tick()
        {
            base.Tick();
            if (Find.TickManager.TicksGame % 30 == thingIDNumber % 30)
            {
                RemoveInactiveLoaders();
                TryStartAutomaticReload();
            }
        }

        protected override float BurstCooldownTime()
        {
            int loaders = ActiveLoaderCount;
            float factor = loaders >= 2 ? 0.65f : loaders == 1 ? 0.82f : 1f;
            return base.BurstCooldownTime() * factor;
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            int gunnerCount = Gunner != null ? 1 : 0;
            int loaders = ActiveLoaderCount;
            string reloadFactor = loaders >= 2 ? "0.65" : loaders == 1 ? "0.82" : "1.00";
            string crew = "EA_ColossalCrew_Status".Translate(gunnerCount + loaders, 3, loaders, reloadFactor);
            return text.NullOrEmpty() ? crew : text + "\n" + crew;
        }

        public void NotifyLoaderPresent(Pawn pawn)
        {
            if (pawn != null && !pawn.Destroyed)
            {
                loaderLastSeen[pawn] = Find.TickManager.TicksGame;
            }
        }

        public IntVec3 LoaderCell(int index)
        {
            IntVec3 local = index == 0 ? new IntVec3(-2, 0, -3) : new IntVec3(2, 0, -3);
            int x = local.x;
            int z = local.z;

            switch (Rotation.AsInt)
            {
                case 1:
                    local = new IntVec3(-z, 0, x);
                    break;
                case 2:
                    local = new IntVec3(-x, 0, -z);
                    break;
                case 3:
                    local = new IntVec3(z, 0, -x);
                    break;
            }

            return Position + local;
        }

        public bool TryFindLoaderCell(Pawn pawn, out IntVec3 cell)
        {
            for (int i = 0; i < LoaderSlots; i++)
            {
                IntVec3 candidate = LoaderCell(i);
                if (!candidate.InBounds(Map) || !candidate.Standable(Map)) continue;
                if (!pawn.CanReach(candidate, PathEndMode.OnCell, Danger.Deadly)) continue;
                if (!pawn.CanReserve(candidate)) continue;
                cell = candidate;
                return true;
            }

            cell = IntVec3.Invalid;
            return false;
        }

        private void RemoveInactiveLoaders()
        {
            if (loaderLastSeen.Count == 0) return;

            int cutoff = Find.TickManager.TicksGame - 2;
            List<Pawn> remove = null;
            foreach (KeyValuePair<Pawn, int> pair in loaderLastSeen)
            {
                if (pair.Key == null || pair.Key.Destroyed || pair.Key.Dead || pair.Value < cutoff)
                {
                    if (remove == null) remove = new List<Pawn>();
                    remove.Add(pair.Key);
                }
            }

            if (remove == null) return;
            for (int i = 0; i < remove.Count; i++) loaderLastSeen.Remove(remove[i]);
        }

        private void TryStartAutomaticReload()
        {
            int now = Find.TickManager.TicksGame;
            if (now - lastAutoReloadAttemptTick < 90 || (!ForcedTarget.IsValid && !CurrentTarget.IsValid)) return;

            CompRefuelable ammo = GetComp<CompRefuelable>();
            if (ammo == null || ammo.Fuel >= 1f) return;

            Pawn gunner = Gunner;
            if (gunner == null || gunner.Destroyed || gunner.Downed || gunner.jobs == null) return;
            if (gunner.CurJobDef != JobDefOf.ManTurret) return;

            lastAutoReloadAttemptTick = now;
            if (!RefuelWorkGiverUtility.CanRefuel(gunner, this, true)) return;

            Job reload = RefuelWorkGiverUtility.RefuelJob(gunner, this, true, JobDefOf.Refuel, JobDefOf.RefuelAtomic);
            if (reload == null) return;

            Job returnToGun = JobMaker.MakeJob(JobDefOf.ManTurret, this);
            if (gunner.jobs.TryTakeOrderedJob(reload, JobTag.Misc))
            {
                gunner.jobs.jobQueue.EnqueueFirst(returnToGun, JobTag.Misc);
            }
        }
    }

    public class CompProperties_ColossalArtilleryCrew : CompProperties
    {
        public CompProperties_ColossalArtilleryCrew()
        {
            compClass = typeof(CompColossalArtilleryCrew);
        }
    }

    public class CompColossalArtilleryCrew : ThingComp
    {
        private static JobDef LoaderJob => DefDatabase<JobDef>.GetNamed("EA_ManColossalArtilleryLoader");

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            Building_ColossalArtillery artillery = parent as Building_ColossalArtillery;
            if (artillery == null || !parent.Spawned || selPawn == null) yield break;

            if (selPawn.Downed || !selPawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
            {
                yield return new FloatMenuOption("EA_ColossalCrew_CannotMan".Translate(), null);
                yield break;
            }

            if (!artillery.TryFindLoaderCell(selPawn, out IntVec3 loaderCell))
            {
                yield return new FloatMenuOption("EA_ColossalCrew_NoFreePosition".Translate(), null);
                yield break;
            }

            yield return new FloatMenuOption("EA_ColossalCrew_ManLoader".Translate(parent.LabelShort), delegate
            {
                Job job = JobMaker.MakeJob(LoaderJob);
                job.targetA = parent;
                job.targetB = loaderCell;
                selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }
    }

    public class JobDriver_ManColossalArtilleryLoader : JobDriver
    {
        private const TargetIndex ArtilleryInd = TargetIndex.A;
        private const TargetIndex LoaderCellInd = TargetIndex.B;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(ArtilleryInd);
            yield return Toils_Goto.GotoCell(LoaderCellInd, PathEndMode.OnCell);

            Toil serve = ToilMaker.MakeToil("ServeColossalArtillery");
            serve.defaultCompleteMode = ToilCompleteMode.Never;
            serve.tickAction = delegate
            {
                Building_ColossalArtillery artillery = TargetThingA as Building_ColossalArtillery;
                if (artillery == null || !artillery.Spawned)
                {
                    EndJobWith(JobCondition.Incompletable);
                    return;
                }

                pawn.rotationTracker.FaceCell(artillery.Position);
                artillery.NotifyLoaderPresent(pawn);
            };
            yield return serve;
        }
    }
}
