using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public enum AN94FireMode
    {
        Hyperburst,
        Automatic
    }

    public class CompEquippable_AN94 : CompEquippable_ExperimentalAmmoBridge
    {
        private AN94FireMode mode = AN94FireMode.Hyperburst;

        public AN94FireMode Mode => mode;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mode, "an94FireMode", AN94FireMode.Hyperburst);
        }

        public override float GetStatFactor(StatDef stat)
        {
            float factor = base.GetStatFactor(stat);
            if (stat == StatDefOf.RangedWeapon_Cooldown && mode == AN94FireMode.Automatic)
                factor *= 1.25f;
            return factor;
        }

        public override string CompInspectStringExtra()
        {
            return "EA_AN94_CurrentMode".Translate(ModeLabel(mode));
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (!PlayerWeaponControlUtility.CanControl(parent)) yield break;
            yield return CreateModeCommand();
        }

        public override IEnumerable<Gizmo> CompGetEquippedGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetEquippedGizmosExtra()) yield return gizmo;
            if (!PlayerWeaponControlUtility.CanControl(parent)) yield break;
            yield return CreateModeCommand();
        }

        private Command_Action CreateModeCommand()
        {
            AN94FireMode next = mode == AN94FireMode.Hyperburst
                ? AN94FireMode.Automatic
                : AN94FireMode.Hyperburst;
            return new Command_Action
            {
                defaultLabel = "EA_AN94_ModeCommand".Translate(ModeLabel(mode)),
                defaultDesc = "EA_AN94_ModeDescription".Translate(ModeLabel(mode), ModeLabel(next)),
                icon = parent.def.uiIcon,
                action = delegate { mode = next; }
            };
        }

        private static string ModeLabel(AN94FireMode value)
        {
            return value == AN94FireMode.Automatic
                ? "EA_AN94_ModeAutomatic".Translate()
                : "EA_AN94_ModeHyperburst".Translate();
        }
    }

    public class Verb_AN94Shoot : Verb_ExperimentalAmmoShoot
    {
        private CompEquippable_AN94 AN94Comp => EquipmentCompSource as CompEquippable_AN94;

        protected override int ShotsPerBurst => AN94Comp?.Mode == AN94FireMode.Automatic ? 6 : 2;

        public override void BurstingTick()
        {
            int before = burstShotsLeft;
            base.BurstingTick();

            // The first pair leaves the moving firing unit before recoil reaches
            // the shooter. The remaining automatic shots run at a conventional rate.
            if (AN94Comp?.Mode == AN94FireMode.Automatic && burstShotsLeft < before && burstShotsLeft <= 4)
                ticksToNextBurstShot = 8;
        }
    }

    public class CompEquippable_RPR6 : CompEquippable_ExperimentalAmmoBridge
    {
        public const int FullStabilizationTicks = 300;
        private int lastBurstEndTick = -999999;

        public float Stability
        {
            get
            {
                if (Current.Game == null) return 1f;
                return Mathf.Clamp01((Find.TickManager.TicksGame - lastBurstEndTick) /
                                     (float)FullStabilizationTicks);
            }
        }

        public bool IsStable => Stability >= 0.999f;

        public void NotifyBurstComplete()
        {
            lastBurstEndTick = Find.TickManager.TicksGame;
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref lastBurstEndTick, "rpr6LastBurstEndTick", -999999);
        }

        public override string CompInspectStringExtra()
        {
            return IsStable
                ? "EA_RPR6_StabilityReady".Translate()
                : "EA_RPR6_StabilityRecovering".Translate(Stability.ToStringPercent());
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (!PlayerWeaponControlUtility.CanControl(parent)) yield break;
            yield return new Gizmo_RPR6Stability(this);
        }

        public override IEnumerable<Gizmo> CompGetEquippedGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetEquippedGizmosExtra()) yield return gizmo;
            if (!PlayerWeaponControlUtility.CanControl(parent)) yield break;
            yield return new Gizmo_RPR6Stability(this);
        }
    }

    public class Verb_RPR6Shoot : Verb_ExperimentalAmmoShoot
    {
        private CompEquippable_RPR6 RPRComp => EquipmentCompSource as CompEquippable_RPR6;
        private bool unstableBurst;

        public override void WarmupComplete()
        {
            unstableBurst = RPRComp != null && !RPRComp.IsStable;
            base.WarmupComplete();
        }

        protected override bool TryCastShot()
        {
            LocalTargetInfo original = currentTarget;
            int shotIndex = Mathf.Max(0, ShotsPerBurst - burstShotsLeft);
            bool finalPair = shotIndex >= 4;
            float chance = finalPair ? (unstableBurst ? 0.72f : 0.48f) : (unstableBurst ? 0.22f : 0f);
            float radius = finalPair ? (unstableBurst ? 2.5f : 1.7f) : 1.25f;

            if (Caster?.Map != null && Rand.Chance(chance))
            {
                int cells = Mathf.Max(2, GenRadial.NumCellsInRadius(radius));
                IntVec3 disturbed = original.Cell + GenRadial.RadialPattern[Rand.Range(1, cells)];
                if (disturbed.InBounds(Caster.Map)) currentTarget = new LocalTargetInfo(disturbed);
            }

            bool fired;
            try
            {
                fired = base.TryCastShot();
            }
            finally
            {
                currentTarget = original;
            }

            if (fired && burstShotsLeft <= 1) RPRComp?.NotifyBurstComplete();
            return fired;
        }
    }

    public class Gizmo_RPR6Stability : Gizmo
    {
        private readonly CompEquippable_RPR6 comp;

        public Gizmo_RPR6Stability(CompEquippable_RPR6 comp)
        {
            this.comp = comp;
        }

        public override float GetWidth(float maxWidth) => 180f;

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect outer = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawWindowBackground(outer);
            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(outer.x + 8f, outer.y + 5f, outer.width - 16f, 22f),
                "EA_RPR6_StabilityGizmo".Translate());
            Rect bar = new Rect(outer.x + 10f, outer.y + 31f, outer.width - 20f, 25f);
            Widgets.FillableBar(bar, comp.Stability);
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, comp.Stability.ToStringPercent());
            Text.Anchor = TextAnchor.UpperLeft;
            return new GizmoResult(GizmoState.Clear);
        }
    }
}
