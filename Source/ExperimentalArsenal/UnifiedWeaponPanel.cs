using System;
using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public sealed class WeaponTelemetryRow
    {
        public string Label;
        public string Value;
        public Color Color = Color.white;

        public WeaponTelemetryRow(string label, string value, Color? color = null)
        {
            Label = label;
            Value = value;
            if (color.HasValue) Color = color.Value;
        }
    }

    public sealed class WeaponTelemetry
    {
        public Thing Source;
        public Pawn Holder;
        public string Title;
        public string Subtitle;
        public string Mode;
        public string Feature;
        public string FeatureDescription;
        public Texture2D Icon;
        public int Magazine = -1;
        public int MagazineCapacity = -1;
        public int Reserve = -1;
        public int DesiredReserve = -1;
        public float SecondaryFill = -1f;
        public string SecondaryLabel;
        public Color StatusColor = Color.white;
        public readonly List<WeaponTelemetryRow> Rows = new List<WeaponTelemetryRow>();

        public static WeaponTelemetry For(Thing source, Pawn holder = null)
        {
            if (source == null) return null;
            WeaponTelemetry data = new WeaponTelemetry
            {
                Source = source,
                Holder = holder,
                Title = source.LabelCap,
                Icon = source.def.uiIcon,
                Feature = "EA_WeaponPanel_FeatureConventional".Translate(),
                FeatureDescription = "EA_WeaponPanel_FeatureConventionalDesc".Translate()
            };

            ThingWithComps weapon = source as ThingWithComps;
            if (holder == null && weapon?.ParentHolder is Pawn_EquipmentTracker equipment) holder = equipment.pawn;
            if (holder == null && weapon?.ParentHolder is Pawn_ApparelTracker apparel) holder = apparel.pawn;
            data.Holder = holder;
            CompQuality quality = weapon?.GetComp<CompQuality>();
            data.Subtitle = quality == null ? source.def.techLevel.ToStringHuman() : quality.Quality.GetLabel().CapitalizeFirst();

            CompActiveCombatModule activeModule = weapon?.GetComp<CompActiveCombatModule>();
            if (activeModule != null)
            {
                FillActiveModule(data, activeModule);
                return data;
            }

            CompBastionReactiveArmor bastion = weapon?.GetComp<CompBastionReactiveArmor>();
            if (bastion != null)
            {
                FillBastion(data, bastion);
                return data;
            }

            if (source is Building_SlostinTurret slostin)
            {
                FillSlostin(data, slostin);
                return data;
            }
            if (source is Building_StrategicArtillery strategic)
            {
                FillStrategic(data, strategic);
                return data;
            }
            if (weapon == null) return data;

            CompExperimentalAmmo ammo = weapon.GetComp<CompExperimentalAmmo>();
            if (ammo != null)
            {
                data.Magazine = ammo.Rounds;
                data.MagazineCapacity = ammo.MagazineSize;
                data.Reserve = holder == null ? -1 : PhysicalAmmoUtility.CountInventoryAmmo(holder, ammo.SelectedAmmoDef);
                data.DesiredReserve = holder == null ? -1 : PhysicalAmmoUtility.DesiredReserveCount(holder, ammo.SelectedAmmoDef);
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Ammunition".Translate(), ammo.LoadedAmmoDef.LabelCap));
            }

            CompEquippable_Vector39 vector = weapon.GetComp<CompEquippable_Vector39>();
            if (vector != null)
            {
                data.Magazine = vector.Rounds;
                data.MagazineCapacity = CompEquippable_Vector39.MagazineCapacity;
                data.Reserve = holder == null ? -1 : CompEquippable_Vector39.CountInventoryAmmo(holder);
                data.DesiredReserve = holder == null ? -1 : CompEquippable_Vector39.DesiredReserveCount(holder);
                data.Mode = "EA_WeaponPanel_ModeGuided".Translate();
                data.Feature = "EA_WeaponPanel_FeatureGuidance".Translate();
                data.FeatureDescription = "EA_WeaponPanel_FeatureGuidanceDesc".Translate();
            }

            CompEquippable_Perimeter25 perimeter = weapon.GetComp<CompEquippable_Perimeter25>();
            if (perimeter != null)
            {
                data.Magazine = perimeter.Rounds;
                data.MagazineCapacity = CompEquippable_Perimeter25.MagazineCapacity;
                data.Reserve = holder == null ? -1 : PhysicalAmmoUtility.CountInventoryAmmo(holder, perimeter.AmmoDef);
                data.DesiredReserve = holder == null ? -1 : PhysicalAmmoUtility.DesiredReserveCount(holder, perimeter.AmmoDef);
                data.Mode = perimeter.Mode == Perimeter25FireMode.Airburst
                    ? "EA_Perimeter25_ModeAirburst".Translate()
                    : "EA_Perimeter25_ModeContact".Translate();
                data.Feature = "EA_WeaponPanel_FeatureAirburst".Translate();
                data.FeatureDescription = "EA_WeaponPanel_FeatureAirburstDesc".Translate();
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_BlastRadius".Translate(), perimeter.Mode == Perimeter25FireMode.Airburst ? "1.8" : "1.5"));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_RoundsPerAttack".Translate(), perimeter.Mode == Perimeter25FireMode.Airburst ? "2" : "1"));
            }

            CompEquippable_Dardick dardick = weapon.GetComp<CompEquippable_Dardick>();
            if (dardick != null)
            {
                data.Mode = DardickModeLabel(dardick.Mode);
                data.Feature = "EA_WeaponPanel_FeatureTround".Translate();
                data.FeatureDescription = "EA_WeaponPanel_FeatureTroundDesc".Translate();
            }

            if (weapon.def.defName == "EA_Gun_GyrojetCarbine") FillGyrojet(data, weapon, holder);
            AddWeaponStats(data, weapon, holder, dardick?.CurrentProjectile ?? perimeter?.CurrentProjectile);
            UpdateStatusColor(data);
            return data;
        }

        private static void FillActiveModule(WeaponTelemetry data, CompActiveCombatModule module)
        {
            data.Subtitle = "EA_WeaponPanel_ActiveModule".Translate();
            data.Mode = module.ModeLabel;
            data.Feature = module.FeatureKey.Translate();
            data.FeatureDescription = (module.FeatureKey + "Desc").Translate();
            if (module.MaxCharges > 0)
            {
                data.Magazine = module.Charges;
                data.MagazineCapacity = module.MaxCharges;
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Charges".Translate(), module.Charges + " / " + module.MaxCharges));
            }
            else
            {
                data.SecondaryFill = module.StatusFill;
                data.SecondaryLabel = "EA_WeaponPanel_Energy".Translate();
            }
            if (module.EmpDisabled)
                data.StatusColor = Color.red;

            if (module is CompObereg obereg)
            {
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_InterceptorCooldown".Translate(), obereg.CooldownTicks <= 0 ? "EA_WeaponPanel_Ready".Translate() : obereg.CooldownTicks.ToStringTicksToPeriod()));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_DetectionRadius".Translate(), "8"));
            }
            else if (module is CompArgus argus)
            {
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Target".Translate(), argus.CurrentTarget?.LabelShort ?? "EA_WeaponPanel_None".Translate()));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Range".Translate(), argus.Mode == ArgusMode.Perimeter ? "12.9" : "18.9"));
            }
            else if (module is CompZaslon zaslon)
            {
                data.SecondaryFill = zaslon.StatusFill;
                data.SecondaryLabel = "EA_WeaponPanel_Energy".Translate();
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Energy".Translate(), zaslon.StatusLabel));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_ShieldSector".Translate(), zaslon.CurrentSector + "°"));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_DetectedThreats".Translate(), zaslon.DetectedThreats.ToString()));
            }
            else if (module is CompFeldsher feldsher)
            {
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Patient".Translate(), feldsher.AidTarget?.LabelShort ?? "EA_WeaponPanel_None".Translate()));
                if (feldsher.AidTarget != null || feldsher.SelfTreatmentActive)
                {
                    data.SecondaryFill = feldsher.TreatmentProgress;
                    data.SecondaryLabel = "EA_WeaponPanel_Treatment".Translate();
                }
            }
            UpdateStatusColor(data);
        }

        private static void FillBastion(WeaponTelemetry data, CompBastionReactiveArmor bastion)
        {
            data.Subtitle = "EA_WeaponPanel_BastionArmor".Translate();
            data.Magazine = bastion.Charges;
            data.MagazineCapacity = bastion.MaxCharges;
            data.Mode = bastion.ProtectsHead ? "EA_Bastion_HelmetMode".Translate() : "EA_Bastion_BodyMode".Translate();
            data.Feature = "EA_WeaponPanel_FeatureBastion".Translate();
            data.FeatureDescription = "EA_WeaponPanel_FeatureBastionDesc".Translate();
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_ReactivePlates".Translate(), bastion.Charges + " / " + bastion.MaxCharges));
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_DamageReduction".Translate(), bastion.DamageReduction.ToStringPercent()));
            UpdateStatusColor(data);
        }

        private static void AddWeaponStats(WeaponTelemetry data, ThingWithComps weapon, Pawn holder, ThingDef projectileOverride)
        {
            CompEquippable equippable = weapon.GetComp<CompEquippable>();
            Verb verb = equippable?.PrimaryVerb;
            VerbProperties props = verb?.verbProps;
            ThingDef projectile = projectileOverride ?? props?.defaultProjectile;
            ProjectileProperties projectileProps = projectile?.projectile;
            if (projectileProps != null)
            {
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Damage".Translate(), projectileProps.GetDamageAmount(weapon, null).ToString()));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_ArmorPenetration".Translate(), projectileProps.GetArmorPenetration(weapon, null).ToStringPercent()));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_StoppingPower".Translate(), projectileProps.stoppingPower.ToString("0.##")));
            }
            if (props != null)
            {
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Range".Translate(), (verb?.EffectiveRange ?? props.range).ToString("0.#")));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Burst".Translate(), props.burstShotCount.ToString()));
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_AimingTime".Translate(), props.warmupTime.ToString("0.##") + " " + "EA_WeaponPanel_SecondsShort".Translate()));
            }
            if (holder != null && verb != null && verb.CurrentTarget.IsValid)
            {
                float distance = holder.Position.DistanceTo(verb.CurrentTarget.Cell);
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_TargetDistance".Translate(), distance.ToString("0.0")));
            }
        }

        private static void FillGyrojet(WeaponTelemetry data, ThingWithComps weapon, Pawn holder)
        {
            float distance = -1f;
            Verb verb = weapon.GetComp<CompEquippable>()?.PrimaryVerb;
            if (holder != null && verb != null && verb.CurrentTarget.IsValid)
                distance = holder.Position.DistanceTo(verb.CurrentTarget.Cell);
            data.Feature = "EA_WeaponPanel_FeatureGyrojet".Translate();
            data.FeatureDescription = "EA_WeaponPanel_FeatureGyrojetDesc".Translate();
            if (distance >= 0f)
            {
                int damage = Projectile_Gyrojet.DamageForDistance(distance);
                float penetration = Projectile_Gyrojet.ArmorPenetrationForDistance(distance);
                data.Mode = "EA_WeaponPanel_GyrojetLive".Translate(damage, penetration.ToStringPercent());
                data.SecondaryFill = Mathf.Clamp01(distance / 30f);
                data.SecondaryLabel = "EA_WeaponPanel_Acceleration".Translate(distance.ToString("0.0"));
                data.StatusColor = distance < 10f ? Color.yellow : distance >= 23f ? Color.green : Color.white;
            }
            else data.Mode = "EA_WeaponPanel_GyrojetOptimal".Translate();
        }

        private static void FillSlostin(WeaponTelemetry data, Building_SlostinTurret turret)
        {
            CompRefuelable ammo = turret.GetComp<CompRefuelable>();
            data.Subtitle = "EA_WeaponPanel_Emplacement".Translate();
            data.Magazine = ammo == null ? -1 : Mathf.RoundToInt(ammo.Fuel);
            data.MagazineCapacity = ammo == null ? -1 : Mathf.RoundToInt(ammo.Props.fuelCapacity);
            data.Mode = turret.FireMode == SlostinFireMode.ControlledBurst
                ? "EA_Slostin_ModeControlled".Translate()
                : "EA_Slostin_ModeSuppression".Translate();
            data.Feature = "EA_WeaponPanel_FeatureRotary".Translate();
            data.FeatureDescription = "EA_WeaponPanel_FeatureRotaryDesc".Translate();
            data.SecondaryFill = Mathf.Clamp01(turret.Heat / 120f);
            data.SecondaryLabel = "EA_WeaponPanel_Heat".Translate(Mathf.RoundToInt(turret.Heat), 120);
            data.StatusColor = turret.Overheated ? Color.red : turret.Heat >= 80f ? Color.yellow : Color.white;
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Operator".Translate(), turret.ManningPawn?.LabelShort ?? "EA_WeaponPanel_None".Translate()));
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_HeatState".Translate(), turret.Overheated ? "EA_WeaponPanel_Overheated".Translate() : "EA_WeaponPanel_Operational".Translate(), data.StatusColor));
        }

        private static void FillStrategic(WeaponTelemetry data, Building_StrategicArtillery gun)
        {
            CompRefuelable ammo = gun.GetComp<CompRefuelable>();
            data.Subtitle = "EA_WeaponPanel_StrategicArtillery".Translate();
            data.Magazine = ammo == null ? -1 : Mathf.RoundToInt(ammo.Fuel);
            data.MagazineCapacity = ammo == null ? -1 : Mathf.RoundToInt(ammo.Props.fuelCapacity);
            data.Mode = gun.HasStrategicMission ? "EA_WeaponPanel_FireMissionActive".Translate() : "EA_WeaponPanel_FireMissionIdle".Translate();
            data.Feature = "EA_WeaponPanel_FeatureStrategic".Translate();
            data.FeatureDescription = "EA_WeaponPanel_FeatureStrategicDesc".Translate();
            data.SecondaryFill = gun.OperationPercent;
            data.SecondaryLabel = "EA_WeaponPanel_Preparation".Translate(gun.OperationPercent.ToStringPercent());
            data.StatusColor = gun.HasStrategicMission && gun.ActiveStrategicCrew == 0 ? Color.yellow : Color.white;
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_Crew".Translate(), gun.ActiveStrategicCrew + " / " + gun.Stats.Crew));
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_WorldRange".Translate(), gun.Stats.Range.ToString()));
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_BlastRadius".Translate(), gun.Stats.Radius.ToString("0.#")));
            data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_ShockwaveRadius".Translate(), gun.Stats.ShockwaveRadius.ToString("0.#")));
            if (gun.HasStrategicMission)
                data.Rows.Add(new WeaponTelemetryRow("EA_WeaponPanel_TargetDistance".Translate(), gun.TargetDistance.ToString()));
        }

        private static string DardickModeLabel(DardickTroundMode mode)
        {
            switch (mode)
            {
                case DardickTroundMode.ArmorPiercing: return "EA_Dardick_ModeAP".Translate();
                case DardickTroundMode.Shotgun: return "EA_Dardick_ModeShotgun".Translate();
                case DardickTroundMode.Incendiary: return "EA_Dardick_ModeIncendiary".Translate();
                default: return "EA_Dardick_ModeStandard".Translate();
            }
        }

        private static void UpdateStatusColor(WeaponTelemetry data)
        {
            if (data.Magazine == 0) data.StatusColor = Color.red;
            else if (data.MagazineCapacity > 0 && data.Magazine <= Mathf.CeilToInt(data.MagazineCapacity * .25f)) data.StatusColor = Color.yellow;
        }
    }

    public class Gizmo_UnifiedWeaponPanel : Gizmo
    {
        private readonly Thing source;
        private readonly Pawn holder;

        public Gizmo_UnifiedWeaponPanel(Thing source, Pawn holder = null)
        {
            this.source = source;
            this.holder = holder;
            Order = -110f;
        }

        public override float GetWidth(float maxWidth) => 260f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            WeaponTelemetry data = WeaponTelemetry.For(source, holder);
            if (data == null) return new GizmoResult(GizmoState.Clear);
            Rect outer = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawWindowBackground(outer);
            Widgets.DrawHighlightIfMouseover(outer);

            Rect iconRect = new Rect(outer.x + 7f, outer.y + 7f, 38f, 38f);
            GUI.color = data.StatusColor;
            if (data.Icon != null) GUI.DrawTexture(iconRect, data.Icon, ScaleMode.ScaleToFit);
            GUI.color = Color.white;

            Rect titleRect = new Rect(outer.x + 50f, outer.y + 4f, outer.width - 58f, 22f);
            Text.Font = GameFont.Small;
            Text.Font = Text.CalcSize(data.Title).x <= titleRect.width ? GameFont.Small : GameFont.Tiny;
            Text.Anchor = TextAnchor.UpperLeft;
            Text.WordWrap = false;
            Widgets.Label(titleRect, data.Title);
            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            Widgets.Label(new Rect(outer.x + 50f, outer.y + 24f, outer.width - 58f, 18f), data.Mode.NullOrEmpty() ? data.Feature : data.Mode);
            GUI.color = Color.white;
            Text.WordWrap = true;

            if (data.MagazineCapacity > 0)
            {
                Rect bar = new Rect(outer.x + 9f, outer.y + 47f, 142f, 20f);
                Widgets.FillableBar(bar, Mathf.Clamp01(data.Magazine / (float)data.MagazineCapacity));
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(bar, data.Magazine + " / " + data.MagazineCapacity);
                Text.Anchor = TextAnchor.UpperLeft;
            }
            if (data.Reserve >= 0)
            {
                GUI.color = data.Reserve == 0 ? Color.yellow : Color.white;
                Widgets.Label(new Rect(outer.x + 159f, outer.y + 49f, 92f, 18f), "EA_WeaponPanel_ReserveCompact".Translate(data.Reserve));
                GUI.color = Color.white;
            }
            else if (data.SecondaryFill >= 0f)
            {
                Rect smallBar = new Rect(outer.x + 159f, outer.y + 49f, 92f, 18f);
                Widgets.FillableBar(smallBar, data.SecondaryFill);
            }

            TooltipHandler.TipRegion(outer, "EA_WeaponPanel_OpenDetailsTip".Translate());
            bool clicked = Widgets.ButtonInvisible(outer);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            if (clicked)
            {
                Find.WindowStack.Add(new Dialog_UnifiedWeaponPanel(source, holder));
                return new GizmoResult(GizmoState.Interacted, Event.current);
            }
            return new GizmoResult(GizmoState.Clear);
        }
    }

    public class Dialog_UnifiedWeaponPanel : Window
    {
        private readonly Thing source;
        private readonly Pawn holder;
        private Vector2 scrollPosition;

        public Dialog_UnifiedWeaponPanel(Thing source, Pawn holder = null)
        {
            this.source = source;
            this.holder = holder;
            doCloseX = true;
            closeOnClickedOutside = true;
            absorbInputAroundWindow = false;
        }

        public override Vector2 InitialSize => new Vector2(620f, 570f);

        public override void DoWindowContents(Rect inRect)
        {
            WeaponTelemetry data = WeaponTelemetry.For(source, holder);
            if (data == null || source.Destroyed) { Close(); return; }
            Rect iconRect = new Rect(inRect.x, inRect.y, 72f, 72f);
            if (data.Icon != null) GUI.DrawTexture(iconRect, data.Icon, ScaleMode.ScaleToFit);
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(inRect.x + 84f, inRect.y + 3f, inRect.width - 120f, 32f), data.Title);
            Text.Font = GameFont.Small;
            GUI.color = Color.gray;
            Widgets.Label(new Rect(inRect.x + 84f, inRect.y + 36f, inRect.width - 120f, 25f), data.Subtitle ?? string.Empty);
            GUI.color = Color.white;
            Widgets.DrawLineHorizontal(inRect.x, inRect.y + 82f, inRect.width);

            Rect outRect = new Rect(inRect.x, inRect.y + 92f, inRect.width, inRect.height - 94f);
            float contentHeight = 255f + data.Rows.Count * 30f;
            Rect viewRect = new Rect(0f, 0f, outRect.width - 18f, Mathf.Max(outRect.height, contentHeight));
            Widgets.BeginScrollView(outRect, ref scrollPosition, viewRect);
            float y = 0f;

            DrawSectionTitle(viewRect, ref y, "EA_WeaponPanel_State".Translate());
            if (data.MagazineCapacity > 0)
            {
                DrawRow(viewRect, ref y, "EA_WeaponPanel_Magazine".Translate(), data.Magazine + " / " + data.MagazineCapacity, data.StatusColor);
                Rect bar = new Rect(viewRect.x + 8f, y, viewRect.width - 16f, 20f);
                Widgets.FillableBar(bar, Mathf.Clamp01(data.Magazine / (float)data.MagazineCapacity));
                y += 28f;
            }
            if (data.Reserve >= 0) DrawRow(viewRect, ref y, "EA_WeaponPanel_Reserve".Translate(), data.Reserve + " / " + data.DesiredReserve);
            if (!data.Mode.NullOrEmpty()) DrawRow(viewRect, ref y, "EA_WeaponPanel_Mode".Translate(), data.Mode);
            if (data.SecondaryFill >= 0f)
            {
                DrawRow(viewRect, ref y, data.SecondaryLabel ?? "EA_WeaponPanel_System".Translate(), data.SecondaryFill.ToStringPercent(), data.StatusColor);
            }

            DrawSectionTitle(viewRect, ref y, "EA_WeaponPanel_Feature".Translate());
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(viewRect.x + 8f, y, viewRect.width - 16f, 24f), data.Feature);
            y += 25f;
            Text.Font = GameFont.Tiny;
            GUI.color = Color.gray;
            float descHeight = Text.CalcHeight(data.FeatureDescription, viewRect.width - 16f);
            Widgets.Label(new Rect(viewRect.x + 8f, y, viewRect.width - 16f, descHeight), data.FeatureDescription);
            GUI.color = Color.white;
            y += descHeight + 12f;

            DrawSectionTitle(viewRect, ref y, "EA_WeaponPanel_Characteristics".Translate());
            foreach (WeaponTelemetryRow row in data.Rows) DrawRow(viewRect, ref y, row.Label, row.Value, row.Color);
            Widgets.EndScrollView();
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            GUI.color = Color.white;
        }

        private static void DrawSectionTitle(Rect rect, ref float y, string label)
        {
            if (y > 0f) y += 8f;
            Text.Font = GameFont.Small;
            GUI.color = ColoredText.TipSectionTitleColor;
            Widgets.Label(new Rect(rect.x + 4f, y, rect.width - 8f, 26f), label);
            GUI.color = Color.white;
            y += 28f;
        }

        private static void DrawRow(Rect rect, ref float y, string label, string value, Color? valueColor = null)
        {
            if (((int)(y / 30f) & 1) == 0) Widgets.DrawLightHighlight(new Rect(rect.x + 4f, y, rect.width - 8f, 28f));
            Text.Font = GameFont.Small;
            Widgets.Label(new Rect(rect.x + 10f, y + 3f, rect.width * .53f, 24f), label);
            Text.Anchor = TextAnchor.UpperRight;
            GUI.color = valueColor ?? Color.white;
            Widgets.Label(new Rect(rect.x + rect.width * .53f, y + 3f, rect.width * .44f - 10f, 24f), value);
            GUI.color = Color.white;
            Text.Anchor = TextAnchor.UpperLeft;
            y += 30f;
        }
    }
}
