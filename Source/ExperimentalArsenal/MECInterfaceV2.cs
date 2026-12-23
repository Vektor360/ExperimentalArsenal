using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public static class MECHumanitarianAidUtility
    {
        public static int QuantityForRank(int baseCount, int rankIndex)
        {
            return Mathf.RoundToInt(baseCount * (rankIndex >= 4 ? 1.5f : rankIndex >= 3 ? 1.25f : 1f));
        }

        public static bool TryRequest(Building_MECAccessTerminal terminal, ThingDef def, int count)
        {
            WorldComponent_MECReputation component = MECReputationUtility.Component;
            if (component == null || !component.HumanitarianAidAvailable || terminal == null || !terminal.Spawned || def == null) return false;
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
            return true;
        }
    }

    [StaticConstructorOnStartup]
    public class Window_MECAccessInterfaceV2 : Window
    {
        private Vector2 fleetScroll;
        private enum Page { Overview, Trade, Technologies, Privileges, History }

        private const float HeaderHeight = 78f;
        private const float NavigationWidth = 194f;
        private readonly Building_MECAccessTerminal terminal;
        private readonly Pawn operatorPawn;
        private Page page;
        private Vector2 historyScroll;

        private static readonly Color Background = new Color(0.055f, 0.063f, 0.068f);
        private static readonly Color Panel = new Color(0.085f, 0.095f, 0.10f);
        private static readonly Color PanelLight = new Color(0.115f, 0.128f, 0.133f);
        private static readonly Color Cyan = new Color(0.12f, 0.72f, 0.78f);
        private static readonly Color CyanDark = new Color(0.07f, 0.28f, 0.31f);
        private static readonly Color Amber = new Color(0.82f, 0.60f, 0.18f);
        private static readonly Color Muted = new Color(0.62f, 0.67f, 0.69f);
        private static readonly Texture2D CyanTexture = SolidColorMaterials.NewSolidColorTexture(Cyan);
        private static readonly Texture2D DarkTexture = SolidColorMaterials.NewSolidColorTexture(new Color(0.025f, 0.03f, 0.032f));
        private static readonly Texture2D TerminalTexture = ContentFinder<Texture2D>.Get("Things/Building/VIK/EA_MECAccessTerminal", true);

        public override Vector2 InitialSize => new Vector2(1040f, 720f);

        public Window_MECAccessInterfaceV2(Building_MECAccessTerminal terminal, Pawn operatorPawn)
        {
            this.terminal = terminal;
            this.operatorPawn = operatorPawn;
            doCloseX = true;
            doCloseButton = false;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            draggable = true;
            forcePause = true;
            onlyOneOfTypeAllowed = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (terminal == null || terminal.Destroyed || !terminal.Spawned) { Close(); return; }
            Widgets.DrawBoxSolid(inRect, Background);
            DrawHeader(new Rect(0f, 0f, inRect.width, HeaderHeight));
            float bodyY = HeaderHeight + 9f;
            float footerHeight = 42f;
            Rect nav = new Rect(0f, bodyY, NavigationWidth, inRect.height - bodyY - footerHeight - 8f);
            Rect content = new Rect(NavigationWidth + 10f, bodyY, inRect.width - NavigationWidth - 10f, nav.height);
            DrawNavigation(nav);
            DrawPage(content.ContractedBy(2f));
            DrawFooter(new Rect(0f, inRect.height - footerHeight, inRect.width, footerHeight));
        }

        private void DrawHeader(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, Panel);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.yMax - 3f, rect.width, 3f), Cyan);
            Rect icon = new Rect(rect.x + 12f, rect.y + 8f, 60f, 60f);
            Widgets.DrawBoxSolid(icon, new Color(0.035f, 0.045f, 0.048f));
            GUI.DrawTexture(icon.ContractedBy(4f), TerminalTexture, ScaleMode.ScaleToFit, true);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 84f, rect.y + 10f, 475f, 30f), "EA_MEC_InterfaceTitle".Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(rect.x + 85f, rect.y + 43f, 490f, 22f), "EA_MEC_InterfaceSubtitle".Translate());
            GUI.color = Color.white;

            Rect status = new Rect(rect.xMax - 420f, rect.y + 12f, 392f, 50f);
            Widgets.DrawBoxSolid(status, new Color(0.04f, 0.075f, 0.077f));
            Widgets.DrawBox(status);
            Widgets.DrawBoxSolid(new Rect(status.x + 12f, status.y + 12f, 10f, 10f), terminal.Powered ? Cyan : Color.red);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(status.x + 30f, status.y + 6f, 180f, 25f), terminal.Powered ? "EA_MEC_ConnectionOnline".Translate() : "EA_MEC_ConnectionOffline".Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(status.x + 30f, status.y + 29f, 200f, 19f), "EA_MEC_Operator".Translate(operatorPawn?.LabelShort ?? "—"));
            GUI.color = Amber;
            Text.Anchor = TextAnchor.MiddleRight;
            Widgets.Label(new Rect(status.x + 220f, status.y + 7f, 158f, 34f), "EA_MEC_GamePaused".Translate());
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        private void DrawNavigation(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, Panel);
            Widgets.DrawBox(rect);
            string[] labels = { "EA_MEC_OverviewTitle", "EA_MEC_TradeTitle", "EA_MEC_TechnologiesTitle", "EA_MEC_Privileges", "EA_MEC_HistoryTitle" };
            float y = rect.y + 16f;
            for (int i = 0; i < labels.Length; i++)
            {
                Rect button = new Rect(rect.x + 10f, y, rect.width - 20f, 46f);
                bool selected = (int)page == i;
                if (selected)
                {
                    Widgets.DrawBoxSolid(button, CyanDark);
                    Widgets.DrawBoxSolid(new Rect(button.x, button.y, 5f, button.height), Cyan);
                }
                else if (Mouse.IsOver(button)) Widgets.DrawHighlight(button);
                Text.Anchor = TextAnchor.MiddleLeft;
                GUI.color = selected ? Color.white : Muted;
                Widgets.Label(new Rect(button.x + 15f, button.y, button.width - 30f, button.height), labels[i].Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                if (i == (int)Page.Privileges)
                {
                    Rect badge = new Rect(button.xMax - 35f, button.y + 11f, 24f, 24f);
                    Widgets.DrawBoxSolid(badge, Amber);
                    Text.Anchor = TextAnchor.MiddleCenter;
                    GUI.color = Color.black;
                    Widgets.Label(badge, "2");
                    GUI.color = Color.white;
                    Text.Anchor = TextAnchor.UpperLeft;
                }
                if (Widgets.ButtonInvisible(button)) page = (Page)i;
                y += 52f;
            }
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.43f, 0.48f, 0.50f);
            Widgets.Label(new Rect(rect.x + 14f, rect.yMax - 62f, rect.width - 28f, 48f), "EA_MEC_SecureChannelNotice".Translate());
            GUI.color = Color.white;
            Text.Font = GameFont.Small;
        }

        private void DrawPage(Rect rect)
        {
            switch (page)
            {
                case Page.Trade: Fleet.Catalogue(rect, terminal, ref fleetScroll); break;
                case Page.Technologies: DrawCataloguePlaceholder(rect, false); break;
                case Page.Privileges: DrawPrivileges(rect); break;
                case Page.History: DrawHistory(rect); break;
                default: DrawOverview(rect); break;
            }
        }

        private void DrawOverview(Rect rect)
        {
            int reputation = MECReputationUtility.Reputation;
            MECRank rank = MECReputationUtility.CurrentRank;
            int rankIndex = MECReputationUtility.RankIndex(rank);
            Rect rankCard = new Rect(rect.x, rect.y, rect.width, 94f);
            DrawPanel(rankCard, Cyan);
            Text.Font = GameFont.Tiny;
            GUI.color = Cyan;
            Widgets.Label(new Rect(rankCard.x + 18f, rankCard.y + 11f, 250f, 20f), "EA_MEC_CurrentClearance".Translate());
            Text.Font = GameFont.Medium;
            GUI.color = Color.white;
            Widgets.Label(new Rect(rankCard.x + 18f, rankCard.y + 34f, rankCard.width - 220f, 32f), rank.Label);
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(rankCard.x + 18f, rankCard.y + 68f, rankCard.width - 220f, 20f), rank.Description);
            GUI.color = Color.white;
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.MiddleCenter;
            Rect accessBadge = new Rect(rankCard.xMax - 160f, rankCard.y + 17f, 135f, 58f);
            Widgets.DrawBoxSolid(accessBadge, new Color(0.04f, 0.18f, 0.20f));
            Widgets.DrawBox(accessBadge, 2);
            Widgets.Label(accessBadge, "EA_MEC_AccessLevelShort".Translate(rankIndex + 1));
            Text.Anchor = TextAnchor.UpperLeft;

            Rect progress = new Rect(rect.x, rect.y + 104f, rect.width, 124f);
            DrawPanel(progress, Cyan);
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(progress.x + 16f, progress.y + 12f, 300f, 26f), "EA_MEC_ReputationValue".Translate(reputation));
            Rect bar = new Rect(progress.x + 26f, progress.y + 49f, progress.width - 52f, 24f);
            Widgets.FillableBar(bar, Mathf.InverseLerp(0f, 100f, Mathf.Max(0, reputation)), CyanTexture, DarkTexture, true);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, reputation.ToStringWithSign());
            Text.Anchor = TextAnchor.UpperLeft;
            for (int i = 0; i < MECReputationUtility.Ranks.Count; i++)
            {
                MECRank markerRank = MECReputationUtility.Ranks[i];
                float x = bar.x + bar.width * Mathf.InverseLerp(0f, 100f, markerRank.MinReputation);
                Widgets.DrawBoxSolid(new Rect(x - 1f, bar.y - 5f, 2f, bar.height + 10f), i <= rankIndex ? Color.white : new Color(0.42f, 0.45f, 0.46f));
                Text.Font = GameFont.Tiny;
                Text.Anchor = i == 0 ? TextAnchor.UpperLeft : i == MECReputationUtility.Ranks.Count - 1 ? TextAnchor.UpperRight : TextAnchor.UpperCenter;
                Rect markerLabel = new Rect(x - 57f, bar.yMax + 10f, 114f, 22f);
                Widgets.Label(markerLabel, markerRank.MinReputation.ToString());
                TooltipHandler.TipRegion(new Rect(x - 8f, bar.y - 6f, 16f, 58f), markerRank.Label + "\n" + markerRank.Description);
            }
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;

            float cardY = progress.yMax + 10f;
            float cardW = (rect.width - 20f) / 3f;
            DrawSummaryCard(new Rect(rect.x, cardY, cardW, 86f), "EA_MEC_SummaryTrade", "EA_FleetCatalogue", Cyan);
            DrawSummaryCard(new Rect(rect.x + cardW + 10f, cardY, cardW, 86f), "EA_MEC_SummaryTechnology", "EA_MEC_SummaryPreparing", Amber);
            string aidValue = MECReputationUtility.Component?.HumanitarianAidAvailable == true ? "EA_MEC_AidAvailable" : "EA_MEC_SummaryAidCooldown";
            DrawSummaryCard(new Rect(rect.x + (cardW + 10f) * 2f, cardY, cardW, 86f), "EA_MEC_SummaryAid", aidValue, Cyan);

            Rect recent = new Rect(rect.x, cardY + 96f, rect.width, rect.yMax - (cardY + 96f));
            DrawPanel(recent, new Color(0.24f, 0.27f, 0.28f));
            Widgets.Label(new Rect(recent.x + 16f, recent.y + 11f, recent.width - 32f, 28f), "EA_MEC_RecentActivity".Translate());
            DrawHistoryRows(new Rect(recent.x + 12f, recent.y + 43f, recent.width - 24f, recent.height - 53f), 3);
        }

        private static void DrawSummaryCard(Rect rect, string title, string value, Color accent)
        {
            DrawPanel(rect, accent);
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(rect.x + 13f, rect.y + 12f, rect.width - 26f, 22f), title.Translate());
            Text.Font = GameFont.Small;
            GUI.color = Color.white;
            Widgets.Label(new Rect(rect.x + 13f, rect.y + 43f, rect.width - 26f, 30f), value.Translate());
        }

        private void DrawCataloguePlaceholder(Rect rect, bool trade)
        {
            DrawPanel(rect, trade ? Cyan : Amber);
            string title = trade ? "EA_MEC_TradeTitle" : "EA_MEC_TechnologiesTitle";
            string body = trade ? "EA_MEC_TradePlaceholder" : "EA_MEC_TechnologiesPlaceholder";
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 20f, rect.y + 16f, rect.width - 40f, 34f), title.Translate());
            Text.Font = GameFont.Small;
            GUI.color = Muted;
            Widgets.Label(new Rect(rect.x + 20f, rect.y + 57f, rect.width - 40f, 60f), body.Translate());
            GUI.color = Color.white;
            string[] categories = trade
                ? new[] { "EA_MEC_CategoryFood", "EA_MEC_CategoryMedicine", "EA_MEC_CategoryEquipment", "EA_MEC_CategoryDrones" }
                : new[] { "EA_MEC_CategoryLicenses", "EA_MEC_CategoryData", "EA_MEC_CategoryProjects" };
            float y = rect.y + 135f;
            foreach (string category in categories)
            {
                Rect row = new Rect(rect.x + 20f, y, rect.width - 40f, 62f);
                Widgets.DrawBoxSolid(row, new Color(0.065f, 0.072f, 0.075f));
                Widgets.DrawBox(row);
                GUI.color = new Color(0.45f, 0.48f, 0.49f);
                Widgets.Label(new Rect(row.x + 18f, row.y + 18f, row.width - 160f, 28f), category.Translate());
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(new Rect(row.xMax - 135f, row.y + 13f, 115f, 34f), "EA_MEC_ChannelLocked".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                y += 72f;
            }
        }

        private void DrawPrivileges(Rect rect)
        {
            DrawPanel(rect, Cyan);
            WorldComponent_MECReputation component = MECReputationUtility.Component;
            int rankIndex = MECReputationUtility.RankIndex(MECReputationUtility.CurrentRank);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 18f, rect.y + 14f, rect.width - 36f, 32f), "EA_MEC_HumanitarianTitle".Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(rect.x + 19f, rect.y + 49f, rect.width - 38f, 25f), "EA_MEC_AidExplanation".Translate());
            GUI.color = Color.white;

            Rect cooldown = new Rect(rect.x + 18f, rect.y + 84f, rect.width - 36f, 72f);
            Widgets.DrawBoxSolid(cooldown, new Color(0.06f, 0.073f, 0.076f));
            Widgets.DrawBox(cooldown);
            int ticks = component?.TicksUntilHumanitarianAid ?? 0;
            string status = component?.HumanitarianAidAvailable == true ? "EA_MEC_AidAvailable".Translate() : "EA_MEC_AidCooldown".Translate((ticks / 60000f).ToString("0.0"));
            Widgets.Label(new Rect(cooldown.x + 14f, cooldown.y + 9f, cooldown.width - 28f, 24f), "EA_MEC_AidSharedCooldown".Translate(status));
            Rect coolBar = new Rect(cooldown.x + 14f, cooldown.y + 40f, cooldown.width - 28f, 18f);
            float ready = 1f - Mathf.Clamp01(ticks / (float)WorldComponent_MECReputation.HumanitarianAidCooldownTicks);
            Widgets.FillableBar(coolBar, ready, CyanTexture, DarkTexture, true);

            float cardY = cooldown.yMax + 14f;
            float cardW = (rect.width - 50f) / 2f;
            DrawAidCard(new Rect(rect.x + 18f, cardY, cardW, 262f), true, rankIndex, component);
            DrawAidCard(new Rect(rect.x + 32f + cardW, cardY, cardW, 262f), false, rankIndex, component);
        }

        private void DrawAidCard(Rect rect, bool food, int rankIndex, WorldComponent_MECReputation component)
        {
            Color accent = food ? Amber : Cyan;
            DrawPanel(rect, accent);
            ThingDef preview = DefDatabase<ThingDef>.GetNamedSilentFail(food
                ? (rankIndex >= 2 ? "EA_MECRecoveryRation" : rankIndex >= 1 ? "EA_MECFieldRation" : "EA_MECEmergencyConcentrate")
                : (rankIndex >= 2 ? "EA_MECTraumaKit" : rankIndex >= 1 ? "EA_MECFieldMedicine" : "EA_MECDressingPack"));
            Rect icon = new Rect(rect.x + 18f, rect.y + 18f, 72f, 72f);
            Widgets.DrawBoxSolid(icon, new Color(0.035f, 0.04f, 0.042f));
            if (preview != null) Widgets.ThingIcon(icon.ContractedBy(5f), preview);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 102f, rect.y + 16f, rect.width - 118f, 34f), (food ? "EA_MEC_FoodAid" : "EA_MEC_MedicalAid").Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(rect.x + 103f, rect.y + 51f, rect.width - 118f, 38f), "EA_MEC_AccessLevelLong".Translate(rankIndex + 1));
            GUI.color = Color.white;
            DrawPips(new Rect(rect.x + 18f, rect.y + 105f, rect.width - 36f, 18f), rankIndex + 1, accent);
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 18f, rect.y + 137f, rect.width - 36f, 54f), (food ? "EA_MEC_FoodAidDesc" : "EA_MEC_MedicalAidDesc").Translate(rankIndex + 1));
            Text.Font = GameFont.Small;
            bool available = component != null && component.HumanitarianAidAvailable && MECReputationUtility.Reputation >= 0;
            Rect button = new Rect(rect.x + 18f, rect.yMax - 53f, rect.width - 36f, 36f);
            GUI.color = available ? Color.white : new Color(0.48f, 0.50f, 0.51f);
            bool clicked = Widgets.ButtonText(button, available ? "EA_MEC_SelectAid".Translate() : "EA_MEC_AidUnavailable".Translate());
            GUI.color = Color.white;
            if (clicked && available)
                Find.WindowStack.Add(new Window_MECAidSelection(terminal, food, rankIndex, delegate(ThingDef def, int count)
                {
                    if (MECHumanitarianAidUtility.TryRequest(terminal, def, count)) Close();
                }));
        }

        private static void DrawPips(Rect rect, int level, Color accent)
        {
            float gap = 5f;
            float width = (rect.width - gap * 4f) / 5f;
            for (int i = 0; i < 5; i++)
            {
                Rect pip = new Rect(rect.x + i * (width + gap), rect.y, width, rect.height);
                Widgets.DrawBoxSolid(pip, i < level ? accent : new Color(0.16f, 0.17f, 0.18f));
                Widgets.DrawBox(pip);
            }
        }

        private void DrawHistory(Rect rect)
        {
            DrawPanel(rect, Cyan);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 18f, rect.y + 15f, rect.width - 36f, 32f), "EA_MEC_HistoryTitle".Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(rect.x + 19f, rect.y + 50f, rect.width - 38f, 25f), "EA_MEC_HistoryDesc".Translate());
            GUI.color = Color.white;
            Rect outer = new Rect(rect.x + 14f, rect.y + 83f, rect.width - 28f, rect.height - 97f);
            int count = MECReputationUtility.Component?.ReputationHistory?.Count ?? 0;
            Rect view = new Rect(0f, 0f, outer.width - 16f, Mathf.Max(outer.height, count * 58f + 10f));
            Widgets.BeginScrollView(outer, ref historyScroll, view);
            DrawHistoryRows(new Rect(0f, 0f, view.width, view.height), int.MaxValue);
            Widgets.EndScrollView();
        }

        private static void DrawHistoryRows(Rect rect, int maximum)
        {
            IReadOnlyList<MECReputationRecord> history = MECReputationUtility.Component?.ReputationHistory;
            if (history == null || history.Count == 0)
            {
                GUI.color = Muted;
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(rect, "EA_MEC_NoHistory".Translate());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                return;
            }
            float y = rect.y;
            int shown = 0;
            for (int i = history.Count - 1; i >= 0 && shown < maximum; i--, shown++)
            {
                MECReputationRecord record = history[i];
                Rect row = new Rect(rect.x, y, rect.width, 50f);
                Widgets.DrawBoxSolid(row, shown % 2 == 0 ? new Color(0.07f, 0.078f, 0.081f) : new Color(0.085f, 0.092f, 0.095f));
                GUI.color = record.Delta >= 0 ? Cyan : new Color(0.88f, 0.32f, 0.26f);
                Text.Font = GameFont.Medium;
                Widgets.Label(new Rect(row.x + 10f, row.y + 8f, 58f, 30f), record.Delta.ToStringWithSign());
                Text.Font = GameFont.Small;
                GUI.color = Color.white;
                Widgets.Label(new Rect(row.x + 76f, row.y + 6f, row.width - 205f, 24f), record.Reason.NullOrEmpty() ? "EA_MEC_ReputationReasonGeneric".Translate().ToString() : record.Reason);
                Text.Font = GameFont.Tiny;
                GUI.color = Muted;
                float daysAgo = Mathf.Max(0f, ((Find.TickManager?.TicksGame ?? record.Tick) - record.Tick) / 60000f);
                Widgets.Label(new Rect(row.x + 76f, row.y + 29f, row.width - 205f, 18f), "EA_MEC_DaysAgo".Translate(daysAgo.ToString("0.0")));
                Text.Anchor = TextAnchor.MiddleRight;
                Widgets.Label(new Rect(row.xMax - 120f, row.y + 8f, 105f, 28f), "EA_MEC_HistoryTotal".Translate(record.Total));
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
                Text.Font = GameFont.Small;
                y += 58f;
            }
        }

        private void DrawFooter(Rect rect)
        {
            Widgets.DrawBoxSolid(rect, Panel);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, rect.width, 2f), new Color(0.22f, 0.25f, 0.26f));
            Text.Font = GameFont.Tiny;
            GUI.color = Muted;
            Widgets.Label(new Rect(rect.x + 14f, rect.y + 13f, rect.width - 180f, 22f), "EA_MEC_FooterStatus".Translate(MECReputationUtility.CurrentRank.Label, MECReputationUtility.Reputation));
            GUI.color = Color.white;
            Rect close = new Rect(rect.xMax - 145f, rect.y + 6f, 132f, 30f);
            if (Widgets.ButtonText(close, "EA_MEC_Disconnect".Translate())) Close();
            Text.Font = GameFont.Small;
        }

        private static void DrawPanel(Rect rect, Color accent)
        {
            Widgets.DrawBoxSolid(rect, Panel);
            Widgets.DrawBox(rect);
            Widgets.DrawBoxSolid(new Rect(rect.x, rect.y, 4f, rect.height), accent);
        }
    }

    [StaticConstructorOnStartup]
    public class Window_MECAidSelection : Window
    {
        private readonly Building_MECAccessTerminal terminal;
        private readonly bool food;
        private readonly int rankIndex;
        private readonly Action<ThingDef, int> onSelected;
        private Vector2 scroll;

        private struct AidEntry
        {
            public string DefName;
            public int BaseCount;
            public int RequiredRank;
            public AidEntry(string defName, int baseCount, int requiredRank) { DefName = defName; BaseCount = baseCount; RequiredRank = requiredRank; }
        }

        public override Vector2 InitialSize => new Vector2(780f, 620f);

        public Window_MECAidSelection(Building_MECAccessTerminal terminal, bool food, int rankIndex, Action<ThingDef, int> onSelected)
        {
            this.terminal = terminal;
            this.food = food;
            this.rankIndex = rankIndex;
            this.onSelected = onSelected;
            doCloseX = true;
            closeOnClickedOutside = false;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect inRect)
        {
            Widgets.DrawBoxSolid(inRect, new Color(0.055f, 0.063f, 0.068f));
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(14f, 10f, inRect.width - 28f, 34f), (food ? "EA_MEC_FoodSelectionTitle" : "EA_MEC_MedicalSelectionTitle").Translate());
            Text.Font = GameFont.Tiny;
            GUI.color = new Color(0.62f, 0.67f, 0.69f);
            Widgets.Label(new Rect(15f, 47f, inRect.width - 30f, 39f), "EA_MEC_SelectionNotice".Translate());
            GUI.color = Color.white;
            AidEntry[] entries = food
                ? new[] { new AidEntry("EA_MECEmergencyConcentrate", 36, 0), new AidEntry("EA_MECFieldRation", 24, 1), new AidEntry("EA_MECRecoveryRation", 14, 2) }
                : new[] { new AidEntry("EA_MECDressingPack", 18, 0), new AidEntry("EA_MECFieldMedicine", 10, 1), new AidEntry("EA_MECTraumaKit", 5, 2) };
            Rect outer = new Rect(10f, 94f, inRect.width - 20f, inRect.height - 104f);
            Rect view = new Rect(0f, 0f, outer.width - 16f, entries.Length * 142f);
            Widgets.BeginScrollView(outer, ref scroll, view);
            float y = 0f;
            foreach (AidEntry entry in entries)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamedSilentFail(entry.DefName);
                if (def != null) DrawEntry(new Rect(0f, y, view.width, 130f), def, entry);
                y += 142f;
            }
            Widgets.EndScrollView();
        }

        private void DrawEntry(Rect rect, ThingDef def, AidEntry entry)
        {
            bool unlocked = rankIndex >= entry.RequiredRank;
            int count = MECHumanitarianAidUtility.QuantityForRank(entry.BaseCount, rankIndex);
            Widgets.DrawBoxSolid(rect, unlocked ? new Color(0.09f, 0.102f, 0.107f) : new Color(0.06f, 0.065f, 0.068f));
            Widgets.DrawBox(rect);
            Rect icon = new Rect(rect.x + 14f, rect.y + 14f, 98f, 98f);
            Widgets.DrawBoxSolid(icon, new Color(0.03f, 0.035f, 0.037f));
            GUI.color = unlocked ? Color.white : new Color(0.35f, 0.36f, 0.37f);
            Widgets.ThingIcon(icon.ContractedBy(8f), def);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(rect.x + 126f, rect.y + 12f, rect.width - 315f, 30f), def.LabelCap + " ×" + count);
            Text.Font = GameFont.Tiny;
            Widgets.Label(new Rect(rect.x + 126f, rect.y + 47f, rect.width - 315f, 62f), def.description);
            Rect action = new Rect(rect.xMax - 170f, rect.y + 44f, 150f, 38f);
            bool clicked = Widgets.ButtonText(action, unlocked ? "EA_MEC_SelectAid".Translate() : "EA_MEC_RequiresAccess".Translate(entry.RequiredRank + 1));
            GUI.color = Color.white;
            if (clicked && unlocked)
            {
                Find.WindowStack.Add(Dialog_MessageBox.CreateConfirmation(
                    "EA_MEC_ConfirmAid".Translate(def.LabelCap, count),
                    delegate { onSelected?.Invoke(def, count); Close(); }));
            }
            Text.Font = GameFont.Small;
        }
    }
}
