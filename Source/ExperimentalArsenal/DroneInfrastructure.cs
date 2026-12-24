using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using RimWorld.Planet;
using UnityEngine;
using Verse;
using Verse.AI;

namespace ExperimentalArsenal
{
    public class DroneProgramDef : Def
    {
        public string matrixId, functions;
        [Unsaved] public string[] functionKeys;
        public bool corporate;
        public string iconPath;
        public string overlayPath;
        public Vector2 overlaySize = new Vector2(0.38f, 0.38f);
        public ThingDef moduleDef;
        public List<DroneProgramDef> conflictsWith;
        public bool combatProgram;
        public SkillDef skill;
        public int skillLevel;
        public SkillDef secondarySkill;
        public int secondarySkillLevel;
        public bool mediumProgram;
        public bool largeProgram, titanProgram;
        public HediffDef effectHediff;
    }

    public class CompProperties_DroneUnit : CompProperties
    {
        public int programSlots = 2;
        public int smallProgramSlots = -1;
        public int mediumProgramSlots;
        public int largeProgramSlots, titanProgramSlots;
        public string fleetModel;
        public int controllerCapacityCost = 1;
        public int programSkillBonus;
        public bool highFlightCapable;
        public float highFlightEvasion = 0.30f;
        public float highFlightEnergyPerTick = 1f / 90000f;
        public CompProperties_DroneUnit() { compClass = typeof(CompDroneUnit); }
    }

    public class VIKAutonomousDroneExtension : DefModExtension
    {
        public List<DroneProgramDef> startingPrograms;
    }

    public static class DroneChassisUtility
    {
        public static readonly string[] ChassisDefNames = new string[]
        {
            "EA_DroneChassis_Ground", "EA_DroneChassis_Air", "EA_DroneChassis_Badger",
            "EA_DroneChassis_Weaver", "EA_DroneChassis_Falcon", "EA_DroneChassis_Manta",
            "EA_DroneChassis_MediumBison", "EA_DroneChassis_MediumAtlas", "EA_DroneChassis_MediumBastion",
            "EA_DroneChassis_MediumKite", "EA_DroneChassis_MediumBeacon",
            "EA_DroneChassis_VIKCombatBastion", "EA_DroneChassis_VIKCombatLynx",
            "EA_DroneChassis_VIKCombatPeregrine", "EA_DroneChassis_VIKCombatCorrector",
            "EA_DroneChassis_HeavyBison", "EA_DroneChassis_HeavyTempest"
        }.Concat(Fleet.Models.Select(k => "EA_DroneChassis_" + k)).ToArray();

        public static string KindFor(ThingDef chassis)
        {
            if (Fleet.Model(chassis) is string id) return "EA_" + id + "Drone";
            switch (chassis?.defName)
            {
                case "EA_DroneChassis_Air": return "EA_SmallAirDrone";
                case "EA_DroneChassis_Badger": return "EA_AdvancedBadgerDrone";
                case "EA_DroneChassis_Weaver": return "EA_AdvancedWeaverDrone";
                case "EA_DroneChassis_Falcon": return "EA_AdvancedFalconDrone";
                case "EA_DroneChassis_Manta": return "EA_AdvancedMantaDrone";
                case "EA_DroneChassis_MediumBison": return "EA_MediumBisonDrone";
                case "EA_DroneChassis_MediumAtlas": return "EA_MediumAtlasDrone";
                case "EA_DroneChassis_MediumBastion": return "EA_MediumBastionDrone";
                case "EA_DroneChassis_MediumKite": return "EA_MediumKiteDrone";
                case "EA_DroneChassis_MediumBeacon": return "EA_MediumBeaconDrone";
                case "EA_DroneChassis_VIKCombatBastion": return "EA_VIKCombatBastionDrone";
                case "EA_DroneChassis_VIKCombatLynx": return "EA_VIKCombatLynxDrone";
                case "EA_DroneChassis_VIKCombatPeregrine": return "EA_VIKCombatPeregrineDrone";
                case "EA_DroneChassis_VIKCombatCorrector": return "EA_VIKCombatCorrectorDrone";
                case "EA_DroneChassis_HeavyBison": return "EA_HeavyBisonDrone";
                case "EA_DroneChassis_HeavyTempest": return "EA_HeavyTempestDrone";
                default: return "EA_SmallGroundDrone";
            }
        }

        public static string RaceFor(ThingDef chassis)
        {
            if (Fleet.Model(chassis) is string id) return "EA_Drone_" + id;
            switch (chassis?.defName)
            {
                case "EA_DroneChassis_Air": return "EA_Drone_AirSmall";
                case "EA_DroneChassis_Badger": return "EA_Drone_BadgerSmall";
                case "EA_DroneChassis_Weaver": return "EA_Drone_WeaverSmall";
                case "EA_DroneChassis_Falcon": return "EA_Drone_FalconSmall";
                case "EA_DroneChassis_Manta": return "EA_Drone_MantaSmall";
                case "EA_DroneChassis_MediumBison": return "EA_Drone_MediumBison";
                case "EA_DroneChassis_MediumAtlas": return "EA_Drone_MediumAtlas";
                case "EA_DroneChassis_MediumBastion": return "EA_Drone_MediumBastion";
                case "EA_DroneChassis_MediumKite": return "EA_Drone_MediumKite";
                case "EA_DroneChassis_MediumBeacon": return "EA_Drone_MediumBeacon";
                case "EA_DroneChassis_VIKCombatBastion": return "EA_Drone_VIKCombatBastion";
                case "EA_DroneChassis_VIKCombatLynx": return "EA_Drone_VIKCombatLynx";
                case "EA_DroneChassis_VIKCombatPeregrine": return "EA_Drone_VIKCombatPeregrine";
                case "EA_DroneChassis_VIKCombatCorrector": return "EA_Drone_VIKCombatCorrector";
                case "EA_DroneChassis_HeavyBison": return "EA_Drone_HeavyBison";
                case "EA_DroneChassis_HeavyTempest": return "EA_Drone_HeavyTempest";
                default: return "EA_Drone_GroundSmall";
            }
        }

        public static bool IsMedium(ThingDef chassis) => chassis != null && (chassis.defName.StartsWith("EA_DroneChassis_Medium") || chassis.defName.StartsWith("EA_DroneChassis_VIKCombat"));
        public static bool IsHeavy(ThingDef chassis) => chassis != null && chassis.defName.StartsWith("EA_DroneChassis_Heavy");
        public static int ControlCost(ThingDef chassis) => Fleet.Model(chassis) != null ? DefDatabase<ThingDef>.GetNamed(RaceFor(chassis)).GetCompProperties<CompProperties_DroneUnit>().controllerCapacityCost : chassis == null ? 0 : IsHeavy(chassis) ? 4 : (IsMedium(chassis) ? 2 : 1);
    }

    public partial class CompDroneUnit : ThingComp
    {
        // Short cooldowns, not saved on purpose.
        public readonly int[] nextInterceptTick = new int[3];
        public int nextSmokeTick;
        private const float InterruptForChargeBelow = 0.18f;

        // At zero charge the drone crawls on reserve power instead of moving at full speed.
        private void SyncReservePower()
        {
            Pawn drone = Drone;
            HediffDef def = DefDatabase<HediffDef>.GetNamedSilentFail("EA_DroneReservePower");
            if (def == null || IsMicro || drone?.health == null) return;
            Hediff existing = drone.health.hediffSet.GetFirstHediffOfDef(def);
            if (EmergencyShutdown) { if (existing == null) drone.health.AddHediff(def); }
            else if (existing != null) drone.health.RemoveHediff(existing);
        }

        // The think tree only looks for a charger between jobs, so long jobs have to be interrupted.
        private void TryInterruptForCharge()
        {
            Pawn drone = Drone;
            Job current = drone.CurJob;
            if (Energy >= InterruptForChargeBelow || current == null || current.playerForced || drone.Drafted ||
                drone.Downed || IsMicro || !Operational) return;
            if (current.def == DroneEnergyDefOf.EA_RechargeDrone || current.def == JobDefOf.Rescue ||
                current.def == JobDefOf.TendPatient) return;
            if (DroneEnergyUtility.TryMakeRechargeJob(drone, this) != null)
                drone.jobs.EndCurrentJob(JobCondition.InterruptForced);
        }

        private Building_DroneControlCenter controller;
        private List<DroneProgramDef> programs = new List<DroneProgramDef>();
        private bool autoRepair = true;
        private float legacyEnergy = 1f;
        private int lastDirectActivityTick = -1;
        private bool wasDrafted;
        private bool highFlight;
        public Pawn Drone => parent as Pawn;
        public Building_DroneControlCenter Controller => controller;
        public int SlotCount => ((CompProperties_DroneUnit)props).programSlots;
        public int SmallSlotCount => Props.smallProgramSlots >= 0 ? Props.smallProgramSlots : Mathf.Max(0, SlotCount - Props.mediumProgramSlots - Props.largeProgramSlots);
        public int MediumSlotCount => Props.mediumProgramSlots;
        public int LargeSlotCount => Props.largeProgramSlots;
        public bool IsMediumChassis => MediumSlotCount > 0 || LargeSlotCount > 0;
        public bool IsLargeChassis => LargeSlotCount > 0;
        public int ControllerCapacityCost => Mathf.Max(1, Props.controllerCapacityCost);
        public bool IsMediumSlot(int index) => index >= SmallSlotCount && index < SmallSlotCount + MediumSlotCount;
        public bool IsLargeSlot(int index) => index >= SmallSlotCount + MediumSlotCount && index < SmallSlotCount + MediumSlotCount + LargeSlotCount;
        public bool IsTitanSlot(int i) => i >= SlotCount - Props.titanProgramSlots && i < SlotCount;
        private CompProperties_DroneUnit Props => (CompProperties_DroneUnit)props;
        public bool Linked => controller != null && !controller.Destroyed;
        public bool FactionAutonomous => Drone?.Faction?.def?.defName == "EA_VIKFaction" &&
                                          (Model != null || Drone.kindDef?.GetModExtension<VIKAutonomousDroneExtension>() != null || parent.GetComp<CompVIKCombatAI>() != null);
        public bool Operational => IsMicro ? Mother?.Spawned == true : Linked || FactionAutonomous;
        public bool DirectControlAvailable => Linked && controller.DirectControlAvailable;
        public bool CanUseWeapon => HasProgram("EA_DroneProgram_Guard") || HasProgram("EA_DroneProgram_Hunting") ||
                                    HasProgram("EA_DroneProgram_Assault") || HasProgram("EA_DroneProgram_Suppression") ||
                                    HasProgram("EA_DroneProgram_MediumAssault") || HasProgram("EA_DroneProgram_MediumFireSupport") || HasProgram("EA_DroneProgram_VIKCerberus") ||
                                    parent.GetComp<CompVIKCombatAI>() != null;
        public bool HasConstructionProgram => HasProgram("EA_DroneProgram_Construction") || HasProgram("EA_DroneProgram_MediumEngineering") || HasProgram("EA_DroneProgram_VIKIndustrialCoordinator");
        public bool HasHaulingProgram => HasProgram("EA_DroneProgram_Hauling") || HasProgram("EA_DroneProgram_MediumEngineering") || HasProgram("EA_DroneProgram_MediumLogistics") || HasProgram("EA_DroneProgram_MediumMedicalEvacuation") || HasProgram("EA_DroneProgram_VIKIndustrialCoordinator") || HasProgram("EA_DroneProgram_VIKHeavyLogistics") || HasProgram("EA_DroneProgram_VIKEmergencyMedical");
        public bool HasMiningProgram => HasProgram("EA_DroneProgram_Mining") || HasProgram("EA_DroneProgram_MediumMining");
        public bool HasAgronomyProgram => HasProgram("EA_DroneProgram_Agronomy") || HasProgram("EA_DroneProgram_MediumAgronomy");
        public bool HasCraftingProgram => HasProgram("EA_DroneProgram_PrecisionAssembly") || HasProgram("EA_DroneProgram_MediumManufacturing") || HasProgram("EA_DroneProgram_VIKIndustrialCoordinator");
        public bool HasMedicProgram => HasProgram("EA_DroneProgram_FieldMedic") || HasProgram("EA_DroneProgram_MediumMedicalEvacuation") || HasProgram("EA_DroneProgram_VIKEmergencyMedical");
        public bool HasEvacuationProgram => HasProgram("EA_DroneProgram_Evacuation") || HasProgram("EA_DroneProgram_MediumMedicalEvacuation") || HasProgram("EA_DroneProgram_VIKEmergencyMedical");
        public bool AutoRepair { get => autoRepair; set => autoRepair = value; }
        public Area AssignedArea
        {
            get => Drone?.playerSettings?.AreaRestrictionInPawnCurrentMap;
            set { if (Drone?.playerSettings != null) Drone.playerSettings.AreaRestrictionInPawnCurrentMap = value; }
        }
        public bool CellAllowed(IntVec3 cell) => AssignedArea == null || AssignedArea[cell];
        public float Energy => Drone?.needs?.energy?.CurLevelPercentage ?? legacyEnergy;
        public bool IsAirDrone => Props.highFlightCapable;
        public bool HighFlight => IsAirDrone && highFlight;
        public bool NeedsCharge => Energy < 0.25f;
        public bool EmergencyShutdown => Energy <= 0.001f;
        public DroneProgramDef ProgramAt(int index) => index >= 0 && index < programs.Count ? programs[index] : null;
        public bool HasProgram(string defName) => BuiltIn(defName) || MatrixFunction(defName);
        public bool HasProgram(DroneProgramDef program) => program != null && programs != null && programs.Contains(program);

