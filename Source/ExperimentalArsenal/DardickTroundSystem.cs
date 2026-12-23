using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public enum DardickTroundMode
    {
        Standard,
        ArmorPiercing,
        Shotgun,
        Incendiary
    }

    public class CompEquippable_Dardick : CompEquippable
    {
        private DardickTroundMode mode = DardickTroundMode.Standard;

        public DardickTroundMode Mode => mode;

        public ThingDef CurrentProjectile
        {
            get
            {
                switch (mode)
                {
                    case DardickTroundMode.ArmorPiercing:
                        return DefDatabase<ThingDef>.GetNamed("EA_Projectile_DardickAP");
                    case DardickTroundMode.Shotgun:
                        return DefDatabase<ThingDef>.GetNamed("EA_Projectile_DardickPellet");
                    case DardickTroundMode.Incendiary:
                        return DefDatabase<ThingDef>.GetNamed("EA_Projectile_DardickIncendiary");
                    default:
                        return DefDatabase<ThingDef>.GetNamed("EA_Projectile_DardickStandard");
                }
            }
        }

        public float CurrentRange => mode == DardickTroundMode.Shotgun ? 14.9f : 23.9f;

        public ThingDef CurrentAmmoDef
        {
            get
            {
                switch (mode)
                {
                    case DardickTroundMode.ArmorPiercing:
                        return DefDatabase<ThingDef>.GetNamed("EA_Ammo_DardickArmorPiercing");
                    case DardickTroundMode.Shotgun:
                        return DefDatabase<ThingDef>.GetNamed("EA_Ammo_DardickShot");
                    case DardickTroundMode.Incendiary:
                        return DefDatabase<ThingDef>.GetNamed("EA_Ammo_DardickIncendiary");
                    default:
                        return DefDatabase<ThingDef>.GetNamed("EA_Ammo_DardickStandard");
                }
            }
        }

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mode, "dardickTroundMode", DardickTroundMode.Standard);
        }

        public override float GetStatFactor(StatDef stat)
        {
            float factor = base.GetStatFactor(stat);
            if (stat == StatDefOf.RangedWeapon_Cooldown && mode == DardickTroundMode.Incendiary)
            {
                factor *= 1.2f;
            }
            return factor;
        }

        public override string CompInspectStringExtra()
        {
            return "EA_Dardick_CurrentMode".Translate(ModeLabel(mode));
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra())
            {
                yield return gizmo;
            }
            if (!PlayerWeaponControlUtility.CanControl(parent)) yield break;
            yield return CreateModeCommand();
        }

        public override IEnumerable<Gizmo> CompGetEquippedGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetEquippedGizmosExtra())
            {
                yield return gizmo;
            }
            if (!PlayerWeaponControlUtility.CanControl(parent)) yield break;
            yield return CreateModeCommand();

            CompExperimentalAmmo ammo = parent.GetComp<CompExperimentalAmmo>();
            if (ammo != null)
            {
                foreach (Gizmo gizmo in ammo.GetEquippedAmmoGizmos())
                {
                    yield return gizmo;
                }
            }
        }

        private Command_Action CreateModeCommand()
        {
            DardickTroundMode nextMode = NextMode(mode);
            return new Command_Action
            {
                defaultLabel = "EA_Dardick_ModeCommand".Translate(ModeLabel(mode)),
                defaultDesc = "EA_Dardick_ModeDescription".Translate(ModeLabel(mode), ModeLabel(nextMode)),
                icon = parent.def.uiIcon,
                action = CycleMode
            };
        }

        private void CycleMode()
        {
            mode = NextMode(mode);
            parent.GetComp<CompExperimentalAmmo>()?.SelectAmmo(CurrentAmmoDef);
        }

        private static DardickTroundMode NextMode(DardickTroundMode current)
        {
            return (DardickTroundMode)(((int)current + 1) % 4);
        }

        private static string ModeLabel(DardickTroundMode value)
        {
            switch (value)
            {
                case DardickTroundMode.ArmorPiercing:
                    return "EA_Dardick_ModeAP".Translate();
                case DardickTroundMode.Shotgun:
                    return "EA_Dardick_ModeShotgun".Translate();
                case DardickTroundMode.Incendiary:
                    return "EA_Dardick_ModeIncendiary".Translate();
                default:
                    return "EA_Dardick_ModeStandard".Translate();
            }
        }
    }

    public class Verb_DardickShoot : Verb_ExperimentalAmmoShoot
    {
        private CompEquippable_Dardick DardickComp => EquipmentCompSource as CompEquippable_Dardick;

        public override ThingDef Projectile => DardickComp?.CurrentProjectile ?? base.Projectile;

        public override float EffectiveRange => DardickComp?.CurrentRange ?? base.EffectiveRange;

        protected override bool TryCastShot()
        {
            if (DardickComp?.Mode != DardickTroundMode.Shotgun)
            {
                return base.TryCastShot();
            }

            CompExperimentalAmmo ammoComp = AmmoComp;
            if (ammoComp != null && !ammoComp.ConsumeRound())
            {
                ammoComp.RequestReload(CasterPawn);
                return false;
            }
            bool launchedAny = false;
            for (int pellet = 0; pellet < 4; pellet++)
            {
                launchedAny |= TryCastProjectileWithoutAmmo();
            }
            if (!launchedAny) ammoComp?.RefundRound();
            return launchedAny;
        }
    }

    public class Projectile_DardickIncendiary : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map impactMap = Map;
            IntVec3 impactCell = Position;
            Thing instigator = Launcher;

            base.Impact(hitThing, blockedByShield);

            if (!blockedByShield && impactMap != null && Rand.Chance(0.15f))
            {
                FireUtility.TryStartFireIn(impactCell, impactMap, 0.2f, instigator);
            }
        }
    }
}
