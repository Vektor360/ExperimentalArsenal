using System.Reflection;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public class Building_NordenfeltTurret : Building_TurretGun
    {
        private static readonly FieldInfo WarmupTicksField = typeof(Building_TurretGun).GetField(
            "burstWarmupTicksLeft",
            BindingFlags.Instance | BindingFlags.NonPublic);

        private bool warmupAdjusted;
        private int volleysSinceCassetteChange;
        private bool cassetteChangeDue;

        public Pawn ManningPawn => GetComp<CompMannable>()?.ManningPawn;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Values.Look(ref volleysSinceCassetteChange, "nordenfeltVolleysSinceCassetteChange", 0);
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
        }

        protected override void BurstComplete()
        {
            volleysSinceCassetteChange++;
            cassetteChangeDue = volleysSinceCassetteChange >= 5;
            if (cassetteChangeDue)
            {
                volleysSinceCassetteChange = 0;
            }

            base.BurstComplete();
            cassetteChangeDue = false;
        }

        protected override float BurstCooldownTime()
        {
            int shooting = ShootingSkill;
            float cooldown = shooting <= 4 ? 2.55f : shooting <= 9 ? 2.30f : shooting >= 15 ? 1.85f : 2.10f;
            return cassetteChangeDue ? cooldown + 2.5f : cooldown;
        }

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            int volleysLeft = 5 - volleysSinceCassetteChange;
            string cassetteText = "EA_Nordenfelt_CassetteInspect".Translate(volleysLeft, 5);
            return text.NullOrEmpty() ? cassetteText : text + "\n" + cassetteText;
        }

        private int ShootingSkill => ManningPawn?.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0;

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

            int shooting = ShootingSkill;
            float seconds = shooting <= 4 ? 1.15f : shooting <= 9 ? 1.00f : shooting >= 15 ? 0.75f : 0.90f;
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
    }

    public class PlaceWorker_NordenfeltTurretTop : PlaceWorker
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
}
