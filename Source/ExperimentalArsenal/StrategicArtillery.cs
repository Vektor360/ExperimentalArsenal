using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace ExperimentalArsenal
{
    public enum StrategicShellMode { HighExplosive, BunkerBuster }

    public sealed class StrategicGunStats
    {
        public int Range, Crew, OperationTicks, StrategicDamage, LocalDamage, ShockwaveDamage, SecondaryBlasts, CraterRadius;
        public float AccuracyNear, AccuracyFar, Radius, ShockwaveRadius, ArmorPenetration;
        public string ShellDefName, ImpactSoundDefName;

        public static StrategicGunStats For(ThingDef def, StrategicShellMode mode)
        {
            switch (def.defName)
            {
                case "EA_Turret_Dora":
                    return mode == StrategicShellMode.BunkerBuster
                        ? new StrategicGunStats { Range = 120, Crew = 6, OperationTicks = 30000, StrategicDamage = 340, LocalDamage = 600, ShockwaveDamage = 42, SecondaryBlasts = 4, CraterRadius = 10, AccuracyNear = .75f, AccuracyFar = .60f, Radius = 10f, ShockwaveRadius = 20f, ArmorPenetration = .95f, ShellDefName = "EA_Ammo_800mmDoraPenetrator", ImpactSoundDefName = "EA_StrategicImpact_Dora" }
                        : new StrategicGunStats { Range = 120, Crew = 6, OperationTicks = 30000, StrategicDamage = 280, LocalDamage = 360, ShockwaveDamage = 48, SecondaryBlasts = 8, CraterRadius = 16, AccuracyNear = .75f, AccuracyFar = .60f, Radius = 21f, ShockwaveRadius = 32f, ArmorPenetration = .50f, ShellDefName = "EA_Ammo_800mmDoraHE", ImpactSoundDefName = "EA_StrategicImpact_Dora" };
                case "EA_Turret_ParisGun":
                    return new StrategicGunStats { Range = 160, Crew = 4, OperationTicks = 22000, StrategicDamage = 100, LocalDamage = 125, ShockwaveDamage = 20, SecondaryBlasts = 2, CraterRadius = 6, AccuracyNear = .45f, AccuracyFar = .28f, Radius = 8.5f, ShockwaveRadius = 14f, ArmorPenetration = .30f, ShellDefName = "EA_Ammo_210mmParisShell", ImpactSoundDefName = "EA_StrategicImpact_Paris" };
                default:
                    return new StrategicGunStats { Range = 80, Crew = 4, OperationTicks = 25000, StrategicDamage = 180, LocalDamage = 280, ShockwaveDamage = 36, SecondaryBlasts = 5, CraterRadius = 12, AccuracyNear = .60f, AccuracyFar = .40f, Radius = 16f, ShockwaveRadius = 25f, ArmorPenetration = .45f, ShellDefName = "EA_Ammo_600mmKarlShell", ImpactSoundDefName = "EA_StrategicImpact_Karl" };
            }
        }
    }

    public class StrategicImpactVisual : IExposable
    {
        public IntVec3 cell;
        public float radius;
        public int age;
        public string soundDefName;

        public void ExposeData()
        {
            Scribe_Values.Look(ref cell, "cell");
            Scribe_Values.Look(ref radius, "radius");
            Scribe_Values.Look(ref age, "age");
            Scribe_Values.Look(ref soundDefName, "soundDefName");
        }
    }

    public class MapComponent_StrategicImpactEffects : MapComponent
    {
        private List<StrategicImpactVisual> effects = new List<StrategicImpactVisual>();

        public MapComponent_StrategicImpactEffects(Map map) : base(map) { }

        public void Start(IntVec3 cell, StrategicGunStats stats)
        {
            effects.Add(new StrategicImpactVisual { cell = cell, radius = stats.ShockwaveRadius, soundDefName = stats.ImpactSoundDefName });
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref effects, "eaStrategicImpactEffects", LookMode.Deep);
            effects ??= new List<StrategicImpactVisual>();
        }

        public override void MapComponentTick()
        {
            base.MapComponentTick();
            for (int i = effects.Count - 1; i >= 0; i--)
            {
                StrategicImpactVisual effect = effects[i];
                effect.age++;
                if (effect.age == 1)
                {
                    SoundDef sound = DefDatabase<SoundDef>.GetNamed(effect.soundDefName, false);
                    sound?.PlayOneShot(new TargetInfo(effect.cell, map));
                    if (Find.CurrentMap == map) Find.CameraDriver?.shaker.DoShake(Mathf.Clamp(effect.radius * .8f, 8f, 26f), 110);
                }
                if (effect.age == 1 || effect.age == 9 || effect.age == 22)
                {
                    float phase = effect.age == 1 ? 1f : effect.age == 9 ? .66f : .42f;
                    FleckMaker.ThrowLightningGlow(effect.cell.ToVector3Shifted(), map, effect.radius * .72f * phase);
                    FleckMaker.ThrowFireGlow(effect.cell.ToVector3Shifted(), map, effect.radius * .55f * phase);
                    int puffs = Mathf.Clamp(Mathf.RoundToInt(effect.radius * phase), 6, 28);
                    for (int p = 0; p < puffs; p++)
                    {
                        Vector3 position = effect.cell.ToVector3Shifted() + Gen.RandomHorizontalVector(effect.radius * Rand.Range(.12f, .95f));
                        FleckMaker.ThrowDustPuffThick(position, map, Rand.Range(2.2f, 5.8f) * phase, new Color(.26f, .22f, .18f));
                    }
                }
                if (effect.age == 26)
                    DefDatabase<SoundDef>.GetNamed("Explosion_Thump").PlayOneShot(new TargetInfo(effect.cell, map));
                if (effect.age <= 150 && effect.age % 3 == 0)
                {
                    Vector3 smoke = effect.cell.ToVector3Shifted() + Gen.RandomHorizontalVector(effect.radius * Rand.Range(.05f, .82f));
                    FleckMaker.ThrowSmoke(smoke, map, Rand.Range(2.2f, 5.5f));
                }
                if (effect.age > 180) effects.RemoveAt(i);
            }
        }
    }

    public class Building_StrategicArtillery : Building_ColossalArtillery
    {
        private readonly Dictionary<Pawn, int> crewLastSeen = new Dictionary<Pawn, int>();
        private readonly Dictionary<Pawn, int> crewNextMove = new Dictionary<Pawn, int>();
        private WorldObject missionTarget;
        private IntVec3 localTargetCell = IntVec3.Invalid;
        private int shotsRemaining;
        private int operationProgress;
        private int shotsFiredInMission;
        private int lastStrategicReloadAttemptTick = -9999;
        private int lastCrewFlavorTick = -9999;
        private float rangingBonus;
        private StrategicShellMode shellMode;

        public bool HasStrategicMission => missionTarget != null && !missionTarget.Destroyed && shotsRemaining != 0;
        public StrategicGunStats Stats => StrategicGunStats.For(def, shellMode);
        public int ActiveStrategicCrew { get { RemoveInactiveCrew(); return crewLastSeen.Count; } }
        public int TargetDistance => missionTarget == null ? 0 : Mathf.RoundToInt(Find.WorldGrid.ApproxDistanceInTiles(Map.Tile, missionTarget.Tile));
        public int RequiredOperationWork
        {
            get
            {
                // Ten real seconds with a full crew on the firing map, rising smoothly
                // to the original maximum preparation time at the gun's range limit.
                float fraction = Mathf.Clamp01((float)TargetDistance / Mathf.Max(1, Stats.Range));
                float curved = Mathf.Pow(fraction, 0.82f);
                return Mathf.RoundToInt(Mathf.Lerp(600f * Stats.Crew, Stats.OperationTicks, curved));
            }
        }
        public float OperationPercent => Mathf.Clamp01((float)operationProgress / RequiredOperationWork);

        protected override void Tick()
        {
            base.Tick();
            RemoveInactiveCrew();
            if (missionTarget != null && missionTarget.Destroyed && shotsRemaining != 0)
            {
                FinishMission();
                return;
            }
            if (!HasStrategicMission) return;
            UpdateStrategicAim();
            if (ActiveStrategicCrew == 0) return;
            CompRefuelable ammo = GetComp<CompRefuelable>();
            if (ammo == null || !ammo.HasFuel) return;

            operationProgress += Mathf.Max(1, ActiveStrategicCrew);
            if (operationProgress < RequiredOperationWork) return;
            operationProgress = 0;
            LaunchStrategicShell();
            ammo.ConsumeFuel(1f);
            shotsFiredInMission++;
            rangingBonus = Mathf.Min(.20f, rangingBonus + .05f);
            if (shotsRemaining > 0) shotsRemaining--;
            if (shotsRemaining == 0) FinishMission();
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref missionTarget, "strategicMissionTarget");
            Scribe_Values.Look(ref localTargetCell, "strategicLocalTarget", IntVec3.Invalid);
            Scribe_Values.Look(ref shotsRemaining, "strategicShotsRemaining");
            Scribe_Values.Look(ref operationProgress, "strategicOperationProgress");
            Scribe_Values.Look(ref shotsFiredInMission, "strategicShotsFired");
            Scribe_Values.Look(ref lastStrategicReloadAttemptTick, "strategicLastReloadAttempt", -9999);
            Scribe_Values.Look(ref rangingBonus, "strategicRangingBonus");
            Scribe_Values.Look(ref shellMode, "strategicShellMode");
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string strategic = HasStrategicMission
                ? "EA_Strategic_StatusActive".Translate(missionTarget.LabelCap, shotsRemaining < 0 ? "∞" : shotsRemaining.ToString(), ActiveStrategicCrew, Stats.Crew, OperationPercent.ToStringPercent())
                : "EA_Strategic_StatusIdle".Translate();
            if (HasStrategicMission)
                strategic += "\n" + "EA_Strategic_Timing".Translate(TargetDistance, Mathf.CeilToInt((float)RequiredOperationWork / Mathf.Max(1, Stats.Crew)).ToStringTicksToPeriod(), EstimatedFlightTicks().ToStringTicksToPeriod());
            return text.NullOrEmpty() ? strategic : text + "\n" + strategic;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo g in base.GetGizmos()) yield return g;
            if (Faction != Faction.OfPlayer) yield break;

            yield return new Gizmo_UnifiedWeaponPanel(this);

            Command_Action fire = new Command_Action
            {
                defaultLabel = "EA_Strategic_SelectTarget".Translate(),
                defaultDesc = "EA_Strategic_SelectTargetDesc".Translate(Stats.Range),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", true),
                action = BeginWorldTargeting
            };
            if (HasStrategicMission) fire.Disable("EA_Strategic_AlreadyAssigned".Translate());
            yield return fire;

            Command_Action tacticalFire = new Command_Action
            {
                defaultLabel = "EA_Strategic_TacticalTarget".Translate(),
                defaultDesc = "EA_Strategic_TacticalTargetDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/Attack", true),
                action = BeginTacticalTargeting
            };
            if (HasStrategicMission) tacticalFire.Disable("EA_Strategic_AlreadyAssigned".Translate());
            yield return tacticalFire;

            if (def.defName == "EA_Turret_Dora")
            {
                yield return new Command_Action
                {
                    defaultLabel = shellMode == StrategicShellMode.HighExplosive ? "EA_Strategic_DoraHE".Translate() : "EA_Strategic_DoraPenetrator".Translate(),
                    defaultDesc = "EA_Strategic_DoraModeDesc".Translate(),
                    icon = ContentFinder<Texture2D>.Get(shellMode == StrategicShellMode.HighExplosive ? "Things/Item/Resource/EA_Ammo_800mmDoraHE" : "Things/Item/Resource/EA_Ammo_800mmDoraPenetrator", true),
                    action = delegate { shellMode = shellMode == StrategicShellMode.HighExplosive ? StrategicShellMode.BunkerBuster : StrategicShellMode.HighExplosive; }
                };
            }

            if (HasStrategicMission)
            {
                yield return new Command_Action
                {
                    defaultLabel = "EA_Strategic_CallCrew".Translate(),
                    defaultDesc = "EA_Strategic_CallCrewDesc".Translate(Stats.Crew),
                    icon = ContentFinder<Texture2D>.Get("UI/Commands/Draft", true),
                    action = ForceFullCrew
                };
                yield return new Command_Action { defaultLabel = "EA_Strategic_Cancel".Translate(), defaultDesc = "EA_Strategic_CancelDesc".Translate(), icon = TexCommand.ClearPrioritizedWork, action = CancelMission };
            }
        }

        private void BeginWorldTargeting()
        {
            CameraJumper.TryJump(Map.Tile, CameraJumper.MovementMode.Cut);
            Find.WorldTargeter.BeginTargeting(delegate(GlobalTargetInfo target)
            {
                WorldObject wo = WorldTargetAt(target);
                if (!CanBombard(wo, out string reason)) { Messages.Message(reason, MessageTypeDefOf.RejectInput, false); return false; }
                SelectImpactPoint(wo);
                return true;
            }, true, ContentFinder<Texture2D>.Get("UI/Commands/Attack", true), true, null,
            target => TargetLabel(target), target => CanBombard(WorldTargetAt(target), out _), Map.Tile, true);
        }

        private TaggedString TargetLabel(GlobalTargetInfo target)
        {
            if (!target.IsValid || !target.IsWorldTarget || !target.Tile.Valid || Map == null || !Map.Tile.Valid)
                return TaggedString.Empty;
            int distance = Mathf.RoundToInt(Find.WorldGrid.ApproxDistanceInTiles(Map.Tile, target.Tile));
            return "EA_Strategic_TargetDistance".Translate(distance, Stats.Range);
        }

        private WorldObject WorldTargetAt(GlobalTargetInfo target)
        {
            if (!target.IsValid || !target.IsWorldTarget || !target.Tile.Valid) return null;
            return target.WorldObject ?? Find.WorldObjects.MapParentAt(target.Tile);
        }

        private void BeginTacticalTargeting()
        {
            if (Map?.Parent == null) return;
            TargetingParameters parms = TargetingParameters.ForCell();
            Find.Targeter.BeginTargeting(parms, delegate(LocalTargetInfo target)
            {
                if (!target.IsValid || !target.Cell.InBounds(Map)) return;
                SelectSalvo(Map.Parent, target.Cell);
            }, null, null, ContentFinder<Texture2D>.Get("UI/Commands/Attack", true));
        }

        private bool CanBombard(WorldObject target, out string reason)
        {
            if (target == null || target.Destroyed || !target.Tile.Valid || Map == null || !Map.Tile.Valid) { reason = "EA_Strategic_InvalidTarget".Translate(); return false; }
            int distance = Mathf.RoundToInt(Find.WorldGrid.ApproxDistanceInTiles(Map.Tile, target.Tile));
            if (distance > Stats.Range) { reason = "EA_Strategic_OutOfRange".Translate(distance, Stats.Range); return false; }
            reason = null;
            return true;
        }

        private void SelectSalvo(WorldObject target, IntVec3 cell)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            foreach (int count in new[] { 1, 3, 5, -1 })
            {
                int captured = count;
                string label = captured < 0 ? "EA_Strategic_UntilDestroyed".Translate() : "EA_Strategic_ShellCount".Translate(captured);
                options.Add(new FloatMenuOption(label, delegate { AssignMission(target, captured, cell); }));
            }
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void SelectImpactPoint(WorldObject target)
        {
            MapParent parent = target as MapParent;
            if (parent != null && parent.HasMap)
            {
                CameraJumper.TryJump(parent.Map.Center, parent.Map);
                TargetingParameters parms = TargetingParameters.ForCell();
                Find.Targeter.BeginTargeting(parms, delegate(LocalTargetInfo cell) { SelectSalvo(target, cell.Cell); });
            }
            else SelectSalvo(target, IntVec3.Invalid);
        }

        private void ForceFullCrew()
        {
            if (!HasStrategicMission) return;
            List<Pawn> candidates = Map.mapPawns.FreeColonistsSpawned
                .Where(p => !p.Downed && p.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation))
                .OrderBy(p => p.Position.DistanceToSquared(Position)).ToList();
            int assigned = 0;
            for (int slot = 0; slot < Stats.Crew; slot++)
            {
                IntVec3 cell = StrategicCrewCell(slot);
                if (!cell.InBounds(Map) || !cell.Standable(Map)) continue;
                Pawn pawn = candidates.FirstOrDefault(p => p.CanReach(cell, PathEndMode.OnCell, Danger.Deadly) && p.CanReserve(cell));
                if (pawn == null) continue;
                candidates.Remove(pawn);
                Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("EA_OperateStrategicArtillery"), this, cell);
                job.playerForced = true;
                if (pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc)) assigned++;
            }
            Messages.Message("EA_Strategic_CrewCalled".Translate(assigned, Stats.Crew), this, assigned > 0 ? MessageTypeDefOf.TaskCompletion : MessageTypeDefOf.RejectInput, false);
        }

        private void AssignMission(WorldObject target, int count, IntVec3 cell)
        {
            missionTarget = target;
            localTargetCell = cell;
            shotsRemaining = count;
            operationProgress = 0;
            shotsFiredInMission = 0;
            rangingBonus = 0f;
            Messages.Message("EA_Strategic_MissionAssigned".Translate(target.LabelCap), this, MessageTypeDefOf.TaskCompletion, false);
        }

        private void CancelMission()
        {
            if (shotsFiredInMission > 0) Find.World.GetComponent<WorldComponent_StrategicArtillery>().RegisterMissionRetaliation(missionTarget, Map.Parent, shotsFiredInMission);
            missionTarget = null; shotsRemaining = 0; operationProgress = 0; shotsFiredInMission = 0; rangingBonus = 0f;
        }

        private void FinishMission()
        {
            WorldObject target = missionTarget;
            MapParent source = Map.Parent;
            int fired = shotsFiredInMission;
            missionTarget = null; operationProgress = 0; shotsFiredInMission = 0; rangingBonus = 0f;
            Find.World.GetComponent<WorldComponent_StrategicArtillery>().RegisterMissionRetaliation(target, source, fired);
        }

        private void LaunchStrategicShell()
        {
            PlayStrategicMuzzleEffects();
            int flightTicks = EstimatedFlightTicks();
            WorldObject_StrategicShell shell = (WorldObject_StrategicShell)WorldObjectMaker.MakeWorldObject(DefDatabase<WorldObjectDef>.GetNamed("EA_StrategicShellInFlight"));
            shell.Configure(Map.Parent, missionTarget, localTargetCell, def.defName, shellMode, rangingBonus, flightTicks);
            shell.Tile = Map.Tile;
            Find.WorldObjects.Add(shell);
            Messages.Message("EA_Strategic_ShellLaunched".Translate(missionTarget.LabelCap, flightTicks.ToStringTicksToPeriod()), this, MessageTypeDefOf.NeutralEvent, false);
        }

        public void NotifyStrategicCrew(Pawn pawn) { if (pawn != null && !pawn.Destroyed) crewLastSeen[pawn] = Find.TickManager.TicksGame; }

        public bool TryStartStrategicReload(Pawn pawn, IntVec3 returnCell)
        {
            CompRefuelable ammo = GetComp<CompRefuelable>();
            int now = Find.TickManager.TicksGame;
            if (ammo == null || ammo.HasFuel || pawn == null || now - lastStrategicReloadAttemptTick < 90) return false;
            lastStrategicReloadAttemptTick = now;
            if (!RefuelWorkGiverUtility.CanRefuel(pawn, this, true)) return false;
            Job reload = RefuelWorkGiverUtility.RefuelJob(pawn, this, true, JobDefOf.Refuel, JobDefOf.RefuelAtomic);
            if (reload == null) return false;
            Job resume = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("EA_OperateStrategicArtillery"), this, returnCell);
            resume.playerForced = true;
            if (!pawn.jobs.TryTakeOrderedJob(reload, JobTag.Misc)) return false;
            pawn.jobs.jobQueue.EnqueueFirst(resume, JobTag.Misc);
            Messages.Message("EA_Strategic_AutoReload".Translate(pawn.LabelShort, LabelShort), this, MessageTypeDefOf.NeutralEvent, false);
            return true;
        }

        public void UpdateCrewFlavor(Pawn pawn, IntVec3 homeCell)
        {
            int slot = -1;
            for (int i = 0; i < Stats.Crew; i++) if (StrategicCrewCell(i) == homeCell) { slot = i; break; }
            if (slot < 0) return;
            int now = Find.TickManager.TicksGame;

            // The last crew member acts as commander and periodically calls corrections.
            if (slot == Stats.Crew - 1 && now - lastCrewFlavorTick > 720)
            {
                lastCrewFlavorTick = now + Rand.Range(-90, 120);
                string key = "EA_Strategic_CrewCall_" + Rand.RangeInclusive(1, 4);
                MoteMaker.ThrowText(pawn.DrawPos, Map, key.Translate(), 3.2f);
            }

            if (slot == Stats.Crew - 1 && !pawn.pather.Moving && (!crewNextMove.TryGetValue(pawn, out int nextMove) || now >= nextMove))
            {
                IntVec3 destination = homeCell;
                if (pawn.Position == homeCell)
                {
                    List<IntVec3> nearby = GenAdj.CellsAdjacent8Way(pawn).Where(c => c.InBounds(Map) && c.Standable(Map) && !GenAdj.OccupiedRect(this).Contains(c)).OrderBy(c => c.DistanceToSquared(Position)).ToList();
                    if (nearby.Count > 0) destination = nearby[0];
                }
                if (destination != pawn.Position && pawn.CanReach(destination, PathEndMode.OnCell, Danger.Deadly))
                    pawn.pather.StartPath(destination, PathEndMode.OnCell);
                crewNextMove[pawn] = now + Rand.Range(240, 420);
            }

            // Wheel operators visibly alternate their attention between the carriage
            // and the target while the barrel performs its small laying corrections.
            if (slot < 2)
            {
                float side = ((now / 90 + slot) & 1) == 0 ? -1f : 1f;
                Vector3 look = Position.ToVector3Shifted() + AimDirection() * 3f + new Vector3(AimDirection().z, 0f, -AimDirection().x) * side;
                pawn.rotationTracker.FaceCell(look.ToIntVec3());
            }
            else pawn.rotationTracker.FaceCell(Position);
        }

        private int EstimatedFlightTicks()
        {
            float fraction = Mathf.Clamp01((float)TargetDistance / Mathf.Max(1, Stats.Range));
            return Mathf.RoundToInt(Mathf.Lerp(30f, 2500f, Mathf.Pow(fraction, .9f)));
        }

        private float TargetAimAngle()
        {
            if (missionTarget != null && missionTarget.Tile == Map.Tile && localTargetCell.IsValid)
            {
                IntVec3 delta = localTargetCell - Position;
                if (delta.x != 0 || delta.z != 0) return Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            }
            int tile = missionTarget?.Tile ?? Map.Tile;
            return Mathf.Repeat(Gen.HashCombineInt(Map.Tile, tile) * 0.6180339f, 360f);
        }

        private Vector3 AimDirection()
        {
            float radians = TargetAimAngle() * Mathf.Deg2Rad;
            return new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
        }

        private void UpdateStrategicAim()
        {
            if (Top == null) return;
            float settle = Mathf.Clamp01(OperationPercent / .92f);
            float correction = Mathf.Sin((Find.TickManager.TicksGame + thingIDNumber) * .035f) * Mathf.Lerp(3.5f, 0f, settle);
            Top.CurRotation = TargetAimAngle() + correction;
        }

        private void PlayStrategicMuzzleEffects()
        {
            if (Map == null) return;
            UpdateStrategicAim();
            Vector3 direction = AimDirection();
            float barrel = def.defName == "EA_Turret_Dora" ? 4.9f : def.defName == "EA_Turret_ParisGun" ? 4.3f : 3.1f;
            Vector3 muzzle = DrawPos + direction * barrel;
            FleckMaker.ThrowFireGlow(muzzle, Map, def.defName == "EA_Turret_Dora" ? 5.2f : 4.2f);
            FleckMaker.ThrowLightningGlow(muzzle, Map, 3.8f);
            for (int i = 0; i < 18; i++)
            {
                Vector3 smoke = muzzle + direction * Rand.Range(.2f, 2.2f) + Gen.RandomHorizontalVector(Rand.Range(0f, 1.1f));
                FleckMaker.ThrowSmoke(smoke, Map, Rand.Range(1.2f, 2.5f));
            }
            FleckMaker.ThrowDustPuffThick(muzzle, Map, 4.5f, new Color(.35f, .28f, .20f));
            TargetInfo info = new TargetInfo(Position, Map);
            DefDatabase<SoundDef>.GetNamed("Mortar_LaunchA").PlayOneShot(info);
            DefDatabase<SoundDef>.GetNamed("Explosion_GiantBomb").PlayOneShot(info);
            DefDatabase<SoundDef>.GetNamed("Explosion_Thump").PlayOneShot(info);
            Find.CameraDriver.shaker.DoShake(def.defName == "EA_Turret_Dora" ? 8f : 5.5f);
        }

        public bool TryFindStrategicCrewCell(Pawn pawn, out IntVec3 result)
        {
            RemoveInactiveCrew();
            for (int i = 0; i < Stats.Crew; i++)
            {
                IntVec3 cell = StrategicCrewCell(i);
                if (cell.InBounds(Map) && cell.Standable(Map) && pawn.CanReach(cell, PathEndMode.OnCell, Danger.Deadly) && pawn.CanReserve(cell)) { result = cell; return true; }
            }
            result = IntVec3.Invalid; return false;
        }

        public IntVec3 StrategicCrewCell(int index) => Position + RotateOffset(CrewOffset(index), Rotation);

        private IntVec3 CrewOffset(int i)
        {
            int row = i / 2;
            int side = i % 2 == 0 ? -1 : 1;
            int halfWidth = Mathf.Max(1, (def.size.x - 1) / 2);
            return new IntVec3(side * halfWidth, 0, -def.size.z / 2 + 1 + row);
        }

        private static IntVec3 RotateOffset(IntVec3 v, Rot4 rot)
        {
            switch (rot.AsInt) { case 1: return new IntVec3(-v.z, 0, v.x); case 2: return new IntVec3(-v.x, 0, -v.z); case 3: return new IntVec3(v.z, 0, -v.x); default: return v; }
        }

        private void RemoveInactiveCrew()
        {
            int cutoff = Find.TickManager.TicksGame - 2;
            List<Pawn> remove = crewLastSeen.Where(p => p.Key == null || p.Key.Destroyed || p.Key.Dead || p.Value < cutoff).Select(p => p.Key).ToList();
            foreach (Pawn pawn in remove) crewLastSeen.Remove(pawn);
            foreach (Pawn pawn in remove) crewNextMove.Remove(pawn);
        }
    }

    public class CompProperties_StrategicArtillery : CompProperties
    {
        public CompProperties_StrategicArtillery() { compClass = typeof(CompStrategicArtillery); }
    }

    public class CompStrategicArtillery : ThingComp
    {
        private static JobDef OperateJob => DefDatabase<JobDef>.GetNamed("EA_OperateStrategicArtillery");
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn)
        {
            Building_StrategicArtillery gun = parent as Building_StrategicArtillery;
            if (gun == null || !gun.HasStrategicMission) yield break;
            if (!gun.TryFindStrategicCrewCell(pawn, out IntVec3 cell)) { yield return new FloatMenuOption("EA_Strategic_NoCrewPosition".Translate(), null); yield break; }
            yield return new FloatMenuOption("EA_Strategic_ForceOperate".Translate(parent.LabelShort), delegate
            {
                Job job = JobMaker.MakeJob(OperateJob, parent, cell); job.playerForced = true; pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }
    }

    public class WorkGiver_StrategicArtillery : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);
        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Building_StrategicArtillery gun = t as Building_StrategicArtillery;
            if (gun == null || !gun.HasStrategicMission || gun.Faction != pawn.Faction || gun.IsForbidden(pawn) || !pawn.health.capacities.CapableOf(PawnCapacityDefOf.Manipulation)) return false;
            CompRefuelable ammo = gun.GetComp<CompRefuelable>();
            if (ammo != null && !ammo.HasFuel) return RefuelWorkGiverUtility.CanRefuel(pawn, gun, forced);
            return gun.ActiveStrategicCrew < gun.Stats.Crew && gun.TryFindStrategicCrewCell(pawn, out _);
        }
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Building_StrategicArtillery gun = (Building_StrategicArtillery)t;
            CompRefuelable ammo = gun.GetComp<CompRefuelable>();
            if (ammo != null && !ammo.HasFuel) return RefuelWorkGiverUtility.RefuelJob(pawn, gun, forced, JobDefOf.Refuel, JobDefOf.RefuelAtomic);
            if (!gun.TryFindStrategicCrewCell(pawn, out IntVec3 cell)) return null;
            return JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("EA_OperateStrategicArtillery"), gun, cell);
        }
    }

    public class JobDriver_OperateStrategicArtillery : JobDriver
    {
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetB, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoCell(TargetIndex.B, PathEndMode.OnCell);
            Toil operate = ToilMaker.MakeToil("OperateStrategicArtillery");
            operate.defaultCompleteMode = ToilCompleteMode.Never;
            operate.tickAction = delegate
            {
                Building_StrategicArtillery gun = TargetThingA as Building_StrategicArtillery;
                if (gun == null || !gun.HasStrategicMission) { EndJobWith(JobCondition.Succeeded); return; }
                if (!job.playerForced && ((pawn.needs.food != null && pawn.needs.food.CurLevelPercentage < .22f) || (pawn.needs.rest != null && pawn.needs.rest.CurLevelPercentage < .18f))) { EndJobWith(JobCondition.Succeeded); return; }
                CompRefuelable ammo = gun.GetComp<CompRefuelable>();
                if (ammo != null && !ammo.HasFuel && gun.TryStartStrategicReload(pawn, TargetB.Cell)) return;
                gun.UpdateCrewFlavor(pawn, TargetB.Cell);
                gun.NotifyStrategicCrew(pawn);
                pawn.skills?.Learn(SkillDefOf.Shooting, .025f);
            };
            yield return operate;
        }
    }

    public class WorldObject_StrategicShell : WorldObject
    {
        private WorldObject source, target;
        private IntVec3 localTarget = IntVec3.Invalid;
        private string gunDefName;
        private StrategicShellMode mode;
        private int launchTick, impactTick;
        private float rangingBonus;

        public override Vector3 DrawPos
        {
            get
            {
                if (source == null || target == null) return base.DrawPos;
                float p = Mathf.InverseLerp(launchTick, impactTick, Find.TickManager.TicksGame);
                Vector3 a = Find.WorldGrid.GetTileCenter(source.Tile), b = Find.WorldGrid.GetTileCenter(target.Tile);
                return Vector3.Slerp(a, b, p).normalized * a.magnitude;
            }
        }
        public void Configure(WorldObject source, WorldObject target, IntVec3 localTarget, string gunDefName, StrategicShellMode mode, float rangingBonus, int flightTicks)
        { this.source = source; this.target = target; this.localTarget = localTarget; this.gunDefName = gunDefName; this.mode = mode; this.rangingBonus = rangingBonus; launchTick = Find.TickManager.TicksGame; impactTick = launchTick + Mathf.Max(1, flightTicks); }
        public override void ExposeData()
        { base.ExposeData(); Scribe_References.Look(ref source, "source"); Scribe_References.Look(ref target, "target"); Scribe_Values.Look(ref localTarget, "localTarget", IntVec3.Invalid); Scribe_Values.Look(ref gunDefName, "gunDefName"); Scribe_Values.Look(ref mode, "mode"); Scribe_Values.Look(ref launchTick, "launchTick"); Scribe_Values.Look(ref impactTick, "impactTick"); Scribe_Values.Look(ref rangingBonus, "rangingBonus"); }
        protected override void Tick()
        {
            base.Tick();
            if (Find.TickManager.TicksGame < impactTick) return;
            Find.World.GetComponent<WorldComponent_StrategicArtillery>().ResolveImpact(source, target, localTarget, gunDefName, mode, rangingBonus);
            Destroy();
        }
        public override string GetInspectString()
        { int ticks = Mathf.Max(0, impactTick - Find.TickManager.TicksGame); return "EA_Strategic_InFlightInspect".Translate(ticks.ToStringTicksToPeriod()); }
    }

    public class StrategicTargetDamage : IExposable
    {
        public int targetId, damage; public bool mapScarsApplied; public string gunDefName; public StrategicShellMode mode;
        public void ExposeData() { Scribe_Values.Look(ref targetId, "targetId"); Scribe_Values.Look(ref damage, "damage"); Scribe_Values.Look(ref mapScarsApplied, "mapScarsApplied"); Scribe_Values.Look(ref gunDefName, "gunDefName"); Scribe_Values.Look(ref mode, "mode"); }
    }

    public class StrategicRetaliation : IExposable
    {
        public Faction faction; public MapParent target; public int executeTick; public float points; public bool edgeDrop;
        public void ExposeData() { Scribe_References.Look(ref faction, "faction"); Scribe_References.Look(ref target, "target"); Scribe_Values.Look(ref executeTick, "executeTick"); Scribe_Values.Look(ref points, "points"); Scribe_Values.Look(ref edgeDrop, "edgeDrop"); }
    }

    public class WorldComponent_StrategicArtillery : WorldComponent
    {
        private List<StrategicTargetDamage> damageRecords = new List<StrategicTargetDamage>();
        private List<StrategicRetaliation> retaliations = new List<StrategicRetaliation>();
        private List<Faction> cooldownKeys;
        private List<int> cooldownValues;
        private Dictionary<Faction, int> factionCooldowns = new Dictionary<Faction, int>();
        private int lastGlobalRetaliationTick = -999999;
        public WorldComponent_StrategicArtillery(World world) : base(world) { }
        public override void ExposeData()
        {
            base.ExposeData(); Scribe_Collections.Look(ref damageRecords, "strategicDamage", LookMode.Deep); Scribe_Collections.Look(ref retaliations, "strategicRetaliations", LookMode.Deep); Scribe_Collections.Look(ref factionCooldowns, "strategicFactionCooldowns", LookMode.Reference, LookMode.Value, ref cooldownKeys, ref cooldownValues); Scribe_Values.Look(ref lastGlobalRetaliationTick, "lastStrategicRetaliation");
            damageRecords ??= new List<StrategicTargetDamage>(); retaliations ??= new List<StrategicRetaliation>(); factionCooldowns ??= new Dictionary<Faction, int>();
        }
        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            if (Find.TickManager.TicksGame % 250 != 0) return;
            ApplyStoredDamageToNewMaps();
            for (int i = retaliations.Count - 1; i >= 0; i--)
            {
                StrategicRetaliation r = retaliations[i];
                if (r.executeTick > Find.TickManager.TicksGame || r.target == null || r.target.Destroyed || !r.target.HasMap) continue;
                if (Find.TickManager.TicksGame - lastGlobalRetaliationTick < 180000) { r.executeTick += 15000; continue; }
                IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, r.target.Map);
                parms.target = r.target.Map; parms.faction = r.faction; parms.points = r.points; parms.forced = true; parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack; parms.raidArrivalMode = r.edgeDrop ? PawnsArrivalModeDefOf.EdgeDrop : PawnsArrivalModeDefOf.EdgeWalkIn;
                if (IncidentDefOf.RaidEnemy.Worker.TryExecute(parms)) { lastGlobalRetaliationTick = Find.TickManager.TicksGame; retaliations.RemoveAt(i); }
                else r.executeTick += 15000;
            }
        }

        private void ApplyStoredDamageToNewMaps()
        {
            for (int i = 0; i < damageRecords.Count; i++)
            {
                StrategicTargetDamage record = damageRecords[i];
                if (record.mapScarsApplied) continue;
                MapParent parent = Find.WorldObjects.AllWorldObjects.FirstOrDefault(w => w.ID == record.targetId) as MapParent;
                if (parent == null || !parent.HasMap) continue;
                ThingDef gunDef = DefDatabase<ThingDef>.GetNamed(record.gunDefName.NullOrEmpty() ? "EA_Turret_KarlGerat" : record.gunDefName, false) ?? DefDatabase<ThingDef>.GetNamed("EA_Turret_KarlGerat");
                StrategicGunStats stats = StrategicGunStats.For(gunDef, record.mode);
                int blasts = Mathf.Clamp(Mathf.CeilToInt((float)record.damage / Mathf.Max(1, stats.StrategicDamage)), 1, 4);
                for (int b = 0; b < blasts; b++)
                {
                    IntVec3 cell = CellFinder.RandomClosewalkCellNear(parent.Map.Center, parent.Map, 25);
                    DoLocalImpact(parent.Map, cell, stats);
                }
                record.mapScarsApplied = true;
                Find.LetterStack.ReceiveLetter("EA_Strategic_OldDamageAppliedLabel".Translate(), "EA_Strategic_OldDamageAppliedText".Translate(parent.LabelCap), LetterDefOf.NegativeEvent, parent);
            }
        }

        public void ResolveImpact(WorldObject source, WorldObject target, IntVec3 requestedCell, string gunDefName, StrategicShellMode mode, float rangingBonus)
        {
            if (target == null || target.Destroyed) return;
            StrategicGunStats stats = StrategicGunStats.For(DefDatabase<ThingDef>.GetNamed(gunDefName), mode);
            int distance = source == null ? stats.Range : Mathf.RoundToInt(Find.WorldGrid.ApproxDistanceInTiles(source.Tile, target.Tile));
            float t = Mathf.Clamp01((float)distance / stats.Range);
            float accuracy = Mathf.Lerp(stats.AccuracyNear, stats.AccuracyFar, t) + rangingBonus;
            bool hit = Rand.Chance(accuracy);
            MapParent parent = target as MapParent;
            if (parent != null && parent.HasMap)
            {
                IntVec3 cell = requestedCell.IsValid && requestedCell.InBounds(parent.Map) ? requestedCell : parent.Map.Center;
                if (!hit) cell = CellFinder.RandomClosewalkCellNear(cell, parent.Map, Mathf.RoundToInt(12f * (1f - accuracy) + 4f));
                DoLocalImpact(parent.Map, cell, stats);
                Find.LetterStack.ReceiveLetter("EA_Strategic_ImpactLabel".Translate(), "EA_Strategic_LocalImpact".Translate(target.LabelCap), hit ? LetterDefOf.NeutralEvent : LetterDefOf.NegativeEvent, new GlobalTargetInfo(cell, parent.Map));
                return;
            }
            if (!hit) { Find.LetterStack.ReceiveLetter("EA_Strategic_MissLabel".Translate(), "EA_Strategic_MissText".Translate(target.LabelCap), LetterDefOf.NeutralEvent, target); return; }
            int applied = Mathf.RoundToInt(stats.StrategicDamage * Rand.Range(.85f, 1.15f));
            StrategicTargetDamage record = damageRecords.FirstOrDefault(x => x.targetId == target.ID);
            if (record == null) { record = new StrategicTargetDamage { targetId = target.ID }; damageRecords.Add(record); }
            record.gunDefName = gunDefName;
            record.mode = mode;
            record.damage += applied;
            int durability = TargetDurability(target);
            if (record.damage >= durability)
            {
                string label = target.LabelCap;
                target.Destroy(); damageRecords.Remove(record);
                Find.LetterStack.ReceiveLetter("EA_Strategic_DestroyedLabel".Translate(), "EA_Strategic_DestroyedText".Translate(label), LetterDefOf.PositiveEvent);
            }
            else Find.LetterStack.ReceiveLetter("EA_Strategic_DamagedLabel".Translate(), "EA_Strategic_DamagedText".Translate(target.LabelCap, applied, record.damage, durability), LetterDefOf.NeutralEvent, target);
        }

        private static void DoLocalImpact(Map map, IntVec3 cell, StrategicGunStats stats)
        {
            map.GetComponent<MapComponent_StrategicImpactEffects>().Start(cell, stats);
            GenExplosion.DoExplosion(cell, map, stats.ShockwaveRadius, DamageDefOf.Bomb, null, stats.ShockwaveDamage, .08f);
            GenExplosion.DoExplosion(cell, map, stats.Radius, DamageDefOf.Bomb, null, stats.LocalDamage, stats.ArmorPenetration);
            int scatterRadius = Mathf.Max(2, Mathf.RoundToInt(stats.Radius * .72f));
            for (int i = 0; i < stats.SecondaryBlasts; i++)
            {
                IntVec3 secondary = cell;
                for (int attempt = 0; attempt < 12; attempt++)
                {
                    IntVec3 candidate = cell + new IntVec3(Rand.RangeInclusive(-scatterRadius, scatterRadius), 0, Rand.RangeInclusive(-scatterRadius, scatterRadius));
                    if (candidate.InBounds(map) && candidate.DistanceTo(cell) <= scatterRadius) { secondary = candidate; break; }
                }
                GenExplosion.DoExplosion(secondary, map, Mathf.Max(2.5f, stats.Radius * .24f), DamageDefOf.Bomb, null, Mathf.RoundToInt(stats.LocalDamage * .28f), stats.ArmorPenetration * .45f);
            }
            foreach (IntVec3 c in GenRadial.RadialCellsAround(cell, stats.CraterRadius, true))
            {
                if (!c.InBounds(map) || !Rand.Chance(.82f)) continue;
                TerrainDef terrain = map.terrainGrid.TerrainAt(c);
                if (terrain != null && terrain.changeable) map.terrainGrid.SetTerrain(c, TerrainDefOf.Gravel);
                if (Rand.Chance(.025f)) FireUtility.TryStartFireIn(c, map, Rand.Range(.15f, .45f), null);
            }
            SpawnCraterField(map, cell, stats);
        }

        private static void SpawnCraterField(Map map, IntVec3 center, StrategicGunStats stats)
        {
            ThingDef large = DefDatabase<ThingDef>.GetNamed("CraterLarge", false);
            ThingDef medium = DefDatabase<ThingDef>.GetNamed("CraterMedium", false);
            ThingDef small = DefDatabase<ThingDef>.GetNamed("CraterSmall", false);
            if (large == null || medium == null || small == null) return;

            TrySpawnCrater(map, center, large);
            int largeCount = stats.ShockwaveRadius >= 30f ? 8 : stats.ShockwaveRadius >= 24f ? 5 : stats.ShockwaveRadius >= 19f ? 3 : 1;
            int mediumCount = stats.ShockwaveRadius >= 30f ? 8 : stats.ShockwaveRadius >= 24f ? 6 : 3;
            int smallCount = stats.ShockwaveRadius >= 30f ? 10 : stats.ShockwaveRadius >= 20f ? 7 : 4;
            SpawnCraterRing(map, center, large, largeCount, 5, Mathf.Max(6, stats.CraterRadius));
            SpawnCraterRing(map, center, medium, mediumCount, 3, Mathf.Max(5, stats.CraterRadius + 2));
            SpawnCraterRing(map, center, small, smallCount, 2, Mathf.Max(4, stats.CraterRadius + 3));
        }

        private static void SpawnCraterRing(Map map, IntVec3 center, ThingDef craterDef, int count, int minimumDistance, int maximumDistance)
        {
            int spawned = 0;
            for (int attempt = 0; attempt < count * 18 && spawned < count; attempt++)
            {
                float angle = Rand.Range(0f, Mathf.PI * 2f);
                float distance = Rand.Range(minimumDistance, maximumDistance + .99f);
                IntVec3 candidate = center + new IntVec3(Mathf.RoundToInt(Mathf.Sin(angle) * distance), 0, Mathf.RoundToInt(Mathf.Cos(angle) * distance));
                if (TrySpawnCrater(map, candidate, craterDef)) spawned++;
            }
        }

        private static bool TrySpawnCrater(Map map, IntVec3 cell, ThingDef craterDef)
        {
            if (!cell.InBounds(map) || cell.GetThingList(map).Any(t => t.def.building?.crater == true)) return false;
            AcceptanceReport report = GenConstruct.CanPlaceBlueprintAt(craterDef, cell, Rot4.North, map, true);
            if (!report.Accepted) return false;
            GenSpawn.Spawn(ThingMaker.MakeThing(craterDef), cell, map, Rot4.North, WipeMode.Vanish);
            return true;
        }

        private static int TargetDurability(WorldObject target)
        {
            if (target is Settlement) return target.Faction != null && target.Faction.def.techLevel >= TechLevel.Industrial ? 850 : 650;
            Site site = target as Site;
            if (site != null)
            {
                if (site.HandlesConditionCausers) return 220;
                if (site.desiredThreatPoints > 1500f) return 600;
                if (site.desiredThreatPoints > 700f) return 400;
                return 150;
            }
            return 300;
        }

        public void RegisterMissionRetaliation(WorldObject attacked, MapParent source, int shots)
        {
            if (attacked == null || source == null || shots <= 0 || attacked.Faction == null || attacked.Faction == Faction.OfPlayer) return;
            Faction faction = attacked.Faction;
            StrategicRetaliation pending = retaliations.FirstOrDefault(x => x.faction == faction);
            if (pending != null) { float cap = source.HasMap ? StorytellerUtility.DefaultThreatPointsNow(source.Map) * 1.8f : 2700f; pending.points = Mathf.Min(pending.points * 1.5f, cap); return; }
            if (retaliations.Count >= 2 || (factionCooldowns.TryGetValue(faction, out int until) && until > Find.TickManager.TicksGame)) return;
            float chance = attacked is Settlement ? .50f : attacked is Site s && s.desiredThreatPoints > 700f ? .35f : .15f;
            if (!Rand.Chance(chance)) return;
            bool mech = faction.def == FactionDefOf.Mechanoid;
            bool richDrop = !mech && source.HasMap && source.Map.PlayerWealthForStoryteller > 350000f && Rand.Chance(.25f);
            int delay = richDrop ? Rand.RangeInclusive(15000, 30000) : mech ? Rand.RangeInclusive(60000, 120000) : Rand.RangeInclusive(120000, 240000);
            float basePoints = source.HasMap ? StorytellerUtility.DefaultThreatPointsNow(source.Map) : 1000f;
            retaliations.Add(new StrategicRetaliation { faction = faction, target = source, executeTick = Find.TickManager.TicksGame + delay, points = basePoints * Mathf.Clamp(1f + shots * .08f, 1f, 1.5f), edgeDrop = richDrop });
            factionCooldowns[faction] = Find.TickManager.TicksGame + Rand.RangeInclusive(360000, 600000);
            Find.LetterStack.ReceiveLetter("EA_Strategic_ResponseDetectedLabel".Translate(), "EA_Strategic_ResponseDetectedText".Translate(faction.Name, delay.ToStringTicksToPeriod()), LetterDefOf.ThreatSmall, source);
        }
    }
}
