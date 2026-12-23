using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public class Building_FieldEmplacement : Building_TurretGun
    {
        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            SetIdleRotation();
        }

        protected override void Tick()
        {
            base.Tick();
            if (!CurrentTarget.IsValid && GunCompEq?.PrimaryVerb?.Bursting != true)
            {
                SetIdleRotation();
            }
        }

        protected void SetIdleRotation()
        {
            if (Top != null)
            {
                Top.CurRotation = Rotation.AsAngle + 90f;
            }
        }
    }

    public class PlaceWorker_FieldEmplacementTop : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            ThingDef gunDef = def.building?.turretGunDef;
            if (gunDef?.graphicData == null)
            {
                return;
            }

            float drawSize = def.building.turretTopDrawSize;
            Material material = MaterialPool.MatFrom(gunDef.graphicData.texPath, ShaderDatabase.MetaOverlay, ghostCol);
            Vector2 offset2D = def.building.turretTopOffset;
            Vector3 offset = Quaternion.AngleAxis(rot.AsAngle, Vector3.up) * new Vector3(offset2D.x, 0f, offset2D.y);
            Vector3 drawPos = center.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays) + offset;
            Matrix4x4 matrix = Matrix4x4.TRS(drawPos, Quaternion.AngleAxis(rot.AsAngle, Vector3.up), new Vector3(drawSize, 1f, drawSize));
            Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0);
        }
    }

    public class Projectile_SqueezeBore : Bullet
    {
        private float DistanceTravelled
        {
            get
            {
                Vector3 offset = ExactPosition - origin;
                return Mathf.Sqrt(offset.x * offset.x + offset.z * offset.z);
            }
        }

        public override float ArmorPenetration
        {
            get
            {
                float distance = DistanceTravelled;
                if (distance < 12f) return 0.64f;
                if (distance < 24f) return 0.56f;
                return 0.42f;
            }
        }
    }

    public class Building_AmpulometTurret : Building_FieldEmplacement
    {
        private bool smokeMode;
        private bool payloadRuptureStarted;

        public bool SmokeMode => smokeMode;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref smokeMode, "ampulometSmokeMode", false);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            string current = smokeMode ? "EA_Ampulomet_ModeSmoke".Translate() : "EA_Ampulomet_ModeIncendiary".Translate();
            string next = smokeMode ? "EA_Ampulomet_ModeIncendiary".Translate() : "EA_Ampulomet_ModeSmoke".Translate();
            yield return new Command_Action
            {
                defaultLabel = "EA_Ampulomet_ModeCommand".Translate(current),
                defaultDesc = "EA_Ampulomet_ModeDescription".Translate(current, next),
                icon = ContentFinder<Texture2D>.Get("UI/Commands/DesirePower", true),
                action = delegate { smokeMode = !smokeMode; }
            };
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string mode = smokeMode ? "EA_Ampulomet_ModeSmoke".Translate() : "EA_Ampulomet_ModeIncendiary".Translate();
            string modeText = "EA_Ampulomet_CurrentMode".Translate(mode);
            return text.NullOrEmpty() ? modeText : text + "\n" + modeText;
        }

        public override void Destroy(DestroyMode mode = DestroyMode.Vanish)
        {
            Map map = Map;
            IntVec3 cell = Position;
            float fuel = GetComp<CompRefuelable>()?.Fuel ?? 0f;
            bool rupture = !payloadRuptureStarted && Spawned && mode == DestroyMode.KillFinalize && fuel >= 1f;
            payloadRuptureStarted = true;
            base.Destroy(mode);

            if (rupture && map != null)
            {
                float radius = Mathf.Min(3.2f, 1.4f + fuel * 0.18f);
                GenExplosion.DoExplosion(cell, map, radius, DamageDefOf.Flame, null, Mathf.RoundToInt(8f + fuel), 0.12f);
            }
        }
    }

    public class Verb_Ampulomet : Verb_Shoot
    {
        private static readonly ThingDef IncendiaryProjectile = DefDatabase<ThingDef>.GetNamed("EA_Projectile_AmpulometIncendiary");
        private static readonly ThingDef SmokeProjectile = DefDatabase<ThingDef>.GetNamed("EA_Projectile_AmpulometSmoke");

        public override ThingDef Projectile => (Caster as Building_AmpulometTurret)?.SmokeMode == true ? SmokeProjectile : IncendiaryProjectile;
    }

    public class Projectile_AmpulometIncendiary : Projectile_Explosive
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map impactMap = Map;
            IntVec3 impactCell = Position;
            Thing instigator = Launcher;
            base.Impact(hitThing, blockedByShield);

            if (blockedByShield || impactMap == null)
            {
                return;
            }

            Thing_WhitePhosphorusZone zone = ThingMaker.MakeThing(
                DefDatabase<ThingDef>.GetNamed("EA_WhitePhosphorusZone")) as Thing_WhitePhosphorusZone;
            if (zone != null)
            {
                zone.Initialize(instigator);
                GenSpawn.Spawn(zone, impactCell, impactMap);
            }
        }
    }

    public class Thing_WhitePhosphorusZone : Thing
    {
        private const int LifetimeTicks = 300;
        private int expiryTick;
        private Thing instigator;

        public void Initialize(Thing source)
        {
            instigator = source;
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref expiryTick, "expiryTick", 0);
            Scribe_References.Look(ref instigator, "instigator");
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (!respawningAfterLoad || expiryTick <= 0)
            {
                expiryTick = Find.TickManager.TicksGame + LifetimeTicks;
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (Find.TickManager.TicksGame >= expiryTick)
            {
                Destroy();
                return;
            }

            if (Find.TickManager.TicksGame % 12 == thingIDNumber % 12)
            {
                IntVec3 smokeCell = GenRadial.RadialCellsAround(Position, 2.7f, true).RandomElement();
                if (smokeCell.InBounds(Map) && GenSight.LineOfSight(Position, smokeCell, Map))
                {
                    FleckMaker.ThrowSmoke(smokeCell.ToVector3Shifted(), Map, Rand.Range(0.7f, 1.25f));
                }
            }

            if (Find.TickManager.TicksGame % 30 != thingIDNumber % 30) return;

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(Position, 2.7f, true))
            {
                if (!cell.InBounds(Map) || !GenSight.LineOfSight(Position, cell, Map)) continue;

                float distance = Position.DistanceTo(cell);
                float intensity = Mathf.Clamp01(1f - distance / 3.3f);
                List<Thing> things = cell.GetThingList(Map);
                for (int i = things.Count - 1; i >= 0; i--)
                {
                    Thing thing = things[i];
                    if (thing == this || thing is Fire || (!thing.def.useHitPoints && !(thing is Pawn))) continue;
                    if (Rand.Chance(0.30f + intensity * 0.55f))
                    {
                        thing.TakeDamage(new DamageInfo(DamageDefOf.Flame, 2.2f, 0.12f, -1f, instigator ?? this));
                    }
                }

                if (Rand.Chance(0.10f + intensity * 0.30f))
                {
                    FireUtility.TryStartFireIn(cell, Map, Rand.Range(0.18f, 0.38f), instigator ?? this);
                }
            }
        }
    }

    public class Projectile_AmpulometSmoke : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map impactMap = Map;
            IntVec3 impactCell = Position;
            base.Impact(hitThing, blockedByShield);

            if (blockedByShield || impactMap == null)
            {
                return;
            }

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(impactCell, 3.4f, true))
            {
                if (!cell.InBounds(impactMap)) continue;
                impactMap.gasGrid.AddGas(cell, GasType.BlindSmoke, Rand.RangeInclusive(95, 145), false);
                if (Rand.Chance(0.40f))
                {
                    FleckMaker.ThrowSmoke(cell.ToVector3Shifted(), impactMap, Rand.Range(0.7f, 1.2f));
                }
            }
        }
    }
}
