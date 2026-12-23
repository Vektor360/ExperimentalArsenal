using RimWorld;
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    internal sealed class ProductionChoice
    {
        public readonly string Label;
        public readonly Action Select;
        public ProductionChoice(string label, Action select) { Label = label; Select = select; }
    }

    internal sealed class ProductionWindow : Window
    {
        readonly Building owner;
        readonly List<ProductionChoice> rows;
        readonly string heading;
        readonly Action back;
        Vector2 scroll;
        string search = "";
        static bool Russian => LanguageDatabase.activeLanguage.folderName.StartsWith("Russian", StringComparison.OrdinalIgnoreCase);
        public override Vector2 InitialSize => new Vector2(760f, 580f);

        public ProductionWindow(Building owner, string title, IEnumerable<ProductionChoice> choices, Action back = null)
        {
            this.owner = owner;
            heading = title;
            rows = choices.ToList();
            this.back = back;
            doCloseX = true;
            draggable = true;
            absorbInputAroundWindow = true;
            forcePause = true;
        }

        public override void DoWindowContents(Rect rect)
        {
            if (!owner.Spawned || owner.Faction != Faction.OfPlayer) { Close(); return; }
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0, 0, rect.width - 36, 36), heading);
            Text.Font = GameFont.Small;
            float left = back == null ? 0f : 102f;
            if (back != null && Widgets.ButtonText(new Rect(0, 44, 94, 30), Russian ? "Назад" : "Back"))
            {
                Close(); back(); return;
            }
            Widgets.Label(new Rect(left, 48, 84, 28), Russian ? "Поиск" : "Search");
            string next = Widgets.TextField(new Rect(left + 86, 44, rect.width - left - 86, 30), search);
            if (next != search) { search = next; scroll = Vector2.zero; }
            var outer = new Rect(0, 88, rect.width, rect.height - 88);
            float width = outer.width - 20;
            var visible = rows.Where(x => x.Label.IndexOf(search.Trim(), StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            if (visible.Count == 0) { Widgets.Label(outer, Russian ? "Нет совпадений" : "No matches"); return; }
            float Height(ProductionChoice row) => Mathf.Max(44f, Text.CalcHeight(row.Label, width - 32) + 18);
            var view = new Rect(0, 0, width, visible.Sum(Height));
            Widgets.BeginScrollView(outer, ref scroll, view);
            float y = 0;
            Action chosen = null;
            foreach (var row in visible)
            {
                float h = Height(row);
                var r = new Rect(0, y, width, h - 4);
                if (row.Select == null)
                {
                    Widgets.DrawLightHighlight(r);
                    Widgets.Label(r.ContractedBy(6), row.Label);
                }
                else if (Widgets.ButtonText(r, row.Label)) chosen = row.Select;
                y += h;
            }
            Widgets.EndScrollView();
            if (chosen != null) { Close(); chosen(); }
        }
    }
}

