using System.Collections.Generic;
using RimWorld;
using Verse;

namespace ExperimentalArsenal
{
    public enum ChimeraFireMode
    {
        Automatic,
        Expanding,
        Penetrator
    }

    public class CompEquippable_Chimera : CompEquippable_ExperimentalAmmoBridge
    {
        private ChimeraFireMode mode = ChimeraFireMode.Automatic;

        public ChimeraFireMode Mode => mode;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mode, "chimeraFireMode", ChimeraFireMode.Automatic);
        }

        public override string CompInspectStringExtra()
        {
            return "EA_Chimera_CurrentMode".Translate(ModeLabel(mode));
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
            ChimeraFireMode next = NextMode(mode);
            return new Command_Action
            {
                defaultLabel = "EA_Chimera_ModeCommand".Translate(ModeLabel(mode)),
                defaultDesc = "EA_Chimera_ModeDescription".Translate(ModeLabel(mode), ModeLabel(next)),
                icon = parent.def.uiIcon,
                action = delegate { mode = next; }
            };
        }

        private static ChimeraFireMode NextMode(ChimeraFireMode current)
        {
            return (ChimeraFireMode)(((int)current + 1) % 3);
        }

        private static string ModeLabel(ChimeraFireMode value)
        {
            switch (value)
            {
                case ChimeraFireMode.Expanding:
                    return "EA_Chimera_ModeExpanding".Translate();
                case ChimeraFireMode.Penetrator:
                    return "EA_Chimera_ModePenetrator".Translate();
                default:
                    return "EA_Chimera_ModeAutomatic".Translate();
            }
        }
    }

    public class Verb_ChimeraShoot : Verb_ExperimentalAmmoShoot
    {
        private CompEquippable_Chimera ChimeraComp => EquipmentCompSource as CompEquippable_Chimera;

        public override float WarmupTime => base.WarmupTime +
            (ChimeraComp?.Mode == ChimeraFireMode.Automatic ? 0.25f : 0f);

        public override ThingDef Projectile
        {
            get
            {
                bool penetrator = ShouldUsePenetrator();
                return DefDatabase<ThingDef>.GetNamed(penetrator
                    ? "EA_Projectile_ChimeraPenetrator"
                    : "EA_Projectile_ChimeraExpanding");
            }
        }

        public override void WarmupComplete()
        {
            if (Caster?.Map != null)
            {
                FleckMaker.ThrowMetaIcon(Caster.Position, Caster.Map, FleckDefOf.FeedbackGoto);
                FleckMaker.ThrowLightningGlow(Caster.DrawPos, Caster.Map, 0.35f);
            }
            base.WarmupComplete();
        }

        private bool ShouldUsePenetrator()
        {
            ChimeraFireMode mode = ChimeraComp?.Mode ?? ChimeraFireMode.Automatic;
            if (mode == ChimeraFireMode.Penetrator) return true;
            if (mode == ChimeraFireMode.Expanding) return false;

            Thing target = currentTarget.Thing;
            bool armored = IsArmoredTarget(target);
            Map map = Caster?.Map;
            if (map != null && currentTarget.IsValid &&
                Vector39GuidanceUtility.LineHasSmoke(map, Caster.Position, currentTarget.Cell) &&
                Rand.Chance(0.35f))
            {
                armored = !armored;
            }
            return armored;
        }

        private static bool IsArmoredTarget(Thing target)
        {
            if (target == null) return false;
            if (target is Building) return true;
            Pawn pawn = target as Pawn;
            if (pawn?.RaceProps?.IsMechanoid == true) return true;
            return target.GetStatValue(StatDefOf.ArmorRating_Sharp, true) >= 0.35f;
        }
    }

    public class Projectile_ChimeraExpanding : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Thing target = hitThing;
            Thing instigator = Launcher;
            base.Impact(hitThing, blockedByShield);

            if (blockedByShield || target == null || target.Destroyed || !(target is Pawn)) return;
            for (int i = 0; i < 2; i++)
            {
                target.TakeDamage(new DamageInfo(
                    DamageDefOf.Bullet,
                    3f,
                    0.08f,
                    -1f,
                    instigator,
                    null,
                    def));
            }
        }
    }
}
