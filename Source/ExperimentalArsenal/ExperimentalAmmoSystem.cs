using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public static class PlayerWeaponControlUtility
    {
        public static Pawn HolderPawn(Thing thing)
        {
            return thing?.ParentHolder is Pawn_EquipmentTracker equipment ? equipment.pawn : null;
        }

        public static bool CanControl(Thing thing)
        {
            Pawn holder = HolderPawn(thing);
            return holder == null || holder.Faction == Faction.OfPlayer;
        }

        public static bool CanControl(Pawn pawn) => pawn != null && pawn.Faction == Faction.OfPlayer;
    }

    public class CompProperties_ExperimentalAmmo : CompProperties
    {
        public ThingDef ammoDef;
        public List<ThingDef> alternateAmmoDefs;
        public int magazineSize = 1;
        public int reloadTicks = 120;

        public CompProperties_ExperimentalAmmo()
        {
            compClass = typeof(CompExperimentalAmmo);
        }
    }

    public class CompExperimentalAmmo : ThingComp
    {
        private int rounds = -1;
        private ThingDef loadedAmmoDef;
        private ThingDef selectedAmmoDef;
        private bool reloadRequested;
        private int nextReloadAttemptTick;
        private int nextAutoSupplyTick;

        public CompProperties_ExperimentalAmmo Props => (CompProperties_ExperimentalAmmo)props;
        public int Rounds => Mathf.Max(0, rounds);
        public int MagazineSize => Mathf.Max(1, Props.magazineSize);
        public int MissingRounds => MagazineSize - Rounds;
        public ThingDef SelectedAmmoDef => selectedAmmoDef ?? Props.ammoDef;
        public ThingDef LoadedAmmoDef => loadedAmmoDef ?? SelectedAmmoDef;

        public Pawn HolderPawn
        {
            get
            {
                if (parent.ParentHolder is Pawn_EquipmentTracker equipment) return equipment.pawn;
                return null;
            }
        }

        public override void PostPostMake()
        {
            base.PostPostMake();
            rounds = MagazineSize;
            selectedAmmoDef = Props.ammoDef;
            loadedAmmoDef = Props.ammoDef;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref rounds, "eaAmmoRounds", MagazineSize);
            Scribe_Defs.Look(ref loadedAmmoDef, "eaLoadedAmmoDef");
            Scribe_Defs.Look(ref selectedAmmoDef, "eaSelectedAmmoDef");
            rounds = Mathf.Clamp(rounds, 0, MagazineSize);
            if (selectedAmmoDef == null) selectedAmmoDef = Props.ammoDef;
            if (loadedAmmoDef == null) loadedAmmoDef = selectedAmmoDef;
        }

        public override void Notify_Equipped(Pawn pawn)
        {
            base.Notify_Equipped(pawn);
            nextAutoSupplyTick = Find.TickManager.TicksGame + 30;
            if (pawn?.Faction != null && pawn.Faction.def != FactionDefOf.PlayerColony &&
                PhysicalAmmoUtility.CountInventoryAmmo(pawn, SelectedAmmoDef) == 0)
            {
                Thing reserve = ThingMaker.MakeThing(SelectedAmmoDef);
                reserve.stackCount = Mathf.Min(SelectedAmmoDef.stackLimit, MagazineSize * 2);
                if (pawn.inventory?.innerContainer == null || !pawn.inventory.innerContainer.TryAdd(reserve, true))
                    reserve.Destroy(DestroyMode.Vanish);
            }
        }

        public override bool CompAllowVerbCast(Verb verb)
        {
            if (!base.CompAllowVerbCast(verb)) return false;
            if (Rounds > 0) return true;
            RequestReload(HolderPawn);
            return false;
        }

        public override string CompInspectStringExtra()
        {
            string status = "EA_Ammo_MagazineStatus".Translate(Rounds, MagazineSize, LoadedAmmoDef.LabelCap);
            Pawn pawn = HolderPawn;
            return pawn == null
                ? status
                : status + "\n" + "EA_Ammo_ReserveStatus".Translate(
                    PhysicalAmmoUtility.CountInventoryAmmo(pawn, SelectedAmmoDef),
                    PhysicalAmmoUtility.DesiredReserveCount(pawn, SelectedAmmoDef));
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            foreach (Gizmo gizmo in GetEquippedAmmoGizmos()) yield return gizmo;
        }

        public IEnumerable<Gizmo> GetEquippedAmmoGizmos()
        {
            if (!PlayerWeaponControlUtility.CanControl(HolderPawn)) yield break;
            yield return new Gizmo_UnifiedWeaponPanel(parent, HolderPawn);

            Pawn pawn = HolderPawn;
            Command_Action reload = new Command_Action
            {
                defaultLabel = "EA_Ammo_Reload".Translate(),
                defaultDesc = "EA_Ammo_ReloadDesc".Translate(parent.LabelCap, Props.reloadTicks.ToStringTicksToPeriod()),
                icon = SelectedAmmoDef.uiIcon,
                action = delegate { TryStartReload(pawn, true); }
            };
            if (Rounds >= MagazineSize && LoadedAmmoDef == SelectedAmmoDef)
                reload.Disable("EA_Ammo_MagazineFull".Translate());
            yield return reload;
        }

        public bool Accepts(ThingDef ammoDef)
        {
            if (ammoDef == Props.ammoDef) return true;
            return Props.alternateAmmoDefs != null && Props.alternateAmmoDefs.Contains(ammoDef);
        }

        public bool ConsumeRound()
        {
            if (Rounds <= 0) return false;
            rounds--;
            if (rounds == 0) RequestReload(HolderPawn);
            return true;
        }

        public void RefundRound()
        {
            rounds = Mathf.Min(MagazineSize, Rounds + 1);
        }

        public void SelectAmmo(ThingDef ammoDef)
        {
            if (ammoDef == null || !Accepts(ammoDef) || selectedAmmoDef == ammoDef) return;
            Pawn pawn = HolderPawn;
            UnloadMagazine(pawn);
            selectedAmmoDef = ammoDef;
            loadedAmmoDef = ammoDef;
            RequestReload(pawn);
        }

        public void UnloadMagazine(Pawn pawn)
        {
            if (Rounds <= 0 || LoadedAmmoDef == null)
            {
                rounds = 0;
                return;
            }

            Thing ammo = ThingMaker.MakeThing(LoadedAmmoDef);
            ammo.stackCount = Rounds;
            rounds = 0;
            if (pawn?.inventory?.innerContainer != null && pawn.inventory.innerContainer.TryAdd(ammo, true)) return;
            if (pawn != null && pawn.Spawned)
                GenPlace.TryPlaceThing(ammo, pawn.Position, pawn.Map, ThingPlaceMode.Near);
            else
                ammo.Destroy(DestroyMode.Vanish);
        }

        public int ReloadFrom(Thing ammo)
        {
            if (ammo == null || ammo.Destroyed || ammo.def != SelectedAmmoDef || MissingRounds <= 0) return 0;
            if (Rounds > 0 && LoadedAmmoDef != ammo.def) return 0;
            loadedAmmoDef = ammo.def;
            int loaded = Mathf.Min(MissingRounds, ammo.stackCount);
            rounds += loaded;
            reloadRequested = false;
            if (loaded == ammo.stackCount) ammo.Destroy(DestroyMode.Vanish);
            else ammo.stackCount -= loaded;
            return loaded;
        }

        public void RequestReload(Pawn pawn)
        {
            if (pawn == null || MissingRounds <= 0) return;
            reloadRequested = true;
            if (nextReloadAttemptTick <= 0)
                nextReloadAttemptTick = Find.TickManager.TicksGame + 1;
        }

        public void ProcessPendingReload(Pawn pawn)
        {
            if (!reloadRequested || pawn == null || !pawn.Spawned ||
                Find.TickManager.TicksGame < nextReloadAttemptTick) return;
            nextReloadAttemptTick = Find.TickManager.TicksGame + 60;
            if (TryStartReload(pawn, false)) reloadRequested = false;
        }

        public bool TryStartReload(Pawn pawn, bool showMessages)
        {
            if (pawn == null || !pawn.Spawned || MissingRounds <= 0) return false;
            Thing inventoryAmmo = PhysicalAmmoUtility.FindInventoryAmmo(pawn, SelectedAmmoDef);
            Thing mapAmmo = inventoryAmmo == null ? PhysicalAmmoUtility.FindMapAmmo(pawn, SelectedAmmoDef) : null;
            Thing ammo = inventoryAmmo ?? mapAmmo;
            if (ammo == null)
            {
                if (showMessages)
                    Messages.Message("EA_Ammo_NoAmmo".Translate(SelectedAmmoDef.LabelCap), pawn,
                        MessageTypeDefOf.RejectInput, false);
                return false;
            }

            if (pawn.CurJobDef == ExperimentalAmmoDefOf.EA_ReloadExperimentalWeapon)
            {
                reloadRequested = false;
                return true;
            }

            Job job = JobMaker.MakeJob(ExperimentalAmmoDefOf.EA_ReloadExperimentalWeapon);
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

            int desired = PhysicalAmmoUtility.DesiredReserveCount(pawn, SelectedAmmoDef);
            int carried = PhysicalAmmoUtility.CountInventoryAmmo(pawn, SelectedAmmoDef);
            int missing = desired - carried;
            if (missing <= 0) return;
            Thing mapAmmo = PhysicalAmmoUtility.FindMapAmmo(pawn, SelectedAmmoDef);
            if (mapAmmo == null || pawn.CurJob?.playerForced == true) return;
            Job take = JobMaker.MakeJob(JobDefOf.TakeInventory, mapAmmo);
            take.count = Mathf.Min(missing, mapAmmo.stackCount);
            pawn.jobs.TryTakeOrderedJob(take, JobTag.Misc);
        }
    }

    /// <summary>
    /// RimWorld asks only the primary CompEquippable for commands shown while a
    /// pawn is selected. The physical magazine is a separate component, so this
    /// bridge forwards its indicator and reload command to the pawn command bar.
    /// </summary>
    public class CompEquippable_ExperimentalAmmoBridge : CompEquippable
    {
        public override IEnumerable<Gizmo> CompGetEquippedGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetEquippedGizmosExtra()) yield return gizmo;

            CompExperimentalAmmo ammo = parent.GetComp<CompExperimentalAmmo>();
            if (ammo == null) yield break;
            foreach (Gizmo gizmo in ammo.GetEquippedAmmoGizmos()) yield return gizmo;
        }
    }

    [DefOf]
    public static class ExperimentalAmmoDefOf
    {
        public static JobDef EA_ReloadExperimentalWeapon;

        static ExperimentalAmmoDefOf()
        {
            DefOfHelper.EnsureInitializedInCtor(typeof(ExperimentalAmmoDefOf));
        }
    }

    public class Verb_ExperimentalAmmoShoot : Verb_Shoot
    {
        protected CompExperimentalAmmo AmmoComp => EquipmentSource?.GetComp<CompExperimentalAmmo>();

        protected bool TryCastProjectileWithoutAmmo()
        {
            return base.TryCastShot();
        }

        protected override bool TryCastShot()
        {
            CompExperimentalAmmo comp = AmmoComp;
            if (comp == null) return base.TryCastShot();
            if (!comp.ConsumeRound())
            {
                comp.RequestReload(CasterPawn);
                return false;
            }
            bool fired = base.TryCastShot();
            if (!fired) comp.RefundRound();
            return fired;
        }
    }

    public class JobDriver_ReloadExperimentalWeapon : JobDriver
    {
        private Thing MapAmmo => job.GetTarget(TargetIndex.A).Thing;
        private ThingWithComps Weapon => job.GetTarget(TargetIndex.B).Thing as ThingWithComps;

        public override string GetReport()
        {
            return "EA_Ammo_ReloadingReport".Translate(Weapon?.LabelShort ?? "Unknown".Translate());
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

            CompExperimentalAmmo comp = Weapon?.GetComp<CompExperimentalAmmo>();
            Toil reload = Toils_General.Wait(comp?.Props.reloadTicks ?? 120);
            if (ammo != null) reload.WithProgressBarToilDelay(TargetIndex.A, false, -0.5f);
            yield return reload;

            yield return Toils_General.Do(delegate
            {
                CompExperimentalAmmo currentComp = Weapon?.GetComp<CompExperimentalAmmo>();
                if (currentComp == null) return;
                Thing source = MapAmmo;
                if (source == null || source.Destroyed)
                    source = PhysicalAmmoUtility.FindInventoryAmmo(pawn, currentComp.SelectedAmmoDef);
                int loaded = currentComp.ReloadFrom(source);
                if (loaded > 0 && pawn.Map != null)
                    MoteMaker.ThrowText(pawn.DrawPos, pawn.Map, "+" + loaded + " " + "EA_Ammo_RoundsShort".Translate(), 3.2f);
            });
        }
    }

    public class MapComponent_ExperimentalAmmoLogistics : MapComponent
    {
        public MapComponent_ExperimentalAmmoLogistics(Map map) : base(map)
        {
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            if (Find.TickManager.TicksGame % 60 != 0) return;
            foreach (Pawn pawn in map.mapPawns.FreeColonistsSpawned)
            {
                CompExperimentalAmmo comp = pawn.equipment?.Primary?.GetComp<CompExperimentalAmmo>();
                if (comp == null) continue;
                comp.ProcessPendingReload(pawn);
                if (Find.TickManager.TicksGame % 300 == 0) comp.TryAutoSupply(pawn);
            }
        }
    }

    public class CompExperimentalAmmoOrders : ThingComp
    {
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(selPawn)) yield return option;
            if (!PlayerWeaponControlUtility.CanControl(selPawn)) yield break;
            CompExperimentalAmmo weaponComp = selPawn?.equipment?.Primary?.GetComp<CompExperimentalAmmo>();
            if (weaponComp == null || !weaponComp.Accepts(parent.def)) yield break;

            string label = "EA_Ammo_TakeAmmo".Translate(parent.LabelCap);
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
                yield return new FloatMenuOption(label + ": " + "EA_Ammo_NoCarryCapacity".Translate(), null);
                yield break;
            }

            yield return new FloatMenuOption(label, delegate
            {
                int desired = Mathf.Clamp(
                    PhysicalAmmoUtility.DesiredReserveCount(selPawn, parent.def) -
                    PhysicalAmmoUtility.CountInventoryAmmo(selPawn, parent.def), 1, maxCount);
                Find.WindowStack.Add(new Dialog_Slider(
                    count => "EA_Ammo_TakeAmmoCount".Translate(parent.LabelCap, count),
                    1, maxCount, count => OrderTakeAmmo(selPawn, count), desired, 1f));
            });
        }

        private void OrderTakeAmmo(Pawn pawn, int count)
        {
            if (parent.Destroyed || !parent.Spawned || count <= 0) return;
            Job job = JobMaker.MakeJob(JobDefOf.TakeInventory, parent);
            job.count = Mathf.Min(count, parent.stackCount);
            pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
        }
    }

    public class Gizmo_ExperimentalMagazine : Gizmo
    {
        private readonly CompExperimentalAmmo comp;

        public Gizmo_ExperimentalMagazine(CompExperimentalAmmo comp)
        {
            this.comp = comp;
        }

        public override float GetWidth(float maxWidth) => 190f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect outer = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawWindowBackground(outer);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(outer.x + 8f, outer.y + 4f, outer.width - 16f, 22f),
                "EA_Ammo_MagazineGizmo".Translate());
            Rect bar = new Rect(outer.x + 10f, outer.y + 27f, outer.width - 20f, 23f);
            Widgets.FillableBar(bar, comp.Rounds / (float)comp.MagazineSize);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, comp.Rounds + " / " + comp.MagazineSize);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(outer.x + 10f, outer.y + 53f, outer.width - 20f, 19f),
                comp.LoadedAmmoDef.LabelCap);
            Text.Font = GameFont.Small;
            return new GizmoResult(GizmoState.Clear);
        }
    }
}
