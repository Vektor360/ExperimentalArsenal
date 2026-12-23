using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public enum PirateSignalType
    {
        Cargo,
        Technical,
        CombatDrones,
        AssaultTransport,
        SecretTransfer
    }

    public enum PirateInterceptionMode
    {
        SpoofCoordinates,
        ShootDown,
        FullSeizure
    }

    [DefOf]
    public static class PirateInterceptionDefOf
    {
        public static JobDef EA_OperatePirateInterceptionConsole;
        static PirateInterceptionDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(PirateInterceptionDefOf));
    }

    public static class PirateInterceptionUtility
    {
        public const int SignalLifetimeTicks = 15000; // Six in-game hours.

        public static WorldComponent_PirateInterception Component => Find.World?.GetComponent<WorldComponent_PirateInterception>();

        public static string SignalLabel(PirateSignalType type) => ("EA_PirateSignal_" + type + "_Label").Translate();
        public static string SignalDescription(PirateSignalType type) => ("EA_PirateSignal_" + type + "_Desc").Translate();

        public static void MakeMECEnemy()
        {
            Faction mec = MECReputationUtility.Faction;
            if (mec == null || mec.HostileTo(Faction.OfPlayer)) return;
            mec.TryAffectGoodwillWith(Faction.OfPlayer, -100, true, true, null, null);
        }

        public static bool TryLaunchRaid(Map map, float pointsFactor, bool centerDrop)
        {
            if (map == null || MECReputationUtility.Faction == null) return false;
            MakeMECEnemy();
            IncidentParms parms = StorytellerUtility.DefaultParmsNow(IncidentCategoryDefOf.ThreatBig, map);
            parms.faction = MECReputationUtility.Faction;
            parms.points = Mathf.Max(450f, parms.points * Mathf.Max(0.65f, pointsFactor));
            parms.raidStrategy = RaidStrategyDefOf.ImmediateAttack;
            parms.raidArrivalMode = centerDrop ? PawnsArrivalModeDefOf.CenterDrop : PawnsArrivalModeDefOf.EdgeWalkIn;
            return IncidentDefOf.RaidEnemy.Worker.TryExecute(parms);
        }

        public static void DropThings(Map map, IntVec3 near, IEnumerable<Thing> things)
        {
            if (map == null || things == null) return;
            List<Thing> list = things.Where(t => t != null).ToList();
            if (list.Count == 0) return;
            ActiveTransporterInfo info = new ActiveTransporterInfo();
            foreach (Thing thing in list) info.innerContainer.TryAdd(thing);
            IntVec3 cell = CellFinder.RandomClosewalkCellNear(near, map, 9);
            DropPodUtility.MakeDropPodAt(cell, map, info);
        }

        public static Thing MakeStack(string defName, int count)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null || count <= 0) return null;
            Thing thing = ThingMaker.MakeThing(def);
            thing.stackCount = Mathf.Clamp(count, 1, def.stackLimit);
            return thing;
        }

        public static IEnumerable<Thing> MakeStacks(string defName, int count)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null) yield break;
            int remaining = Mathf.Max(0, count);
            while (remaining > 0)
            {
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = Mathf.Min(remaining, def.stackLimit);
                remaining -= thing.stackCount;
                yield return thing;
            }
        }
    }

    public class WorldComponent_PirateInterception : WorldComponent
    {
        private float digitalTrace;
        private int nextRetaliationTick = -1;
        private int retaliationTargetTile = -1;
        private float retaliationPointsFactor = 1f;
        private bool retaliationCenterDrop;
        private int lastRetaliationTick = -600000;

        public float DigitalTrace => digitalTrace;
        public int NextRetaliationTick => nextRetaliationTick;
        public bool RetaliationPending => nextRetaliationTick >= 0;

        public WorldComponent_PirateInterception(World world) : base(world) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref digitalTrace, "EA_PirateDigitalTrace", 0f);
            Scribe_Values.Look(ref nextRetaliationTick, "EA_PirateNextRetaliationTick", -1);
            Scribe_Values.Look(ref retaliationTargetTile, "EA_PirateRetaliationTargetTile", -1);
            Scribe_Values.Look(ref retaliationPointsFactor, "EA_PirateRetaliationPointsFactor", 1f);
            Scribe_Values.Look(ref retaliationCenterDrop, "EA_PirateRetaliationCenterDrop", false);
            Scribe_Values.Look(ref lastRetaliationTick, "EA_PirateLastRetaliationTick", -600000);
            digitalTrace = Mathf.Clamp(digitalTrace, 0f, 100f);
        }

        public override void WorldComponentTick()
        {
            base.WorldComponentTick();
            int tick = Find.TickManager.TicksGame;
            if (tick % 250 != 0) return;

            // Roughly five trace points disappear per day without new interceptions.
            digitalTrace = Mathf.Max(0f, digitalTrace - 5f * 250f / 60000f);
            if (nextRetaliationTick < 0 || tick < nextRetaliationTick) return;

            Map target = Find.Maps.FirstOrDefault(m => m.IsPlayerHome && (retaliationTargetTile < 0 || m.Tile == retaliationTargetTile));
            if (target == null) target = Find.Maps.FirstOrDefault(m => m.IsPlayerHome);
            if (target == null) return;

            if (PirateInterceptionUtility.TryLaunchRaid(target, retaliationPointsFactor, retaliationCenterDrop))
            {
                Find.LetterStack.ReceiveLetter("EA_PirateRetaliation_Label".Translate(), "EA_PirateRetaliation_Text".Translate(), LetterDefOf.ThreatBig, target.Parent);
                lastRetaliationTick = tick;
                nextRetaliationTick = -1;
                retaliationTargetTile = -1;
                digitalTrace = Mathf.Max(18f, digitalTrace - 48f);
            }
            else nextRetaliationTick = tick + 2500;
        }

        public void RegisterInterception(PirateSignalType type, PirateInterceptionMode mode, Map map)
        {
            float addition;
            switch (type)
            {
                case PirateSignalType.Technical: addition = 13f; break;
                case PirateSignalType.CombatDrones: addition = 18f; break;
                case PirateSignalType.AssaultTransport: addition = 24f; break;
                case PirateSignalType.SecretTransfer: addition = 36f; break;
                default: addition = 9f; break;
            }
            if (mode == PirateInterceptionMode.SpoofCoordinates) addition *= 0.5f;
            else if (mode == PirateInterceptionMode.FullSeizure) addition *= 1.45f;
            digitalTrace = Mathf.Clamp(digitalTrace + addition, 0f, 100f);

            PirateInterceptionUtility.MakeMECEnemy();
            if (type == PirateSignalType.SecretTransfer)
            {
                ScheduleRetaliation(map, Rand.RangeInclusive(45000, 90000), 1.85f, true, true);
                return;
            }

            // Military transports already produce an immediate combat encounter.
            // They must not also schedule a second raid from the same interception.
            if (type == PirateSignalType.CombatDrones || type == PirateSignalType.AssaultTransport) return;

            int tick = Find.TickManager.TicksGame;
            if (nextRetaliationTick >= 0 || tick - lastRetaliationTick < 180000) return;
            float chance = digitalTrace >= 85f ? 0.85f : digitalTrace >= 60f ? 0.48f : digitalTrace >= 35f ? 0.18f : 0f;
            if (Rand.Chance(chance))
                ScheduleRetaliation(map, Rand.RangeInclusive(30000, 90000), digitalTrace >= 85f ? 1.55f : 1.05f, digitalTrace >= 85f, false);
        }

        private void ScheduleRetaliation(Map map, int delay, float pointsFactor, bool centerDrop, bool replaceExisting)
        {
            if (nextRetaliationTick >= 0 && !replaceExisting) return;
            nextRetaliationTick = Find.TickManager.TicksGame + delay;
            retaliationTargetTile = map?.Tile ?? -1;
            retaliationPointsFactor = pointsFactor;
            retaliationCenterDrop = centerDrop;
        }

        public void DebugClearTrace()
        {
            digitalTrace = 0f;
            nextRetaliationTick = -1;
            retaliationTargetTile = -1;
        }


        public void NotifyImmediateMilitaryResponse()
        {
            lastRetaliationTick = Find.TickManager.TicksGame;
            if (nextRetaliationTick >= 0 && retaliationPointsFactor < 1.8f)
            {
                nextRetaliationTick = -1;
                retaliationTargetTile = -1;
            }
        }
    }

    public class Building_PirateInterceptionConsole : Building
    {
        private const float SearchWorkRequired = 30000f;
        private bool searchEnabled;
        private float searchWork;
        private int signalType = -1;
        private int signalExpiryTick = -1;
        private int signalSecurity;
        private int signalValue;
        private int lastOperatorTick = -1;

        private CompPowerTrader Power => GetComp<CompPowerTrader>();
        public bool Powered => Power?.PowerOn ?? true;
        public bool HasSignal => signalType >= 0 && signalExpiryTick > Find.TickManager.TicksGame;
        public bool SearchEnabled => searchEnabled;
        public bool NeedsOperator => Faction == Faction.OfPlayer && Powered && searchEnabled && !HasSignal;
        public PirateSignalType CurrentSignalType => (PirateSignalType)Mathf.Max(0, signalType);
        public float SearchProgress => Mathf.Clamp01(searchWork / SearchWorkRequired);
        public int TicksUntilSignalExpiry => HasSignal ? Mathf.Max(0, signalExpiryTick - Find.TickManager.TicksGame) : 0;
        public int SignalSecurity => signalSecurity;
        public int SignalValue => signalValue;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref searchEnabled, "eaPirateSearchEnabled", false);
            Scribe_Values.Look(ref searchWork, "eaPirateSearchWork", 0f);
            Scribe_Values.Look(ref signalType, "eaPirateSignalType", -1);
            Scribe_Values.Look(ref signalExpiryTick, "eaPirateSignalExpiryTick", -1);
            Scribe_Values.Look(ref signalSecurity, "eaPirateSignalSecurity", 0);
            Scribe_Values.Look(ref signalValue, "eaPirateSignalValue", 0);
            Scribe_Values.Look(ref lastOperatorTick, "eaPirateLastOperatorTick", -1);
        }

        protected override void Tick()
        {
            base.Tick();
            if (signalType >= 0 && Find.TickManager.TicksGame >= signalExpiryTick)
            {
                ClearSignal();
                Find.LetterStack.ReceiveLetter("EA_PirateSignalExpired_Label".Translate(), "EA_PirateSignalExpired_Text".Translate(), LetterDefOf.NeutralEvent, this);
            }
        }

        public bool CanWork(Pawn pawn)
        {
            return NeedsOperator && pawn != null && pawn.Faction == Faction.OfPlayer && !this.IsForbidden(pawn) &&
                   pawn.CanReserve(this) && pawn.CanReach(InteractionCell, PathEndMode.OnCell, Danger.Some);
        }

        public void NotifyWorkTick(Pawn pawn)
        {
            if (!NeedsOperator || pawn == null) return;
            int skill = pawn.skills?.GetSkill(SkillDefOf.Intellectual)?.Level ?? 0;
            searchWork += 0.65f + skill * 0.07f;
            lastOperatorTick = Find.TickManager.TicksGame;
            pawn.skills?.Learn(SkillDefOf.Intellectual, 0.035f);
            if (Find.TickManager.TicksGame % 150 == thingIDNumber % 150)
                FleckMaker.ThrowMicroSparks(DrawPos, Map);
            if (searchWork >= SearchWorkRequired) GenerateSignal();
        }

        private void GenerateSignal()
        {
            searchWork = 0f;
            float roll = Rand.Value;
            PirateSignalType type = roll < 0.34f ? PirateSignalType.Cargo :
                roll < 0.60f ? PirateSignalType.Technical :
                roll < 0.78f ? PirateSignalType.CombatDrones :
                roll < 0.90f ? PirateSignalType.AssaultTransport : PirateSignalType.SecretTransfer;
            signalType = (int)type;
            signalExpiryTick = Find.TickManager.TicksGame + PirateInterceptionUtility.SignalLifetimeTicks;
            signalSecurity = Rand.RangeInclusive(1, type == PirateSignalType.SecretTransfer || type == PirateSignalType.AssaultTransport ? 5 : 4);
            signalValue = Rand.RangeInclusive(1, type == PirateSignalType.SecretTransfer ? 5 : 4);
            Find.LetterStack.ReceiveLetter("EA_PirateSignalDetected_Label".Translate(),
                "EA_PirateSignalDetected_Text".Translate(PirateInterceptionUtility.SignalLabel(type), signalSecurity, signalValue),
                type == PirateSignalType.AssaultTransport ? LetterDefOf.ThreatSmall : LetterDefOf.PositiveEvent, this);
        }

        private void ClearSignal()
        {
            signalType = -1;
            signalExpiryTick = -1;
            signalSecurity = 0;
            signalValue = 0;
        }

        public void ResolveSignal(PirateInterceptionMode mode)
        {
            if (!HasSignal || Map == null) return;
            PirateSignalType type = CurrentSignalType;
            int value = signalValue;
            ClearSignal();

            WorldComponent_PirateInterception component = PirateInterceptionUtility.Component;
            component?.RegisterInterception(type, mode, Map);
            float yield = mode == PirateInterceptionMode.SpoofCoordinates ? 0.58f : mode == PirateInterceptionMode.FullSeizure ? 1.42f : 1f;

            switch (type)
            {
                case PirateSignalType.Cargo: ResolveCargo(yield, value); break;
                case PirateSignalType.Technical: ResolveTechnical(yield, value); break;
                case PirateSignalType.CombatDrones: ResolveCombatDrones(mode, yield); break;
                case PirateSignalType.AssaultTransport: ResolveAssaultTransport(mode); break;
                case PirateSignalType.SecretTransfer: ResolveSecretTransfer(yield); break;
            }

            Find.LetterStack.ReceiveLetter("EA_PirateInterceptionSuccess_Label".Translate(),
                "EA_PirateInterceptionSuccess_Text".Translate(PirateInterceptionUtility.SignalLabel(type), component?.DigitalTrace.ToString("0") ?? "0"),
                LetterDefOf.PositiveEvent, this);
        }

        private void ResolveCargo(float yield, int value)
        {
            List<Thing> loot = new List<Thing>();
            loot.AddRange(PirateInterceptionUtility.MakeStacks("Steel", Mathf.RoundToInt((100 + value * 45) * yield)));
            loot.AddRange(PirateInterceptionUtility.MakeStacks("Chemfuel", Mathf.RoundToInt((25 + value * 15) * yield)));
            if (Rand.Chance(0.7f)) loot.AddRange(PirateInterceptionUtility.MakeStacks("Plasteel", Mathf.RoundToInt((8 + value * 5) * yield)));
            if (Rand.Chance(0.65f)) loot.AddRange(PirateInterceptionUtility.MakeStacks("ComponentIndustrial", Mathf.Max(1, Mathf.RoundToInt((2 + value) * yield))));
            PirateInterceptionUtility.DropThings(Map, Position, loot);
        }

        private void ResolveTechnical(float yield, int value)
        {
            List<Thing> loot = new List<Thing>();
            loot.AddRange(PirateInterceptionUtility.MakeStacks("ComponentIndustrial", Mathf.Max(1, Mathf.RoundToInt((3 + value) * yield))));
            loot.AddRange(PirateInterceptionUtility.MakeStacks("Plasteel", Mathf.RoundToInt((12 + value * 6) * yield)));
            string[] modules = { "EA_DroneProgramModule_Cleaning", "EA_DroneProgramModule_Hauling", "EA_DroneProgramModule_Construction", "EA_DroneProgramModule_Guard", "EA_DroneProgramModule_Hunting", "EA_DroneProgramModule_Firefighting" };
            Thing module = PirateInterceptionUtility.MakeStack(modules.RandomElement(), 1);
            if (module != null) loot.Add(module);
            if (Rand.Chance(0.30f * yield))
            {
                string[] chassis = { "EA_DroneChassis_Ground", "EA_DroneChassis_Air" };
                Thing frame = PirateInterceptionUtility.MakeStack(chassis.RandomElement(), 1);
                if (frame != null) loot.Add(frame);
            }
            PirateInterceptionUtility.DropThings(Map, Position, loot);
        }

        private void ResolveCombatDrones(PirateInterceptionMode mode, float yield)
        {
            if (mode == PirateInterceptionMode.SpoofCoordinates)
            {
                ResolveTechnical(yield, 3);
                return;
            }
            PirateInterceptionUtility.Component?.NotifyImmediateMilitaryResponse();
            PirateInterceptionUtility.TryLaunchRaid(Map, mode == PirateInterceptionMode.FullSeizure ? 1.15f : 0.8f, true);
            if (mode == PirateInterceptionMode.FullSeizure)
                PirateInterceptionUtility.DropThings(Map, Position, new[] { PirateInterceptionUtility.MakeStack("EA_DroneChassis_MediumBastion", 1) });
        }

        private void ResolveAssaultTransport(PirateInterceptionMode mode)
        {
            float factor = mode == PirateInterceptionMode.SpoofCoordinates ? 0.85f : mode == PirateInterceptionMode.FullSeizure ? 1.55f : 1.2f;
            PirateInterceptionUtility.Component?.NotifyImmediateMilitaryResponse();
            PirateInterceptionUtility.TryLaunchRaid(Map, factor, true);
            if (mode != PirateInterceptionMode.SpoofCoordinates)
                PirateInterceptionUtility.DropThings(Map, Position, new[] { PirateInterceptionUtility.MakeStack("ComponentSpacer", mode == PirateInterceptionMode.FullSeizure ? 2 : 1) });
        }

        private void ResolveSecretTransfer(float yield)
        {
            Thing disk = MakeMissingResearchDisk();
            List<Thing> loot = new List<Thing> { disk, PirateInterceptionUtility.MakeStack("ComponentSpacer", Mathf.Max(1, Mathf.RoundToInt(2f * yield))) };
            if (Rand.Chance(Mathf.Clamp01(0.35f + yield * 0.20f))) loot.Add(PirateInterceptionUtility.MakeStack("EA_VIKProtectedCore", 1));
            PirateInterceptionUtility.DropThings(Map, Position, loot);
        }

        private static Thing MakeMissingResearchDisk()
        {
            string[,] choices =
            {
                { "EA_DroneInfrastructure", "EA_MECResearchDisk_Infrastructure" },
                { "EA_BasicDronePrograms", "EA_MECResearchDisk_BasicPrograms" },
                { "EA_AdvancedSmallDroneChassis", "EA_MECResearchDisk_AdvancedChassis" },
                { "EA_TacticalDronePrograms", "EA_MECResearchDisk_TacticalPrograms" },
                { "EA_MediumDroneChassis", "EA_MECResearchDisk_MediumSystems" },
                { "EA_VIKCombatPlatforms", "EA_MECResearchDisk_CombatPlatforms" },
                { "EA_VIKAdaptiveMatrices", "EA_MECResearchDisk_AdaptiveMatrices" },
                { "EA_HeavyDronePlatforms", "EA_MECResearchDisk_HeavyPlatforms" }
            };
            List<string> available = new List<string>();
            for (int i = 0; i < choices.GetLength(0); i++)
            {
                ResearchProjectDef research = DefDatabase<ResearchProjectDef>.GetNamedSilentFail(choices[i, 0]);
                ThingDef diskDef = DefDatabase<ThingDef>.GetNamedSilentFail(choices[i, 1]);
                bool alreadyOwned = diskDef != null && Find.Maps.Any(m => m.listerThings.ThingsOfDef(diskDef).Count > 0);
                if (diskDef != null && research != null && !research.IsFinished && !alreadyOwned) available.Add(choices[i, 1]);
            }
            string selected = available.Count > 0 ? available.RandomElement() : "EA_MECResearchDisk_Archive";
            return PirateInterceptionUtility.MakeStack(selected, 1);
        }

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn)) yield return option;
            if (!CanWork(selPawn)) yield break;
            yield return new FloatMenuOption("EA_PirateForceOperate".Translate(LabelShort), delegate
            {
                Job job = JobMaker.MakeJob(PirateInterceptionDefOf.EA_OperatePirateInterceptionConsole, this);
                job.playerForced = true;
                selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            if (Faction != Faction.OfPlayer) yield break;
            yield return new Command_Toggle
            {
                defaultLabel = "EA_PirateSearchToggle".Translate(),
                defaultDesc = "EA_PirateSearchToggleDesc".Translate(),
                icon = def.uiIcon,
                isActive = () => searchEnabled,
                toggleAction = () => searchEnabled = !searchEnabled
            };
            if (HasSignal)
            {
                yield return new Command_Action
                {
                    defaultLabel = "EA_PirateOpenSignal".Translate(),
                    defaultDesc = "EA_PirateOpenSignalDesc".Translate((signalExpiryTick - Find.TickManager.TicksGame).ToStringTicksToPeriod()),
                    icon = def.uiIcon,
                    action = () => Find.WindowStack.Add(new Window_PirateInterception(this))
                };
            }
            if (Prefs.DevMode)
            {
                yield return new Command_Action { defaultLabel = "DEV: generate pirate signal", icon = def.uiIcon, action = GenerateSignal };
                yield return new Command_Action { defaultLabel = "DEV: clear digital trace", icon = def.uiIcon, action = () => PirateInterceptionUtility.Component?.DebugClearTrace() };
            }
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            if (!text.NullOrEmpty()) text += "\n";
            if (HasSignal)
                text += "EA_PirateInspectSignal".Translate(PirateInterceptionUtility.SignalLabel(CurrentSignalType), (signalExpiryTick - Find.TickManager.TicksGame).ToStringTicksToPeriod());
            else
                text += "EA_PirateInspectSearch".Translate(searchEnabled ? "EA_PirateSearchActive".Translate() : "EA_PirateSearchStopped".Translate(), (searchWork / SearchWorkRequired).ToStringPercent());
            text += "\n" + "EA_PirateInspectTrace".Translate((PirateInterceptionUtility.Component?.DigitalTrace ?? 0f).ToString("0"));
            return text;
        }
    }

    public class WorkGiver_OperatePirateInterceptionConsole : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);
        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false) => t is Building_PirateInterceptionConsole console && console.CanWork(pawn);
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false) => JobMaker.MakeJob(PirateInterceptionDefOf.EA_OperatePirateInterceptionConsole, t);
    }

    public class JobDriver_OperatePirateInterceptionConsole : JobDriver
    {
        private Building_PirateInterceptionConsole Console => TargetThingA as Building_PirateInterceptionConsole;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            Toil work = ToilMaker.MakeToil("OperatePirateInterceptionConsole");
            work.defaultCompleteMode = ToilCompleteMode.Never;
            work.tickAction = delegate
            {
                Building_PirateInterceptionConsole console = Console;
                if (console == null || !console.NeedsOperator)
                {
                    ReadyForNextToil();
                    return;
                }
                pawn.rotationTracker.FaceCell(console.Position);
                console.NotifyWorkTick(pawn);
            };
            work.WithProgressBar(TargetIndex.A, () => Console?.SearchProgress ?? 0f);
            yield return work;
            yield return Toils_General.Do(() => { });
        }
    }

    [StaticConstructorOnStartup]
    public class Window_PirateInterception : Window
    {
        private readonly Building_PirateInterceptionConsole console;
        private static readonly Color Cyan = new Color(0.12f, 0.72f, 0.78f);
        private static readonly Color Amber = new Color(0.82f, 0.57f, 0.14f);

        public override Vector2 InitialSize => new Vector2(780f, 570f);

        public Window_PirateInterception(Building_PirateInterceptionConsole console)
        {
            this.console = console;
            doCloseX = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (console == null || console.Destroyed || !console.HasSignal) { Close(); return; }
            Widgets.DrawMenuSection(inRect);
            Widgets.DrawBoxSolid(new Rect(0f, 0f, 7f, inRect.height), Cyan);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(22f, 18f, inRect.width - 44f, 34f), "EA_PirateWindowTitle".Translate());
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(22f, 62f, inRect.width - 44f, 30f), PirateInterceptionUtility.SignalLabel(console.CurrentSignalType));
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.72f, 0.78f, 0.80f);
            Widgets.Label(new Rect(22f, 98f, inRect.width - 44f, 92f), PirateInterceptionUtility.SignalDescription(console.CurrentSignalType));
            Widgets.Label(new Rect(22f, 194f, inRect.width - 44f, 28f), "EA_PirateWindowCountdown".Translate(GetCountdown()));
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(inRect.width - 290f, 194f, 268f, 28f), "EA_PirateWindowRatings".Translate(console.SignalSecurity, console.SignalValue));
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;

            float width = (inRect.width - 68f) / 3f;
            DrawMode(new Rect(22f, 238f, width, 250f), PirateInterceptionMode.SpoofCoordinates, "EA_PirateModeSpoof", "EA_PirateModeSpoofDesc", Cyan);
            DrawMode(new Rect(34f + width, 238f, width, 250f), PirateInterceptionMode.ShootDown, "EA_PirateModeShoot", "EA_PirateModeShootDesc", Amber);
            DrawMode(new Rect(46f + width * 2f, 238f, width, 250f), PirateInterceptionMode.FullSeizure, "EA_PirateModeSeize", "EA_PirateModeSeizeDesc", new Color(0.78f, 0.22f, 0.18f));
            Text.Font = GameFont.Small;
        }

        private string GetCountdown()
        {
            return console.TicksUntilSignalExpiry.ToStringTicksToPeriod();
        }

        private void DrawMode(Rect rect, PirateInterceptionMode mode, string labelKey, string descKey, Color accent)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.075f, 0.085f, 0.095f));
            Widgets.DrawBox(rect);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 6f), accent);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperCenter;
            Widgets.Label(new Rect(rect.x + 10f, rect.y + 18f, rect.width - 20f, 54f), labelKey.Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 13f, rect.y + 76f, rect.width - 26f, 112f), descKey.Translate());
            Text.Font = GameFont.Small;
            if (Widgets.ButtonText(new Rect(rect.x + 13f, rect.yMax - 49f, rect.width - 26f, 36f), "EA_PirateIntercept".Translate()))
            {
                console.ResolveSignal(mode);
                Close();
            }
        }
    }
}
