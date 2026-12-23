using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public class Building_M40A1Turret : Building_TurretGun
    {
        private bool spottingSucceeded;

        public Pawn ManningPawn => GetComp<CompMannable>()?.ManningPawn;
        public bool SpottingSucceeded => spottingSucceeded;
        public ThingDef GunDefinition => GunCompEq?.parent?.def;
        public bool HasShell => GetComp<CompRefuelable>()?.Fuel >= 1f;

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

        public void ResetSpotting()
        {
            spottingSucceeded = false;
        }

        public void NotifySpottingResult(bool successful)
        {
            spottingSucceeded |= successful;
        }

        public void ApplyBackblast(LocalTargetInfo target)
        {
            if (Map == null || !target.IsValid)
            {
                return;
            }

            Vector3 forward = target.CenterVector3 - DrawPos;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.01f)
            {
                return;
            }
            forward.Normalize();

            List<IntVec3> cone = BackblastCells(Position, forward, Map);
            bool enclosed = IsBackblastObstructed(forward);

            foreach (IntVec3 cell in cone)
            {
                Vector3 smokePosition = cell.ToVector3Shifted();
                FleckMaker.ThrowDustPuffThick(
                    smokePosition,
                    Map,
                    Rand.Range(1.15f, 1.65f),
                    new Color(0.025f, 0.025f, 0.025f, 0.96f));
                FleckMaker.ThrowSmoke(smokePosition + Gen.RandomHorizontalVector(0.22f), Map, 1.05f);
                FleckMaker.ThrowSmoke(smokePosition + Gen.RandomHorizontalVector(0.28f), Map, 0.75f);

                List<Thing> things = cell.GetThingList(Map).ToList();
                foreach (Thing thing in things)
                {
                    if (thing == this || thing.Destroyed)
                    {
                        continue;
                    }

                    Pawn pawn = thing as Pawn;
                    if (pawn != null)
                    {
                        pawn.TakeDamage(new DamageInfo(DamageDefOf.Flame, 12f, 0.12f, -1f, this));
                        if (!pawn.Destroyed)
                        {
                            pawn.TakeDamage(new DamageInfo(DamageDefOf.Blunt, 8f, 0.10f, -1f, this));
                            pawn.stances?.stunner?.StunFor(90, this);
                            if (Rand.Chance(0.45f))
                            {
                                pawn.TryAttachFire(0.20f, this);
                            }
                        }
                    }
                    else if (thing.def.category == ThingCategory.Item || thing.def.category == ThingCategory.Plant)
                    {
                        thing.TakeDamage(new DamageInfo(DamageDefOf.Flame, 12f, 0.05f, -1f, this));
                    }
                }

                if (Rand.Chance(0.18f))
                {
                    FireUtility.TryStartFireIn(cell, Map, 0.18f, this);
                }
            }

            if (enclosed)
            {
                ApplyEnclosedBackblast(forward);
            }
        }

        public void ConsumeShell()
        {
            CompRefuelable ammunition = GetComp<CompRefuelable>();
            if (ammunition != null && ammunition.Fuel >= 1f)
            {
                ammunition.ConsumeFuel(1f);
            }
        }

        public static List<IntVec3> BackblastCells(IntVec3 center, Vector3 forward, Map map)
        {
            Vector3 back = -forward.normalized;
            List<IntVec3> cells = new List<IntVec3>();
            foreach (IntVec3 cell in GenRadial.RadialCellsAround(center, 5f, true))
            {
                if (map != null && !cell.InBounds(map))
                {
                    continue;
                }

                Vector3 delta = (cell - center).ToVector3();
                float projection = Vector3.Dot(delta, back);
                if (projection < 0.75f || projection > 5.25f)
                {
                    continue;
                }

                float lateral = Mathf.Abs(delta.x * back.z - delta.z * back.x);
                float allowedHalfWidth = 0.15f + projection * 0.27f;
                if (lateral <= allowedHalfWidth)
                {
                    cells.Add(cell);
                }
            }
            return cells;
        }

        private bool IsBackblastObstructed(Vector3 forward)
        {
            foreach (IntVec3 cell in BackblastCells(Position, forward, Map))
            {
                Vector3 delta = (cell - Position).ToVector3();
                if (delta.magnitude > 2.35f)
                {
                    continue;
                }

                Building edifice = cell.GetEdifice(Map);
                if (edifice != null && edifice != this && edifice.def.passability == Traversability.Impassable)
                {
                    return true;
                }
            }
            return false;
        }

        private void ApplyEnclosedBackblast(Vector3 forward)
        {
            Pawn operatorPawn = ManningPawn;
            if (operatorPawn != null && !operatorPawn.Destroyed)
            {
                operatorPawn.TakeDamage(new DamageInfo(DamageDefOf.Flame, 10f, 0.10f, -1f, this));
                operatorPawn.stances?.stunner?.StunFor(120, this);
            }

            TakeDamage(new DamageInfo(DamageDefOf.Blunt, Rand.RangeInclusive(15, 25), 0.20f, -1f, this));

            foreach (IntVec3 cell in GenRadial.RadialCellsAround(Position, 3f, true))
            {
                if (!cell.InBounds(Map))
                {
                    continue;
                }
                Map.gasGrid.AddGas(cell, GasType.BlindSmoke, 80, false);
                FleckMaker.ThrowSmoke(cell.ToVector3Shifted(), Map, 0.9f);
                if (Rand.Chance(0.10f))
                {
                    FireUtility.TryStartFireIn(cell, Map, 0.20f, this);
                }
            }
        }

        private void SetIdleRotation()
        {
            if (Top != null)
            {
                Top.CurRotation = Rotation.AsAngle + 90f;
            }
        }
    }

    public class Verb_M40A1 : Verb_Shoot
    {
        private static readonly ThingDef SpottingProjectile = DefDatabase<ThingDef>.GetNamed("EA_Projectile_M40Spotting");
        private static readonly ThingDef HeatProjectile = DefDatabase<ThingDef>.GetNamed("EA_Projectile_M40Heat");
        private static readonly SoundDef SpottingShotSound = DefDatabase<SoundDef>.GetNamed("Shot_HeavySMG");
        private static readonly SoundDef MainShotSound = DefDatabase<SoundDef>.GetNamed("Shot_IncendiaryLauncher");
        private static readonly StatDef[] AccuracyStats =
        {
            StatDefOf.AccuracyTouch,
            StatDefOf.AccuracyShort,
            StatDefOf.AccuracyMedium,
            StatDefOf.AccuracyLong
        };

        private Building_M40A1Turret Turret => Caster as Building_M40A1Turret;
        private bool IsMainShot => burstShotsLeft <= 1;

        protected override int ShotsPerBurst => 2;

        public override ThingDef Projectile => IsMainShot ? HeatProjectile : SpottingProjectile;

        public override void WarmupComplete()
        {
            Turret?.ResetSpotting();
            base.WarmupComplete();
        }

        protected override bool TryCastShot()
        {
            bool mainShot = IsMainShot;
            if (mainShot && Turret?.HasShell != true)
            {
                return false;
            }

            bool fired;
            SoundDef originalSound = verbProps.soundCast;
            verbProps.soundCast = mainShot ? MainShotSound : SpottingShotSound;
            try
            {
                if (mainShot && Turret?.SpottingSucceeded == true)
                {
                    fired = TryCastMainShotWithAccuracyBonus();
                }
                else
                {
                    fired = base.TryCastShot();
                }
            }
            finally
            {
                verbProps.soundCast = originalSound;
            }

            if (fired && mainShot)
            {
                Turret?.ConsumeShell();
                Turret?.ApplyBackblast(currentTarget);
                Turret?.ResetSpotting();
            }
            return fired;
        }

        private bool TryCastMainShotWithAccuracyBonus()
        {
            ThingDef gunDef = Turret?.GunDefinition;
            if (gunDef?.statBases == null)
            {
                return base.TryCastShot();
            }

            List<StatModifier> changed = new List<StatModifier>();
            List<float> oldValues = new List<float>();
            foreach (StatDef stat in AccuracyStats)
            {
                StatModifier modifier = gunDef.statBases.FirstOrDefault(entry => entry.stat == stat);
                if (modifier == null)
                {
                    continue;
                }
                changed.Add(modifier);
                oldValues.Add(modifier.value);
                modifier.value = Mathf.Min(1f, modifier.value + 0.20f);
            }

            try
            {
                return base.TryCastShot();
            }
            finally
            {
                for (int i = 0; i < changed.Count; i++)
                {
                    changed[i].value = oldValues[i];
                }
            }
        }
    }

    public class Projectile_M40Spotting : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Building_M40A1Turret turret = Launcher as Building_M40A1Turret;
            bool successful = false;
            if (!blockedByShield && turret != null && turret.CurrentTarget.IsValid)
            {
                successful = hitThing == turret.CurrentTarget.Thing ||
                    Position.DistanceToSquared(turret.CurrentTarget.Cell) <= 2.25f;
            }
            turret?.NotifySpottingResult(successful);
            base.Impact(hitThing, blockedByShield);
        }
    }

    public class Projectile_M40Heat : Bullet
    {
        protected override void Impact(Thing hitThing, bool blockedByShield = false)
        {
            Map impactMap = Map;
            IntVec3 impactCell = Position;
            Thing instigator = Launcher;

            if (!blockedByShield && hitThing is Building && !hitThing.Destroyed)
            {
                hitThing.TakeDamage(new DamageInfo(DamageDefOf.Bullet, 23f, 0.55f, -1f, instigator, null, def));
            }

            base.Impact(hitThing, blockedByShield);

            if (!blockedByShield && impactMap != null)
            {
                GenExplosion.DoExplosion(
                    impactCell,
                    impactMap,
                    1.5f,
                    DamageDefOf.Bomb,
                    instigator,
                    22,
                    0.25f);
            }
        }
    }

    public class PlaceWorker_M40A1TurretTop : PlaceWorker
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
            Vector3 offset = new Vector3(offset2D.x, 0f, offset2D.y);
            offset = Quaternion.AngleAxis(rot.AsAngle, Vector3.up) * offset;
            Vector3 drawPos = center.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays) + offset;

            Matrix4x4 matrix = Matrix4x4.TRS(
                drawPos,
                Quaternion.AngleAxis(rot.AsAngle, Vector3.up),
                new Vector3(drawSize, 1f, drawSize));
            Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0);

            Vector3 forward = Quaternion.AngleAxis(rot.AsAngle, Vector3.up) * Vector3.right;
            List<IntVec3> dangerCells = Building_M40A1Turret.BackblastCells(center, forward, Find.CurrentMap);
            GenDraw.DrawFieldEdges(dangerCells, new Color(1f, 0.22f, 0.08f, 0.72f));
        }
    }
}
