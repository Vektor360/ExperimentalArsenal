using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    /// <summary>
    /// The PFV-9 computes one stabilized firing solution for its hyperburst.
    /// Blind smoke prevents the electronic package from keeping that solution.
    /// </summary>
    public class Verb_MorpheusShoot : Verb_ExperimentalAmmoShoot
    {
        private bool StabilizationAvailable
        {
            get
            {
                Map map = Caster?.Map;
                return map != null && currentTarget.IsValid &&
                       !Vector39GuidanceUtility.LineHasSmoke(map, Caster.Position, currentTarget.Cell);
            }
        }

        public override void WarmupComplete()
        {
            if (StabilizationAvailable && Caster?.Map != null)
            {
                Vector3 direction = (currentTarget.Cell - Caster.Position).ToVector3().normalized;
                FleckMaker.ThrowLightningGlow(Caster.DrawPos + direction * 0.45f, Caster.Map, 0.36f);
            }

            base.WarmupComplete();
        }

        protected override bool TryCastShot()
        {
            LocalTargetInfo originalTarget = currentTarget;
            bool smokeDisruption = !StabilizationAvailable;

            // Without a clean optical path, programming remains functional but the
            // burst receives a small ranging error instead of the stabilized solution.
            if (smokeDisruption && Caster?.Map != null && Rand.Chance(0.38f))
            {
                int count = Mathf.Max(2, GenRadial.NumCellsInRadius(1.9f));
                IntVec3 offset = GenRadial.RadialPattern[Rand.Range(1, count)];
                IntVec3 disturbedCell = originalTarget.Cell + offset;
                if (disturbedCell.InBounds(Caster.Map))
                    currentTarget = new LocalTargetInfo(disturbedCell);
            }

            try
            {
                return base.TryCastShot();
            }
            finally
            {
                currentTarget = originalTarget;
            }
        }
    }
}