        public override void PostExposeData()
        {
            base.PostExposeData();
            Scribe_References.Look(ref controller, "eaDroneController");
            Scribe_Collections.Look(ref programs, "eaDronePrograms", LookMode.Def);
            Scribe_Values.Look(ref autoRepair, "eaDroneAutoRepair", true);
            Scribe_Values.Look(ref legacyEnergy, "eaDroneEnergy", 1f);
            Scribe_Values.Look(ref lastDirectActivityTick, "eaDroneLastDirectActivity", -1);
            Scribe_Values.Look(ref highFlight, "eaDroneHighFlight", false);
            ExposeAdaptiveMatrixData();
            ExposeFleet();
            ExposeMatrices();
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (programs == null) programs = new List<DroneProgramDef>();
                RemoveObsoleteBodyHediffs();
                ApplyProgramSkills();
            }
        }

        private void RemoveObsoleteBodyHediffs()
        {
            Pawn drone = Drone;
            if (drone?.health?.hediffSet == null || drone.RaceProps?.body == null) return;
            HashSet<BodyPartRecord> currentParts = new HashSet<BodyPartRecord>(drone.RaceProps.body.AllParts);
            foreach (Hediff hediff in drone.health.hediffSet.hediffs.Where(h => h.Part != null && !currentParts.Contains(h.Part)).ToList())
                drone.health.RemoveHediff(hediff);
        }

        public override void CompTick()
        {
            base.CompTick();
            Pawn drone = Drone;
            if (FactionAutonomous && Energy < 0.99f) AddEnergy(1f - Energy);
            if (drone?.drafter != null && drone.Drafted && !DirectControlAvailable) drone.drafter.Drafted = false;
            if (drone == null || !drone.Spawned) return;
            if (drone.def.defName == "EA_Drone_HeavyBison" &&
                !drone.Map.roofGrid.Roofed(drone.Position) && drone.Map.skyManager.CurSkyGlow >= 0.45f)
                AddEnergy(0.00003f);
            TickAdaptiveMatrices();
            if (Model != null) FleetTick();
            TickMatrices();
            if (!drone.Spawned) return;
            if (Find.TickManager.TicksGame % AdvancedDroneProgramUtility.InterceptCheckTicks == 0)
                AdvancedDroneProgramUtility.TickInterceptors(this);
            if (HighFlight)
            {
                bool mustLand = Energy <= 0.15f || drone.Downed ||
                                !drone.health.capacities.CapableOf(PawnCapacityDefOf.Moving) ||
                                drone.Map.roofGrid.Roofed(drone.Position) || !Operational || (controller != null && !controller.Powered);
                if (mustLand) SetHighFlight(false, false);
                else
                {
                    AddEnergy(-Mathf.Max(0.000001f, Props.highFlightEnergyPerTick));
                    if (Find.TickManager.TicksGame % 90 == parent.thingIDNumber % 90)
                        FleckMaker.ThrowLightningGlow(drone.DrawPos + new Vector3(0f, 0f, -0.12f), drone.Map, 0.42f);
                }
            }
            if (drone.Drafted && !wasDrafted)
            {
                lastDirectActivityTick = Find.TickManager.TicksGame;
                if (drone.CurJob != null && !drone.CurJob.playerForced) drone.jobs.EndCurrentJob(JobCondition.InterruptForced);
            }
            wasDrafted = drone.Drafted;
            if (Find.TickManager.TicksGame % 60 == 0)
            {
                AdvancedDroneProgramUtility.TickPrograms(this);
                SyncReservePower();
                TryInterruptForCharge();
                bool activelyWorking = drone.pather?.MovingNow == true || (drone.CurJob != null && drone.CurJobDef != JobDefOf.Wait && drone.CurJobDef != JobDefOf.Wait_Combat);
                // Only drain the mod battery when the game does not supply a mech energy need.
                if (drone.needs?.energy == null && Linked && !IsMicro && !FactionAutonomous &&
                    !drone.Downed && !EmergencyShutdown && drone.CurJobDef != DroneEnergyDefOf.EA_RechargeDrone)
                {
                    float factor = Mathf.Clamp(drone.GetStatValue(StatDefOf.MechEnergyUsageFactor), .5f, 9f);
                    float load = activelyWorking ? 1f : .2f;
                    AddEnergy(-load * factor / 9000f);
                }
                if (drone.Drafted && activelyWorking) lastDirectActivityTick = Find.TickManager.TicksGame;
                if (drone.Drafted && Find.TickManager.TicksGame - lastDirectActivityTick >= 20000)
                {
                    drone.drafter.Drafted = false;
                    Messages.Message("EA_Drone_AutoUndrafted".Translate(drone.LabelShort), drone, MessageTypeDefOf.NeutralEvent, false);
                }
                if (Energy <= 0.05f && drone.Drafted)
                {
                    drone.drafter.Drafted = false;
                    Messages.Message("EA_Drone_EnergyCritical".Translate(drone.LabelShort), drone, MessageTypeDefOf.CautionInput, false);
                }
            }
        }

        public override void PostSpawnSetup(bool respawningAfterLoad)
        {
            base.PostSpawnSetup(respawningAfterLoad);
            if (Drone?.ageTracker != null && FactionAutonomous && Drone.ageTracker.AgeChronologicalTicks <= 0L)
            {
                long serviceTicks = Rand.RangeInclusive(GenDate.TicksPerDay * 30, GenDate.TicksPerYear * 12);
                Drone.ageTracker.AgeBiologicalTicks = serviceTicks;
                Drone.ageTracker.AgeChronologicalTicks = serviceTicks;
            }
            else if (!respawningAfterLoad && Drone?.ageTracker != null)
            {
                Drone.ageTracker.AgeBiologicalTicks = 0L;
                Drone.ageTracker.AgeChronologicalTicks = 0L;
            }
            if (!respawningAfterLoad && !factoryLoaded) { InstallFactionStartingPrograms(); EquipFactory(); }
            ApplyProgramSkills();
        }

        private void InstallFactionStartingPrograms()
        {
            VIKAutonomousDroneExtension extension = Drone?.kindDef?.GetModExtension<VIKAutonomousDroneExtension>();
            if (extension?.startingPrograms == null || Drone?.Faction?.def?.defName != "EA_VIKFaction") return;
            while (programs.Count < SlotCount) programs.Add(null);
            foreach (DroneProgramDef program in extension.startingPrograms.Where(p => p != null))
            {
                int slot = -1;
                for (int i = 0; i < SlotCount; i++)
                    if (programs[i] == null &&
                        (program.titanProgram ? IsTitanSlot(i) : program.largeProgram ? IsLargeSlot(i) :
                         program.mediumProgram ? IsMediumSlot(i) :
                         !IsMediumSlot(i) && !IsLargeSlot(i) && !IsTitanSlot(i))) { slot = i; break; }
                if (slot >= 0) programs[slot] = program;
            }
        }

        public void NotifyDirectActivity() => lastDirectActivityTick = Find.TickManager.TicksGame;
        public void AddEnergy(float amount)
        {
            if (Drone?.needs?.energy != null) Drone.needs.energy.CurLevel = Mathf.Clamp(Drone.needs.energy.CurLevel + amount * Drone.needs.energy.MaxLevel, 0f, Drone.needs.energy.MaxLevel);
            else legacyEnergy = Mathf.Clamp01(legacyEnergy + amount);
        }

        public void TickCaravanSolar(Caravan caravan, int deltaTicks)
        {
            Pawn drone = Drone;
            if (drone?.def?.defName != "EA_Drone_HeavyBison" || caravan == null || Energy >= 0.999f) return;
            if (!caravan.PawnsListForReading.Any(p => p != drone && p.RaceProps?.Humanlike == true && !p.Dead)) return;
            int hour = GenLocalDate.HourOfDay(caravan.Tile);
            if (hour >= 6 && hour < 18) AddEnergy(0.00002f * Mathf.Max(1, deltaTicks));
        }

