using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    /// <summary>
    /// A micro-rocket that becomes more damaging as its motor accelerates it.
    /// Distance is measured from the saved launch origin to the current projectile position.
    /// </summary>
    public class Projectile_Gyrojet : Bullet
    {
        private float DistanceTravelled
        {
            get
            {
                Vector3 offset = ExactPosition - origin;
                return Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
            }
        }

        public override int DamageAmount => DamageForDistance(DistanceTravelled);

        public override float ArmorPenetration => ArmorPenetrationForDistance(DistanceTravelled);

        public static int DamageForDistance(float distance)
        {
            if (distance < 5f) return 4;
            if (distance < 10f) return 8;
            if (distance < 16f) return 13;
            if (distance < 23f) return 17;
            return 20;
        }

        public static float ArmorPenetrationForDistance(float distance)
        {
            if (distance < 5f) return 0.05f;
            if (distance < 10f) return 0.11f;
            if (distance < 16f) return 0.19f;
            if (distance < 23f) return 0.27f;
            return 0.32f;
        }

        protected override void Tick()
        {
            base.Tick();

            if (!Destroyed && Spawned && ticksToImpact % 3 == 0)
            {
                FleckMaker.ThrowSmoke(ExactPosition, Map, 0.18f);
            }
        }
    }
}
