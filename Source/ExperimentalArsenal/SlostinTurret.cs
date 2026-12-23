using System.Collections.Generic;
using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public enum SlostinFireMode
    {
        ControlledBurst,
        Suppression
    }

    public class Building_SlostinTurret : Building_TurretGun
    {
        private static readonly FieldInfo WarmupTicksField = typeof(Building_TurretGun).GetField(
            "burstWarmupTicksLeft",
            BindingFlags.Instance | BindingFlags.NonPublic);

        private float heat;
        private int coolingDelayTicks;
        private bool warmupAdjusted;
        private SlostinFireMode fireMode = SlostinFireMode.ControlledBurst;

        public float Heat => heat;
        public Pawn ManningPawn => GetComp<CompMannable>()?.ManningPawn;
        public SlostinFireMode FireMode => fireMode;
        public bool Overheated => heat >= 120f;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref heat, "slostinHeat", 0f);
            Scribe_Values.Look(ref coolingDelayTicks, "slostinCoolingDelayTicks", 0);
            Scribe_Values.Look(ref fireMode, "slostinFireMode", SlostinFireMode.ControlledBurst);
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            SetIdleRotation();
        }

        protected override void Tick()
        {
            base.Tick();
            AdjustOperatorWarmup();

            if (!CurrentTarget.IsValid && GunCompEq?.PrimaryVerb?.Bursting != true)
            {
                SetIdleRotation();
            }

            bool manned = GetComp<CompMannable>()?.MannedNow == true;
            if (!manned && heat > 0f)
            {
                coolingDelayTicks = 0;
                heat = Mathf.Max(0f, heat - 0.1f);
            }
            else if (coolingDelayTicks > 0)
            {
                coolingDelayTicks--;
            }
            else if (GunCompEq?.PrimaryVerb?.Bursting != true && heat > 0f)
            {
                heat = Mathf.Max(0f, heat - 0.05f);
            }
        }

        protected override void BurstComplete()
        {
            base.BurstComplete();
        }

        public void NotifyShotFired()
        {
            heat = Mathf.Min(120f, heat + 0.5f);
            coolingDelayTicks = 180;
        }

        protected override float BurstCooldownTime()
        {
            float cooldown = base.BurstCooldownTime();
            if (heat >= 120f)
            {
                return cooldown + 6f;
            }
            if (heat >= 80f)
            {
                return cooldown * 1.2f;
            }
            return cooldown;
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            string heatText = "EA_Slostin_HeatInspect".Translate(Mathf.RoundToInt(heat), 120);
            return text.NullOrEmpty() ? heatText : text + "\n" + heatText;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                yield return gizmo;
            }

            yield return new Command_Action
            {
                defaultLabel = "EA_Slostin_ModeCommand".Translate(FireModeLabel(fireMode)),
                defaultDesc = fireMode == SlostinFireMode.ControlledBurst
                    ? "EA_Slostin_ModeControlledDesc".Translate()
                    : "EA_Slostin_ModeSuppressionDesc".Translate(),
                icon = def.uiIcon,
                action = () => fireMode = fireMode == SlostinFireMode.ControlledBurst
                    ? SlostinFireMode.Suppression
                    : SlostinFireMode.ControlledBurst
            };

            yield return new Gizmo_UnifiedWeaponPanel(this, ManningPawn);
        }

        private void AdjustOperatorWarmup()
        {
            if (WarmupTicksField == null)
            {
                return;
            }

            int ticks = (int)WarmupTicksField.GetValue(this);
            if (ticks <= 0)
            {
                warmupAdjusted = false;
                return;
            }
            if (warmupAdjusted)
            {
                return;
            }

            int shooting = ManningPawn?.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0;
            float factor = shooting <= 4 ? 1.25f : shooting <= 9 ? 1.10f : shooting >= 15 ? 0.85f : 1f;
            float seconds = 1.8f * factor;

            WarmupTicksField.SetValue(this, Mathf.RoundToInt(seconds * 60f));
            warmupAdjusted = true;
        }

        private void SetIdleRotation()
        {
            if (Top != null)
            {
                Top.CurRotation = Rotation.AsAngle + 90f;
            }
        }

        private static string FireModeLabel(SlostinFireMode mode)
        {
            return mode == SlostinFireMode.ControlledBurst
                ? "EA_Slostin_ModeControlled".Translate()
                : "EA_Slostin_ModeSuppression".Translate();
        }
    }

    public class PlaceWorker_SlostinTurretTop : PlaceWorker
    {
        public override void DrawGhost(ThingDef def, IntVec3 center, Rot4 rot, Color ghostCol, Thing thing = null)
        {
            ThingDef gunDef = def.building?.turretGunDef;
            if (gunDef?.graphicData == null)
            {
                return;
            }

            float drawSize = def.building.turretTopDrawSize;
            Material material = MaterialPool.MatFrom(
                gunDef.graphicData.texPath,
                ShaderDatabase.MetaOverlay,
                ghostCol);

            Vector2 offset2D = def.building.turretTopOffset;
            Vector3 offset = new Vector3(offset2D.x, 0f, offset2D.y);
            offset = Quaternion.AngleAxis(rot.AsAngle, Vector3.up) * offset;
            Vector3 drawPos = center.ToVector3ShiftedWithAltitude(AltitudeLayer.MetaOverlays) + offset;

            Matrix4x4 matrix = Matrix4x4.TRS(
                drawPos,
                Quaternion.AngleAxis(rot.AsAngle, Vector3.up),
                new Vector3(drawSize, 1f, drawSize));
            Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0);
        }
    }

    public class Verb_SlostinRotary : Verb_Shoot
    {
        private int shotsFired;

        private Building_SlostinTurret SlostinTurret => Caster as Building_SlostinTurret;

        protected override int ShotsPerBurst => SlostinTurret?.FireMode == SlostinFireMode.Suppression ? 600 : 8;

        public override void WarmupComplete()
        {
            shotsFired = 0;
            base.WarmupComplete();
        }

        public override void BurstingTick()
        {
            int shotsBefore = burstShotsLeft;
            base.BurstingTick();

            if (burstShotsLeft < shotsBefore)
            {
                shotsFired++;
                ticksToNextBurstShot = NextShotInterval();
            }
        }

        protected override bool TryCastShot()
        {
            if (SlostinTurret?.Overheated == true)
            {
                return false;
            }

            RetargetIfNecessary();
            bool fired = base.TryCastShot();
            if (fired)
            {
                SlostinTurret?.NotifyShotFired();
            }
            return fired;
        }

        private int NextShotInterval()
        {
            if (shotsFired < 4)
            {
                return 10;
            }
            if (shotsFired < 10)
            {
                return 6;
            }
            return 3;
        }

        private void RetargetIfNecessary()
        {
            Thing oldThing = currentTarget.Thing;
            if (oldThing != null && oldThing.Spawned && !oldThing.Destroyed)
            {
                Pawn oldPawn = oldThing as Pawn;
                if (oldPawn == null || (!oldPawn.Dead && !oldPawn.Downed))
                {
                    return;
                }
            }

            Map map = Caster?.Map;
            if (map == null)
            {
                return;
            }

            IntVec3 previousCell = currentTarget.Cell;
            Vector3 previousDirection = (previousCell - Caster.Position).ToVector3();
            Pawn best = null;
            float bestDistance = float.MaxValue;

            foreach (Pawn candidate in map.mapPawns.AllPawnsSpawned)
            {
                if (candidate.Dead || candidate.Downed || !candidate.HostileTo(Caster.Faction))
                {
                    continue;
                }

                float distanceFromOldTarget = candidate.Position.DistanceToSquared(previousCell);
                bool suppression = SlostinTurret?.FireMode == SlostinFireMode.Suppression;
                if ((!suppression && distanceFromOldTarget > 36f) || !CanHitTarget(candidate))
                {
                    continue;
                }

                Vector3 candidateDirection = (candidate.Position - Caster.Position).ToVector3();
                if (!suppression && Vector3.Angle(previousDirection, candidateDirection) > 35f)
                {
                    continue;
                }

                float comparisonDistance = suppression
                    ? candidate.Position.DistanceToSquared(Caster.Position)
                    : distanceFromOldTarget;
                if (comparisonDistance < bestDistance)
                {
                    best = candidate;
                    bestDistance = comparisonDistance;
                }
            }

            if (best != null)
            {
                currentTarget = best;
            }
        }
    }

    public class Gizmo_SlostinHeat : Gizmo
    {
        private readonly Building_SlostinTurret turret;

        public Gizmo_SlostinHeat(Building_SlostinTurret turret)
        {
            this.turret = turret;
        }

        public override float GetWidth(float maxWidth)
        {
            return 160f;
        }

        public override GizmoResult GizmoOnGUI(Vector2 topLeft, float maxWidth, GizmoRenderParms parms)
        {
            Rect outer = new Rect(topLeft.x, topLeft.y, GetWidth(maxWidth), Height);
            Widgets.DrawWindowBackground(outer);

            Text.Font = GameFont.Small;
            Text.Anchor = TextAnchor.UpperLeft;
            Widgets.Label(new Rect(outer.x + 8f, outer.y + 6f, outer.width - 16f, 24f), "EA_Slostin_HeatGizmo".Translate());

            Rect bar = new Rect(outer.x + 10f, outer.y + 34f, outer.width - 20f, 26f);
            Widgets.FillableBar(bar, Mathf.Clamp01(turret.Heat / 120f));
            Text.Anchor = TextAnchor.MiddleCenter;
            Widgets.Label(bar, $"{Mathf.RoundToInt(turret.Heat)} / 120");
            Text.Anchor = TextAnchor.UpperLeft;

            return new GizmoResult(GizmoState.Clear);
        }
    }
}