        public bool SetHighFlight(bool enabled, bool showMessage = true)
        {
            Pawn drone = Drone;
            if (!IsAirDrone || drone == null) return false;
            if (!enabled)
            {
                if (!highFlight) return true;
                highFlight = false;
                if (showMessage && drone.Spawned)
                    Messages.Message("EA_Drone_HighFlightDisabled".Translate(drone.LabelShort), drone, MessageTypeDefOf.NeutralEvent, false);
                return true;
            }
            string reason = null;
            if (!Operational || (controller != null && !controller.Powered)) reason = "EA_Drone_HighFlightNoLink".Translate();
            else if (Energy <= 0.15f) reason = "EA_Drone_HighFlightLowEnergy".Translate();
            else if (drone.Downed || !drone.health.capacities.CapableOf(PawnCapacityDefOf.Moving)) reason = "EA_Drone_HighFlightDamaged".Translate();
            else if (drone.Spawned && drone.Map.roofGrid.Roofed(drone.Position)) reason = "EA_Drone_HighFlightRoofed".Translate();
            if (reason != null)
            {
                if (showMessage) Messages.Message(reason, drone, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            highFlight = true;
            if (drone.CurJob != null && drone.CurJobDef != JobDefOf.Wait && drone.CurJobDef != JobDefOf.Wait_Combat)
                drone.jobs.EndCurrentJob(JobCondition.InterruptForced);
            if (showMessage && drone.Spawned)
                Messages.Message("EA_Drone_HighFlightEnabled".Translate(drone.LabelShort), drone, MessageTypeDefOf.PositiveEvent, false);
            return true;
        }

        public override void PostPreApplyDamage(ref DamageInfo dinfo, out bool absorbed)
        {
            base.PostPreApplyDamage(ref dinfo, out absorbed);
            if (!absorbed && MatrixDamage(ref dinfo)) { absorbed=true; return; }
            if (!absorbed && Model == "HeavyRhino") RhinoArmour(ref dinfo);
            if (TryAbsorbWithAdaptiveMatrices(ref dinfo, ref absorbed)) return;
            if (absorbed || !HighFlight || dinfo.Def != DamageDefOf.Bullet || dinfo.Instigator == null ||
                !Drone.Spawned || dinfo.Instigator.Position.DistanceTo(Drone.Position) <= 1.9f || !Rand.Chance(Mathf.Clamp01(Props.highFlightEvasion))) return;
            absorbed = true;
            FleckMaker.ThrowMicroSparks(Drone.DrawPos, Drone.Map);
            MoteMaker.ThrowText(Drone.DrawPos, Drone.Map, "EA_Drone_HighFlightEvaded".Translate(), 2.4f);
        }

        public bool CanInstall(DroneProgramDef program, int slot, out string reason)
        {
            reason = null;
            if (IsMicro) { reason="Micro"; return false; }
            if (program != null && BuiltIn(program.defName)) { reason = "EA_Drone_ProgramAlreadyInstalled".Translate(); return false; }
            if (program == null || slot < 0 || slot >= SlotCount) { reason = "EA_Drone_InvalidProgram".Translate(); return false; }
            bool correctSlot = program.titanProgram ? IsTitanSlot(slot) : program.largeProgram ? IsLargeSlot(slot) :
                               program.mediumProgram ? IsMediumSlot(slot) :
                               !IsMediumSlot(slot) && !IsLargeSlot(slot) && !IsTitanSlot(slot);
            if (!correctSlot)
            {
                reason = (program.titanProgram ? "EA_TitanRequired" : program.largeProgram ? "EA_Drone_NeedsLargeSlot" :
                          program.mediumProgram ? "EA_Drone_NeedsMediumSlot" :
                          "EA_Drone_NeedsSmallSlot").Translate();
                return false;
            }
            for (int i = 0; i < programs.Count; i++)
            {
                DroneProgramDef installed = programs[i];
                if (i == slot || installed == null) continue;
                if (installed == program) { reason = "EA_Drone_ProgramAlreadyInstalled".Translate(program.LabelCap); return false; }
                if ((program.conflictsWith?.Contains(installed) ?? false) || (installed.conflictsWith?.Contains(program) ?? false))
                {
                    reason = "EA_Drone_ProgramConflict".Translate(program.LabelCap, installed.LabelCap);
                    return false;
                }
            }
            return true;
        }

        public DroneProgramDef ReplaceProgram(int slot, DroneProgramDef program)
        {
            while (programs.Count < SlotCount) programs.Add(null);
            DroneProgramDef old = programs[slot];
            programs[slot] = program;
            MatrixChanged(old);
            ApplyProgramSkills();
            return old;
        }

        private void ApplyProgramSkills()
        {
            Pawn drone = Drone;
            if (drone != null)
            {
                if (drone.skills == null) drone.skills = new Pawn_SkillTracker(drone);
                if (drone.workSettings == null) drone.workSettings = new Pawn_WorkSettings(drone);
                drone.workSettings.EnableAndInitializeIfNotAlreadyInitialized();
                SetProgramPriority(drone, WorkTypeDefOf.Construction, HasConstructionProgram);
                SetProgramPriority(drone, WorkTypeDefOf.Hauling, HasHaulingProgram);
                SetProgramPriority(drone, WorkTypeDefOf.Cleaning, HasProgram("EA_DroneProgram_Cleaning"));
                SetProgramPriority(drone, WorkTypeDefOf.Firefighter, HasProgram("EA_DroneProgram_Firefighting"));
                SetProgramPriority(drone, WorkTypeDefOf.Hunting, HasProgram("EA_DroneProgram_Hunting"));
                SetProgramPriority(drone, WorkTypeDefOf.Mining, HasMiningProgram);
                SetProgramPriority(drone, WorkTypeDefOf.Growing, HasAgronomyProgram);
                SetProgramPriority(drone, WorkTypeDefOf.PlantCutting, HasAgronomyProgram);
                SetProgramPriority(drone, WorkTypeDefOf.Crafting, HasCraftingProgram);
                SetProgramPriority(drone, WorkTypeDefOf.Smithing, HasCraftingProgram);
                SetProgramPriority(drone, DefDatabase<WorkTypeDef>.GetNamed("Tailoring"), HasCraftingProgram);
                SetProgramPriority(drone, WorkTypeDefOf.Doctor, HasMedicProgram);
            }
            if (drone?.skills != null)
            {
                IEnumerable<SkillDef> definedSkills = DefDatabase<DroneProgramDef>.AllDefsListForReading
                    .SelectMany(p => new[] { p.skill, p.secondarySkill }).Where(s => s != null).Distinct();
                foreach (SkillDef skill in definedSkills)
                {
                    int level = EffectiveSkills().Select(p => Mathf.Max(
                        p.skill == skill ? p.skillLevel + Props.programSkillBonus : 0,
                        p.secondarySkill == skill ? p.secondarySkillLevel + Props.programSkillBonus : 0)).DefaultIfEmpty(0).Max();
                    if ((Model == "VIKArchitect" && skill == SkillDefOf.Construction) || (Model == "VIKValkyrie" && skill == SkillDefOf.Medicine)) level = 18;
                    if (level>0 && MX("VIKOmni")) level+=System.Math.Min(5,learnedTicks/15000);
                    SkillRecord record = drone.skills.GetSkill(skill);
                    if (record != null) record.Level = Mathf.Clamp(level, 0, 20);
                }
            }
            SyncInternalWeapon();
            SyncProgramEffects();
        }

        private void SyncProgramEffects()
        {
            Pawn drone = Drone;
            if (drone?.health?.hediffSet == null) return;
            HashSet<HediffDef> active = new HashSet<HediffDef>(programs.Where(p => p?.effectHediff != null).Select(p => p.effectHediff));
            foreach (DroneProgramDef def in DefDatabase<DroneProgramDef>.AllDefsListForReading.Where(p => p.effectHediff != null))
            {
                Hediff existing = drone.health.hediffSet.GetFirstHediffOfDef(def.effectHediff);
                if (active.Contains(def.effectHediff))
                {
                    if (existing == null) drone.health.AddHediff(def.effectHediff);
                }
                else if (existing != null) drone.health.RemoveHediff(existing);
            }
        }

        private void SyncInternalWeapon()
        {
            Pawn drone = Drone;
            if (drone?.equipment == null) return;
            string platformGun = parent.GetComp<CompVIKCombatAI>()?.WeaponDefName;
            string gunName = MatrixWeapon ?? (!platformGun.NullOrEmpty() ? platformGun :
                             HasProgram("EA_DroneProgram_VIKCerberus") ? "EA_Weapon_DroneVIKCerberusGun" :
                             HasProgram("EA_DroneProgram_MediumFireSupport") ? "EA_Weapon_DroneMediumSupportGun" :
                             HasProgram("EA_DroneProgram_MediumAssault") ? "EA_Weapon_DroneMediumAssaultGun" :
                             HasProgram("EA_DroneProgram_Suppression") ? "EA_Weapon_DroneSuppressionGun" :
                             HasProgram("EA_DroneProgram_Assault") ? "EA_Weapon_DroneAssaultGun" : "EA_Weapon_DroneInternalGun");
            ThingDef gunDef = DefDatabase<ThingDef>.GetNamedSilentFail(gunName);
            if (gunDef == null) return;
            List<ThingWithComps> droneGuns = drone.equipment.AllEquipmentListForReading
                .Where(e => e.def.defName.StartsWith("EA_Weapon_Drone")).ToList();
            ThingWithComps installed = droneGuns.FirstOrDefault(e => e.def == gunDef);
            foreach (ThingWithComps obsolete in droneGuns.Where(e => e != installed).ToList())
            {
                drone.equipment.Remove(obsolete);
                if (!obsolete.Destroyed) obsolete.Destroy(DestroyMode.Vanish);
            }
            if (CanUseWeapon)
            {
                if (installed == null && drone.equipment.Primary == null)
                    drone.equipment.AddEquipment((ThingWithComps)ThingMaker.MakeThing(gunDef));
            }
            else if (installed != null)
            {
                drone.equipment.Remove(installed);
                if (!installed.Destroyed) installed.Destroy(DestroyMode.Vanish);
            }
        }

        private static void SetProgramPriority(Pawn drone, WorkTypeDef workType, bool enabled)
        {
            if (drone?.workSettings == null || workType == null || drone.GetDisabledWorkTypes(false).Contains(workType)) return;
            drone.workSettings.SetPriority(workType, enabled ? 3 : 0);
        }

        public override void PostDraw()
        {
            base.PostDraw();
            Pawn drone = Drone;
            if (drone == null) return;
            DrawStateIndicator(drone);
            DrawAdaptiveMatrixEffects();
        }

        private void DrawStateIndicator(Pawn drone)
        {
            if (!drone.Spawned || drone.Dead) return;

            float integrity = drone.health?.summaryHealth?.SummaryHealthPercent ?? 1f;
            bool critical = drone.Downed || integrity <= 0.25f || Energy <= 0.08f;
            bool warning = integrity <= 0.60f || Energy <= 0.25f;
            CompVIKCombatAI combatAI = parent.GetComp<CompVIKCombatAI>();
            bool combatMode = drone.Drafted || (combatAI != null && combatAI.Mode != VIKCombatMode.Disabled);

            Color color = critical
                ? new Color(1f, 0.08f, 0.045f)
                : warning
                    ? new Color(1f, 0.72f, 0.08f)
                    : combatMode
                        ? new Color(0.18f, 0.95f, 0.30f)
                        : new Color(0.10f, 0.78f, 1f);

            float pulseSpeed = critical ? 0.18f : warning ? 0.10f : 0.055f;
            float pulse = 0.94f + Mathf.Sin((Find.TickManager?.TicksGame ?? 0) * pulseSpeed) * 0.06f;
            float northOffset = Mathf.Clamp(0.34f + drone.BodySize * 0.11f, 0.38f, 0.58f);
            Vector3 position = drone.DrawPos + new Vector3(0f, 0f, northOffset);
            position.y = AltitudeLayer.Pawn.AltitudeFor() + 0.08f;

            Material back = SolidColorMaterials.SimpleSolidColorMaterial(new Color(0.025f, 0.035f, 0.04f), true);
            Material lamp = SolidColorMaterials.SimpleSolidColorMaterial(color, true);
            Quaternion diamond = Quaternion.AngleAxis(45f, Vector3.up);
            Graphics.DrawMesh(MeshPool.plane10,
                Matrix4x4.TRS(position, diamond, new Vector3(0.155f, 1f, 0.155f)),
                back, 0);
            position.y += 0.004f;
            Graphics.DrawMesh(MeshPool.plane10,
                Matrix4x4.TRS(position, diamond, new Vector3(0.095f * pulse, 1f, 0.095f * pulse)),
                lamp, 0);
        }

        public void Bind(Building_DroneControlCenter newController)
        {
            controller = newController;
            ApplyProgramSkills();
        }

        public override string CompInspectStringExtra()
        {
            string center = Linked ? controller.LabelShortCap : FactionAutonomous ? "EA_VIK_AutonomousCore".Translate() : "EA_Drone_NoControlCenter".Translate();
            string lines = "EA_Drone_ControlCenterStatus".Translate(center);
            lines += MatrixStatus();
            for (int i = 0; i < SlotCount; i++)
            {
                string program = i < programs.Count && programs[i] != null ? programs[i].LabelCap : "EA_Drone_ProgramEmpty".Translate();
                string slotKey = IsTitanSlot(i) ? "EA_TitanSlot" : IsLargeSlot(i) ? "EA_Drone_LargeProgramSlot" : IsMediumSlot(i) ? "EA_Drone_MediumProgramSlot" : "EA_Drone_ProgramSlot";
                lines += "\n" + slotKey.Translate(i + 1, program);
            }
            if (Drone?.def?.defName == "EA_Drone_HeavyBison")
                lines += "\n" + "EA_Drone_MammothIntegratedSystem".Translate();
            else if (Drone?.def?.defName == "EA_Drone_HeavyTempest")
                lines += "\n" + (HighFlight ? "EA_Drone_TempestRelayActive".Translate() : "EA_Drone_TempestRelayInactive".Translate());
            lines += "\n" + (DirectControlAvailable ? "EA_Drone_DirectControlActive".Translate() : "EA_Drone_AwaitingPrograms".Translate());
            lines += "\n" + "EA_Drone_EnergyInspect".Translate(Energy.ToStringPercent());
            if (IsAirDrone)
            {
                lines += "\n" + (HighFlight ? "EA_Drone_HighFlightStatusOn".Translate() : "EA_Drone_HighFlightStatusOff".Translate());
                lines += "\n" + "EA_Drone_HighFlightEvasion".Translate(Props.highFlightEvasion.ToStringPercent());
            }
            if (Model == "VIKValkyrie") lines += "\n" + Fleet.T("Медицинские дозы ", "Medical charges ") + supplies + "/12";
            if (Props.programSkillBonus > 0) lines += "\n" + "EA_Drone_ProgramSkillBonus".Translate(Props.programSkillBonus);
            lines += "\n" + "EA_Drone_AreaInspect".Translate(AreaUtility.AreaAllowedLabel(Drone));
            lines += AdaptiveMatrixInspectString();
            return lines;
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            foreach (Gizmo gizmo in base.CompGetGizmosExtra()) yield return gizmo;
            if (IsMicro) yield break;
            foreach(var command in MatrixCommands()) yield return command;
            foreach (var cmd in FleetCommands()) yield return cmd;
            Command_Toggle draft = new Command_Toggle
            {
                defaultLabel = "CommandDraftLabel".Translate(),
                defaultDesc = "EA_Drone_DraftDesc".Translate(),
                icon = TexCommand.Draft,
                isActive = () => Drone?.Drafted ?? false,
                toggleAction = delegate
                {
                    if (Drone?.drafter == null) return;
                    bool drafted = !Drone.Drafted;
                    Drone.drafter.Drafted = drafted;
                    if (drafted)
                    {
                        NotifyDirectActivity();
                        if (Drone.CurJob != null && !Drone.CurJob.playerForced) Drone.jobs.EndCurrentJob(JobCondition.InterruptForced);
                    }
                }
            };
            if (!DirectControlAvailable) draft.Disable("EA_Drone_DirectControlRequired".Translate());
            yield return draft;

            if (IsAirDrone)
            {
                Command_Toggle flight = new Command_Toggle
                {
                    defaultLabel = "EA_Drone_HighFlight".Translate(),
                    defaultDesc = "EA_Drone_HighFlightDesc".Translate(),
                    icon = parent.def.uiIcon ?? ContentFinder<Texture2D>.Get("Things/Pawn/Mechanoid/EA_AirDrone", false) ?? BaseContent.BadTex,
                    isActive = () => HighFlight,
                    toggleAction = delegate { SetHighFlight(!HighFlight); }
                };
                if (!Linked || !controller.Powered) flight.Disable("EA_Drone_HighFlightNoLink".Translate());
                yield return flight;
            }

            Command_Action attack = new Command_Action
            {
                defaultLabel = "EA_Drone_DirectAttack".Translate(),
                defaultDesc = "EA_Drone_DirectAttackDesc".Translate(),
                icon = TexCommand.Attack,
                action = BeginDirectAttack
            };
            if (!DirectControlAvailable || !(Drone?.Drafted ?? false) || !CanUseWeapon)
                attack.Disable(!CanUseWeapon ? "EA_Drone_CombatProgramRequired".Translate() : "EA_Drone_DirectControlRequired".Translate());
            yield return attack;

            foreach (Command_Action workCommand in DirectWorkCommands()) yield return workCommand;
            foreach (Gizmo special in AdaptiveMatrixGizmos()) yield return special;
            yield return new Gizmo_EADroneEnergy(this);

            Command_Action halt = new Command_Action
            {
                defaultLabel = "EA_Drone_Halt".Translate(),
                defaultDesc = "EA_Drone_HaltDesc".Translate(),
                icon = TexCommand.ClearPrioritizedWork,
                action = delegate
                {
                    Drone?.pather?.StopDead();
                    Drone?.jobs?.EndCurrentJob(JobCondition.InterruptForced);
                }
            };
            if (!DirectControlAvailable) halt.Disable("EA_Drone_DirectControlRequired".Translate());
            yield return halt;
        }

        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn selPawn)
        {
            foreach (FloatMenuOption option in base.CompFloatMenuOptions(selPawn)) yield return option;
            Pawn drone = Drone;
            if (selPawn == null || drone == null || selPawn.Faction != Faction.OfPlayer || drone.Faction != Faction.OfPlayer || !DroneRepairUtility.Damaged(drone)) yield break;
            Job repair = DroneRepairUtility.TryMakeRepairJob(selPawn, drone, true, out string reason);
            if (repair == null)
            {
                yield return new FloatMenuOption("EA_Drone_ForceRepairUnavailable".Translate(drone.LabelShort, reason), null);
                yield break;
            }
            yield return new FloatMenuOption("EA_Drone_ForceRepair".Translate(drone.LabelShort), delegate
            {
                repair.playerForced = true;
                selPawn.jobs.TryTakeOrderedJob(repair, JobTag.Misc);
            });
        }

        private IEnumerable<Command_Action> DirectWorkCommands()
        {
            if (!DirectControlAvailable || HighFlight) yield break;
            if (HasHaulingProgram) yield return WorkCommand("EA_Drone_OrderHaul", ProgramIcon("EA_DroneProgram_MediumLogistics", DroneProgramDefOf.EA_DroneProgram_Hauling), new[] { "HaulGeneral" }, true, false, false);
            if (HasProgram("EA_DroneProgram_Cleaning")) yield return WorkCommand("EA_Drone_OrderClean", DroneProgramDefOf.EA_DroneProgram_Cleaning, new[] { "CleanFilth" }, true, false, false);
            if (HasConstructionProgram) yield return WorkCommand("EA_Drone_OrderConstruct", ProgramIcon("EA_DroneProgram_MediumEngineering", DroneProgramDefOf.EA_DroneProgram_Construction), new[] { "Repair", "ConstructFinishFrames" }, false, false, true);
            if (HasProgram("EA_DroneProgram_Firefighting")) yield return WorkCommand("EA_Drone_OrderExtinguish", DroneProgramDefOf.EA_DroneProgram_Firefighting, new[] { "FightFires" }, false, false, true);
            if (HasMiningProgram) yield return WorkCommand("EA_Drone_OrderMine", ProgramIcon("EA_DroneProgram_MediumMining", DroneProgramDefOf.EA_DroneProgram_Mining), new[] { "Mine" }, false, false, true);
            if (HasAgronomyProgram) yield return WorkCommand("EA_Drone_OrderPlants", ProgramIcon("EA_DroneProgram_MediumAgronomy", DroneProgramDefOf.EA_DroneProgram_Agronomy), new[] { "GrowerHarvest", "GrowerSow", "PlantsCut" }, false, false, true);
            if (HasCraftingProgram) yield return WorkCommand("EA_Drone_OrderCraft", ProgramIcon("EA_DroneProgram_MediumManufacturing", DroneProgramDefOf.EA_DroneProgram_PrecisionAssembly), new[] { "EA_DoDroneBills", "DoBillsFabricationBench", "DoBillsMachiningTable", "DoBillsMakeWeapons", "DoBillsMakeApparel" }, false, false, true);
            if (HasEvacuationProgram) yield return WorkCommand("EA_Drone_OrderEvacuate", ProgramIcon("EA_DroneProgram_MediumMedicalEvacuation", DroneProgramDefOf.EA_DroneProgram_Evacuation), new[] { "DoctorRescue" }, false, true, false);
            if (HasMedicProgram) yield return FieldTendCommand();
        }

        private DroneProgramDef ProgramIcon(string preferred, DroneProgramDef fallback)
        {
            DroneProgramDef def = DefDatabase<DroneProgramDef>.GetNamedSilentFail(preferred);
            return def != null && HasProgram(preferred) ? def : fallback;
        }

        private Command_Action FieldTendCommand()
        {
            return new Command_Action
            {
                defaultLabel = "EA_Drone_OrderTend".Translate(),
                defaultDesc = "EA_Drone_OrderTendDesc".Translate(),
                icon = ContentFinder<Texture2D>.Get(DroneProgramDefOf.EA_DroneProgram_FieldMedic.iconPath, false) ?? parent.def.uiIcon,
                action = delegate
                {
                    TargetingParameters parms = new TargetingParameters
                    {
                        canTargetPawns = true,
                        validator = target => target.Thing is Pawn && DroneNetworkUtility.InCommandNetwork(this, target.Cell) &&
                            ThinkNode_JobGiver_DronePrograms.TryMakeFieldTendJob(Drone, target.Thing as Pawn, true) != null
                    };
                    Find.Targeter.BeginTargeting(parms, target =>
                    {
                        Job job = ThinkNode_JobGiver_DronePrograms.TryMakeFieldTendJob(Drone, target.Thing as Pawn, true);
                        if (job == null) return;
                        NotifyDirectActivity();
                        Drone.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    }, null, null, ContentFinder<Texture2D>.Get(DroneProgramDefOf.EA_DroneProgram_FieldMedic.iconPath, false));
                }
            };
        }

        private Command_Action WorkCommand(string key, DroneProgramDef program, string[] workGivers, bool items, bool pawns, bool buildings)
        {
            return new Command_Action
            {
                defaultLabel = key.Translate(),
                defaultDesc = (key + "Desc").Translate(),
                icon = ContentFinder<Texture2D>.Get(program.iconPath, false) ?? parent.def.uiIcon,
                action = delegate
                {
                    TargetingParameters parms = new TargetingParameters
                    {
                        canTargetItems = items,
                        canTargetPawns = pawns,
                        canTargetBuildings = buildings,
                        canTargetLocations = false,
                        validator = target => target.HasThing && DroneNetworkUtility.InCommandNetwork(this, target.Cell) && workGivers.Any(w => ThinkNode_JobGiver_DronePrograms.TryMakeWorkJob(Drone, w, target.Thing, true) != null)
                    };
                    Find.Targeter.BeginTargeting(parms, target =>
                    {
                        Job job = workGivers.Select(w => ThinkNode_JobGiver_DronePrograms.TryMakeWorkJob(Drone, w, target.Thing, true)).FirstOrDefault(j => j != null);
                        if (job == null) return;
                        job.playerForced = true;
                        NotifyDirectActivity();
                        Drone.jobs.TryTakeOrderedJob(job, JobTag.Misc);
                    }, null, null, ContentFinder<Texture2D>.Get(program.iconPath, false));
                }
            };
        }


        private void BeginDirectAttack()
        {
            Pawn drone = Drone;
            if (drone == null || !drone.Spawned || !DirectControlAvailable) return;
            TargetingParameters parms = new TargetingParameters
            {
                canTargetPawns = true,
                canTargetBuildings = true,
                canTargetItems = false,
                canTargetLocations = false,
                validator = target => target.HasThing && DroneNetworkUtility.InCommandNetwork(this, target.Cell) && target.Thing.HostileTo(drone) && target.Cell.DistanceTo(drone.Position) <= 28f
            };
            Find.Targeter.BeginTargeting(parms, target =>
            {
                Job job = JobMaker.MakeJob(DroneDefOf.EA_DroneGuardAttack, target.Thing);
                job.playerForced = true;
                NotifyDirectActivity();
                drone.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            }, null, null, TexCommand.Attack);
        }
    }

