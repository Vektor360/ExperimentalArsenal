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
    public sealed class MECRank
    {
        public readonly int MinReputation;
        public readonly string LabelKey;
        public readonly string DescriptionKey;
        public readonly string[] PrivilegeKeys;

        public MECRank(int minReputation, string labelKey, string descriptionKey, params string[] privilegeKeys)
        {
            MinReputation = minReputation;
            LabelKey = labelKey;
            DescriptionKey = descriptionKey;
            PrivilegeKeys = privilegeKeys ?? Array.Empty<string>();
        }

        public string Label => LabelKey.Translate();
        public string Description => DescriptionKey.Translate();
    }

    public static class MECReputationUtility
    {
        public const int MinimumReputation = -100;
        public const int MaximumReputation = 100;

        public static readonly IReadOnlyList<MECRank> Ranks = new[]
        {
            new MECRank(0, "EA_MEC_Rank_Independent", "EA_MEC_Rank_IndependentDesc", "EA_MEC_Privilege_Status"),
            new MECRank(5, "EA_MEC_Rank_Trusted", "EA_MEC_Rank_TrustedDesc", "EA_MEC_Privilege_Status", "EA_MEC_Privilege_BasicContracts"),
            new MECRank(20, "EA_MEC_Rank_Certified", "EA_MEC_Rank_CertifiedDesc", "EA_MEC_Privilege_BasicContracts", "EA_MEC_Privilege_IndustrialModules"),
            new MECRank(45, "EA_MEC_Rank_Senior", "EA_MEC_Rank_SeniorDesc", "EA_MEC_Privilege_PriorityContracts", "EA_MEC_Privilege_AdvancedModules"),
            new MECRank(80, "EA_MEC_Rank_Strategic", "EA_MEC_Rank_StrategicDesc", "EA_MEC_Privilege_FullCatalogue", "EA_MEC_Privilege_EmergencySupport")
        };

        public static WorldComponent_MECReputation Component => Find.World?.GetComponent<WorldComponent_MECReputation>();
        public static int Reputation => Component?.Reputation ?? 0;
        public static MECRank CurrentRank => RankFor(Reputation);
        public static Faction Faction => Find.FactionManager?.AllFactionsListForReading.FirstOrDefault(f => f?.def?.defName == "EA_VIKFaction");

        public static MECRank RankFor(int reputation)
        {
            MECRank result = Ranks[0];
            foreach (MECRank rank in Ranks)
            {
                if (reputation < rank.MinReputation) break;
                result = rank;
            }
            return result;
        }

        public static int RankIndex(MECRank rank)
        {
            for (int i = 0; i < Ranks.Count; i++) if (ReferenceEquals(Ranks[i], rank)) return i;
            return 0;
        }

        public static void AddReputation(int amount, string reason = null, bool notify = true)
        {
            Component?.AddReputation(amount, reason, notify);
        }
    }

    [DefOf]
    public static class MECJobDefOf
    {
        public static JobDef EA_UseMECAccessTerminal;
        static MECJobDefOf() => DefOfHelper.EnsureInitializedInCtor(typeof(MECJobDefOf));
    }

    public class MECReputationRecord : IExposable
    {
        public int Tick;
        public int Delta;
        public int Total;
        public string Reason;

        public MECReputationRecord() { }
        public MECReputationRecord(int tick, int delta, int total, string reason)
        {
            Tick = tick;
            Delta = delta;
            Total = total;
            Reason = reason;
        }

        public void ExposeData()
        {
            Scribe_Values.Look(ref Tick, "tick");
            Scribe_Values.Look(ref Delta, "delta");
            Scribe_Values.Look(ref Total, "total");
            Scribe_Values.Look(ref Reason, "reason");
        }
    }

    public class WorldComponent_MECReputation : WorldComponent
    {
        public const int HumanitarianAidCooldownTicks = 20 * 60000;
        private int reputation;
        private int lastHumanitarianAidTick = -HumanitarianAidCooldownTicks;
        private List<MECReputationRecord> reputationHistory = new List<MECReputationRecord>();

        public int Reputation => reputation;
        public int TicksUntilHumanitarianAid => Mathf.Max(0, lastHumanitarianAidTick + HumanitarianAidCooldownTicks - (Find.TickManager?.TicksGame ?? 0));
        public bool HumanitarianAidAvailable => TicksUntilHumanitarianAid <= 0;
        public IReadOnlyList<MECReputationRecord> ReputationHistory => reputationHistory;

        public WorldComponent_MECReputation(World world) : base(world) { }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref reputation, "EA_MECReputation", 0);
            Scribe_Values.Look(ref lastHumanitarianAidTick, "EA_MECLastHumanitarianAidTick", -HumanitarianAidCooldownTicks);
            Scribe_Collections.Look(ref reputationHistory, "EA_MECReputationHistory", LookMode.Deep);
            if (reputationHistory == null) reputationHistory = new List<MECReputationRecord>();
            reputation = Mathf.Clamp(reputation, MECReputationUtility.MinimumReputation, MECReputationUtility.MaximumReputation);
        }

        public void AddReputation(int amount, string reason = null, bool notify = true)
        {
            if (amount == 0) return;
            MECRank oldRank = MECReputationUtility.RankFor(reputation);
            int oldValue = reputation;
            reputation = Mathf.Clamp(reputation + amount, MECReputationUtility.MinimumReputation, MECReputationUtility.MaximumReputation);
            if (reputation == oldValue) return;

            string recordReason = reason.NullOrEmpty() ? "EA_MEC_ReputationReasonGeneric".Translate().ToString() : reason;
            reputationHistory.Add(new MECReputationRecord(Find.TickManager?.TicksGame ?? 0, reputation - oldValue, reputation, recordReason));
            if (reputationHistory.Count > 40) reputationHistory.RemoveRange(0, reputationHistory.Count - 40);

            MECRank newRank = MECReputationUtility.RankFor(reputation);
            if (notify)
            {
                Messages.Message("EA_MEC_ReputationChanged".Translate(reputation - oldValue, reputation, recordReason), MessageTypeDefOf.NeutralEvent, false);
                if (!ReferenceEquals(oldRank, newRank))
                    Find.LetterStack.ReceiveLetter("EA_MEC_RankChangedLabel".Translate(), "EA_MEC_RankChangedText".Translate(newRank.Label), LetterDefOf.PositiveEvent);
            }
        }

        public void SetReputation(int value, bool notify = false)
        {
            int difference = Mathf.Clamp(value, MECReputationUtility.MinimumReputation, MECReputationUtility.MaximumReputation) - reputation;
            AddReputation(difference, "EA_MEC_ReputationReasonDebug".Translate(), notify);
        }

        public void RecordHumanitarianAidRequest()
        {
            lastHumanitarianAidTick = Find.TickManager.TicksGame;
        }

        public void ResetHumanitarianAidCooldown()
        {
            lastHumanitarianAidTick = (Find.TickManager?.TicksGame ?? 0) - HumanitarianAidCooldownTicks;
        }
    }

    public class Building_MECAccessTerminal : Building
    {
        private CompPowerTrader Power => GetComp<CompPowerTrader>();
        public bool Powered => Power?.PowerOn ?? true;

        public override IEnumerable<FloatMenuOption> GetFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.GetFloatMenuOptions(selPawn)) yield return option;
            if (Faction != Faction.OfPlayer || selPawn?.Faction != Faction.OfPlayer) yield break;
            if (!Powered)
            {
                yield return new FloatMenuOption("EA_MEC_CannotConnectNoPower".Translate(), null);
                yield break;
            }
            if (!selPawn.CanReach(InteractionCell, PathEndMode.OnCell, Danger.Deadly))
            {
                yield return new FloatMenuOption("NoPath".Translate(), null);
                yield break;
            }
            if (!selPawn.CanReserve(this))
            {
                yield return new FloatMenuOption("Reserved".Translate(), null);
                yield break;
            }
            yield return new FloatMenuOption("EA_MEC_ConnectTerminal".Translate(), delegate
            {
                Job job = JobMaker.MakeJob(MECJobDefOf.EA_UseMECAccessTerminal, this);
                job.playerForced = true;
                selPawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            if (Faction != Faction.OfPlayer) yield break;

            if (!Prefs.DevMode) yield break;
            yield return DebugCommand("EA_MEC_DebugAdd".Translate(), 5);
            yield return DebugCommand("EA_MEC_DebugRemove".Translate(), -5);
            yield return new Command_Action
            {
                defaultLabel = "EA_MEC_DebugReset".Translate(),
                defaultDesc = "EA_MEC_DebugControlsDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("Things/Building/VIK/EA_MECAccessTerminal", true),
                action = () => MECReputationUtility.Component?.SetReputation(0, false)
            };
            yield return new Command_Action
            {
                defaultLabel = "EA_MEC_DebugResetAid".Translate(),
                defaultDesc = "EA_MEC_DebugControlsDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("Things/Building/VIK/EA_MECAccessTerminal", true),
                action = () => MECReputationUtility.Component?.ResetHumanitarianAidCooldown()
            };
        }

        private static Command_Action DebugCommand(string label, int amount)
        {
            return new Command_Action
            {
                defaultLabel = label,
                defaultDesc = "EA_MEC_DebugControlsDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get("Things/Building/VIK/EA_MECAccessTerminal", true),
                action = () => MECReputationUtility.AddReputation(amount, "EA_MEC_ReputationReasonDebug".Translate())
            };
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            if (!text.NullOrEmpty()) text += "\n";
            text += "EA_MEC_InspectStatus".Translate(MECReputationUtility.CurrentRank.Label, MECReputationUtility.Reputation);
            return text;
        }
    }

    public class JobDriver_UseMECAccessTerminal : JobDriver
    {
        private Building_MECAccessTerminal Terminal => TargetThingA as Building_MECAccessTerminal;

        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOn(() => Terminal == null || !Terminal.Powered || Terminal.Faction != Faction.OfPlayer);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            Toil authenticate = Toils_General.Wait(180, TargetIndex.A);
            authenticate.WithProgressBarToilDelay(TargetIndex.A);
            authenticate.tickAction = delegate
            {
                pawn.rotationTracker.FaceCell(Terminal.Position);
                if (Find.TickManager.TicksGame % 45 == pawn.thingIDNumber % 45)
                    FleckMaker.ThrowMicroSparks(Terminal.DrawPos, Terminal.Map);
            };
            yield return authenticate;
            yield return Toils_General.Do(delegate
            {
                if (Terminal != null && Terminal.Spawned && Terminal.Powered)
                    Find.WindowStack.Add(new Window_MECAccessInterfaceV2(Terminal, pawn));
            });
        }
    }

    [StaticConstructorOnStartup]
    public class Window_MECAccessInterface : Window
    {
        private enum MECPage { Overview, Trade, Technologies, Privileges }

        private readonly Building_MECAccessTerminal terminal;
        private readonly Pawn operatorPawn;
        private Vector2 privilegeScroll;
        private MECPage page;
        private static readonly Texture2D AccentTexture = SolidColorMaterials.NewSolidColorTexture(new Color(0.12f, 0.72f, 0.78f));

        public override Vector2 InitialSize => new Vector2(900f, 670f);

        public Window_MECAccessInterface(Building_MECAccessTerminal terminal, Pawn operatorPawn = null)
        {
            this.terminal = terminal;
            this.operatorPawn = operatorPawn;
            doCloseX = true;
            doCloseButton = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            draggable = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (terminal == null || terminal.Destroyed || !terminal.Spawned) { Close(); return; }

            DrawHeader(new Rect(0f, 0f, inRect.width, 72f));
            DrawTabs(new Rect(0f, 80f, inRect.width, 36f));
            Rect pageRect = new Rect(0f, 124f, inRect.width, inRect.height - 174f);
            switch (page)
            {
                case MECPage.Trade: DrawPlaceholder(pageRect, "EA_MEC_TradeTitle", "EA_MEC_TradePlaceholder"); break;
                case MECPage.Technologies: DrawPlaceholder(pageRect, "EA_MEC_TechnologiesTitle", "EA_MEC_TechnologiesPlaceholder"); break;
                case MECPage.Privileges: DrawHumanitarianPrivileges(pageRect); break;
                default: DrawOverview(pageRect); break;
            }
        }

        private void DrawHeader(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, 7f, rect.height), new Color(0.12f, 0.72f, 0.78f));
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 20f, rect.y + 10f, rect.width - 30f, 30f), "EA_MEC_InterfaceTitle".Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.72f, 0.78f, 0.80f);
            Widgets.Label(new Rect(rect.x + 21f, rect.y + 42f, rect.width - 30f, 22f), "EA_MEC_InterfaceSubtitle".Translate());
            if (operatorPawn != null)
            {
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(new Rect(rect.x + rect.width - 280f, rect.y + 42f, 260f, 22f), "EA_MEC_Operator".Translate(operatorPawn.LabelShort));
                Text.Anchor = TextAnchor.UpperLeft;
            }
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        private void DrawTabs(Rect rect)
        {
            string[] labels = { "EA_MEC_OverviewTitle", "EA_MEC_TradeTitle", "EA_MEC_TechnologiesTitle", "EA_MEC_Privileges" };
            float width = rect.width / labels.Length;
            for (int i = 0; i < labels.Length; i++)
            {
                Rect tab = new Rect(rect.x + width * i, rect.y, width - 4f, rect.height);
                if ((int)page == i) Widgets.DrawHighlightSelected(tab);
                if (Widgets.ButtonText(tab, labels[i].Translate())) page = (MECPage)i;
            }
        }

        private void DrawOverview(Rect rect)
        {
            DrawReputation(new Rect(rect.x, rect.y, rect.width, 92f));
            DrawRanks(new Rect(rect.x, rect.y + 104f, 390f, rect.height - 104f));
            DrawRankBenefits(new Rect(rect.x + 404f, rect.y + 104f, rect.width - 404f, rect.height - 104f));
        }

        private static void DrawPlaceholder(Rect rect, string titleKey, string bodyKey)
        {
            Widgets.DrawMenuSection(rect);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 18f, rect.y + 16f, rect.width - 36f, 34f), titleKey.Translate());
            Text.Font = GameFont.Small;
            GUI.color = new Color(0.72f, 0.78f, 0.80f);
            Widgets.Label(new Rect(rect.x + 18f, rect.y + 62f, rect.width - 36f, 100f), bodyKey.Translate());
            GUI.color = Color.white;
        }

        private static void DrawReputation(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            int reputation = MECReputationUtility.Reputation;
            MECRank rank = MECReputationUtility.CurrentRank;
            int index = MECReputationUtility.RankIndex(rank);
            bool max = index >= MECReputationUtility.Ranks.Count - 1;
            int nextThreshold = max ? MECReputationUtility.MaximumReputation : MECReputationUtility.Ranks[index + 1].MinReputation;
            float progress = max ? 1f : Mathf.InverseLerp(rank.MinReputation, nextThreshold, reputation);

            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 14f, rect.y + 9f, 360f, 30f), rank.Label);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(rect.x + 570f, rect.y + 12f, rect.width - 584f, 26f), "EA_MEC_ReputationValue".Translate(reputation));
            Rect bar = new Rect(rect.x + 14f, rect.y + 47f, rect.width - 28f, 25f);
            Widgets.FillableBar(bar, progress, AccentTexture, BaseContent.BlackTex, true);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, max ? "EA_MEC_MaxRank".Translate() : "EA_MEC_NextRankProgress".Translate(reputation, nextThreshold));
            Text.Anchor = TextAnchor.UpperLeft;
        }

        private static void DrawRanks(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Widgets.Label(new Rect(rect.x + 12f, rect.y + 9f, rect.width - 24f, 28f), "EA_MEC_RankList".Translate());
            MECRank current = MECReputationUtility.CurrentRank;
            int currentIndex = MECReputationUtility.RankIndex(current);
            float y = rect.y + 42f;
            for (int i = 0; i < MECReputationUtility.Ranks.Count; i++)
            {
                MECRank rank = MECReputationUtility.Ranks[i];
                Rect row = new Rect(rect.x + 10f, y, rect.width - 20f, 64f);
                Color color = i == currentIndex ? new Color(0.10f, 0.30f, 0.33f) : i < currentIndex ? new Color(0.13f, 0.16f, 0.17f) : new Color(0.085f, 0.09f, 0.10f);
                Widgets.DrawBoxSolid(row, color);
                Widgets.DrawBox(row, i == currentIndex ? 2 : 1);
                GUI.color = i <= currentIndex ? Color.white : new Color(0.55f, 0.57f, 0.58f);
                Widgets.Label(new Rect(row.x + 10f, row.y + 7f, row.width - 95f, 24f), rank.Label);
                Text.Anchor = TextAnchor.UpperRight;
                Widgets.Label(new Rect(row.xMax - 82f, row.y + 7f, 70f, 24f), rank.MinReputation.ToStringWithSign());
                Text.Anchor = TextAnchor.UpperLeft;
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(row.x + 10f, row.y + 34f, row.width - 20f, 24f), rank.Description);
                Text.Font = GameFont.Small;
                GUI.color = Color.white;
                y += 70f;
            }
        }

        private void DrawRankBenefits(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Widgets.Label(new Rect(rect.x + 12f, rect.y + 9f, rect.width - 24f, 28f), "EA_MEC_Privileges".Translate());
            MECRank rank = MECReputationUtility.CurrentRank;
            Rect outer = new Rect(rect.x + 10f, rect.y + 42f, rect.width - 20f, rect.height - 52f);
            float contentHeight = Mathf.Max(outer.height, 54f + rank.PrivilegeKeys.Length * 72f);
            Rect view = new Rect(0f, 0f, outer.width - 16f, contentHeight);
            Widgets.BeginScrollView(outer, ref privilegeScroll, view);
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.72f, 0.78f, 0.80f);
            Widgets.Label(new Rect(4f, 0f, view.width - 8f, 44f), "EA_MEC_PrivilegesNotice".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
            float y = 52f;
            foreach (string key in rank.PrivilegeKeys)
            {
                Rect card = new Rect(4f, y, view.width - 8f, 60f);
                Widgets.DrawBoxSolid(card, new Color(0.10f, 0.12f, 0.13f));
                Widgets.DrawBox(card);
                Widgets.DrawBoxSolid(new Rect(card.x + 7f, card.y + 9f, 5f, card.height - 18f), new Color(0.12f, 0.72f, 0.78f));
                Widgets.Label(new Rect(card.x + 23f, card.y + 9f, card.width - 32f, card.height - 16f), key.Translate());
                y += 70f;
            }
            Widgets.EndScrollView();
        }

        private void DrawHumanitarianPrivileges(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            WorldComponent_MECReputation component = MECReputationUtility.Component;
            int rankIndex = MECReputationUtility.RankIndex(MECReputationUtility.CurrentRank);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 16f, rect.y + 13f, rect.width - 32f, 32f), "EA_MEC_HumanitarianTitle".Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.72f, 0.78f, 0.80f);
            string cooldown = component != null && component.HumanitarianAidAvailable
                ? "EA_MEC_AidAvailable".Translate()
                : "EA_MEC_AidCooldown".Translate(((component?.TicksUntilHumanitarianAid ?? 0) / 60000f).ToString("0.0"));
            Widgets.Label(new Rect(rect.x + 17f, rect.y + 48f, rect.width - 34f, 28f), "EA_MEC_AidSharedCooldown".Translate(cooldown));
            GUI.color = Color.white;
            Text.Font = GameFont.Small;

            DrawAidCard(new Rect(rect.x + 16f, rect.y + 88f, (rect.width - 44f) / 2f, 220f), true, rankIndex, component);
            DrawAidCard(new Rect(rect.x + 28f + (rect.width - 44f) / 2f, rect.y + 88f, (rect.width - 44f) / 2f, 220f), false, rankIndex, component);
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.68f, 0.72f, 0.74f);
            Widgets.Label(new Rect(rect.x + 18f, rect.y + 326f, rect.width - 36f, 70f), "EA_MEC_AidExplanation".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        private void DrawAidCard(Rect rect, bool food, int rankIndex, WorldComponent_MECReputation component)
        {
            Widgets.DrawBoxSolid(rect, new Color(0.095f, 0.11f, 0.12f));
            Widgets.DrawBox(rect);
            Widgets.DrawBoxSolid(new Rect(rect.x + 8f, rect.y + 10f, 6f, rect.height - 20f), food ? new Color(0.78f, 0.58f, 0.17f) : new Color(0.12f, 0.72f, 0.78f));
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 25f, rect.y + 13f, rect.width - 38f, 30f), (food ? "EA_MEC_FoodAid" : "EA_MEC_MedicalAid").Translate());
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 25f, rect.y + 49f, rect.width - 38f, 74f), (food ? "EA_MEC_FoodAidDesc" : "EA_MEC_MedicalAidDesc").Translate(rankIndex + 1));
            Text.Font = GameFont.Small;
            Rect button = new Rect(rect.x + 25f, rect.yMax - 55f, rect.width - 38f, 38f);
            bool available = component != null && component.HumanitarianAidAvailable && MECReputationUtility.Reputation >= 0;
            if (!available) GUI.color = new Color(0.55f, 0.55f, 0.55f);
            if (Widgets.ButtonText(button, "EA_MEC_SelectAid".Translate()) && available) OpenAidMenu(food, rankIndex);
            GUI.color = Color.white;
        }

        private void OpenAidMenu(bool food, int rankIndex)
        {
            List<FloatMenuOption> options = new List<FloatMenuOption>();
            AddAidOption(options, food ? "EA_MECEmergencyConcentrate" : "EA_MECDressingPack", food ? 36 : 18, 0, rankIndex);
            AddAidOption(options, food ? "EA_MECFieldRation" : "EA_MECFieldMedicine", food ? 24 : 10, 1, rankIndex);
            AddAidOption(options, food ? "EA_MECRecoveryRation" : "EA_MECTraumaKit", food ? 14 : 5, 2, rankIndex);
            Find.WindowStack.Add(new FloatMenu(options));
        }

        private void AddAidOption(List<FloatMenuOption> options, string defName, int baseCount, int requiredRankIndex, int rankIndex)
        {
            ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(defName);
            if (def == null) return;
            int count = Mathf.RoundToInt(baseCount * (rankIndex >= 4 ? 1.5f : rankIndex >= 3 ? 1.25f : 1f));
            string label = "EA_MEC_AidOption".Translate(def.LabelCap, count, requiredRankIndex + 1);
            if (rankIndex < requiredRankIndex)
            {
                options.Add(new FloatMenuOption(label + " (" + "EA_MEC_AidLocked".Translate() + ")", null));
                return;
            }
            options.Add(new FloatMenuOption(label, () => RequestAid(def, count)));
        }

        private void RequestAid(ThingDef def, int count)
        {
            WorldComponent_MECReputation component = MECReputationUtility.Component;
            if (component == null || !component.HumanitarianAidAvailable || terminal == null || !terminal.Spawned) return;
            List<Thing> things = new List<Thing>();
            int remaining = count;
            while (remaining > 0)
            {
                Thing thing = ThingMaker.MakeThing(def);
                thing.stackCount = Mathf.Min(remaining, def.stackLimit);
                remaining -= thing.stackCount;
                things.Add(thing);
            }
            IntVec3 cell = CellFinder.RandomClosewalkCellNear(terminal.Position, terminal.Map, 7);
            ActiveTransporterInfo info = new ActiveTransporterInfo();
            foreach (Thing thing in things) info.innerContainer.TryAdd(thing);
            DropPodUtility.MakeDropPodAt(cell, terminal.Map, info);
            component.RecordHumanitarianAidRequest();
            Find.LetterStack.ReceiveLetter("EA_MEC_AidIncomingLabel".Translate(), "EA_MEC_AidIncomingText".Translate(def.LabelCap, count), LetterDefOf.PositiveEvent, new TargetInfo(cell, terminal.Map));
            Close();
        }
    }
}
