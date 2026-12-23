using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.Sound;

namespace ExperimentalArsenal
{
    public class CompProperties_BastionReactiveArmor : CompProperties
    {
        public bool protectsHead;
        public float damageReduction = .70f;

        public CompProperties_BastionReactiveArmor()
        {
            compClass = typeof(CompBastionReactiveArmor);
        }
    }

    public class CompBastionReactiveArmor : ThingComp
    {
        private int lastActivationTick = -9999;
        public CompProperties_BastionReactiveArmor Props => (CompProperties_BastionReactiveArmor)props;
        public Apparel Apparel => parent as Apparel;
        public Pawn Wearer => Apparel?.Wearer;
        public CompApparelReloadable Reloadable => parent.GetComp<CompApparelReloadable>();
        public int Charges => Reloadable?.RemainingCharges ?? 0;
        public int MaxCharges => Reloadable?.MaxCharges ?? 0;
        public bool ProtectsHead => Props.protectsHead;
        public float DamageReduction => Props.damageReduction;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref lastActivationTick, "eaBastionLastActivation", -9999);
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra()) yield return gizmo;
            yield return new Gizmo_UnifiedWeaponPanel(parent, Wearer);
        }

        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = false;
            Pawn wearer = Wearer;
            if (wearer == null || wearer.Dead || !IsReactiveThreat(dinfo) || !ProtectsHitPart(dinfo.HitPart)) return;
            if (Charges <= 0 || SelectedProtector(wearer, dinfo) != this) return;

            int now = Find.TickManager.TicksGame;
            bool sameImpact = now - lastActivationTick <= 8;
            if (!sameImpact)
            {
                if (Reloadable == null || !Reloadable.CanBeUsed(out _)) return;
                Reloadable.UsedOnce();
                lastActivationTick = now;
                TriggerDischarge(wearer);
            }

            float remainingFraction = Mathf.Clamp01(1f - Props.damageReduction);
            dinfo.SetAmount(Mathf.Max(.5f, dinfo.Amount * remainingFraction));
        }

        private static bool IsReactiveThreat(DamageInfo dinfo)
        {
            if (dinfo.Def == DamageDefOf.EMP || dinfo.Amount < 8f) return false;
            bool explosiveWeapon = dinfo.Weapon?.projectile?.explosionRadius > .1f;
            return dinfo.Def.isExplosive || explosiveWeapon || (dinfo.Def.isRanged && dinfo.Amount >= 26f);
        }

        private bool ProtectsHitPart(BodyPartRecord hitPart)
        {
            bool headHit = IsHeadPart(hitPart);
            return Props.protectsHead ? headHit : !headHit;
        }

        private static bool IsHeadPart(BodyPartRecord part)
        {
            while (part != null)
            {
                if (part.def == BodyPartDefOf.Head) return true;
                part = part.parent;
            }
            return false;
        }

        private static CompBastionReactiveArmor SelectedProtector(Pawn wearer, DamageInfo dinfo)
        {
            bool headHit = IsHeadPart(dinfo.HitPart);
            return wearer.apparel?.WornApparel
                .Select(a => a.GetComp<CompBastionReactiveArmor>())
                .FirstOrDefault(c => c != null && c.Charges > 0 && c.ProtectsHead == headHit);
        }

        private void TriggerDischarge(Pawn wearer)
        {
            if (!wearer.Spawned) return;
            FleckMaker.ThrowMicroSparks(wearer.DrawPos, wearer.Map);
            FleckMaker.ThrowLightningGlow(wearer.DrawPos, wearer.Map, Props.protectsHead ? .75f : 1.15f);
            DefDatabase<SoundDef>.GetNamed("Explosion_Thump").PlayOneShot(new TargetInfo(wearer.Position, wearer.Map));
            MoteMaker.ThrowText(wearer.DrawPos, wearer.Map, Props.protectsHead ? "EA_Bastion_HelmetDischarge".Translate() : "EA_Bastion_PlateDischarge".Translate(), 3.1f);

            if (Props.protectsHead)
            {
                wearer.stances?.stunner?.StunFor(35, wearer, false, false, false);
                return;
            }

            foreach (Pawn nearby in wearer.Map.mapPawns.AllPawnsSpawned)
            {
                if (nearby == wearer || nearby.Dead || nearby.Position.DistanceTo(wearer.Position) > 1.45f) continue;
                nearby.TakeDamage(new DamageInfo(DamageDefOf.Burn, 4f, .08f, -1f, wearer, null, parent.def));
            }
        }
    }

    public class CompProperties_BastionUnderlayer : CompProperties
    {
        public float fragmentReduction = .12f;

        public CompProperties_BastionUnderlayer()
        {
            compClass = typeof(CompBastionUnderlayer);
        }
    }

    public class CompBastionUnderlayer : ThingComp
    {
        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = false;
            if (dinfo.Def == DamageDefOf.EMP || dinfo.Amount <= 0f) return;
            bool fragmentLike = dinfo.Def.isExplosive || (dinfo.Def.isRanged && dinfo.Amount <= 18f);
            if (!fragmentLike) return;
            float reduction = ((CompProperties_BastionUnderlayer)props).fragmentReduction;
            dinfo.SetAmount(Mathf.Max(.25f, dinfo.Amount * (1f - reduction)));
        }
    }
}