    public class DroneSlotState : IExposable
    {
        public Pawn drone;
        public Thing chassis;
        public int activationTicksLeft = -1;
        public bool activationLockApplied;
        public bool Empty => drone == null && chassis == null;
        public void ExposeData()
        {
            Scribe_References.Look(ref drone, "drone");
            Scribe_References.Look(ref chassis, "chassis");
            Scribe_Values.Look(ref activationTicksLeft, "activationTicksLeft", -1);
            Scribe_Values.Look(ref activationLockApplied, "activationLockApplied", false);
        }
    }

    public class Building_DroneControlCenter : Building
    {
        private List<Pawn> linkedDrones = new List<Pawn>(); // Legacy save migration.
        private List<DroneSlotState> slots = new List<DroneSlotState>();
        private Pawn operatorPawn;
        private bool directControlMode; // Legacy save field.
        private int slotCapacity = 12;
        public const int InitialSlotCapacity = 12;
        public const int ActivationDuration = 600;
        public IReadOnlyList<DroneSlotState> Slots { get { EnsureSlots(); return slots; } }
        public int SlotCapacity => slotCapacity + (slots?.Any(s=>s.drone?.Spawned==true && s.drone.GetComp<CompDroneUnit>()?.MX("Citadel")==true) == true ? 4 : 0);
        public int UsedCapacity
        {
            get
            {
                EnsureSlots();
                return slots.Sum(s => s.drone?.GetComp<CompDroneUnit>()?.ControllerCapacityCost ?? DroneChassisUtility.ControlCost(s.chassis?.def));
            }
        }
        public bool Powered => GetComp<CompPowerTrader>()?.PowerOn ?? true;
        public bool DirectControlAvailable => Powered && OperatorActive;
        public bool OperatorActive => operatorPawn != null && operatorPawn.Spawned && !operatorPawn.Dead && operatorPawn.CurJobDef == DroneDefOf.OperateCenter && operatorPawn.CurJob?.targetA.Thing == this;

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            base.DrawAt(drawLoc, flip);
            EnsureSlots();
            foreach (DroneSlotState slot in slots)
            {
                Thing chassis = slot.chassis;
                if (!IsInActivationZone(chassis) || slot.activationTicksLeft < 0) continue;
                Vector3 position = chassis.Position.ToVector3Shifted();
                position.y = AltitudeLayer.MoteOverhead.AltitudeFor() - 0.08f;
                chassis.Graphic.Draw(position, Rotation, chassis, 0f);
            }
        }

