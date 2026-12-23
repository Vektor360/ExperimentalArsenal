using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using UnityEngine;
using Verse;
using Verse.AI;
using Verse.Sound;

namespace ExperimentalArsenal
{
    public abstract class CompActiveCombatModule : ThingComp
    {
        protected int empDisabledUntil;
        public Apparel ModuleApparel => parent as Apparel;
        public Pawn Wearer => ModuleApparel?.Wearer;
        public CompApparelReloadable Reloadable => parent.GetComp<CompApparelReloadable>();
        public bool EmpDisabled => Find.TickManager.TicksGame < empDisabledUntil;
        public int Charges => Reloadable?.RemainingCharges ?? 0;
        public int MaxCharges => Reloadable?.MaxCharges ?? 0;
        public virtual string ModeLabel => string.Empty;
        public virtual float StatusFill => MaxCharges > 0 ? Charges / (float)MaxCharges : 0f;
        public virtual string StatusLabel => MaxCharges > 0 ? Charges + " / " + MaxCharges : string.Empty;
        public virtual string FeatureKey => "EA_Module_FeatureGeneric";

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref empDisabledUntil, "eaModuleEmpDisabledUntil");
        }

        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            absorbed = false;
            if (dinfo.Def == DamageDefOf.EMP)
                empDisabledUntil = Mathf.Max(empDisabledUntil, Find.TickManager.TicksGame + 600);
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra()) yield return gizmo;
            yield return new Gizmo_UnifiedWeaponPanel(parent, Wearer);
        }

        protected bool ConsumeCharge()
        {
            if (Reloadable == null || !Reloadable.CanBeUsed(out _)) return false;
            Reloadable.UsedOnce();
            return true;
        }

        protected void DrawModuleHead(string texturePath, float angle, float size, Vector3 offset)
        {
            Pawn wearer = Wearer;
            if (wearer == null || !wearer.Spawned) return;
            Texture2D texture = ContentFinder<Texture2D>.Get(texturePath, false);
            if (texture == null) return;
            Material material = MaterialPool.MatFrom(texturePath, ShaderDatabase.Cutout);
            Vector3 position = wearer.DrawPos + offset;
            position.y = AltitudeLayer.Pawn.AltitudeFor() + 0.035f;
            Matrix4x4 matrix = Matrix4x4.TRS(position, Quaternion.AngleAxis(angle, Vector3.up), new Vector3(size, 1f, size));
            Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0);
        }
    }

    public class CompProperties_Obereg : CompProperties
    {
        public CompProperties_Obereg() { compClass = typeof(CompObereg); }
    }

    public class CompObereg : CompActiveCombatModule
    {
        private int nextInterceptTick;
        private int lastThreatId = -1;
        private static int claimTick = -1;
        private static readonly HashSet<int> claimedProjectiles = new HashSet<int>();
        public override string ModeLabel => EmpDisabled ? "EA_Module_EMPDisabled".Translate() : "EA_Obereg_ModeAutomatic".Translate();
        public override string FeatureKey => "EA_Module_FeatureObereg";
        public int CooldownTicks => Mathf.Max(0, nextInterceptTick - Find.TickManager.TicksGame);
        public int LastThreatId => lastThreatId;

        public override void CompTick()
        {
            base.CompTick();
            Pawn wearer = Wearer;
            if (wearer == null || !wearer.Spawned || wearer.Dead || EmpDisabled || Charges <= 0 || Find.TickManager.TicksGame < nextInterceptTick) return;
            if (Find.TickManager.TicksGame % 3 != parent.thingIDNumber % 3) return;
            if (claimTick != Find.TickManager.TicksGame)
            {
                claimTick = Find.TickManager.TicksGame;
                claimedProjectiles.Clear();
            }

            Projectile best = null;
            float bestDistance = float.MaxValue;
            float detectionRange = wearer.Map.gasGrid.DensityPercentAt(wearer.Position, GasType.BlindSmoke) >= .15f ? 4.5f : 8f;
            foreach (Thing thing in wearer.Map.listerThings.ThingsInGroup(ThingRequestGroup.Projectile))
            {
                Projectile projectile = thing as Projectile;
                if (!IsThreat(projectile, wearer) || claimedProjectiles.Contains(projectile.thingIDNumber)) continue;
                float distance = projectile.Position.DistanceTo(wearer.Position);
                if (distance > detectionRange || distance < 2.2f || distance >= bestDistance) continue;
                best = projectile;
                bestDistance = distance;
            }
            if (best != null) Intercept(best, wearer);
        }

        private static bool IsThreat(Projectile projectile, Pawn wearer)
        {
            if (projectile == null || projectile.Destroyed || !projectile.Spawned || projectile.Launcher == null) return false;
            if (!projectile.Launcher.HostileTo(wearer)) return false;
            ProjectileProperties props = projectile.def.projectile;
            if (props == null) return false;
            string name = projectile.def.defName.ToLowerInvariant();
            return props.explosionRadius > 0.1f || name.Contains("rocket") || name.Contains("grenade") || name.Contains("missile") || name.Contains("shell");
        }

        private void Intercept(Projectile projectile, Pawn wearer)
        {
            if (!ConsumeCharge()) return;
            claimedProjectiles.Add(projectile.thingIDNumber);
            lastThreatId = projectile.thingIDNumber;
            nextInterceptTick = Find.TickManager.TicksGame + 20;
            Map map = wearer.Map;
            IntVec3 cell = projectile.Position;
            ProjectileProperties props = projectile.def.projectile;
            float radius = Mathf.Clamp(props.explosionRadius * .45f, .45f, 2.2f);
            int damage = Mathf.Clamp(Mathf.RoundToInt(props.GetDamageAmount(parent, null) * .45f), 4, 35);
            float penetration = props.GetArmorPenetration(parent, null) * .45f;
            DamageDef damageDef = props.damageDef ?? DamageDefOf.Bomb;
            projectile.Destroy(DestroyMode.Vanish);
            FleckMaker.ThrowMicroSparks(cell.ToVector3Shifted(), map);
            FleckMaker.ThrowLightningGlow(cell.ToVector3Shifted(), map, 1.1f);
            GenExplosion.DoExplosion(cell, map, radius, damageDef, wearer, damage, penetration);
            MoteMaker.ThrowText(wearer.DrawPos, map, "EA_Obereg_Intercepted".Translate(), 2.8f);
        }

        public override void CompDrawWornExtras()
        {
            base.CompDrawWornExtras();
            Pawn wearer = Wearer;
            if (wearer == null) return;
            float angle = wearer.Rotation.AsAngle + Mathf.Sin((Find.TickManager.TicksGame + parent.thingIDNumber) * .05f) * 18f;
            DrawModuleHead("Things/Pawn/Humanlike/Apparel/EA_Obereg/EA_Obereg_Radar", angle, .34f, new Vector3(0f, 0f, .18f));
        }
    }

    public enum ArgusMode { Perimeter, Synchronized, HoldFire }

    public class CompProperties_Argus : CompProperties
    {
        public CompProperties_Argus() { compClass = typeof(CompArgus); }
    }

    public class CompArgus : CompActiveCombatModule
    {
        private ArgusMode mode;
        private Thing burstTarget;
        private IntVec3 burstTargetCell = IntVec3.Invalid;
        private int burstShotsLeft;
        private int nextShotTick;
        private int cooldownUntil;
        private float turretAngle;
        public ArgusMode Mode => mode;
        public override string ModeLabel => ArgusModeLabel(mode);
        public override string FeatureKey => "EA_Module_FeatureArgus";
        public Thing CurrentTarget => burstTarget;

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref mode, "eaArgusMode", ArgusMode.Perimeter);
            Scribe_References.Look(ref burstTarget, "eaArgusBurstTarget");
            Scribe_Values.Look(ref burstTargetCell, "eaArgusBurstTargetCell", IntVec3.Invalid);
            Scribe_Values.Look(ref burstShotsLeft, "eaArgusBurstShots");
            Scribe_Values.Look(ref nextShotTick, "eaArgusNextShot");
            Scribe_Values.Look(ref cooldownUntil, "eaArgusCooldown");
            Scribe_Values.Look(ref turretAngle, "eaArgusAngle");
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra()) yield return gizmo;
            yield return new Command_Action
            {
                defaultLabel = "EA_Argus_ModeCommand".Translate(ModeLabel),
                defaultDesc = "EA_Argus_ModeCommandDesc".Translate(),
                icon = parent.def.uiIcon,
                action = delegate { mode = (ArgusMode)(((int)mode + 1) % 3); }
            };
        }

        public override void Notify_UsedVerb(Pawn pawn, Verb verb)
        {
            base.Notify_UsedVerb(pawn, verb);
            if (mode != ArgusMode.Synchronized || pawn != Wearer || verb == null || verb.verbProps.IsMeleeAttack || EmpDisabled) return;
            if (verb.CurrentTarget.IsValid) StartBurst(verb.CurrentTarget.Thing, verb.CurrentTarget.Cell);
        }

        public override void CompTick()
        {
            base.CompTick();
            Pawn wearer = Wearer;
            if (wearer == null || !wearer.Spawned || wearer.Dead || EmpDisabled || mode == ArgusMode.HoldFire) return;
            int now = Find.TickManager.TicksGame;
            if (burstShotsLeft > 0 && now >= nextShotTick)
            {
                FireOne(wearer);
                return;
            }
            if (mode == ArgusMode.Perimeter && now >= cooldownUntil && now % 20 == parent.thingIDNumber % 20)
            {
                Pawn target = FindPerimeterTarget(wearer);
                if (target != null) StartBurst(target, target.Position);
            }
        }

        private Pawn FindPerimeterTarget(Pawn wearer)
        {
            Pawn best = null;
            float bestScore = float.MinValue;
            foreach (Pawn candidate in wearer.Map.mapPawns.AllPawnsSpawned)
            {
                if (candidate.Dead || candidate.Downed || !candidate.HostileTo(wearer) || candidate.Position.DistanceTo(wearer.Position) > 12.9f) continue;
                if (!GenSight.LineOfSight(wearer.Position, candidate.Position, wearer.Map)) continue;
                float distance = candidate.Position.DistanceTo(wearer.Position);
                float angle = Mathf.Abs(Mathf.DeltaAngle(wearer.Rotation.AsAngle, AngleTo(wearer.Position, candidate.Position)));
                float score = 30f - distance + angle * .08f;
                if (candidate.CurJobDef == JobDefOf.AttackMelee) score += 20f;
                if (candidate.CurJob?.targetA.Thing == wearer) score += 25f;
                if (score > bestScore) { best = candidate; bestScore = score; }
            }
            return best;
        }

        private void StartBurst(Thing target, IntVec3 cell)
        {
            if (Find.TickManager.TicksGame < cooldownUntil || Charges <= 0) return;
            burstTarget = target;
            burstTargetCell = target?.Spawned == true ? target.Position : cell;
            burstShotsLeft = Mathf.Min(3, Charges);
            nextShotTick = Find.TickManager.TicksGame + (mode == ArgusMode.Synchronized ? 9 : 1);
        }

        private void FireOne(Pawn wearer)
        {
            if (burstTarget != null && burstTarget.Spawned && !burstTarget.Destroyed) burstTargetCell = burstTarget.Position;
            if (!burstTargetCell.IsValid || !burstTargetCell.InBounds(wearer.Map) || !GenSight.LineOfSight(wearer.Position, burstTargetCell, wearer.Map) || !ConsumeCharge())
            {
                burstShotsLeft = 0;
                cooldownUntil = Find.TickManager.TicksGame + 90;
                return;
            }
            LocalTargetInfo target = burstTarget != null && burstTarget.Spawned ? new LocalTargetInfo(burstTarget) : new LocalTargetInfo(burstTargetCell);
            int skill = wearer.skills?.GetSkill(SkillDefOf.Shooting)?.Level ?? 0;
            if (!Rand.Chance(Mathf.Clamp01(.52f + skill * .018f)))
            {
                IntVec3 miss = burstTargetCell + GenRadial.RadialPattern[Rand.Range(1, 9)];
                if (miss.InBounds(wearer.Map)) target = new LocalTargetInfo(miss);
            }
            ThingDef projectileDef = DefDatabase<ThingDef>.GetNamed("EA_Projectile_ArgusMicro");
            Projectile projectile = (Projectile)GenSpawn.Spawn(projectileDef, wearer.Position, wearer.Map);
            projectile.Launch(wearer, wearer.DrawPos + new Vector3(0f, 0f, .25f), target, target, ProjectileHitFlags.IntendedTarget, false, parent);
            turretAngle = AngleTo(wearer.Position, burstTargetCell);
            FleckMaker.ThrowMicroSparks(wearer.DrawPos + new Vector3(0f, 0f, .25f), wearer.Map);
            burstShotsLeft--;
            nextShotTick = Find.TickManager.TicksGame + 5;
            if (burstShotsLeft <= 0) cooldownUntil = Find.TickManager.TicksGame + 96;
        }

        public override void CompDrawWornExtras()
        {
            base.CompDrawWornExtras();
            Pawn wearer = Wearer;
            if (wearer == null) return;
            float desired = burstTarget != null && burstTarget.Spawned ? AngleTo(wearer.Position, burstTarget.Position) : wearer.Rotation.AsAngle;
            turretAngle = Mathf.MoveTowardsAngle(turretAngle, desired, 4f);
            DrawModuleHead("Things/Pawn/Humanlike/Apparel/EA_Argus/EA_Argus_Turret", turretAngle, .42f, new Vector3(.12f, 0f, .20f));
        }

        public static string ArgusModeLabel(ArgusMode value)
        {
            switch (value)
            {
                case ArgusMode.Synchronized: return "EA_Argus_ModeSynchronized".Translate();
                case ArgusMode.HoldFire: return "EA_Argus_ModeHoldFire".Translate();
                default: return "EA_Argus_ModePerimeter".Translate();
            }
        }

        private static float AngleTo(IntVec3 from, IntVec3 to)
        {
            IntVec3 delta = to - from;
            return Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        }
    }

    public enum ZaslonMode { Automatic, Narrow, Standard, Wide, Disabled }

    public class CompProperties_Zaslon : CompProperties
    {
        public CompProperties_Zaslon() { compClass = typeof(CompZaslon); }
    }

    public class CompZaslon : CompActiveCombatModule
    {
        public const float MaxEnergy = 70f;
        private float energy = MaxEnergy;
        private ZaslonMode mode;
        private float shieldAngle;
        private int currentSector = 110;
        private int lastHitTick = -9999;
        private int lastThreatSeenTick = -9999;
        private int nextAnalysisTick;
        private int detectedThreats;
        public float Energy => energy;
        public int CurrentSector => currentSector;
        public int DetectedThreats => detectedThreats;
        public ZaslonMode Mode => mode;
        public override float StatusFill => energy / MaxEnergy;
        public override string StatusLabel => Mathf.RoundToInt(energy) + " / " + Mathf.RoundToInt(MaxEnergy);
        public override string ModeLabel => ZaslonModeLabel(mode) + " · " + currentSector + "°";
        public override string FeatureKey => "EA_Module_FeatureZaslon";

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_Values.Look(ref energy, "eaZaslonEnergy", MaxEnergy);
            Scribe_Values.Look(ref mode, "eaZaslonMode", ZaslonMode.Automatic);
            Scribe_Values.Look(ref shieldAngle, "eaZaslonAngle");
            Scribe_Values.Look(ref currentSector, "eaZaslonSector", 110);
            Scribe_Values.Look(ref lastHitTick, "eaZaslonLastHit", -9999);
            Scribe_Values.Look(ref lastThreatSeenTick, "eaZaslonLastThreatSeen", -9999);
            Scribe_Values.Look(ref nextAnalysisTick, "eaZaslonNextAnalysis");
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra()) yield return gizmo;
            yield return new Command_Action
            {
                defaultLabel = "EA_Zaslon_ModeCommand".Translate(ModeLabel),
                defaultDesc = "EA_Zaslon_ModeCommandDesc".Translate(),
                icon = parent.def.uiIcon,
                action = delegate { mode = (ZaslonMode)(((int)mode + 1) % 5); ApplyManualSector(); }
            };
        }

        public override void CompTick()
        {
            base.CompTick();
            Pawn wearer = Wearer;
            if (wearer == null || !wearer.Spawned || wearer.Dead) return;
            int now = Find.TickManager.TicksGame;
            if (EmpDisabled) { energy = Mathf.Max(0f, energy - .2f); return; }
            if (mode != ZaslonMode.Disabled && now - lastHitTick > 180)
                energy = Mathf.Min(MaxEnergy, energy + (mode == ZaslonMode.Automatic && detectedThreats == 0 ? .06f : .035f));
            if (mode != ZaslonMode.Disabled && now >= nextAnalysisTick)
            {
                nextAnalysisTick = now + 45;
                AnalyzeThreats(wearer, mode == ZaslonMode.Automatic);
            }
        }

        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PostPreApplyDamage(ref dinfo, out absorbed);
            Pawn wearer = Wearer;
            if (absorbed || wearer == null || mode == ZaslonMode.Disabled || EmpDisabled || energy <= 0f || dinfo.Instigator == null) return;
            if (!dinfo.Def.isRanged && !dinfo.Def.isExplosive && !(dinfo.Weapon?.IsRangedWeapon ?? false)) return;
            float attackAngle = AngleTo(wearer.Position, dinfo.Instigator.Position);
            if (Mathf.Abs(Mathf.DeltaAngle(shieldAngle, attackAngle)) > currentSector * .5f) return;
            float multiplier = currentSector <= 60 ? .75f : currentSector >= 170 ? 1.5f : 1f;
            float cost = Mathf.Max(1f, dinfo.Amount * multiplier);
            float blockedFraction = Mathf.Clamp01(energy / cost);
            energy = Mathf.Max(0f, energy - cost);
            lastHitTick = Find.TickManager.TicksGame;
            if (blockedFraction >= .999f) absorbed = true;
            else dinfo.SetAmount(dinfo.Amount * (1f - blockedFraction));
            if (wearer.Spawned)
            {
                FleckMaker.ThrowLightningGlow(wearer.DrawPos, wearer.Map, Mathf.Lerp(.55f, 1.3f, blockedFraction));
                DefDatabase<SoundDef>.GetNamed(blockedFraction >= .999f ? "EnergyShield_AbsorbDamage" : "EnergyShield_Broken").PlayOneShot(new TargetInfo(wearer.Position, wearer.Map));
            }
        }

        private void AnalyzeThreats(Pawn wearer, bool adjustSector)
        {
            List<float> angles = new List<float>();
            foreach (Pawn candidate in wearer.Map.mapPawns.AllPawnsSpawned)
            {
                if (candidate.Dead || candidate.Downed || !candidate.HostileTo(wearer) || candidate.Position.DistanceTo(wearer.Position) > 40f) continue;
                Verb verb = candidate.equipment?.PrimaryEq?.PrimaryVerb;
                if (verb == null || verb.verbProps.IsMeleeAttack || !GenSight.LineOfSight(candidate.Position, wearer.Position, wearer.Map)) continue;
                angles.Add(AngleTo(wearer.Position, candidate.Position));
            }
            detectedThreats = angles.Count;
            if (angles.Count == 0)
            {
                if (adjustSector) currentSector = 60;
                // Drafted pawns retain the last tactically selected direction. This
                // deliberately decouples the shield from reload/work animations that
                // temporarily force the pawn graphic to face south.
                if (lastThreatSeenTick < 0 || (!wearer.Drafted && Find.TickManager.TicksGame - lastThreatSeenTick > 900))
                    shieldAngle = wearer.Rotation.AsAngle;
                return;
            }
            lastThreatSeenTick = Find.TickManager.TicksGame;
            Vector2 sum = Vector2.zero;
            foreach (float angle in angles)
            {
                float radians = angle * Mathf.Deg2Rad;
                sum += new Vector2(Mathf.Sin(radians), Mathf.Cos(radians));
            }
            shieldAngle = Mathf.Atan2(sum.x, sum.y) * Mathf.Rad2Deg;
            float maxDeviation = angles.Max(a => Mathf.Abs(Mathf.DeltaAngle(shieldAngle, a)));
            if (adjustSector) currentSector = maxDeviation <= 30f ? 60 : maxDeviation <= 55f ? 110 : 170;
        }

        private void ApplyManualSector()
        {
            switch (mode)
            {
                case ZaslonMode.Narrow: currentSector = 60; break;
                case ZaslonMode.Standard: currentSector = 110; break;
                case ZaslonMode.Wide: currentSector = 170; break;
            }
        }

        public override void CompDrawWornExtras()
        {
            base.CompDrawWornExtras();
            Pawn wearer = Wearer;
            if (wearer == null || energy <= 0f || mode == ZaslonMode.Disabled || EmpDisabled) return;
            DrawModuleHead("Things/Pawn/Humanlike/Apparel/EA_Zaslon/EA_Zaslon_Emitter", shieldAngle, .30f, new Vector3(0f, 0f, .16f));
            int now = Find.TickManager.TicksGame;
            if (wearer.Drafted || detectedThreats > 0 || now - lastHitTick <= 300)
                DrawBarrier(wearer);
            if (wearer.Spawned && Find.Selector.IsSelected(wearer))
            {
                List<IntVec3> sectorCells = new List<IntVec3>();
                foreach (IntVec3 cell in GenRadial.RadialCellsAround(wearer.Position, 5f, false))
                {
                    if (!cell.InBounds(wearer.Map)) continue;
                    float angle = AngleTo(wearer.Position, cell);
                    if (Mathf.Abs(Mathf.DeltaAngle(shieldAngle, angle)) <= currentSector * .5f) sectorCells.Add(cell);
                }
                GenDraw.DrawFieldEdges(sectorCells, new Color(.15f, .75f, 1f, .68f));
            }
        }

        private void DrawBarrier(Pawn wearer)
        {
            string texturePath;
            Vector3 scale;
            if (currentSector <= 60)
            {
                texturePath = "Things/Pawn/Humanlike/Apparel/EA_Zaslon/EA_Zaslon_Barrier60";
                scale = new Vector3(1.25f, 1f, .82f);
            }
            else if (currentSector >= 170)
            {
                texturePath = "Things/Pawn/Humanlike/Apparel/EA_Zaslon/EA_Zaslon_Barrier170";
                scale = new Vector3(2.35f, 1f, 1.32f);
            }
            else
            {
                texturePath = "Things/Pawn/Humanlike/Apparel/EA_Zaslon/EA_Zaslon_Barrier110";
                scale = new Vector3(1.82f, 1f, 1.03f);
            }
            Texture2D texture = ContentFinder<Texture2D>.Get(texturePath, false);
            if (texture == null) return;
            float radians = shieldAngle * Mathf.Deg2Rad;
            Vector3 forward = new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
            Vector3 position = wearer.DrawPos + forward * .72f;
            position.y = AltitudeLayer.Pawn.AltitudeFor() + .045f;
            Material material = MaterialPool.MatFrom(texturePath, ShaderDatabase.Transparent);
            Matrix4x4 matrix = Matrix4x4.TRS(position, Quaternion.AngleAxis(shieldAngle, Vector3.up), scale);
            Graphics.DrawMesh(MeshPool.plane10, matrix, material, 0);
        }

        public static string ZaslonModeLabel(ZaslonMode value)
        {
            switch (value)
            {
                case ZaslonMode.Narrow: return "EA_Zaslon_ModeNarrow".Translate();
                case ZaslonMode.Standard: return "EA_Zaslon_ModeStandard".Translate();
                case ZaslonMode.Wide: return "EA_Zaslon_ModeWide".Translate();
                case ZaslonMode.Disabled: return "EA_Zaslon_ModeDisabled".Translate();
                default: return "EA_Zaslon_ModeAutomatic".Translate();
            }
        }

        private static float AngleTo(IntVec3 from, IntVec3 to)
        {
            IntVec3 delta = to - from;
            return Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
        }
    }

    public class CompProperties_Feldsher : CompProperties
    {
        public CompProperties_Feldsher() { compClass = typeof(CompFeldsher); }
    }

    public class CompFeldsher : CompActiveCombatModule
    {
        public const float AidRadius = 3f;
        private Pawn aidTarget;
        private Pawn pendingAidTarget;
        private int aidCompleteTick;
        private int selfCompleteTick;
        private bool selfTreatmentActive;
        private int nextMovementWarningTick;
        public Pawn AidTarget => aidTarget;
        public bool SelfTreatmentActive => selfTreatmentActive;
        public float TreatmentProgress
        {
            get
            {
                int finish = selfTreatmentActive ? selfCompleteTick : aidCompleteTick;
                if (finish <= 0) return 0f;
                return 1f - Mathf.Clamp01((finish - Find.TickManager.TicksGame) / (selfTreatmentActive ? 720f : 420f));
            }
        }
        public override string ModeLabel => selfTreatmentActive ? "EA_Feldsher_SelfTreating".Translate() : aidTarget != null ? "EA_Feldsher_Assisting".Translate(aidTarget.LabelShort) : pendingAidTarget != null ? "EA_Feldsher_Approaching".Translate(pendingAidTarget.LabelShort) : "EA_Feldsher_Ready".Translate();
        public override string FeatureKey => "EA_Module_FeatureFeldsher";

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref aidTarget, "eaFeldsherAidTarget");
            Scribe_References.Look(ref pendingAidTarget, "eaFeldsherPendingAidTarget");
            Scribe_Values.Look(ref aidCompleteTick, "eaFeldsherAidComplete");
            Scribe_Values.Look(ref selfCompleteTick, "eaFeldsherSelfComplete");
            Scribe_Values.Look(ref selfTreatmentActive, "eaFeldsherSelfActive");
        }

        public override IEnumerable<Gizmo> CompGetWornGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetWornGizmosExtra()) yield return gizmo;
            Command_Action aid = new Command_Action
            {
                defaultLabel = "EA_Feldsher_EmergencyAid".Translate(),
                defaultDesc = "EA_Feldsher_EmergencyAidDesc".Translate(),
                icon = parent.def.uiIcon,
                action = BeginTargetingAid
            };
            if (Charges <= 0 || EmpDisabled || aidTarget != null || pendingAidTarget != null || selfTreatmentActive)
                aid.Disable(EmpDisabled ? "EA_Module_EMPDisabled".Translate() : "EA_Feldsher_Unavailable".Translate());
            yield return aid;
            if (aidTarget != null || pendingAidTarget != null)
            {
                yield return new Command_Action
                {
                    defaultLabel = "EA_Feldsher_BreakConnection".Translate(),
                    defaultDesc = "EA_Feldsher_BreakConnectionDesc".Translate(),
                    icon = TexCommand.ClearPrioritizedWork,
                    action = BreakConnection
                };
            }
        }

        public override void CompTick()
        {
            base.CompTick();
            Pawn wearer = Wearer;
            if (wearer == null || !wearer.Spawned || wearer.Dead || EmpDisabled) return;
            int now = Find.TickManager.TicksGame;
            if (pendingAidTarget != null)
            {
                JobDef approachJob = DefDatabase<JobDef>.GetNamed("EA_ApproachFeldsherPatient");
                if (!CanSelectForAid(wearer, pendingAidTarget) || wearer.CurJobDef != approachJob)
                    pendingAidTarget = null;
            }
            if (wearer.Downed && !selfTreatmentActive && aidTarget == null && pendingAidTarget == null && Charges >= 2)
            {
                selfTreatmentActive = true;
                selfCompleteTick = now + 720;
                MoteMaker.ThrowText(wearer.DrawPos, wearer.Map, "EA_Feldsher_SelfStarted".Translate(), 3f);
            }
            if (selfTreatmentActive && now >= selfCompleteTick)
            {
                selfTreatmentActive = false;
                selfCompleteTick = 0;
                if (!wearer.Dead && Charges >= 2)
                {
                    ConsumeCharge(); ConsumeCharge();
                    TendPawn(wearer, wearer, true);
                }
            }
            if (aidTarget != null)
            {
                if (!CanRemainConnected(wearer, aidTarget))
                {
                    BreakConnection();
                }
                else if (aidTarget.Position.DistanceTo(wearer.Position) > AidRadius)
                {
                    aidCompleteTick++;
                    if (!wearer.pather.Moving || wearer.pather.Destination.Thing != aidTarget)
                        wearer.pather.StartPath(aidTarget, PathEndMode.Touch);
                }
                else
                {
                    if (wearer.pather.Moving && wearer.pather.Destination.IsValid && wearer.pather.Destination.Cell.DistanceTo(aidTarget.Position) > AidRadius)
                    {
                        wearer.pather.StopDead();
                        wearer.jobs.EndCurrentJob(JobCondition.InterruptForced);
                        if (now >= nextMovementWarningTick)
                        {
                            nextMovementWarningTick = now + 180;
                            Messages.Message("EA_Feldsher_MovementLocked".Translate(aidTarget.LabelShort), wearer, MessageTypeDefOf.RejectInput, false);
                        }
                    }
                    if (now >= aidCompleteTick)
                    {
                        TendPawn(wearer, aidTarget, false);
                        BreakConnection();
                    }
                }
            }
        }

        private void BeginTargetingAid()
        {
            Pawn wearer = Wearer;
            if (wearer == null) return;
            TargetingParameters parms = TargetingParameters.ForPawns();
            parms.validator = target => CanSelectForAid(wearer, target.Thing as Pawn);
            Find.Targeter.BeginTargeting(parms, target => StartAidOrApproach(wearer, target.Pawn), null, null, parent.def.uiIcon);
        }

        private static bool CanSelectForAid(Pawn wearer, Pawn target)
        {
            return target != null && target.Spawned && !target.Dead && target.Map == wearer.Map && !target.HostileTo(wearer) &&
                   target.health.hediffSet.hediffs.Any(h => h.TendableNow(false)) &&
                   wearer.CanReach(target, PathEndMode.Touch, Danger.Deadly);
        }

        private void StartAidOrApproach(Pawn wearer, Pawn target)
        {
            if (!CanSelectForAid(wearer, target)) return;
            if (target.Position.DistanceTo(wearer.Position) <= AidRadius)
            {
                BeginAidNow(wearer, target);
                return;
            }
            pendingAidTarget = target;
            Job job = JobMaker.MakeJob(DefDatabase<JobDef>.GetNamed("EA_ApproachFeldsherPatient"), target);
            job.playerForced = true;
            if (!wearer.jobs.TryTakeOrderedJob(job, JobTag.Misc)) pendingAidTarget = null;
        }

        public void TryBeginAidFromApproach(Pawn wearer, Pawn target)
        {
            if (pendingAidTarget != target || target == null || target.Position.DistanceTo(wearer.Position) > AidRadius || !CanSelectForAid(wearer, target))
            {
                pendingAidTarget = null;
                return;
            }
            pendingAidTarget = null;
            BeginAidNow(wearer, target);
        }

        private void BeginAidNow(Pawn wearer, Pawn target)
        {
            if (!CanSelectForAid(wearer, target) || target.Position.DistanceTo(wearer.Position) > AidRadius || !ConsumeCharge()) return;
            aidTarget = target;
            aidCompleteTick = Find.TickManager.TicksGame + 420;
            MoteMaker.ThrowText(target.DrawPos, target.Map, "EA_Feldsher_AidStarted".Translate(), 3f);
        }

        private static bool CanRemainConnected(Pawn wearer, Pawn target)
        {
            return target != null && !target.Destroyed && !target.Dead && target.Spawned && target.Map == wearer.Map &&
                   target.health.hediffSet.hediffs.Any(h => h.TendableNow(false)) && wearer.CanReach(target, PathEndMode.Touch, Danger.Deadly);
        }

        private void BreakConnection()
        {
            aidTarget = null;
            pendingAidTarget = null;
            aidCompleteTick = 0;
        }

        private static void TendPawn(Pawn medic, Pawn patient, bool selfRescue)
        {
            int skill = medic.skills?.GetSkill(SkillDefOf.Medicine)?.Level ?? 0;
            float quality = Mathf.Clamp(.35f + skill * .04f, .35f, 1f);
            List<Hediff> tendable = patient.health.hediffSet.hediffs.Where(h => h.TendableNow(false)).OrderByDescending(h => h.TendPriority).ToList();
            foreach (Hediff hediff in tendable) hediff.Tended(quality, 1f, 0);
            medic.skills?.Learn(SkillDefOf.Medicine, selfRescue ? 120f : 80f);
            if (selfRescue)
            {
                patient.health.AddHediff(DefDatabase<HediffDef>.GetNamed("Anesthetic"));
                patient.health.AddHediff(DefDatabase<HediffDef>.GetNamed("EA_PostTraumaticWeakness"));
                Messages.Message("EA_Feldsher_SelfComplete".Translate(patient.LabelShort), patient, MessageTypeDefOf.PositiveEvent, false);
            }
            else Messages.Message("EA_Feldsher_AidComplete".Translate(patient.LabelShort, quality.ToStringPercent()), patient, MessageTypeDefOf.PositiveEvent, false);
        }

        public override void CompDrawWornExtras()
        {
            base.CompDrawWornExtras();
            Pawn wearer = Wearer;
            if (wearer == null) return;
            if (wearer.Spawned && (Find.Selector.IsSelected(wearer) || aidTarget != null || pendingAidTarget != null))
                GenDraw.DrawRadiusRing(wearer.Position, AidRadius, Color.green);
            if (aidTarget != null && aidTarget.Spawned)
                GenDraw.DrawLineBetween(wearer.DrawPos + new Vector3(0f, 0f, .18f), aidTarget.DrawPos, SimpleColor.Green, .045f);
            if (aidTarget != null || selfTreatmentActive)
                DrawModuleHead("Things/Pawn/Humanlike/Apparel/EA_Feldsher/EA_Feldsher_Arms", wearer.Rotation.AsAngle, .48f, new Vector3(0f, 0f, .08f));
        }
    }

    public class JobDriver_ApproachFeldsherPatient : JobDriver
    {
        private Pawn Patient => job.targetA.Pawn;

        public override bool TryMakePreToilReservations(bool errorOnFailed)
        {
            return pawn.Reserve(Patient, job, 1, -1, null, errorOnFailed);
        }

        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDespawnedNullOrForbidden(TargetIndex.A);
            this.FailOn(() => Patient == null || Patient.Dead || Patient.HostileTo(pawn));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.Touch);
            Toil connect = ToilMaker.MakeToil("ConnectFeldsher");
            connect.initAction = delegate
            {
                CompFeldsher feldsher = pawn.apparel?.WornApparel.Select(a => a.GetComp<CompFeldsher>()).FirstOrDefault(c => c != null);
                feldsher?.TryBeginAidFromApproach(pawn, Patient);
            };
            connect.defaultCompleteMode = ToilCompleteMode.Instant;
            yield return connect;
        }
    }
}
