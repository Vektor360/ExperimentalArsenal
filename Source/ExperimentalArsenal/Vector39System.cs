using System;
using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public class CompEquippable_Vector39 : CompEquippable
    {
        public const int MagazineCapacity = 10;
        public const int ReloadTicks = 144;

        private int rounds = MagazineCapacity;
        private int nextAutoSupplyTick;
        private bool reloadRequested;
        private int nextReloadAttemptTick;

        public int Rounds => rounds;
        public int MissingRounds => MagazineCapacity - rounds;

        public Pawn HolderPawn
        {
            get
            {
                if (parent.ParentHolder is Pawn_EquipmentTracker equipment)
                {
                    return equipment.pawn;
                }
                return null;
            }
        }

        private static ThingDef AmmoDef => DefDatabase<ThingDef>.GetNamed("EA_Ammo_VectorCartridge");
        private static JobDef ReloadJobDef => DefDatabase<JobDef>.GetNamed("EA_ReloadVectorWeapon");

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref rounds, "vector39Rounds", MagazineCapacity);
            rounds = Mathf.Clamp(rounds, 0, MagazineCapacity);
        }

        public override void CompTick()
        {
            base.CompTick();
            ProcessPendingReload(HolderPawn);
            TryAutoSupply(HolderPawn);
        }

        public override void Notify_Equipped(Pawn pawn)
        {
            base.Notify_Equipped(pawn);
            nextAutoSupplyTick = Find.TickManager.TicksGame + 30;
        }

        public void TryAutoSupply(Pawn pawn)
        {
            if (Find.TickManager.TicksGame < nextAutoSupplyTick)
            {
                return;
            }
            nextAutoSupplyTick = Find.TickManager.TicksGame + 1200;

            if (pawn == null || !pawn.Spawned || pawn.Faction != Faction.OfPlayer || pawn.Drafted || pawn.InMentalState)
            {
                return;
            }

            int desired = DesiredReserveCount(pawn);
            int carried = CountInventoryAmmo(pawn);
            int missing = desired - carried;
            if (missing < 5)
            {
                return;
            }

            Thing mapAmmo = FindMapAmmo(pawn);
            if (mapAmmo == null)
            {
                return;
            }

            Job current = pawn.CurJob;
            if (current != null && current.playerForced)
            {
                return;
            }

            Job take = JobMaker.MakeJob(JobDefOf.TakeInventory, mapAmmo);
            take.count = Mathf.Min(missing, mapAmmo.stackCount);
            pawn.jobs.TryTakeOrderedJob(take, JobTag.Misc);
        }

        public override string CompInspectStringExtra()
        {
            Pawn pawn = HolderPawn;
            if (pawn == null)
            {
                return "EA_Vector39_AmmoStatus".Translate(rounds, MagazineCapacity);
            }
            return "EA_Vector39_AmmoStatus".Translate(rounds, MagazineCapacity) + "\n" +
                "EA_Vector39_ReserveStatus".Translate(CountInventoryAmmo(pawn), DesiredReserveCount(pawn));
        }

        public override bool CompAllowVerbCast(Verb verb)
        {
            if (!base.CompAllowVerbCast(verb))
            {
                return false;
            }

            if (rounds > 0)
            {
                return true;
            }

            Pawn pawn = HolderPawn;
            if (pawn != null && pawn.Spawned && pawn.Faction == Faction.OfPlayer)
            {
                RequestReload(pawn);
            }
            return false;
        }

        public void RequestReload(Pawn pawn)
        {
            if (pawn == null || rounds > 0 || MissingRounds <= 0)
            {
                return;
            }
            reloadRequested = true;
            nextReloadAttemptTick = Mathf.Min(nextReloadAttemptTick, Find.TickManager.TicksGame + 1);
        }

        public void ProcessPendingReload(Pawn pawn)
        {
            if (!reloadRequested || pawn == null || !pawn.Spawned || Find.TickManager.TicksGame < nextReloadAttemptTick)
            {
                return;
            }
            nextReloadAttemptTick = Find.TickManager.TicksGame + 60;
            if (TryStartReload(pawn, false))
            {
                reloadRequested = false;
            }
        }

        public override IEnumerable<Gizmo> CompGetEquippedGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetEquippedGizmosExtra())
            {
                yield return gizmo;
            }
            if (!PlayerWeaponControlUtility.CanControl(HolderPawn)) yield break;

            yield return new Gizmo_UnifiedWeaponPanel(parent, HolderPawn);

            Pawn pawn = HolderPawn;
            Command_Action reload = new Command_Action
            {
                defaultLabel = "EA_Vector39_Reload".Translate(),
                defaultDesc = "EA_Vector39_ReloadDesc".Translate(MagazineCapacity, ReloadTicks.ToStringTicksToPeriod()),
                icon = AmmoDef.uiIcon,
                action = delegate { TryStartReload(pawn, true); }
            };
            if (rounds >= MagazineCapacity)
            {
                reload.Disable("EA_Vector39_MagazineFull".Translate());
            }
            yield return reload;
        }

        public bool ConsumeRound()
        {
            if (rounds <= 0)
            {
                return false;
            }
            rounds--;
            return true;
        }

        public int ReloadFrom(Thing ammo)
        {
            if (ammo == null || ammo.Destroyed || ammo.def != AmmoDef || MissingRounds <= 0)
            {
                return 0;
            }

            int loaded = Mathf.Min(MissingRounds, ammo.stackCount);
            rounds += loaded;
            reloadRequested = false;
            if (loaded == ammo.stackCount)
            {
                ammo.Destroy(DestroyMode.Vanish);
            }
            else
            {
                ammo.stackCount -= loaded;
            }
            return loaded;
        }

        public bool TryStartReload(Pawn pawn, bool showMessages)
        {
            if (pawn == null || !pawn.Spawned || MissingRounds <= 0)
            {
                return false;
            }

            Thing inventoryAmmo = FindInventoryAmmo(pawn);
            Thing mapAmmo = inventoryAmmo == null ? FindMapAmmo(pawn) : null;
            Thing ammo = inventoryAmmo ?? mapAmmo;
            if (ammo == null)
            {
                if (showMessages)
                {
                    Messages.Message("EA_Vector39_NoAmmo".Translate(AmmoDef.label), pawn, MessageTypeDefOf.RejectInput, false);
                }
                return false;
            }

            Job job = JobMaker.MakeJob(ReloadJobDef);
            job.SetTarget(TargetIndex.B, parent);
            if (mapAmmo != null)
            {
                job.SetTarget(TargetIndex.A, mapAmmo);
                job.count = Mathf.Min(MissingRounds, mapAmmo.stackCount);
            }
            if (pawn.CurJobDef == ReloadJobDef)
            {
                reloadRequested = false;
                return true;
            }
            pawn.jobs.StartJob(job, JobCondition.InterruptForced, null, true);
            reloadRequested = false;
            return true;
        }

        public static Thing FindInventoryAmmo(Pawn pawn)
        {
            return PhysicalAmmoUtility.FindInventoryAmmo(pawn, AmmoDef);
        }

        public static int CountInventoryAmmo(Pawn pawn)
        {
            return PhysicalAmmoUtility.CountInventoryAmmo(pawn, AmmoDef);
        }

        public static int DesiredReserveCount(Pawn pawn)
        {
            return PhysicalAmmoUtility.DesiredReserveCount(pawn, AmmoDef);
        }

        public static Thing FindMapAmmo(Pawn pawn)
        {
            return PhysicalAmmoUtility.FindMapAmmo(pawn, AmmoDef);
        }
    }

    public class MapComponent_Vector39Logistics : MapComponent
    {
        public MapComponent_Vector39Logistics(Map map) : base(map)
        {
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
            {
                CompEquippable_Vector39 comp = pawn.equipment?.Primary?.GetComp<CompEquippable_Vector39>();
                comp?.ProcessPendingReload(pawn);
                if (Find.TickManager.TicksGame % 300 == 0)
                {
                    comp?.TryAutoSupply(pawn);
                }
            }
        }
    }

    public class CompVector39AmmoOrders : ThingComp
    {
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(selPawn))
            {
                yield return option;
            }

            if (selPawn?.equipment?.Primary?.GetComp<CompEquippable_Vector39>() == null)
            {
                yield break;
            }

            string label = "EA_Vector39_TakeAmmo".Translate();
            if (!selPawn.CanReserveAndReach(parent, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                yield break;
            }

            float unitMass = Mathf.Max(0.001f, parent.GetStatValue(StatDefOf.Mass));
            float freeMass = Mathf.Max(0f, MassUtility.Capacity(selPawn) - MassUtility.GearAndInventoryMass(selPawn));
            int maxCount = Mathf.Min(parent.stackCount, Mathf.FloorToInt(freeMass / unitMass));
            if (maxCount <= 0)
            {
                yield return new FloatMenuOption(label + ": " + "EA_Vector39_NoCarryCapacity".Translate(), null);
                yield break;
            }

            yield return new FloatMenuOption(label, delegate
            {
                int desiredDefault = Mathf.Clamp(
                    CompEquippable_Vector39.DesiredReserveCount(selPawn) - CompEquippable_Vector39.CountInventoryAmmo(selPawn),
                    1,
                    maxCount);
                Find.WindowStack.Add(new Dialog_Slider(
                    count => "EA_Vector39_TakeAmmoCount".Translate(count),
                    1,
                    maxCount,
                    count => OrderTakeAmmo(selPawn, count),
                    desiredDefault,
                    1f));
            });
        }

        private void OrderTakeAmmo(Pawn pawn, int count)
        {
            if (parent.Destroyed || !parent.Spawned || count <= 0)
            {
                return;
            }
            Job job = JobMaker.MakeJob(JobDefOf.TakeInventory, parent);
            job.count = Mathf.Min(count, parent.stackCount);
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    public class Gizmo_Vector39Magazine : Gizmo
    {
        private readonly CompEquippable_Vector39 comp;

        public Gizmo_Vector39Magazine(CompEquippable_Vector39 comp)
        {
            this.comp = comp;
        }

        public override float GetWidth(float maxWidth)
        {
            return 170f;
        }

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect outer = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawWindowBackground(outer);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(outer.x + 8f, outer.y + 4f, outer.width - 16f, 22f), "EA_Vector39_MagazineGizmo".Translate());

            Rect bar = new Rect(outer.x + 10f, outer.y + 27f, outer.width - 20f, 23f);
            Widgets.FillableBar(bar, comp.Rounds / (float)CompEquippable_Vector39.MagazineCapacity);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, comp.Rounds + " / " + CompEquippable_Vector39.MagazineCapacity);
            Text.Anchor = TextAnchor.UpperLeft;

            Pawn pawn = comp.HolderPawn;
            if (pawn != null)
            {
                int carried = CompEquippable_Vector39.CountInventoryAmmo(pawn);
                int desired = CompEquippable_Vector39.DesiredReserveCount(pawn);
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(outer.x + 10f, outer.y + 53f, outer.width - 20f, 19f), "EA_Vector39_ReserveStatus".Translate(carried, desired));
                Text.Font = GameFont.Small;
            }
            return new GizmoResult(GizmoState.Clear);
        }
    }

    public class JobDriver_ReloadVector39 : JobDriver
    {
        private Thing MapAmmo => job.GetTarget(TargetIndex.A).Thing;

        public override string GetReport()
        {
            ThingWithComps weapon = pawn.equipment?.Primary;
            string weaponLabel = weapon?.LabelShort ?? DefDatabase<ThingDef>.GetNamed("EA_Gun_Vector").label;
            return "EA_Vector39_ReloadingReport".Translate(weaponLabel);
        }

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            Thing ammo = MapAmmo;
            return ammo == null || pawn.Reserve(ammo, job, 1, job.count, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            Thing ammo = MapAmmo;
            if (ammo != null)
            {
                this.FailOnDestroyedNullOrForbidden(TargetIndex.A);
                yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            }

            Toil reload = Toils_General.Wait(CompEquippable_Vector39.ReloadTicks);
            if (ammo != null)
            {
                reload.WithProgressBarToilDelay(TargetIndex.A, false, -0.5f);
            }
            yield return reload;

            yield return Toils_General.Do(delegate
            {
                CompEquippable_Vector39 comp = pawn.equipment?.Primary?.GetComp<CompEquippable_Vector39>();
                if (comp == null)
                {
                    return;
                }

                Thing source = MapAmmo;
                if (source == null || source.Destroyed)
                {
                    source = CompEquippable_Vector39.FindInventoryAmmo(pawn);
                }
                int loaded = comp.ReloadFrom(source);
                if (loaded > 0)
                {
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "+" + loaded + " " + "EA_Vector39_RoundsShort".Translate(), 3.2f);
                }
            });
        }
    }

    public class Verb_Vector39Shoot : Verb_Shoot
    {
        private float extraWarmup;
        private LocalTargetInfo pendingTarget;

        private CompEquippable_Vector39 VectorComp => EquipmentCompSource as CompEquippable_Vector39;

        public override float WarmupTime => base.WarmupTime + extraWarmup;

        public override bool TryStartCastOn(LocalTargetInfo castTarg, LocalTargetInfo destTarg, bool surpriseAttack = false,
            bool canHitNonTargetPawns = true, bool preventFriendlyFire = false, bool nonInterruptingSelfCast = false)
        {
            if (VectorComp == null || VectorComp.Rounds <= 0)
            {
                VectorComp?.RequestReload(CasterPawn);
                return false;
            }
            pendingTarget = castTarg;
            extraWarmup = CalculateEnvironmentalLockDelay(castTarg);
            bool started = base.TryStartCastOn(castTarg, destTarg, surpriseAttack, canHitNonTargetPawns, preventFriendlyFire, nonInterruptingSelfCast);
            if (started && Caster?.Map != null)
            {
                int duration = Mathf.CeilToInt(WarmupTime * 60f) + 10;
                Caster.Map.GetComponent<MapComponent_Vector39Locks>().Register(Caster, castTarg, duration);
            }
            return started;
        }

        public override void WarmupComplete()
        {
            if (VectorComp == null || VectorComp.Rounds <= 0)
            {
                VectorComp?.RequestReload(CasterPawn);
                return;
            }

            Map map = Caster?.Map;
            IntVec3 targetCell = pendingTarget.IsValid ? pendingTarget.Cell : CurrentTarget.Cell;
            if (map == null || !targetCell.IsValid || !GenSight.LineOfSight(Caster.Position, targetCell, map))
            {
                if (CasterPawn?.Faction == Faction.OfPlayer)
                {
                    Messages.Message("EA_Vector39_LockLost".Translate(), CasterPawn, MessageTypeDefOf.RejectInput, false);
                }
                return;
            }

            base.WarmupComplete();
        }

        protected override bool TryCastShot()
        {
            if (VectorComp == null || VectorComp.Rounds <= 0)
            {
                VectorComp?.RequestReload(CasterPawn);
                return false;
            }
            bool fired = base.TryCastShot();
            if (fired)
            {
                VectorComp.ConsumeRound();
            }
            return fired;
        }

        private float CalculateEnvironmentalLockDelay(LocalTargetInfo target)
        {
            Map map = Caster?.Map;
            if (map == null || !target.IsValid)
            {
                return 0f;
            }

            float delay = 0f;
            if (Vector39GuidanceUtility.IsDark(map, target.Cell))
            {
                delay += 0.35f;
            }
            if (Vector39GuidanceUtility.LineHasSmoke(map, Caster.Position, target.Cell))
            {
                delay += 0.25f;
            }
            return delay;
        }
    }

    public class Projectile_Vector39Guided : Bullet
    {
        private bool correctionAttempted;
        private int initialTicksToImpact;
        private Vector3 launchOrigin;
        private int correctionFlashTicks;

        protected override void Tick()
        {
            if (initialTicksToImpact <= 0)
            {
                initialTicksToImpact = Mathf.Max(1, ticksToImpact);
                launchOrigin = origin;
            }

            base.Tick();

            if (correctionFlashTicks > 0)
            {
                correctionFlashTicks--;
            }

            if (Destroyed || !Spawned || correctionAttempted || ticksToImpact > initialTicksToImpact * 0.66f)
            {
                return;
            }

            correctionAttempted = true;
            TryCorrectTrajectory();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref correctionAttempted, "vectorCorrectionAttempted", false);
            Scribe_Values.Look(ref initialTicksToImpact, "vectorInitialTicks", 0);
            Scribe_Values.Look(ref launchOrigin, "vectorLaunchOrigin");
            Scribe_Values.Look(ref correctionFlashTicks, "vectorCorrectionFlashTicks", 0);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            Vector3 direction = destination - origin;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
            {
                direction.Normalize();
                GenDraw.DrawLineBetween(drawLoc - direction * 0.42f, drawLoc + direction * 0.08f, SimpleColor.Green, 0.055f);
            }
            GenDraw.DrawCircleOutline(drawLoc, 0.12f, SimpleColor.Green);
            if (correctionFlashTicks > 0)
            {
                float progress = 1f - correctionFlashTicks / 9f;
                GenDraw.DrawCircleOutline(drawLoc, 0.18f + progress * 0.38f, SimpleColor.Green);
                GenDraw.DrawLineBetween(drawLoc + new Vector3(-0.34f, 0f, 0f), drawLoc + new Vector3(0.34f, 0f, 0f), SimpleColor.Green, 0.045f);
                GenDraw.DrawLineBetween(drawLoc + new Vector3(0f, 0f, -0.34f), drawLoc + new Vector3(0f, 0f, 0.34f), SimpleColor.Green, 0.045f);
            }
        }

        private void TryCorrectTrajectory()
        {
            Thing target = intendedTarget.Thing;
            if (target == null || target.Destroyed || !target.Spawned || target.Map != Map)
            {
                return;
            }

            Vector3 desired = target.DrawPos;
            Vector3 intendedDirection = desired - launchOrigin;
            Vector3 actualDirection = destination - launchOrigin;
            intendedDirection.y = 0f;
            actualDirection.y = 0f;

            if (intendedDirection.sqrMagnitude < 0.01f || actualDirection.sqrMagnitude < 0.01f ||
                Vector3.Angle(intendedDirection, actualDirection) > 9f ||
                DistanceToSegment(desired, launchOrigin, destination) > 1.5f ||
                Vector39GuidanceUtility.LineHasSmoke(Map, Position, target.Position) ||
                !GenSight.LineOfSight(Position, target.Position, Map) ||
                !Rand.Chance(0.70f))
            {
                return;
            }

            Vector3 current = ExactPosition;
            origin = current;
            destination = desired;
            float remainingDistance = (destination - origin).MagnitudeHorizontal();
            ticksToImpact = Mathf.Max(1, Mathf.CeilToInt(remainingDistance / def.projectile.speed * 60f));
            correctionFlashTicks = 9;
            FleckMaker.ThrowMicroSparks(current, Map);
            FleckMaker.ThrowLightningGlow(current, Map, 0.85f);
        }

        private static float DistanceToSegment(Vector3 point, Vector3 start, Vector3 end)
        {
            Vector2 p = new Vector2(point.x, point.z);
            Vector2 a = new Vector2(start.x, start.z);
            Vector2 b = new Vector2(end.x, end.z);
            Vector2 ab = b - a;
            if (ab.sqrMagnitude < 0.0001f)
            {
                return Vector2.Distance(p, a);
            }
            float t = Mathf.Clamp01(Vector2.Dot(p - a, ab) / ab.sqrMagnitude);
            return Vector2.Distance(p, a + ab * t);
        }
    }

    public static class Vector39GuidanceUtility
    {
        private static MethodInfo psychGlowAt;
        private static MethodInfo numericGlowAt;

        public static bool IsDark(Map map, IntVec3 cell)
        {
            object glowGrid = map?.glowGrid;
            if (glowGrid == null)
            {
                return false;
            }

            Type type = glowGrid.GetType();
            if (psychGlowAt == null)
            {
                psychGlowAt = type.GetMethod("PsychGlowAt", new[] { typeof(IntVec3) });
            }
            if (psychGlowAt != null)
            {
                object value = psychGlowAt.Invoke(glowGrid, new object[] { cell });
                return value != null && value.ToString().IndexOf("dark", StringComparison.OrdinalIgnoreCase) >= 0;
            }

            if (numericGlowAt == null)
            {
                numericGlowAt = type.GetMethod("GameGlowAt", new[] { typeof(IntVec3), typeof(bool) })
                    ?? type.GetMethod("GroundGlowAt", new[] { typeof(IntVec3) });
            }
            if (numericGlowAt != null)
            {
                object[] args = numericGlowAt.GetParameters().Length == 2
                    ? new object[] { cell, false }
                    : new object[] { cell };
                object value = numericGlowAt.Invoke(glowGrid, args);
                if (value is float glow)
                {
                    return glow < 0.3f;
                }
            }
            return false;
        }

        public static bool LineHasSmoke(Map map, IntVec3 from, IntVec3 to)
        {
            if (map?.gasGrid == null)
            {
                return false;
            }
            foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(from, to))
            {
                if (cell.InBounds(map) && map.gasGrid.DensityPercentAt(cell, GasType.BlindSmoke) >= 0.15f)
                {
                    return true;
                }
            }
            return false;
        }
    }

    public class MapComponent_Vector39Locks : MapComponent
    {
        private struct LockMarker
        {
            public Thing caster;
            public LocalTargetInfo target;
            public int expiresAt;
        }

        private readonly List<LockMarker> markers = new List<LockMarker>();

        public MapComponent_Vector39Locks(Map map) : base(map)
        {
        }

        public void Register(Thing caster, LocalTargetInfo target, int duration)
        {
            markers.RemoveAll(m => m.caster == caster);
            markers.Add(new LockMarker
            {
                caster = caster,
                target = target,
                expiresAt = Find.TickManager.TicksGame + duration
            });
        }

        public override void MapComponentDraw()
        {
            base.MapComponentDraw();
            int now = Find.TickManager.TicksGame;
            markers.RemoveAll(m => m.caster == null || m.caster.Destroyed || !m.target.IsValid || m.expiresAt <= now);
            foreach (LockMarker marker in markers)
            {
                Vector3 center = marker.target.HasThing ? marker.target.Thing.DrawPos : marker.target.Cell.ToVector3Shifted();
                float pulse = 0.42f + Mathf.Sin(Time.realtimeSinceStartup * 7f) * 0.06f;
                GenDraw.DrawCircleOutline(center, pulse, SimpleColor.Green);
                GenDraw.DrawLineBetween(center + new Vector3(-0.58f, 0f, 0f), center + new Vector3(-0.28f, 0f, 0f), SimpleColor.Green, 0.06f);
                GenDraw.DrawLineBetween(center + new Vector3(0.28f, 0f, 0f), center + new Vector3(0.58f, 0f, 0f), SimpleColor.Green, 0.06f);
            }
        }
    }
}
