using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public enum Perimeter25FireMode
    {
        Airburst,
        Contact
    }

    public static class PhysicalAmmoUtility
    {
        public static Thing FindInventoryAmmo(Pawn pawn, ThingDef ammoDef)
        {
            if (pawn?.inventory?.innerContainer == null) return null;
            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing.def == ammoDef && thing.stackCount > 0) return thing;
            }
            return null;
        }

        public static int CountInventoryAmmo(Pawn pawn, ThingDef ammoDef)
        {
            int total = 0;
            if (pawn?.inventory?.innerContainer == null) return total;
            foreach (Thing thing in pawn.inventory.innerContainer)
            {
                if (thing.def == ammoDef) total += thing.stackCount;
            }
            return total;
        }

        public static int DesiredReserveCount(Pawn pawn, ThingDef ammoDef)
        {
            float ammoMass = Mathf.Max(0.001f, ammoDef.GetStatValueAbstract(StatDefOf.Mass));
            int carried = CountInventoryAmmo(pawn, ammoDef);
            float usedWithoutAmmo = Mathf.Max(0f, MassUtility.GearAndInventoryMass(pawn) - carried * ammoMass);
            float capacityAfterOtherGear = Mathf.Max(0f, MassUtility.Capacity(pawn) - usedWithoutAmmo);
            return Mathf.Clamp(Mathf.FloorToInt(capacityAfterOtherGear * 0.30f / ammoMass), 0, ammoDef.stackLimit);
        }

        public static Thing FindMapAmmo(Pawn pawn, ThingDef ammoDef)
        {
            return GenClosest.ClosestThingReachable(pawn.Position, pawn.Map, ThingRequest.ForDef(ammoDef),
                PathEndMode.Touch, TraverseParms.For(pawn), 9999f,
                t => !t.IsForbidden(pawn) && pawn.CanReserve(t));
        }
    }

    public class CompEquippable_Perimeter25 : CompEquippable
    {
        public const int MagazineCapacity = 8;
        public const int ReloadTicks = 240;

        private int rounds = MagazineCapacity;
        private Perimeter25FireMode mode;
        private bool reloadRequested;
        private int nextReloadAttemptTick;
        private int nextAutoSupplyTick;

        public int Rounds => rounds;
        public int MissingRounds => MagazineCapacity - rounds;
        public Perimeter25FireMode Mode => mode;
        public ThingDef AmmoDef => DefDatabase<ThingDef>.GetNamed("EA_Ammo_PerimeterGrenade");
        private JobDef ReloadJobDef => DefDatabase<JobDef>.GetNamed("EA_ReloadPerimeterWeapon");

        public Pawn HolderPawn
        {
            get
            {
                if (parent.ParentHolder is Pawn_EquipmentTracker equipment) return equipment.pawn;
                return null;
            }
        }

        public ThingDef CurrentProjectile
        {
            get
            {
                if (mode == Perimeter25FireMode.Contact)
                    return DefDatabase<ThingDef>.GetNamed("EA_Projectile_Perimeter25Contact");
                return Verb_Perimeter25Shoot.CurrentShotIndex > 0
                    ? DefDatabase<ThingDef>.GetNamed("EA_Projectile_Perimeter25AirburstSecond")
                    : DefDatabase<ThingDef>.GetNamed("EA_Projectile_Perimeter25AirburstFirst");
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref rounds, "perimeter25Rounds", MagazineCapacity);
            Scribe_Values.Look(ref mode, "perimeter25Mode", Perimeter25FireMode.Airburst);
            rounds = Mathf.Clamp(rounds, 0, MagazineCapacity);
        }

        public override void Notify_Equipped(Pawn pawn)
        {
            base.Notify_Equipped(pawn);
            nextAutoSupplyTick = Find.TickManager.TicksGame + 30;
        }

        public override float GetStatFactor(StatDef stat)
        {
            float factor = base.GetStatFactor(stat);
            if (stat == StatDefOf.RangedWeapon_Cooldown && mode == Perimeter25FireMode.Contact)
                factor *= 1.9f / 2.55f;
            return factor;
        }

        public override bool CompAllowVerbCast(Verb verb)
        {
            if (!base.CompAllowVerbCast(verb)) return false;
            if (rounds > 0) return true;
            RequestReload(HolderPawn);
            return false;
        }

        public override string CompInspectStringExtra()
        {
            Pawn pawn = HolderPawn;
            string result = "EA_Perimeter25_AmmoStatus".Translate(rounds, MagazineCapacity) + "\n" + ModeLabel;
            if (pawn != null)
                result += "\n" + "EA_Perimeter25_ReserveStatus".Translate(
                    PhysicalAmmoUtility.CountInventoryAmmo(pawn, AmmoDef),
                    PhysicalAmmoUtility.DesiredReserveCount(pawn, AmmoDef));
            return result;
        }

        public override IEnumerable<Gizmo> CompGetEquippedGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetEquippedGizmosExtra()) yield return gizmo;
            if (!PlayerWeaponControlUtility.CanControl(HolderPawn)) yield break;
            yield return new Gizmo_UnifiedWeaponPanel(parent, HolderPawn);
            yield return new Command_Action
            {
                defaultLabel = "EA_Perimeter25_ModeCommand".Translate(ModeLabel),
                defaultDesc = mode == Perimeter25FireMode.Airburst
                    ? "EA_Perimeter25_ModeAirburstDesc".Translate()
                    : "EA_Perimeter25_ModeContactDesc".Translate(),
                icon = parent.def.uiIcon,
                action = delegate { mode = mode == Perimeter25FireMode.Airburst ? Perimeter25FireMode.Contact : Perimeter25FireMode.Airburst; }
            };

            Command_Action reload = new Command_Action
            {
                defaultLabel = "EA_Perimeter25_Reload".Translate(),
                defaultDesc = "EA_Perimeter25_ReloadDesc".Translate(MagazineCapacity, ReloadTicks.ToStringTicksToPeriod()),
                icon = AmmoDef.uiIcon,
                action = delegate { TryStartReload(HolderPawn, true); }
            };
            if (rounds >= MagazineCapacity) reload.Disable("EA_Perimeter25_MagazineFull".Translate());
            yield return reload;
        }

        private string ModeLabel => mode == Perimeter25FireMode.Airburst
            ? "EA_Perimeter25_ModeAirburst".Translate()
            : "EA_Perimeter25_ModeContact".Translate();

        public bool ConsumeRound()
        {
            if (rounds <= 0) return false;
            rounds--;
            return true;
        }

        public int ReloadFrom(Thing ammo)
        {
            if (ammo == null || ammo.Destroyed || ammo.def != AmmoDef || MissingRounds <= 0) return 0;
            int loaded = Mathf.Min(MissingRounds, ammo.stackCount);
            rounds += loaded;
            reloadRequested = false;
            if (loaded == ammo.stackCount) ammo.Destroy(DestroyMode.Vanish);
            else ammo.stackCount -= loaded;
            return loaded;
        }

        public void RequestReload(Pawn pawn)
        {
            if (pawn == null || rounds > 0) return;
            reloadRequested = true;
            nextReloadAttemptTick = Find.TickManager.TicksGame + 1;
        }

        public void ProcessPendingReload(Pawn pawn)
        {
            if (!reloadRequested || pawn == null || !pawn.Spawned || Find.TickManager.TicksGame < nextReloadAttemptTick) return;
            nextReloadAttemptTick = Find.TickManager.TicksGame + 60;
            if (TryStartReload(pawn, false)) reloadRequested = false;
        }

        public bool TryStartReload(Pawn pawn, bool showMessages)
        {
            if (pawn == null || !pawn.Spawned || MissingRounds <= 0) return false;
            if (pawn.CurJobDef == ReloadJobDef)
            {
                reloadRequested = false;
                return true;
            }

            Thing inventoryAmmo = PhysicalAmmoUtility.FindInventoryAmmo(pawn, AmmoDef);
            Thing mapAmmo = inventoryAmmo == null ? PhysicalAmmoUtility.FindMapAmmo(pawn, AmmoDef) : null;
            if (inventoryAmmo == null && mapAmmo == null)
            {
                if (showMessages) Messages.Message("EA_Perimeter25_NoAmmo".Translate(AmmoDef.label), pawn, MessageTypeDefOf.RejectInput, false);
                return false;
            }

            Job job = JobMaker.MakeJob(ReloadJobDef);
            job.SetTarget(TargetIndex.B, parent);
            if (mapAmmo != null)
            {
                job.SetTarget(TargetIndex.A, mapAmmo);
                job.count = Mathf.Min(MissingRounds, mapAmmo.stackCount);
            }
            pawn.jobs.StartJob(job, JobCondition.InterruptForced, null, true);
            reloadRequested = false;
            return true;
        }

        public void TryAutoSupply(Pawn pawn)
        {
            if (Find.TickManager.TicksGame < nextAutoSupplyTick) return;
            nextAutoSupplyTick = Find.TickManager.TicksGame + 1200;
            if (pawn == null || !pawn.Spawned || pawn.Faction != Faction.OfPlayer || pawn.Drafted || pawn.InMentalState) return;
            int missing = PhysicalAmmoUtility.DesiredReserveCount(pawn, AmmoDef) - PhysicalAmmoUtility.CountInventoryAmmo(pawn, AmmoDef);
            if (missing < 2) return;
            Thing ammo = PhysicalAmmoUtility.FindMapAmmo(pawn, AmmoDef);
            if (ammo == null || (pawn.CurJob != null && pawn.CurJob.playerForced)) return;
            Job job = JobMaker.MakeJob(JobDefOf.TakeInventory, ammo);
            job.count = Mathf.Min(missing, ammo.stackCount);
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    public class MapComponent_Perimeter25Logistics : MapComponent
    {
        public MapComponent_Perimeter25Logistics(Map map) : base(map) { }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
            {
                CompEquippable_Perimeter25 comp = pawn.equipment?.Primary?.GetComp<CompEquippable_Perimeter25>();
                comp?.ProcessPendingReload(pawn);
                if (Find.TickManager.TicksGame % 300 == 0) comp?.TryAutoSupply(pawn);
            }
        }
    }

    public class CompPerimeter25AmmoOrders : ThingComp
    {
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(pawn)) yield return option;
            CompEquippable_Perimeter25 comp = pawn?.equipment?.Primary?.GetComp<CompEquippable_Perimeter25>();
            if (comp == null) yield break;
            string label = "EA_Perimeter25_TakeAmmo".Translate();
            if (!pawn.CanReserveAndReach(parent, PathEndMode.Touch, Danger.Deadly))
            {
                yield return new FloatMenuOption(label + ": " + "NoPath".Translate(), null);
                yield break;
            }
            float freeMass = Mathf.Max(0f, MassUtility.Capacity(pawn) - MassUtility.GearAndInventoryMass(pawn));
            int max = Mathf.Min(parent.stackCount, Mathf.FloorToInt(freeMass / Mathf.Max(0.001f, parent.GetStatValue(StatDefOf.Mass))));
            if (max <= 0)
            {
                yield return new FloatMenuOption(label + ": " + "EA_Perimeter25_NoCarryCapacity".Translate(), null);
                yield break;
            }
            yield return new FloatMenuOption(label, delegate
            {
                int desired = Mathf.Clamp(PhysicalAmmoUtility.DesiredReserveCount(pawn, comp.AmmoDef) -
                    PhysicalAmmoUtility.CountInventoryAmmo(pawn, comp.AmmoDef), 1, max);
                Find.WindowStack.Add(new Dialog_Slider(count => "EA_Perimeter25_TakeAmmoCount".Translate(count),
                    1, max, count => OrderTake(pawn, count), desired, 1f));
            });
        }

        private void OrderTake(Pawn pawn, int count)
        {
            if (parent.Destroyed || !parent.Spawned || count <= 0) return;
            Job job = JobMaker.MakeJob(JobDefOf.TakeInventory, parent);
            job.count = Mathf.Min(count, parent.stackCount);
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    public class Gizmo_Perimeter25Magazine : Gizmo
    {
        private readonly CompEquippable_Perimeter25 comp;
        public Gizmo_Perimeter25Magazine(CompEquippable_Perimeter25 comp) { this.comp = comp; }
        public override float GetWidth(float maxWidth) => 180f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect outer = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawWindowBackground(outer);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(outer.x + 8f, outer.y + 4f, outer.width - 16f, 22f), "EA_Perimeter25_MagazineGizmo".Translate());
            Rect bar = new Rect(outer.x + 10f, outer.y + 27f, outer.width - 20f, 23f);
            Widgets.FillableBar(bar, comp.Rounds / (float)CompEquippable_Perimeter25.MagazineCapacity);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, comp.Rounds + " / " + CompEquippable_Perimeter25.MagazineCapacity);
            Text.Anchor = TextAnchor.UpperLeft;
            Pawn pawn = comp.HolderPawn;
            if (pawn != null)
            {
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(outer.x + 10f, outer.y + 53f, outer.width - 20f, 19f),
                    "EA_Perimeter25_ReserveStatus".Translate(
                        PhysicalAmmoUtility.CountInventoryAmmo(pawn, comp.AmmoDef),
                        PhysicalAmmoUtility.DesiredReserveCount(pawn, comp.AmmoDef)));
                Text.Font = GameFont.Small;
            }
            return new GizmoResult(GizmoState.Clear);
        }
    }

    public class JobDriver_ReloadPerimeter25 : JobDriver
    {
        private Thing MapAmmo => job.GetTarget(TargetIndex.A).Thing;
        public override string GetReport() => "EA_Perimeter25_ReloadingReport".Translate(
            pawn.equipment?.Primary?.LabelShort ?? DefDatabase<ThingDef>.GetNamed("EA_Gun_Perimeter").label);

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
            Toil wait = Toils_General.Wait(CompEquippable_Perimeter25.ReloadTicks);
            if (ammo != null) wait.WithProgressBarToilDelay(TargetIndex.A, false, -0.5f);
            yield return wait;
            yield return Toils_General.Do(delegate
            {
                CompEquippable_Perimeter25 comp = pawn.equipment?.Primary?.GetComp<CompEquippable_Perimeter25>();
                if (comp == null) return;
                Thing source = MapAmmo;
                if (source == null || source.Destroyed) source = PhysicalAmmoUtility.FindInventoryAmmo(pawn, comp.AmmoDef);
                int loaded = comp.ReloadFrom(source);
                if (loaded > 0) MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "+" + loaded + " " + "EA_Perimeter25_RoundsShort".Translate(), 3.2f);
            });
        }
    }

    public class Verb_Perimeter25Shoot : Verb_Shoot
    {
        [ThreadStatic] public static int CurrentShotIndex;
        private int shotIndex;
        private int lastFriendlyWarningTick;
        private CompEquippable_Perimeter25 Comp => EquipmentCompSource as CompEquippable_Perimeter25;

        public override ThingDef Projectile
        {
            get
            {
                CurrentShotIndex = shotIndex;
                return Comp?.CurrentProjectile ?? base.Projectile;
            }
        }
        protected override int ShotsPerBurst => Comp?.Mode == Perimeter25FireMode.Contact ? 1 : 2;
        public override float WarmupTime => Comp?.Mode == Perimeter25FireMode.Contact ? 1f : base.WarmupTime;

        public override bool TryStartCastOn(LocalTargetInfo castTarg, LocalTargetInfo destTarg, bool surpriseAttack = false,
            bool canHitNonTargetPawns = true, bool preventFriendlyFire = false, bool nonInterruptingSelfCast = false)
        {
            if (Comp == null || Comp.Rounds <= 0)
            {
                Comp?.RequestReload(CasterPawn);
                return false;
            }
            if (Comp.Mode == Perimeter25FireMode.Airburst && FriendlyNear(castTarg.Cell) &&
                Find.TickManager.TicksGame - lastFriendlyWarningTick > 180)
            {
                lastFriendlyWarningTick = Find.TickManager.TicksGame;
                Messages.Message("EA_Perimeter25_FriendlyWarning".Translate(), CasterPawn, MessageTypeDefOf.CautionInput, false);
            }
            return base.TryStartCastOn(castTarg, destTarg, surpriseAttack, canHitNonTargetPawns, preventFriendlyFire, nonInterruptingSelfCast);
        }

        public override bool ValidateTarget(LocalTargetInfo target, bool showMessages = true)
        {
            if (!base.ValidateTarget(target, showMessages)) return false;
            return showMessages || Comp?.Mode != Perimeter25FireMode.Airburst || !FriendlyNear(target.Cell);
        }

        public override void WarmupComplete()
        {
            shotIndex = 0;
            if (Comp == null || Comp.Rounds <= 0)
            {
                Comp?.RequestReload(CasterPawn);
                return;
            }
            if (!GenSight.LineOfSight(Caster.Position, CurrentTarget.Cell, Caster.Map)) return;
            base.WarmupComplete();
        }

        protected override bool TryCastShot()
        {
            if (Comp == null || Comp.Rounds <= 0)
            {
                Comp?.RequestReload(CasterPawn);
                return false;
            }
            CurrentShotIndex = shotIndex;
            bool fired = base.TryCastShot();
            if (fired)
            {
                Comp.ConsumeRound();
                shotIndex++;
            }
            return fired;
        }

        private bool FriendlyNear(IntVec3 cell)
        {
            if (CasterPawn?.Map == null || CasterPawn.Faction == null) return false;
            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(cell, CasterPawn.Map, 1.8f, true))
                if (thing is Pawn pawn && pawn != CasterPawn && pawn.Faction == CasterPawn.Faction) return true;
            return false;
        }
    }

    public class Projectile_Perimeter25 : Bullet
    {
        private bool initialized;
        private bool detonated;
        private bool retargeted;
        private bool programmingFailed;
        private IntVec3 programmedCell;
        private IntVec3 originalCell;
        private int initialTicks;

        private bool IsContact => def.defName == "EA_Projectile_Perimeter25Contact";
        private bool IsSecond => def.defName == "EA_Projectile_Perimeter25AirburstSecond";
        private float BlastRadius => IsContact ? 1.5f : 1.8f;

        protected override void Tick()
        {
            if (!initialized) InitializeProgramming();

            if (!IsContact && !programmingFailed && IsSecond && !retargeted && ticksToImpact <= initialTicks * 0.55f)
                RetargetSecondGrenade();

            if (!IsContact && !programmingFailed && ticksToImpact <= 2)
            {
                Airburst();
                return;
            }
            base.Tick();
        }

        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map impactMap = Map;
            IntVec3 impactCell = Position;
            base.Impact(hitThing, blockedByShield);
            if (!blockedByShield && impactMap != null) Detonate(impactMap, impactCell);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref initialized, "p25Initialized", false);
            Scribe_Values.Look(ref detonated, "p25Detonated", false);
            Scribe_Values.Look(ref retargeted, "p25Retargeted", false);
            Scribe_Values.Look(ref programmingFailed, "p25ProgrammingFailed", false);
            Scribe_Values.Look(ref programmedCell, "p25ProgrammedCell");
            Scribe_Values.Look(ref originalCell, "p25OriginalCell");
            Scribe_Values.Look(ref initialTicks, "p25InitialTicks", 0);
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            Vector3 direction = destination - origin;
            direction.y = 0f;
            if (direction.sqrMagnitude > 0.001f)
            {
                direction.Normalize();
                GenDraw.DrawLineBetween(drawLoc - direction * 0.28f, drawLoc, SimpleColor.Orange, 0.06f);
            }
        }

        private void InitializeProgramming()
        {
            initialized = true;
            initialTicks = Mathf.Max(1, ticksToImpact);
            Thing intendedThing = intendedTarget.HasThing ? intendedTarget.Thing : null;
            originalCell = intendedThing != null && intendedThing.Spawned
                ? intendedThing.Position
                : intendedTarget.IsValid && !intendedTarget.HasThing
                    ? intendedTarget.Cell
                    : destination.ToIntVec3();
            if (!intendedTarget.HasThing && launcher?.Faction != null && Map != null)
            {
                foreach (Thing thing in GenRadial.RadialDistinctThingsAround(originalCell, Map, 2f, true))
                {
                    if (thing is Pawn pawn && pawn.Spawned && !pawn.Dead && pawn.Faction != null && pawn.Faction.HostileTo(launcher.Faction))
                    {
                        originalCell = pawn.Position;
                        break;
                    }
                }
            }
            programmedCell = originalCell;
            if (IsContact || Map == null) return;

            float scatter = 0f;
            bool smoke = Vector39GuidanceUtility.LineHasSmoke(Map, origin.ToIntVec3(), originalCell);
            if (smoke)
            {
                scatter += 1.5f;
                programmingFailed = Rand.Chance(0.20f);
            }
            foreach (IntVec3 cell in GenSight.PointsOnLineOfSight(origin.ToIntVec3(), originalCell))
            {
                if (!cell.InBounds(Map)) continue;
                if (Map.gasGrid.DensityPercentAt(cell, GasType.ToxGas) >= 0.15f ||
                    Map.gasGrid.DensityPercentAt(cell, GasType.RotStink) >= 0.15f ||
                    Map.gasGrid.DensityPercentAt(cell, GasType.DeadlifeDust) >= 0.15f)
                {
                    scatter += 0.8f;
                    break;
                }
            }
            scatter += Map.weatherManager.RainRate * 0.3f + Map.weatherManager.SnowRate * 0.7f + Map.weatherManager.SandRate * 0.8f;
            if (scatter > 0.05f)
            {
                Vector2 offset = Rand.InsideUnitCircle * scatter;
                IntVec3 scattered = originalCell + new IntVec3(Mathf.RoundToInt(offset.x), 0, Mathf.RoundToInt(offset.y));
                if (scattered.InBounds(Map)) programmedCell = scattered;
            }
            destination = programmedCell.ToVector3Shifted();
        }

        private void RetargetSecondGrenade()
        {
            retargeted = true;
            if (Map == null) return;
            IntVec3 chosen = originalCell;
            Pawn targetPawn = intendedTarget.HasThing ? intendedTarget.Thing as Pawn : null;
            if (targetPawn != null && targetPawn.Spawned && !targetPawn.Dead)
                chosen = targetPawn.Position;
            else
            {
                foreach (Thing thing in GenRadial.RadialDistinctThingsAround(originalCell, Map, 3f, true))
                {
                    if (thing is Pawn pawn && !pawn.Dead && pawn.Spawned && launcher?.Faction != null && pawn.Faction != null && pawn.Faction.HostileTo(launcher.Faction))
                    {
                        chosen = pawn.Position;
                        break;
                    }
                }
            }
            if (!GenSight.LineOfSight(Position, chosen, Map)) return;
            programmedCell = chosen;
            Vector3 current = ExactPosition;
            origin = current;
            destination = chosen.ToVector3Shifted();
            ticksToImpact = Mathf.Max(1, Mathf.CeilToInt((destination - origin).MagnitudeHorizontal() / def.projectile.speed * 60f));
            FleckMaker.ThrowMicroSparks(current, Map);
        }

        private void Airburst()
        {
            if (detonated || Map == null) return;
            Map map = Map;
            IntVec3 cell = programmedCell.InBounds(map) ? programmedCell : Position;
            Detonate(map, cell);
            Destroy(DestroyMode.Vanish);
        }

        private void Detonate(Map map, IntVec3 cell)
        {
            if (detonated) return;
            detonated = true;
            GenExplosion.DoExplosion(cell, map, 0.55f, DamageDefOf.Bomb, launcher, 0, 0f);
            FleckMaker.ThrowSmoke(cell.ToVector3Shifted(), map, 1.15f);

            foreach (Thing thing in GenRadial.RadialDistinctThingsAround(cell, map, BlastRadius, true))
            {
                if (!(thing is Pawn pawn) || !CanAffectPawn(pawn, map)) continue;
                float distance = pawn.Position.DistanceTo(cell);
                float hitFactor = Mathf.Lerp(1f, 0.35f, Mathf.Clamp01(distance / BlastRadius));
                float roofFactor = 1f;
                RoofDef roof = map.roofGrid.RoofAt(pawn.Position);
                if (roof != null) roofFactor = roof.isThickRoof ? 0.4f : 0.7f;
                if (pawn.Downed) roofFactor *= 0.8f;

                ApplyFragment(pawn, cell, 11f * roofFactor, hitFactor);
                if (!CanAffectPawn(pawn, map)) continue;
                ApplyFragment(pawn, cell, 6f * roofFactor, hitFactor * 0.65f);
                if (!CanAffectPawn(pawn, map)) continue;
                ApplyFragment(pawn, cell, 6f * roofFactor, hitFactor * 0.65f);
                if (CanAffectPawn(pawn, map)) ApplySuppression(pawn);
            }
        }

        private void ApplyFragment(Pawn pawn, IntVec3 explosionCell, float damage, float hitChance)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned || pawn.Map == null) return;
            Map pawnMap = pawn.Map;
            if (!Rand.Chance(hitChance) || !GenSight.LineOfSight(explosionCell, pawn.Position, pawnMap)) return;
            float blockChance = CoverUtility.CalculateOverallBlockChance(pawn, explosionCell, pawnMap);
            float reduction = 0.60f;
            List<CoverInfo> covers = CoverUtility.CalculateCoverGiverSet(pawn, explosionCell, pawnMap);
            foreach (CoverInfo cover in covers)
            {
                Thing giver = cover.Thing;
                if (giver?.def?.plant != null) reduction = Mathf.Min(reduction, 0.25f);
                else if (giver?.def?.defName.IndexOf("sandbag", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    giver?.def?.defName.IndexOf("barricade", StringComparison.OrdinalIgnoreCase) >= 0)
                    reduction = Mathf.Min(reduction, 0.50f);
            }
            if (Rand.Chance(blockChance * (1f - reduction))) return;
            pawn.TakeDamage(new DamageInfo(DamageDefOf.Bullet, damage, 0.16f, -1f, launcher, null, EquipmentDef));
        }

        private void ApplySuppression(Pawn pawn)
        {
            if (pawn == null || pawn.Destroyed || pawn.Dead || !pawn.Spawned || pawn.health == null) return;
            HediffDef def = DefDatabase<HediffDef>.GetNamed(pawn.RaceProps.IsMechanoid
                ? "EA_PerimeterSensorDisruption"
                : "EA_PerimeterFragmentSuppression");
            Hediff hediff = pawn.health.hediffSet.GetFirstHediffOfDef(def);
            if (hediff == null)
            {
                hediff = HediffMaker.MakeHediff(def, pawn);
                pawn.health.AddHediff(hediff);
            }
            HediffComp_Disappears disappears = hediff.TryGetComp<HediffComp_Disappears>();
            if (disappears != null) disappears.ticksToDisappear = pawn.RaceProps.IsMechanoid ? 120 : 180;
        }

        private static bool CanAffectPawn(Pawn pawn, Map map)
        {
            return pawn != null && !pawn.Destroyed && !pawn.Dead && pawn.Spawned && pawn.Map == map;
        }
    }
}