        public override void DrawExtraSelectionOverlays()
        {
            base.DrawExtraSelectionOverlays();
            // GenRadial has a smaller precomputed radius than this transmitter.
            const int segments = 256;
            var center = Position.ToVector3Shifted();
            center.y = AltitudeLayer.MetaOverlays.AltitudeFor();
            Vector3 Point(int i)
            {
                float angle = 2f * Mathf.PI * i / segments;
                return center + new Vector3(Mathf.Cos(angle), 0f, Mathf.Sin(angle)) * DroneNetworkUtility.CenterRadius;
            }
            var prev = Point(0);
            for (int i = 1; i <= segments; i++)
            {
                var next = Point(i);
                if (prev.ToIntVec3().InBounds(Map) && next.ToIntVec3().InBounds(Map))
                    GenDraw.DrawLineBetween(prev, next, SimpleColor.Cyan, .18f);
                prev = next;
            }
            foreach (Building_DroneRelay relay in DroneNetworkUtility.ConnectedRelays(this))
                GenDraw.DrawRadiusRing(relay.Position, DroneNetworkUtility.RelayRadius, new Color(0.2f, 0.75f, 0.95f));
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Collections.Look(ref linkedDrones, "eaLinkedDrones", LookMode.Reference);
            Scribe_Collections.Look(ref slots, "eaDroneSlots", LookMode.Deep);
            Scribe_References.Look(ref operatorPawn, "eaDroneOperator");
            Scribe_Values.Look(ref directControlMode, "eaDirectControlMode");
            Scribe_Values.Look(ref slotCapacity, "eaDroneSlotCapacity", InitialSlotCapacity);
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                if (linkedDrones == null) linkedDrones = new List<Pawn>();
                if (slots == null) slots = new List<DroneSlotState>();
                EnsureSlots();
            }
        }

        protected override void Tick()
        {
            base.Tick();
            if (Find.TickManager.TicksGame % 30 != thingIDNumber % 30) return;
            EnsureSlots();
            foreach (DroneSlotState slot in slots)
            {
                if (slot.drone != null && (slot.drone.Destroyed || slot.drone.Dead || slot.drone.MapHeld != Map)) slot.drone = null;
                if (slot.chassis != null && slot.chassis.Destroyed)
                {
                    slot.chassis = null;
                    slot.activationTicksLeft = -1;
                    slot.activationLockApplied = false;
                }
                if (!IsInActivationZone(slot.chassis))
                {
                    if (slot.chassis != null)
                    {
                        ReleaseActivationLock(slot);
                        slot.activationTicksLeft = -1;
                    }
                    continue;
                }
                if (!Powered) continue;
                if (slot.activationTicksLeft < 0 || !slot.activationLockApplied) LockForActivation(slot);
                slot.activationTicksLeft -= 30;
                if (slot.activationTicksLeft > 0)
                {
                    Vector3 effectPos = slot.chassis.Position.ToVector3Shifted();
                    FleckMaker.ThrowMicroSparks(effectPos, Map);
                    if (slot.activationTicksLeft % 120 < 30) FleckMaker.ThrowLightningGlow(effectPos, Map, 0.55f);
                }
                if (slot.activationTicksLeft <= 0) ActivateSlot(slot);
            }
            if (!OperatorActive)
            {
                operatorPawn = null;
                directControlMode = false;
            }
        }

        public void NotifyOperator(Pawn pawn)
        {
            operatorPawn = pawn;
        }

        public override string GetInspectString()
        {
            string result = base.GetInspectString();
            if (!result.NullOrEmpty()) result += "\n";
            EnsureSlots();
            result += "EA_Drone_LinkedCount".Translate(UsedCapacity, SlotCapacity);
            result += "\n" + "EA_Drone_OperatorStatus".Translate(OperatorActive ? operatorPawn.LabelShortCap : "EA_Drone_NoOperator".Translate());
            result += "\n" + (DirectControlAvailable ? "EA_Drone_DirectControlActive".Translate() : "EA_Drone_AutomaticMode".Translate());
            return result;
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;

            yield return new Command_Action
            {
                defaultLabel = "EA_Drone_OpenNetwork".Translate(),
                defaultDesc = "EA_Drone_OpenNetworkDesc".Translate(),
                icon = def.uiIcon,
                action = delegate { Find.WindowStack.Add(new Window_DroneControlCenter(this)); }
            };
        }

        private void EnsureSlots()
        {
            if (slots == null) slots = new List<DroneSlotState>();
            slotCapacity = Mathf.Max(InitialSlotCapacity, slotCapacity);
            while (slots.Count < SlotCapacity) slots.Add(new DroneSlotState());
            while (slots.Count > SlotCapacity && slots[slots.Count - 1].Empty) slots.RemoveAt(slots.Count - 1);
            if (linkedDrones == null) linkedDrones = new List<Pawn>();
            foreach (Pawn legacy in linkedDrones.Where(p => p != null && !p.Destroyed && !slots.Any(s => s.drone == p)).ToList())
            {
                DroneSlotState empty = slots.FirstOrDefault(s => s.Empty);
                if (empty != null) empty.drone = legacy;
            }
            linkedDrones.Clear();
        }

        public bool IsQueued(Thing chassis)
        {
            EnsureSlots();
            return chassis != null && slots.Any(s => s.chassis == chassis);
        }

        public bool QueueChassis(Thing chassis, int slotIndex)
        {
            EnsureSlots();
            if (chassis == null || chassis.Destroyed || !chassis.Spawned || chassis.Map != Map || slotIndex < 0 || slotIndex >= slots.Count || !slots[slotIndex].Empty || IsQueued(chassis)) return false;
            if (chassis.TryGetComp<CompCorporateSeal>()?.Locked == true || !DroneChassisUtility.ChassisDefNames.Contains(chassis.def.defName)) return false;
            if (UsedCapacity + DroneChassisUtility.ControlCost(chassis.def) > SlotCapacity)
            {
                Messages.Message("EA_Drone_NotEnoughControlCapacity".Translate(), this, MessageTypeDefOf.RejectInput, false);
                return false;
            }
            slots[slotIndex].chassis = chassis;
            slots[slotIndex].activationTicksLeft = -1;
            slots[slotIndex].activationLockApplied = false;
            Messages.Message("EA_Drone_HaulOrderCreated".Translate(chassis.LabelShort, slotIndex + 1), chassis, MessageTypeDefOf.TaskCompletion, false);
            return true;
        }

        public void CancelPendingSlot(int slotIndex)
        {
            EnsureSlots();
            if (slotIndex < 0 || slotIndex >= slots.Count || slots[slotIndex].drone != null) return;
            ReleaseActivationLock(slots[slotIndex]);
            slots[slotIndex].chassis = null;
            slots[slotIndex].activationTicksLeft = -1;
            slots[slotIndex].activationLockApplied = false;
        }

        public void NotifyChassisDelivered(Thing chassis)
        {
            EnsureSlots();
            DroneSlotState slot = slots.FirstOrDefault(s => s.chassis == chassis);
            if (slot == null || !IsInActivationZone(chassis)) return;
            chassis.Rotation = Rotation;
            LockForActivation(slot);
        }

        public bool TryGetHaulRequest(Pawn pawn, out Thing chassis, out IntVec3 deliveryCell)
        {
            EnsureSlots();
            chassis = null;
            deliveryCell = IntVec3.Invalid;
            foreach (DroneSlotState slot in slots)
            {
                Thing candidate = slot.chassis;
                if (candidate == null || candidate.Destroyed || !candidate.Spawned || candidate.Map != Map || IsInActivationZone(candidate)) continue;
                if (candidate.IsForbidden(pawn) || !pawn.CanReserveAndReach(candidate, PathEndMode.ClosestTouch, Danger.Deadly)) continue;
                if (!TryFindDeliveryCell(candidate.Position, out deliveryCell)) continue;
                chassis = candidate;
                return true;
            }
            return false;
        }

        private bool TryFindDeliveryCell(IntVec3 from, out IntVec3 cell)
        {
            cell = IntVec3.Invalid;
            float best = float.MaxValue;
            foreach (IntVec3 candidate in GenAdj.OccupiedRect(this).Cells)
            {
                if (!candidate.InBounds(Map) || !candidate.Walkable(Map) || Map.thingGrid.ThingsListAtFast(candidate).Any(t => t.def.category == ThingCategory.Item)) continue;
                float score = candidate.DistanceToSquared(from);
                if (score < best) { best = score; cell = candidate; }
            }
            return cell.IsValid;
        }

        private bool IsInActivationZone(Thing chassis)
        {
            return chassis != null && !chassis.Destroyed && chassis.Spawned && chassis.Map == Map &&
                   GenAdj.OccupiedRect(this).ExpandedBy(1).Contains(chassis.Position);
        }

        private void LockForActivation(DroneSlotState slot)
        {
            if (slot?.chassis == null || slot.chassis.Destroyed) return;
            if (!slot.activationLockApplied)
            {
                slot.chassis.SetForbidden(true, false);
                slot.activationLockApplied = true;
            }
            if (slot.activationTicksLeft < 0) slot.activationTicksLeft = ActivationDuration;
        }

        private void ReleaseActivationLock(DroneSlotState slot)
        {
            if (slot == null || !slot.activationLockApplied) return;
            if (slot.chassis != null && !slot.chassis.Destroyed) slot.chassis.SetForbidden(false, false);
            slot.activationLockApplied = false;
        }

        private void ActivateSlot(DroneSlotState slot)
        {
            Thing chassis = slot.chassis;
            if (chassis == null) return;
            string kindName = DroneChassisUtility.KindFor(chassis.def);
            IntVec3 spawnCell = IntVec3.Invalid;
            foreach (IntVec3 cell in GenAdj.CellsAdjacent8Way(this))
            {
                if (!cell.InBounds(Map) || !cell.Standable(Map) || Map.thingGrid.ThingAt<Pawn>(cell) != null) continue;
                spawnCell = cell;
                break;
            }
            if (!spawnCell.IsValid) spawnCell = InteractionCell;
            chassis.Destroy(DestroyMode.Vanish);
            Pawn drone = PawnGenerator.GeneratePawn(DefDatabase<PawnKindDef>.GetNamed(kindName), Faction.OfPlayer);
            GenSpawn.Spawn(drone, spawnCell, Map);
            CompDroneUnit unit = drone.GetComp<CompDroneUnit>();
            unit?.Bind(this);
            slot.chassis = null;
            slot.drone = drone;
            slot.activationTicksLeft = -1;
            slot.activationLockApplied = false;
            FleckMaker.ThrowMicroSparks(drone.DrawPos, Map);
            Messages.Message("EA_Drone_Commissioned".Translate(drone.LabelShort, LabelShort), drone, MessageTypeDefOf.PositiveEvent, false);
        }
    }

    public class Window_DroneControlCenter : Window
    {
        private readonly Building_DroneControlCenter center;
        private Thing selected;
        private Thing dragged;
        private Vector2 inventoryScroll;
        private Vector2 detailsScroll;
        public override Vector2 InitialSize => new Vector2(1120f, 720f);

        public Window_DroneControlCenter(Building_DroneControlCenter center)
        {
            this.center = center;
            doCloseX = true;
            doCloseButton = false;
            absorbInputAroundWindow = true;
            draggable = true;
            closeOnClickedOutside = false;
        }

        public override void DoWindowContents(Rect inRect)
        {
            if (center == null || center.Destroyed || !center.Spawned) { Close(); return; }
            Text.Font = GameFont.Medium;
            Widgets.Label(new Rect(0f, 0f, inRect.width - 40f, 34f), "EA_Drone_NetworkTitle".Translate(center.LabelShortCap));
            Text.Font = GameFont.Small;

            float detailWidth = 300f;
            Rect left = new Rect(0f, 42f, inRect.width - detailWidth - 14f, inRect.height - 42f);
            Rect right = new Rect(left.xMax + 14f, 42f, detailWidth, inRect.height - 42f);
            DrawSlots(new Rect(left.x, left.y, left.width, 112f));
            DrawInventory(new Rect(left.x, left.y + 124f, left.width, left.height - 124f));
            DrawDetails(right);
            DrawDraggedIcon();
        }

        private void DrawSlots(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Widgets.Label(new Rect(rect.x + 10f, rect.y + 5f, rect.width - 20f, 24f), "EA_Drone_NetworkSlots".Translate(center.SlotCapacity));
            float gap = 5f;
            int cells = Mathf.Max(center.SlotCapacity, center.UsedCapacity);
            float slotWidth = (rect.width - 20f - gap * (cells-1)) / cells;
            IReadOnlyList<DroneSlotState> slots = center.Slots;
            int visualCell = 0;
            HashSet<int> drawn = new HashSet<int>();
            for (int i = 0; i < slots.Count && visualCell < cells; i++)
            {
                if (slots[i].Empty) continue;
                int cost = Mathf.Clamp(SlotCapacityCost(slots[i]), 1, cells - visualCell);
                Rect slotRect = new Rect(rect.x + 10f + visualCell * (slotWidth + gap), rect.y + 33f, slotWidth * cost + gap * (cost - 1), 67f);
                DrawSlot(slotRect, slots[i], i);
                DrawCapacityDividers(slotRect, cost);
                drawn.Add(i);
                visualCell += cost;
            }
            for (int i = 0; i < slots.Count && visualCell < cells; i++)
            {
                if (drawn.Contains(i) || !slots[i].Empty) continue;
                Rect slotRect = new Rect(rect.x + 10f + visualCell * (slotWidth + gap), rect.y + 33f, slotWidth, 67f);
                DrawSlot(slotRect, slots[i], i);
                visualCell++;
            }
        }

        private static int SlotCapacityCost(DroneSlotState slot)
        {
            CompDroneUnit unit = slot.drone?.GetComp<CompDroneUnit>();
            if (unit != null) return unit.ControllerCapacityCost;
            return slot.chassis == null ? 1 : DroneChassisUtility.ControlCost(slot.chassis.def);
        }

        private static void DrawCapacityDividers(Rect rect, int capacity)
        {
            if (capacity <= 1) return;
            for (int i = 1; i < capacity; i++)
            {
                float x = rect.x + rect.width * i / capacity;
                Widgets.DrawLineVertical(x, rect.y + 5f, rect.height - 10f);
            }
        }

        private void DrawSlot(Rect rect, DroneSlotState slot, int index)
        {
            Widgets.DrawBoxSolid(rect, new Color(.10f, .12f, .13f, .96f));
            Widgets.DrawBox(rect, slot.Empty ? 1 : 2);
            Rect iconRect = rect.ContractedBy(6f);
            iconRect.height -= 13f;
            Thing display = (Thing)slot.drone ?? slot.chassis;
            if (display != null)
            {
                DrawThingPreview(iconRect, display, .92f);
                if (slot.chassis != null && slot.activationTicksLeft >= 0)
                {
                    float progress = 1f - slot.activationTicksLeft / (float)Building_DroneControlCenter.ActivationDuration;
                    Widgets.FillableBar(new Rect(rect.x + 4f, rect.yMax - 9f, rect.width - 8f, 5f), progress);
                }
            }
            else
            {
                GUI.color = new Color(.55f, .58f, .60f);
                Text.Anchor = TextAnchor.MiddleCenter;
                Widgets.Label(iconRect, (index + 1).ToString());
                Text.Anchor = TextAnchor.UpperLeft;
                GUI.color = Color.white;
            }

            Event ev = Event.current;
            if (ev.type == EventType.MouseUp && ev.button == 0 && rect.Contains(ev.mousePosition) && dragged != null)
            {
                if (center.QueueChassis(dragged, index)) selected = dragged;
                dragged = null;
                ev.Use();
            }
            else if (ev.type == EventType.MouseDown && rect.Contains(ev.mousePosition))
            {
                if (ev.button == 0 && display != null) { selected = display; ev.Use(); }
                else if (ev.button == 1 && slot.chassis != null) { center.CancelPendingSlot(index); if (selected == slot.chassis) selected = null; ev.Use(); }
            }
            TooltipHandler.TipRegion(rect, slot.drone != null ? slot.drone.LabelCap : slot.chassis != null ? "EA_Drone_SlotPending".Translate(slot.chassis.LabelCap) : "EA_Drone_SlotEmpty".Translate(index + 1));
        }

        private void DrawInventory(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            Widgets.Label(new Rect(rect.x + 10f, rect.y + 6f, rect.width - 20f, 24f), "EA_Drone_ChassisInventory".Translate());
            List<Thing> available = AvailableChassis().ToList();
            float cardWidth = 116f;
            float cardHeight = 102f;
            int columns = Mathf.Max(1, Mathf.FloorToInt((rect.width - 20f) / cardWidth));
            float viewHeight = Mathf.Max(rect.height - 38f, Mathf.CeilToInt(available.Count / (float)columns) * cardHeight + 8f);
            Rect outRect = new Rect(rect.x + 8f, rect.y + 34f, rect.width - 16f, rect.height - 42f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 16f, viewHeight);
            Widgets.BeginScrollView(outRect, ref inventoryScroll, viewRect);
            if (available.Count == 0)
            {
                GUI.color = Color.gray;
                Widgets.Label(new Rect(8f, 8f, viewRect.width - 16f, 50f), "EA_Drone_NoAvailableChassis".Translate());
                GUI.color = Color.white;
            }
            for (int i = 0; i < available.Count; i++)
            {
                Thing thing = available[i];
                int row = i / columns;
                int col = i % columns;
                Rect card = new Rect(col * cardWidth + 4f, row * cardHeight + 4f, cardWidth - 8f, cardHeight - 8f);
                Widgets.DrawBoxSolid(card, selected == thing ? new Color(.20f, .30f, .32f) : new Color(.11f, .13f, .14f));
                Widgets.DrawBox(card);
                Widgets.DrawTextureFitted(new Rect(card.x + 20f, card.y + 5f, card.width - 40f, 58f), thing.def.uiIcon, .95f);
                Text.Anchor = TextAnchor.UpperCenter;
                Text.Font = GameFont.Tiny;
                Widgets.Label(new Rect(card.x + 4f, card.y + 66f, card.width - 8f, 28f), thing.LabelCap);
                Text.Font = GameFont.Small;
                Text.Anchor = TextAnchor.UpperLeft;
                Event ev = Event.current;
                if (ev.type == EventType.MouseDown && ev.button == 0 && card.Contains(ev.mousePosition))
                {
                    selected = thing;
                    dragged = thing;
                    ev.Use();
                }
                TooltipHandler.TipRegion(card, "EA_Drone_DragHint".Translate());
            }
            Widgets.EndScrollView();
        }

        private IEnumerable<Thing> AvailableChassis()
        {
            foreach (string defName in DroneChassisUtility.ChassisDefNames)
            {
                ThingDef def = DefDatabase<ThingDef>.GetNamed(defName);
                foreach (Thing thing in center.Map.listerThings.ThingsOfDef(def))
                    if (thing.Spawned && thing.TryGetComp<CompCorporateSeal>()?.Locked != true && !thing.IsForbidden(Faction.OfPlayer) && !center.IsQueued(thing)) yield return thing;
            }
        }

        private void DrawDetails(Rect rect)
        {
            Widgets.DrawMenuSection(rect);
            if (selected == null || selected.Destroyed)
            {
                Widgets.Label(new Rect(rect.x + 10f, rect.y + 7f, rect.width - 20f, 24f), "EA_Drone_Details".Translate());
                GUI.color = Color.gray;
                Widgets.Label(new Rect(rect.x + 12f, rect.y + 40f, rect.width - 24f, 80f), "EA_Drone_SelectForDetails".Translate());
                GUI.color = Color.white;
                return;
            }
            Rect outRect = rect.ContractedBy(5f);
            Rect viewRect = new Rect(0f, 0f, outRect.width - 18f, 1100f);
            Widgets.BeginScrollView(outRect, ref detailsScroll, viewRect);
            DrawDetailsContent(viewRect);
            Widgets.EndScrollView();
        }

        private void DrawDetailsContent(Rect rect)
        {
            Widgets.Label(new Rect(rect.x + 5f, rect.y + 2f, rect.width - 10f, 24f), "EA_Drone_Details".Translate());
            DrawThingPreview(new Rect(rect.x + 42f, rect.y + 30f, rect.width - 84f, 175f), selected, .95f);
            Text.Font = GameFont.Medium;
            Text.Anchor = TextAnchor.UpperCenter;
            Widgets.Label(new Rect(rect.x + 8f, rect.y + 207f, rect.width - 16f, 30f), selected.LabelCap);
            Text.Anchor = TextAnchor.UpperLeft;
            Text.Font = GameFont.Small;
            float y = rect.y + 245f;
            Pawn pawn = selected as Pawn;
            ThingDef statDef = pawn?.def ?? DroneRaceForChassis(selected.def);
            if (statDef != null)
            {
                y = DetailLine(rect, y, "EA_Drone_StatMoveSpeed".Translate(), statDef.GetStatValueAbstract(StatDefOf.MoveSpeed).ToString("0.0"));
                y = DetailLine(rect, y, "EA_Drone_StatSharpArmor".Translate(), statDef.GetStatValueAbstract(StatDefOf.ArmorRating_Sharp).ToStringPercent());
                y = DetailLine(rect, y, "EA_Drone_StatBluntArmor".Translate(), statDef.GetStatValueAbstract(StatDefOf.ArmorRating_Blunt).ToStringPercent());
                y = DetailLine(rect, y, "Mass".Translate(), selected.GetStatValue(StatDefOf.Mass).ToString("0.0") + " kg");
            }
            Widgets.Label(new Rect(rect.x + 12f, y + 8f, rect.width - 24f, 24f), "EA_Drone_ProgramModules".Translate());
            y += 36f;
            CompDroneUnit unit = pawn?.GetComp<CompDroneUnit>();
            CompProperties_DroneUnit props = statDef?.GetCompProperties<CompProperties_DroneUnit>();
            int slotCount = unit?.SlotCount ?? props?.programSlots ?? 2;
            for (int i = 0; i < slotCount; i++)
            {
                int smallSlots = props?.smallProgramSlots >= 0 ? props.smallProgramSlots : Mathf.Max(0, (props?.programSlots ?? 2) - (props?.mediumProgramSlots ?? 0) - (props?.largeProgramSlots ?? 0));
                bool largeSlot = unit?.IsLargeSlot(i) ?? (props != null && i >= smallSlots + props.mediumProgramSlots);
                bool mediumSlot = unit?.IsMediumSlot(i) ?? (props != null && i >= smallSlots && i < smallSlots + props.mediumProgramSlots);
                Rect module = new Rect(rect.x + 12f, y, rect.width - 24f, 52f);
                Widgets.DrawBoxSolid(module, largeSlot ? new Color(.16f, .10f, .20f) : mediumSlot ? new Color(.18f, .15f, .09f) : new Color(.09f, .11f, .12f));
                Widgets.DrawBox(module, largeSlot ? 4 : mediumSlot ? 3 : 1);
                DroneProgramDef program = unit?.ProgramAt(i);
                string slotKey = i >= slotCount - (props?.titanProgramSlots ?? 0) ? "EA_TitanSlot" : largeSlot ? "EA_Drone_LargeProgramSlot" : mediumSlot ? "EA_Drone_MediumProgramSlot" : "EA_Drone_ProgramSlot";
                Widgets.Label(module.ContractedBy(8f), slotKey.Translate(i + 1, program?.LabelCap ?? "EA_Drone_ProgramEmpty".Translate()));
                y += 60f;
            }
            GUI.color = new Color(.70f, .75f, .78f);
            Widgets.Label(new Rect(rect.x + 12f, y + 8f, rect.width - 24f, 90f), selected.def.description);
            GUI.color = Color.white;
        }

        private static ThingDef DroneRaceForChassis(ThingDef chassis)
        {
            string raceName = DroneChassisUtility.RaceFor(chassis);
            return raceName.NullOrEmpty() ? null : DefDatabase<ThingDef>.GetNamedSilentFail(raceName);
        }

        private static float DetailLine(Rect rect, float y, string label, string value)
        {
            Widgets.Label(new Rect(rect.x + 12f, y, rect.width - 24f, 23f), label);
            Text.Anchor = TextAnchor.UpperRight;
            Widgets.Label(new Rect(rect.x + 12f, y, rect.width - 24f, 23f), value);
            Text.Anchor = TextAnchor.UpperLeft;
            return y + 25f;
        }

        private void DrawDraggedIcon()
        {
            if (dragged == null) return;
            Vector2 mouse = Event.current.mousePosition;
            GUI.color = new Color(1f, 1f, 1f, .82f);
            Widgets.DrawTextureFitted(new Rect(mouse.x - 30f, mouse.y - 30f, 60f, 60f), dragged.def.uiIcon, .95f);
            GUI.color = Color.white;
            if (Event.current.type == EventType.MouseUp) dragged = null;
        }

        private static void DrawThingPreview(Rect rect, Thing thing, float scale)
        {
            Pawn pawn = thing as Pawn;
            if (pawn != null)
            {
                Texture portrait = PortraitsCache.Get(pawn, rect.size, Rot4.South, default(Vector3), 1f, true, true, true, true);
                GUI.DrawTexture(rect, portrait, ScaleMode.ScaleToFit, true);
            }
            else Widgets.DrawTextureFitted(rect, thing.def.uiIcon ?? BaseContent.BadTex, scale);
        }
    }

    public class WorkGiver_DroneActivationHaul : WorkGiver_Scanner
    {
        public override ThingRequest PotentialWorkThingRequest => ThingRequest.ForGroup(ThingRequestGroup.BuildingArtificial);
        public override PathEndMode PathEndMode => PathEndMode.InteractionCell;
        public override bool HasJobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Building_DroneControlCenter center = t as Building_DroneControlCenter;
            return center != null && center.Faction == pawn.Faction && !center.IsForbidden(pawn) && center.TryGetHaulRequest(pawn, out _, out _);
        }
        public override Job JobOnThing(Pawn pawn, Thing t, bool forced = false)
        {
            Building_DroneControlCenter center = (Building_DroneControlCenter)t;
            if (!center.TryGetHaulRequest(pawn, out Thing chassis, out IntVec3 cell)) return null;
            Job job = JobMaker.MakeJob(DroneDefOf.HaulChassis, chassis, center, cell);
            job.count = 1;
            return job;
        }
    }

    public class JobDriver_HaulDroneChassis : JobDriver
    {
        private Thing Chassis => TargetThingA;
        private Building_DroneControlCenter Center => TargetThingB as Building_DroneControlCenter;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(Chassis, job, 1, 1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOnDestroyedOrNull(TargetIndex.B);
            this.FailOn(() => Center == null || !Center.IsQueued(Chassis));
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.ClosestTouch);
            yield return Toils_Haul.StartCarryThing(TargetIndex.A, false, true);
            Toil carry = Toils_Haul.CarryHauledThingToCell(TargetIndex.C);
            yield return carry;
            yield return Toils_Haul.PlaceHauledThingInCell(TargetIndex.C, carry, true);
            yield return Toils_General.Do(delegate
            {
                Center?.NotifyChassisDelivered(Chassis);
            });
        }
    }

    public class CompProperties_DroneControlConsole : CompProperties
    {
        public CompProperties_DroneControlConsole() { compClass = typeof(CompDroneControlConsole); }
    }

    public class CompDroneControlConsole : ThingComp
    {
        public override IEnumerable<FloatMenuOption> CompFloatMenuOptions(Pawn pawn)
        {
            Building_DroneControlCenter center = parent as Building_DroneControlCenter;
            if (center == null || center.Faction != pawn.Faction) yield break;
            if (!center.Powered) { yield return new FloatMenuOption("CannotUseNoPower".Translate(), null); yield break; }
            if (!pawn.CanReach(center.InteractionCell, PathEndMode.OnCell, Danger.Deadly)) { yield return new FloatMenuOption("NoPath".Translate(), null); yield break; }
            yield return new FloatMenuOption("EA_Drone_OperateCenter".Translate(center.LabelShort), delegate
            {
                Job job = JobMaker.MakeJob(DroneDefOf.OperateCenter, center);
                job.playerForced = true;
                pawn.jobs.TryTakeOrderedJob(job, JobTag.Misc);
            });
        }
    }

    public class JobDriver_OperateDroneControlCenter : JobDriver
    {
        private Building_DroneControlCenter Center => TargetThingA as Building_DroneControlCenter;
        public override bool TryMakePreToilReservations(bool errorOnFailed) => pawn.Reserve(TargetA, job, 1, -1, null, errorOnFailed);
        protected override IEnumerable<Toil> MakeNewToils()
        {
            this.FailOnDestroyedOrNull(TargetIndex.A);
            this.FailOn(() => Center == null || !Center.Powered);
            yield return Toils_Goto.GotoThing(TargetIndex.A, PathEndMode.InteractionCell);
            Toil operate = ToilMaker.MakeToil("OperateDroneControlCenter");
            operate.defaultCompleteMode = ToilCompleteMode.Never;
            operate.tickAction = delegate
            {
                Center.NotifyOperator(pawn);
                pawn.skills?.Learn(SkillDefOf.Intellectual, .015f);
                pawn.rotationTracker.FaceCell(Center.Position);
            };
            yield return operate;
        }
    }

    public class Building_DroneProgrammingCenter : Building_WorkTable
    {
        private Pawn requestedDrone;
        private Thing requestedModule;
        private int requestedSlot = -1;
        private bool removalOnly;
        public bool Powered => GetComp<CompPowerTrader>()?.PowerOn ?? true;
        public bool HasProgrammingRequest => requestedDrone != null && requestedSlot >= 0;
        public IntVec3 ProgrammingCell => Position;
        public bool RequestedDroneReady => HasProgrammingRequest && requestedDrone != null && requestedDrone.Spawned && requestedDrone.Map == Map &&
                                           requestedDrone.Position == ProgrammingCell && requestedDrone.CurJobDef == DroneDefOf.EA_DroneAwaitProgramming &&
                                           requestedDrone.CurJob?.targetA.Thing == this;

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_References.Look(ref requestedDrone, "eaRequestedDrone");
            Scribe_References.Look(ref requestedModule, "eaRequestedModule");
            Scribe_Values.Look(ref requestedSlot, "eaRequestedProgramSlot", -1);
            Scribe_Values.Look(ref removalOnly, "eaRequestedProgramRemoval");
        }

        protected override void Tick()
        {
            base.Tick();
            if (!HasProgrammingRequest) return;
            if (requestedDrone.Destroyed || requestedDrone.Dead || requestedDrone.Map != Map || (!removalOnly && (requestedModule == null || requestedModule.Destroyed)))
            {
                CancelProgrammingRequest();
                return;
            }
            if (Find.TickManager.TicksGame % 60 == thingIDNumber % 60 && !requestedDrone.Downed)
            {
                EnsureDroneAtProgrammingCradle();
                if (RequestedDroneReady)
                {
                    FleckMaker.ThrowMicroSparks(requestedDrone.DrawPos, Map);
                    if (Find.TickManager.TicksGame % 180 < 60) FleckMaker.ThrowLightningGlow(requestedDrone.DrawPos, Map, 0.45f);
                }
            }
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos()) yield return gizmo;
            Command_Action inspect = new Command_Action
            {
                defaultLabel = "EA_Drone_InspectPrograms".Translate(),
                defaultDesc = "EA_Drone_InspectProgramsDesc".Translate(),
                icon = TexButton.Info,
                action = OpenDroneList
            };
            if (!Powered) inspect.Disable("NoPower".Translate());
            yield return inspect;
            if (HasProgrammingRequest)
            {
                yield return new Command_Action
                {
                    defaultLabel = "EA_Drone_CancelProgramming".Translate(),
                    defaultDesc = "EA_Drone_CancelProgrammingDesc".Translate(),
                    icon = TexCommand.ClearPrioritizedWork,
                    action = CancelProgrammingRequest
                };
            }
        }

        private void OpenDroneList()
        {
            List<Pawn> drones = Map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == Faction.OfPlayer && p.GetComp<CompDroneUnit>()?.IsMicro == false).ToList();
            if (drones.Count == 0) { Messages.Message("EA_Drone_NoDronesForProgramming".Translate(), this, MessageTypeDefOf.RejectInput, false); return; }
            List<FloatMenuOption> options = drones.Select(drone => new FloatMenuOption(drone.LabelShortCap, delegate { Find.WindowStack.Add(new Window_DroneProgramming(this, drone)); })).ToList();
            Find.WindowStack.Add(new FloatMenu(options));
        }

        public IEnumerable<Thing> AvailableModules()
        {
            foreach (ThingDef def in DefDatabase<ThingDef>.AllDefs.Where(d => d.GetCompProperties<CompProperties_DroneProgramModule>() != null))
                foreach (Thing thing in Map.listerThings.ThingsOfDef(def))
                    if (thing.Spawned && !thing.Destroyed && !thing.IsForbidden(Faction.OfPlayer) && thing != requestedModule) yield return thing;
        }

        public bool RequestInstall(Pawn drone, Thing module, int slot, out string reason)
        {
            reason = null;
            if (HasProgrammingRequest) { reason = "EA_Drone_ProgrammingBusy".Translate(); return false; }
            CompDroneUnit unit = drone?.GetComp<CompDroneUnit>();
            DroneProgramDef program = module?.TryGetComp<CompDroneProgramModule>()?.Program;
            if (unit == null || program == null || drone.Map != Map) { reason = "EA_Drone_InvalidProgram".Translate(); return false; }
            if (!unit.CanInstall(program, slot, out reason)) return false;
            unit.SetHighFlight(false, false);
            requestedDrone = drone;
            requestedModule = module;
            requestedSlot = slot;
            removalOnly = false;
            EnsureDroneAtProgrammingCradle();
            Messages.Message("EA_Drone_ProgrammingQueued".Translate(drone.LabelShort, program.LabelCap), drone, MessageTypeDefOf.TaskCompletion, false);
            return true;
        }

        public bool RequestRemoval(Pawn drone, int slot, out string reason)
        {
            reason = null;
            if (HasProgrammingRequest) { reason = "EA_Drone_ProgrammingBusy".Translate(); return false; }
            CompDroneUnit unit = drone?.GetComp<CompDroneUnit>();
            if (unit == null || unit.ProgramAt(slot) == null) { reason = "EA_Drone_EmptySlot".Translate(); return false; }
            unit.SetHighFlight(false, false);
            requestedDrone = drone;
            requestedModule = null;
            requestedSlot = slot;
            removalOnly = true;
            EnsureDroneAtProgrammingCradle();
            Messages.Message("EA_Drone_ProgrammingRemovalQueued".Translate(drone.LabelShort), drone, MessageTypeDefOf.TaskCompletion, false);
            return true;
        }

        public bool TryGetProgrammingRequest(Pawn worker, out Pawn drone, out Thing module)
        {
            drone = requestedDrone;
            module = requestedModule;
            if (!HasProgrammingRequest || !Powered || drone == null) return false;
            if (!worker.CanReserveAndReach(this, PathEndMode.InteractionCell, Danger.Some)) return false;
            if (!removalOnly && (module == null || !worker.CanReserveAndReach(module, PathEndMode.ClosestTouch, Danger.Some))) return false;
            return true;
        }

        public void NotifyProgrammingModuleCarried(Thing carriedModule)
        {
            if (removalOnly || carriedModule == null || carriedModule.Destroyed) return;
            DroneProgramDef carriedProgram = carriedModule.TryGetComp<CompDroneProgramModule>()?.Program;
            DroneProgramDef requestedProgram = requestedModule?.TryGetComp<CompDroneProgramModule>()?.Program;
            if (carriedProgram != null && carriedProgram == requestedProgram) requestedModule = carriedModule;
        }

        public bool IsRequestedDrone(Pawn drone) => HasProgrammingRequest && requestedDrone == drone;

        private void EnsureDroneAtProgrammingCradle()
        {
            if (!HasProgrammingRequest || requestedDrone == null || !requestedDrone.Spawned || requestedDrone.Downed || requestedDrone.Map != Map) return;
            if (requestedDrone.CurJobDef == DroneDefOf.EA_DroneAwaitProgramming && requestedDrone.CurJob?.targetA.Thing == this) return;
            if (!requestedDrone.CanReach(ProgrammingCell, PathEndMode.OnCell, Danger.Deadly)) return;
            Job service = JobMaker.MakeJob(DroneDefOf.EA_DroneAwaitProgramming, this, ProgrammingCell);
            service.playerForced = true;
            service.expiryInterval = 5000;
            requestedDrone.jobs.TryTakeOrderedJob(service, JobTag.Misc);
        }

        public bool CompleteProgramming()
        {
            if (!HasProgrammingRequest || requestedDrone == null || !RequestedDroneReady) return false;
            CompDroneUnit unit = requestedDrone.GetComp<CompDroneUnit>();
            DroneProgramDef incoming = removalOnly ? null : requestedModule?.TryGetComp<CompDroneProgramModule>()?.Program;
            if (unit == null || (!removalOnly && incoming == null)) { CancelProgrammingRequest(); return false; }
            if (!removalOnly && !unit.CanInstall(incoming, requestedSlot, out _)) { CancelProgrammingRequest(); return false; }
            int completedSlot = requestedSlot;
            DroneProgramDef old = unit.ReplaceProgram(requestedSlot, incoming);
            if (!removalOnly) requestedModule?.Destroy(DestroyMode.Vanish);
            if (old?.moduleDef != null)
            {
                Thing returned = ThingMaker.MakeThing(old.moduleDef);
                GenPlace.TryPlaceThing(returned, InteractionCell, Map, ThingPlaceMode.Near);
            }
            requestedDrone.Drawer?.renderer?.SetAllGraphicsDirty();
            FleckMaker.ThrowMicroSparks(requestedDrone.DrawPos, Map);
            TaggedString resultMessage = incoming == null
                ? "EA_Drone_ProgramRemoved".Translate(requestedDrone.LabelShort, old?.LabelCap.ToString() ?? string.Empty)
                : "EA_Drone_ProgramInstalled".Translate(requestedDrone.LabelShort, incoming.LabelCap);
            Messages.Message(resultMessage, requestedDrone, MessageTypeDefOf.PositiveEvent, false);
            bool installed = unit.ProgramAt(completedSlot) == incoming;
            ClearProgrammingRequest();
            return installed;
        }

        public void CancelProgrammingRequest() => ClearProgrammingRequest();
        private void ClearProgrammingRequest()
        {
            Pawn releasedDrone = requestedDrone;
            requestedDrone = null;
            requestedModule = null;
            requestedSlot = -1;
            removalOnly = false;
            if (releasedDrone != null && !releasedDrone.Destroyed && releasedDrone.CurJobDef == DroneDefOf.EA_DroneAwaitProgramming)
                releasedDrone.jobs.EndCurrentJob(JobCondition.Succeeded);
        }
    }

    public class ThinkNode_JobGiver_DroneIdle : ThinkNode_JobGiver
    {
        protected override Job TryGiveJob(Pawn pawn)
        {
            CompDroneUnit unit = pawn.GetComp<CompDroneUnit>();
            if (pawn.Drafted)
            {
                Job draftedWait = JobMaker.MakeJob(JobDefOf.Wait);
                draftedWait.expiryInterval = 600;
                return draftedWait;
            }
            if (unit?.Linked == true && unit.Controller.Spawned && unit.Controller.Map == pawn.Map)
            {
                IntVec3 center = unit.Controller.Position;
                Area idleArea = unit.AssignedArea ?? pawn.Map.areaManager.Home;
                if (idleArea != null && idleArea.TrueCount > 0)
                {
                    if (!idleArea[pawn.Position])
                    {
                        IntVec3 nearest = idleArea.ActiveCells.Where(c => pawn.CanReach(c, PathEndMode.OnCell, Danger.Some)).OrderBy(c => c.DistanceToSquared(pawn.Position)).DefaultIfEmpty(IntVec3.Invalid).First();
                        if (nearest.IsValid) return JobMaker.MakeJob(JobDefOf.Goto, nearest);
                    }
                    IntVec3 idleCell = idleArea.ActiveCells.Where(c => c.InBounds(pawn.Map) && pawn.CanReach(c, PathEndMode.OnCell, Danger.Some)).InRandomOrder().Take(40).OrderBy(c => c.DistanceToSquared(pawn.Position)).DefaultIfEmpty(IntVec3.Invalid).First();
                    if (idleCell.IsValid && idleCell != pawn.Position)
                    {
                        Job patrol = JobMaker.MakeJob(JobDefOf.Goto, idleCell);
                        patrol.expiryInterval = 1200;
                        return patrol;
                    }
                }
                else if (pawn.Position.DistanceTo(center) > 7f || Rand.Chance(0.32f))
                {
                    IntVec3 parking = CellFinder.RandomClosewalkCellNear(center, pawn.Map, 5);
                    if (parking.IsValid && parking != pawn.Position)
                    {
                        Job returnJob = JobMaker.MakeJob(JobDefOf.Goto, parking);
                        returnJob.expiryInterval = 1200;
                        return returnJob;
                    }
                }
            }
            Job job = JobMaker.MakeJob(JobDefOf.Wait);
            job.expiryInterval = Rand.RangeInclusive(180, 420);
            return job;
        }
    }

    [DefOf]
    public static class DroneDefOf
    {
        public static JobDef EA_OperateDroneControlCenter;
        public static JobDef EA_HaulDroneChassis;
        public static JobDef EA_ProgramDrone;
        public static JobDef EA_DroneAwaitProgramming;
        public static JobDef EA_DroneGuardAttack;
        public static JobDef OperateCenter => EA_OperateDroneControlCenter;
        public static JobDef HaulChassis => EA_HaulDroneChassis;
        static DroneDefOf() { DefOfHelper.EnsureInitializedInCtor(typeof(DroneDefOf)); }
    }
}





