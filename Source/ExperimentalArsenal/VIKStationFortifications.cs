using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using RimWorld;
using RimWorld.Planet;
using Verse;
using Verse.AI.Group;

namespace ExperimentalArsenal
{
    [HarmonyPatch(typeof(MapGenerator), nameof(MapGenerator.GenerateMap))]
    public static class Patch_VIKStationFortifications
    {
        public static void Postfix(MapParent parent, Map __result)
        {
            if (__result == null || !(parent is Settlement) || parent.Faction?.def?.defName != "EA_VIKFaction") return;
            try { VIKStationFortifier.Generate(__result, parent.Faction); }
            catch (Exception ex) { Log.Error("Experimental Arsenal: failed to generate MEC engineering station: " + ex); }
        }
    }

    public static class VIKStationFortifier
    {
        [ThreadStatic]
        private static HashSet<IntVec3> generatedCableCells;

        private static ThingDef D(string name) => DefDatabase<ThingDef>.GetNamedSilentFail(name);
        private static TerrainDef T(string name) => DefDatabase<TerrainDef>.GetNamedSilentFail(name);
        private static ThingDef Wall => D("EA_MECCompositeWall") ?? ThingDefOf.Wall;
        private static ThingDef PerimeterWall => D("EA_MECPerimeterWall") ?? Wall;
        private static ThingDef TechnicalWall => D("EA_MECTechnicalWall") ?? Wall;
        private static ThingDef Door => D("EA_MECSealedDoor") ?? D("Door");
        private static ThingDef ArmoredDoor => D("EA_MECArmoredBulkhead") ?? Door;
        private static ThingDef SupportColumn => D("EA_MECCompositeColumn") ?? D("Column");
        private static ThingDef Plasteel => ThingDefOf.Plasteel;
        private static ThingDef Steel => ThingDefOf.Steel;
        private static ThingDef Conduit => D("PowerConduit");

        public static void Generate(Map map, Faction faction)
        {
            IntVec3 center = map.Center;
            center.x = Math.Max(52, Math.Min(map.Size.x - 53, center.x));
            center.z = Math.Max(46, Math.Min(map.Size.z - 47, center.z));
            CellRect perimeter = new CellRect(center.x - 42, center.z - 36, 85, 73);
            CellRect clearRect = perimeter.ExpandedBy(6);
            generatedCableCells = new HashSet<IntVec3>();
            List<Pawn> evacuated = PrepareSite(map, faction, clearRect, perimeter, center);

            int seed = Gen.HashCombineInt(map.Tile.GetHashCode(), 0x56494B37);
            Rand.PushState(seed);
            try
            {
                CellRect dormitory=new CellRect(center.x-12,center.z+10,25,15);
                CellRect droneWorks=new CellRect(center.x-28,center.z-12,19,25);
                CellRect powerSector=new CellRect(center.x+10,center.z-12,19,25);
                CellRect farmKitchen=new CellRect(center.x-12,center.z-24,25,15);
                PrepareGround(map, perimeter, center);
                BuildPerimeter(map, faction, perimeter);
                BuildCommandCenter(map, faction, center);
                BuildDormitory(map,faction,dormitory,Rand.Range(0,3));
                BuildDroneWorks(map,faction,droneWorks,Rand.Range(0,3));
                Fleet.Loot(map, droneWorks.CenterCell);
                BuildPowerSector(map,faction,powerSector,Rand.Range(0,2));
                BuildFarmKitchen(map,faction,farmKitchen,Rand.Range(0,3));
                DecorateCourtyard(map,faction,perimeter,center);
                BuildPowerNetwork(map, faction, center);
                FinishRoofs(map,faction,center,new[]{dormitory,droneWorks,powerSector,farmKitchen});
                BuildDefences(map, faction, perimeter);
                ValidateConnections(map,faction,perimeter,center,dormitory,droneWorks,powerSector,farmKitchen);
                ValidateInfrastructure(map,faction,perimeter,center,dormitory,droneWorks,powerSector,farmKitchen);
                ReinforceGarrison(map, faction, center);
            }
            finally { Rand.PopState(); generatedCableCells = null; }
            ReturnPersonnel(evacuated, map, center);
        }

        private static List<Pawn> PrepareSite(Map map, Faction faction, CellRect clear, CellRect perimeter, IntVec3 center)
        {
            List<Pawn> personnel = map.mapPawns.AllPawnsSpawned.Where(p => p.Faction == faction && clear.Contains(p.Position)).ToList();
            IntVec3 stagingAnchor = new IntVec3(Math.Min(map.Size.x - 8, clear.maxX + 4), 0, center.z);
            foreach (Pawn pawn in personnel)
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(stagingAnchor, map, 6);
                pawn.pather?.StopDead(); pawn.Position = cell; pawn.Notify_Teleported(false, false);
            }

            // Remove the old roof before destroying any wall or column.  Destroying the
            // holders first schedules vanilla roof-collapse events which can otherwise
            // land on top of the newly generated station several ticks later.
            foreach (IntVec3 cell in clear)
                if (cell.InBounds(map)) map.roofGrid.SetRoof(cell, null);

            RelocateSteamGeysers(map,clear,center);

            List<Thing> remove = map.listerThings.AllThings
                .Where(t => t.Spawned && !(t is Pawn) && t.def.destroyable && clear.Contains(t.Position)).ToList();
            for (int i = remove.Count - 1; i >= 0; i--) if (!remove[i].Destroyed) remove[i].Destroy(DestroyMode.Vanish);

            // Clear debris created by modded buildings while they were being removed.
            remove = map.listerThings.AllThings
                .Where(t => t.Spawned && !(t is Pawn) && t.def.destroyable && clear.Contains(t.Position)).ToList();
            for (int i = remove.Count - 1; i >= 0; i--) if (!remove[i].Destroyed) remove[i].Destroy(DestroyMode.Vanish);

            foreach (IntVec3 cell in clear)
            {
                if (!cell.InBounds(map)) continue;
                map.terrainGrid.RemoveTempTerrain(cell, false, false);
                int layers=0;
                while(map.terrainGrid.CanRemoveTopLayerAt(cell) && layers++<4) map.terrainGrid.RemoveTopLayer(cell, false);
                map.terrainGrid.SetTerrain(cell, T("Concrete") ?? TerrainDefOf.Sand);
                map.snowGrid.SetDepth(cell, 0f);
            }
            return personnel;
        }

        private static void RelocateSteamGeysers(Map map,CellRect clear,IntVec3 center)
        {
            List<Thing> geysers=map.listerThings.AllThings
                .Where(t=>t.Spawned && clear.Contains(t.Position) && t.def.defName=="SteamGeyser").ToList();
            HashSet<IntVec3> reserved=new HashSet<IntVec3>();
            foreach(Thing geyser in geysers)
            {
                IntVec3 target=IntVec3.Invalid;
                foreach(IntVec3 candidate in map.AllCells
                    .Where(c=>!clear.Contains(c) && c.DistanceToSquared(center)>55*55)
                    .OrderBy(c=>c.DistanceToSquared(center)))
                {
                    if(reserved.Contains(candidate) || candidate.GetEdifice(map)!=null)continue;
                    TerrainDef terrain=map.terrainGrid.TerrainAt(candidate);
                    if(terrain==null || terrain.IsWater || !terrain.affordances.Contains(TerrainAffordanceDefOf.Heavy))continue;
                    if(candidate.GetThingList(map).Any(t=>t.def.category==ThingCategory.Building))continue;
                    target=candidate;break;
                }
                if(!target.IsValid)continue;
                geyser.DeSpawn();
                GenSpawn.Spawn(geyser,target,map,WipeMode.Vanish);
                reserved.Add(target);
            }
        }

        private static void ReturnPersonnel(List<Pawn> pawns, Map map, IntVec3 center)
        {
            foreach (Pawn pawn in pawns.Where(p => p.Spawned && !p.Dead))
            {
                IntVec3 cell = CellFinder.RandomClosewalkCellNear(center, map, 11);
                pawn.pather?.StopDead(); pawn.Position = cell; pawn.Notify_Teleported(false, false);
            }
        }

        private static void PrepareGround(Map map, CellRect r, IntVec3 c)
        {
            TerrainDef concrete=T("Concrete"), paved=T("PavedTile"), metal=T("MetalTile");
            foreach (IntVec3 cell in r)
            {
                if (!cell.InBounds(map)) continue;
                bool avenue=Math.Abs(cell.x-c.x)<=2 || Math.Abs(cell.z-c.z)<=2;
                bool service=cell.x==r.minX+6 || cell.x==r.maxX-6 || cell.z==r.minZ+6 || cell.z==r.maxZ-6;
                map.terrainGrid.SetTerrain(cell, avenue ? (metal ?? paved) : service ? (paved ?? concrete) : concrete);
            }
        }

        private static bool Gate(IntVec3 c, CellRect r)
        {
            return ((c.z==r.minZ || c.z==r.maxZ) && Math.Abs(c.x-r.CenterCell.x)<=1)
                || ((c.x==r.minX || c.x==r.maxX) && Math.Abs(c.z-r.CenterCell.z)<=1);
        }

        private static void BuildPerimeter(Map map, Faction faction, CellRect r)
        {
            foreach (IntVec3 c in r.EdgeCells) B(Gate(c,r)?ArmoredDoor:PerimeterWall,null,c,map,faction);
            CellRect inner=r.ContractedBy(2);
            foreach(IntVec3 c in inner.EdgeCells)
            {
                if(Math.Abs(c.x-r.CenterCell.x)<=5 || Math.Abs(c.z-r.CenterCell.z)<=5) continue;
                B(PerimeterWall,null,c,map,faction);
            }
            // Armored checkpoint blocks around every entrance.
            int mx=r.CenterCell.x,mz=r.CenterCell.z;
            foreach(IntVec3 c in new[]{new IntVec3(mx-5,0,r.minZ+3),new IntVec3(mx+5,0,r.minZ+3),new IntVec3(mx-5,0,r.maxZ-3),new IntVec3(mx+5,0,r.maxZ-3),new IntVec3(r.minX+3,0,mz-5),new IntVec3(r.minX+3,0,mz+5),new IntVec3(r.maxX-3,0,mz-5),new IntVec3(r.maxX-3,0,mz+5)})
                B(D("Barricade"),Steel,c,map,faction);
        }

        private static bool InOctagon(IntVec3 p, IntVec3 c)
        {
            int x=Math.Abs(p.x-c.x),z=Math.Abs(p.z-c.z);
            return x<=9 && z<=9 && x+z<=15;
        }

        private static void BuildCommandCenter(Map map,Faction faction,IntVec3 c)
        {
            TerrainDef sterile=T("SterileTile");
            for(int x=c.x-9;x<=c.x+9;x++) for(int z=c.z-9;z<=c.z+9;z++)
            {
                IntVec3 p=new IntVec3(x,0,z); if(!InOctagon(p,c)) continue;
                map.terrainGrid.SetTerrain(p,sterile);
                bool edge=GenAdj.CardinalDirections.Any(d=>!InOctagon(p+d,c));
                bool door=(x==c.x && Math.Abs(z-c.z)==9)||(z==c.z && Math.Abs(x-c.x)==9);
                if(edge) B(door?ArmoredDoor:PerimeterWall,null,p,map,faction);
            }
            foreach(IntVec3 p in new[]{c+new IntVec3(-4,0,-5),c+new IntVec3(4,0,-5),c+new IntVec3(-4,0,5),c+new IntVec3(4,0,5)})
                Exact(SupportColumn,p,Rot4.North,map,faction);
            Exact(D("EA_DroneControlCenter"),c+new IntVec3(-4,0,3),Rot4.North,map,faction);
            Exact(D("EA_DroneProgrammingCenter"),c+new IntVec3(4,0,3),Rot4.North,map,faction);
            Exact(D("EA_MECAccessTerminal") ?? D("CommsConsole"),c+new IntVec3(0,0,-4),Rot4.North,map,faction);
            Exact(D("HiTechResearchBench"),c+new IntVec3(-4,0,-3),Rot4.North,map,faction);
            Exact(D("FabricationBench"),c+new IntVec3(4,0,-3),Rot4.North,map,faction);
            Exact(D("StandingLamp"),c+new IntVec3(0,0,0),Rot4.North,map,faction);
            Exact(D("EA_DroneRelay"),c+new IntVec3(-6,0,0),Rot4.North,map,faction);
            Exact(D("EA_DroneRelay"),c+new IntVec3(6,0,0),Rot4.North,map,faction);
            Exact(D("FirefoamPopper"),c+new IntVec3(0,0,6),Rot4.North,map,faction);
        }

        private static void BuildDormitory(Map map,Faction faction,CellRect r,int variant)
        {
            Shell(map,faction,r,T("MetalTile"),new[]{new IntVec3(r.CenterCell.x,0,r.minZ),new IntVec3(r.CenterCell.x,0,r.maxZ)});
            int split=variant==0?r.CenterCell.x-5:variant==1?r.CenterCell.x+4:r.CenterCell.x+6;
            for(int z=r.minZ+1;z<r.maxZ;z++) B(z==r.minZ+5?Door:TechnicalWall,null,new IntVec3(split,0,z),map,faction);
            for(int x=r.minX+3;x<=r.maxX-3;x+=4)
            {
                IntVec3 southBed=new IntVec3(x,0,r.minZ+3),northBed=new IntVec3(x,0,r.maxZ-3);
                Exact(D("Bed"),southBed,Rot4.North,map,faction,Steel); Exact(D("EndTable"),southBed+new IntVec3(1,0,0),Rot4.North,map,faction,Steel);
                Exact(D("Bed"),northBed,Rot4.South,map,faction,Steel); Exact(D("EndTable"),northBed+new IntVec3(-1,0,0),Rot4.North,map,faction,Steel);
            }
            IntVec3 table=r.CenterCell+new IntVec3(7,0,0); Exact(D("Table2x2c"),table,Rot4.North,map,faction,Steel); SeatTable(table,map,faction);
            Exact(D("Dresser"),r.CenterCell+new IntVec3(-8,0,0),Rot4.North,map,faction,Steel);
            Exact(D("Shelf"),r.CenterCell+new IntVec3(0,0,5),Rot4.East,map,faction,Steel);
            foreach(IntVec3 p in new[]{r.CenterCell+new IntVec3(-9,0,0),r.CenterCell,r.CenterCell+new IntVec3(9,0,0)}) Exact(SupportColumn,p,Rot4.North,map,faction);
            Lamps(map,faction,r,new[]{new IntVec3(-7,0,0),new IntVec3(7,0,0)});
        }

        private static void BuildDroneWorks(Map map,Faction faction,CellRect r,int variant)
        {
            Shell(map,faction,r,T("MetalTile"),new[]{new IntVec3(r.minX,0,r.CenterCell.z),new IntVec3(r.maxX,0,r.CenterCell.z)});
            int divide=r.CenterCell.z+(variant==0?-4:variant==1?3:5);
            for(int x=r.minX+1;x<r.maxX;x++) B(x==r.CenterCell.x?Door:TechnicalWall,null,new IntVec3(x,0,divide),map,faction);
            Thing warehouse=Exact(D("EA_VIKSecureWarehouse"),new IntVec3(r.CenterCell.x,0,r.maxZ-4),Rot4.North,map,faction);
            Exact(D("EA_VIKAssemblyBay"),new IntVec3(r.CenterCell.x,0,r.minZ+4),Rot4.North,map,faction);
            Exact(D("EA_VIKChargingHub"),new IntVec3(r.minX+4,0,r.CenterCell.z-4),Rot4.North,map,faction);
            Exact(D("EA_VIKChargingHub"),new IntVec3(r.maxX-4,0,r.CenterCell.z-4),Rot4.North,map,faction);
            Exact(D("ToolCabinet"),new IntVec3(r.minX+3,0,r.minZ+3),Rot4.North,map,faction,Steel);
            Exact(D("FirefoamPopper"),new IntVec3(r.maxX-3,0,r.minZ+3),Rot4.North,map,faction);
            foreach(IntVec3 p in new[]{new IntVec3(r.minX+3,0,r.CenterCell.z-7),new IntVec3(r.maxX-3,0,r.CenterCell.z-7),new IntVec3(r.minX+3,0,r.CenterCell.z+7),new IntVec3(r.maxX-3,0,r.CenterCell.z+7)}) Exact(SupportColumn,p,Rot4.North,map,faction);
            Lamps(map,faction,r,new[]{new IntVec3(0,0,-7),new IntVec3(0,0,7)});
            SeedWarehouse(warehouse,map);
        }

        private static void SeedWarehouse(Thing warehouse,Map map)
        {
            if(warehouse==null)return;
            foreach(var entry in new[]{Tuple.Create(ThingDefOf.Plasteel,220),Tuple.Create(ThingDefOf.ComponentIndustrial,35),Tuple.Create(D("ComponentSpacer"),8),Tuple.Create(D("EA_DroneProgramModule_VIKFieldDispatcher"),1),Tuple.Create(D("EA_DroneProgramModule_VIKSiegeDirector"),1)})
            {
                if(entry.Item1==null)continue; Thing item=ThingMaker.MakeThing(entry.Item1);item.stackCount=Math.Min(entry.Item2,entry.Item1.stackLimit);
                GenPlace.TryPlaceThing(item,warehouse.Position,map,ThingPlaceMode.Near);
            }
        }

        private static void BuildPowerSector(Map map,Faction faction,CellRect r,int variant)
        {
            Shell(map,faction,r,T("MetalTile"),new[]{new IntVec3(r.minX,0,r.CenterCell.z),new IntVec3(r.maxX,0,r.CenterCell.z)});
            int divide=r.CenterCell.z+2;
            for(int x=r.minX+1;x<r.maxX;x++) B(x==r.CenterCell.x?Door:TechnicalWall,null,new IntVec3(x,0,divide),map,faction);
            int zA=r.minZ+4,zB=divide-3;
            Exact(D("EA_VIKPowerCore"),new IntVec3(r.minX+4,0,zA),Rot4.North,map,faction);
            Exact(D("EA_VIKPowerCore"),new IntVec3(r.maxX-4,0,zA),Rot4.North,map,faction);
            Exact(D("EA_VIKPowerCore"),new IntVec3(r.minX+4,0,zB),Rot4.North,map,faction);
            Exact(D("EA_VIKPowerCore"),new IntVec3(r.maxX-4,0,zB),Rot4.North,map,faction);
            for(int z=divide+2;z<=r.maxZ-2;z+=2)
            {
                Exact(D("Battery"),new IntVec3(r.minX+4,0,z),Rot4.North,map,faction);
                Exact(D("Battery"),new IntVec3(r.maxX-4,0,z),Rot4.North,map,faction);
                Exact(D("Battery"),new IntVec3(r.CenterCell.x,0,z),Rot4.North,map,faction);
            }
            Exact(D("PowerSwitch"),new IntVec3(r.CenterCell.x,0,divide+1),Rot4.North,map,faction);
            Exact(D("FirefoamPopper"),new IntVec3(r.minX+2,0,divide-2),Rot4.North,map,faction);
            Exact(D("FirefoamPopper"),new IntVec3(r.maxX-2,0,divide+2),Rot4.North,map,faction);
            foreach(IntVec3 p in new[]{new IntVec3(r.CenterCell.x,0,r.minZ+4),new IntVec3(r.CenterCell.x+3,0,r.maxZ-4)}) Exact(SupportColumn,p,Rot4.North,map,faction);
            Lamps(map,faction,r,new[]{new IntVec3(0,0,-7),new IntVec3(0,0,7)});
        }

        private static void BuildFarmKitchen(Map map,Faction faction,CellRect r,int variant)
        {
            Shell(map,faction,r,T("SterileTile"),new[]{new IntVec3(r.CenterCell.x,0,r.minZ),new IntVec3(r.CenterCell.x,0,r.maxZ)});
            int divide=r.CenterCell.x+(variant==0?-4:variant==1?-2:3);
            for(int z=r.minZ+1;z<r.maxZ;z++) B(z==r.CenterCell.z?Door:TechnicalWall,null,new IntVec3(divide,0,z),map,faction);
            int farmMid=(r.minX+divide)/2;
            for(int x=r.minX+3;x<divide-2;x+=4) for(int z=r.minZ+3;z<=r.maxZ-3;z+=3)
                PlantBasin(new IntVec3(x,0,z),map,faction);
            Exact(D("SunLamp"),new IntVec3(farmMid,0,r.CenterCell.z),Rot4.North,map,faction);
            BuildFreezer(map,faction,new CellRect(r.maxX-5,r.minZ+1,5,6));
            Exact(D("ElectricStove"),new IntVec3(divide+2,0,r.minZ+3),Rot4.North,map,faction);
            Exact(D("TableButcher"),new IntVec3(divide+2,0,r.minZ+8),Rot4.North,map,faction,Steel);
            IntVec3 table=new IntVec3(divide+5,0,r.maxZ-3); Exact(D("Table2x2c"),table,Rot4.North,map,faction,Steel); SeatTable(table,map,faction);
            Exact(D("Shelf"),new IntVec3(divide+3,0,r.CenterCell.z),Rot4.North,map,faction,Steel);
            Exact(D("FirefoamPopper"),new IntVec3(divide+5,0,r.CenterCell.z-1),Rot4.North,map,faction);
            foreach(IntVec3 p in new[]{new IntVec3(r.minX+5,0,r.CenterCell.z),new IntVec3(r.maxX-7,0,r.CenterCell.z)}) Exact(SupportColumn,p,Rot4.North,map,faction);
            Lamps(map,faction,r,new[]{new IntVec3(7,0,0)});
        }

        private static void Shell(Map map,Faction faction,CellRect r,TerrainDef floor,IEnumerable<IntVec3> doors)
        {
            HashSet<IntVec3> doorSet=new HashSet<IntVec3>(doors);
            foreach(IntVec3 c in r) map.terrainGrid.SetTerrain(c,floor);
            foreach(IntVec3 c in r.EdgeCells) B(doorSet.Contains(c)?Door:Wall,null,c,map,faction);
        }

        private static void SeatTable(IntVec3 table,Map map,Faction faction)
        {
            foreach(IntVec3 p in new[]{table+new IntVec3(-2,0,0),table+new IntVec3(2,0,0),table+new IntVec3(0,0,-2),table+new IntVec3(0,0,2)})
                Exact(D("DiningChair"),p,Rot4.North,map,faction,Steel);
        }

        private static void PlantBasin(IntVec3 cell,Map map,Faction faction)
        {
            Thing thing=Exact(D("HydroponicsBasin"),cell,Rot4.East,map,faction); Building_PlantGrower grower=thing as Building_PlantGrower;
            ThingDef crop=Rand.Chance(0.78f)?D("Plant_Rice"):D("Plant_Strawberry"); grower?.SetPlantDefToGrow(crop);
            if(grower==null||crop==null)return;
            foreach(IntVec3 p in grower.OccupiedRect())
            {
                if(p.GetPlant(map)!=null)continue; Plant plant=ThingMaker.MakeThing(crop) as Plant; if(plant==null)continue;
                plant.Growth=Rand.Range(0.28f,0.92f); GenSpawn.Spawn(plant,p,map,WipeMode.Vanish);
            }
        }

        private static void BuildFreezer(Map map,Faction faction,CellRect r)
        {
            IntVec3 door=new IntVec3(r.CenterCell.x,0,r.maxZ),coolerCell=new IntVec3(r.minX,0,r.CenterCell.z);
            foreach(IntVec3 c in r) map.terrainGrid.SetTerrain(c,T("SterileTile"));
            foreach(IntVec3 c in r.EdgeCells)
            {
                if(c==door) B(Door,null,c,map,faction);
                else if(c==coolerCell)
                {
                    // RimWorld's cooler graphic uses the opposite facing convention; West places its cold side inside this freezer.
                    Thing cooler=B(D("Cooler"),null,c,map,faction,Rot4.West); CompTempControl temp=cooler?.TryGetComp<CompTempControl>(); if(temp!=null)temp.targetTemperature=-6f;
                }
                else B(TechnicalWall,null,c,map,faction);
            }
            IntVec3 shelfA=new IntVec3(r.minX+2,0,r.minZ+2),shelfB=new IntVec3(r.minX+2,0,r.minZ+4);
            Exact(D("Shelf"),shelfA,Rot4.North,map,faction,Steel); Exact(D("Shelf"),shelfB,Rot4.North,map,faction,Steel);
            SpawnStack(D("MealSurvivalPack"),24,shelfA,map); SpawnStack(D("RawRice"),75,shelfB,map); SpawnStack(D("MealFine"),16,new IntVec3(r.CenterCell.x,0,r.maxZ-2),map);
        }

        private static void SpawnStack(ThingDef def,int count,IntVec3 cell,Map map)
        {
            if(def==null)return; Thing item=ThingMaker.MakeThing(def); item.stackCount=Math.Min(count,def.stackLimit); GenPlace.TryPlaceThing(item,cell,map,ThingPlaceMode.Near);
        }

        private static void Lamps(Map map,Faction faction,CellRect r,IEnumerable<IntVec3> offsets)
        { foreach(IntVec3 o in offsets) Exact(D("StandingLamp"),r.CenterCell+o,Rot4.North,map,faction); }

        private static void FinishRoofs(Map map,Faction faction,IntVec3 center,IEnumerable<CellRect> modules)
        {
            RoofDef roof=RoofDefOf.RoofConstructed;
            HashSet<IntVec3> roofCells=new HashSet<IntVec3>();
            for(int x=center.x-9;x<=center.x+9;x++) for(int z=center.z-9;z<=center.z+9;z++)
            {
                IntVec3 p=new IntVec3(x,0,z); if(InOctagon(p,center)) roofCells.Add(p);
            }
            foreach(CellRect r in modules) foreach(IntVec3 p in r) roofCells.Add(p);

            // Lay down a deterministic support grid before any roof is created.  It is deliberately
            // denser than the vanilla maximum span so room variants and displaced furniture cannot
            // leave a large unsupported pocket.
            BuildRoofSupportGrid(map,faction,roofCells);
            EnsureRoofSupports(map,faction,roofCells);
            foreach(IntVec3 p in roofCells)
                map.roofGrid.SetRoof(p,RoofCollapseUtility.WithinRangeOfRoofHolder(p,map,true)?roof:null);

            // A second pass may use cells freed by the first placement pass.  Unsupported cells are
            // intentionally left open instead of being allowed to collapse onto station personnel.
            EnsureRoofSupports(map,faction,roofCells);
            foreach(IntVec3 p in roofCells)
                if(RoofCollapseUtility.WithinRangeOfRoofHolder(p,map,true)) map.roofGrid.SetRoof(p,roof);
        }

        private static void BuildRoofSupportGrid(Map map,Faction faction,HashSet<IntVec3> roofCells)
        {
            if(roofCells.Count==0)return;
            int minX=roofCells.Min(p=>p.x),maxX=roofCells.Max(p=>p.x);
            int minZ=roofCells.Min(p=>p.z),maxZ=roofCells.Max(p=>p.z);
            for(int x=minX+3;x<=maxX;x+=6) for(int z=minZ+3;z<=maxZ;z+=6)
            {
                IntVec3 anchor=new IntVec3(x,0,z);
                if(!roofCells.Contains(anchor) || HasRoofHolderWithin(anchor,map,3.25f))continue;
                IntVec3 support=FindSupportCell(anchor,map,roofCells,3);
                if(support.IsValid)Exact(SupportColumn,support,Rot4.North,map,faction);
            }
        }

        private static void EnsureRoofSupports(Map map,Faction faction,HashSet<IntVec3> roofCells)
        {
            for(int pass=0;pass<8;pass++)
            {
                List<IntVec3> unsupported=roofCells
                    .Where(p=>!RoofCollapseUtility.WithinRangeOfRoofHolder(p,map,true))
                    .OrderBy(p=>p.x).ThenBy(p=>p.z).ToList();
                if(unsupported.Count==0)return;
                bool placed=false;
                foreach(IntVec3 p in unsupported)
                {
                    if(RoofCollapseUtility.WithinRangeOfRoofHolder(p,map,true))continue;
                    IntVec3 support=FindSupportCell(p,map,roofCells,6);
                    if(!support.IsValid)continue;
                    Exact(SupportColumn,support,Rot4.North,map,faction);
                    placed=true;
                }
                if(!placed)return;
            }
        }

        private static bool HasRoofHolderWithin(IntVec3 cell,Map map,float radius)
        {
            foreach(IntVec3 p in GenRadial.RadialCellsAround(cell,radius,true))
                if(p.InBounds(map) && p.GetEdifice(map)?.def?.holdsRoof==true) return true;
            return false;
        }

        private static IntVec3 FindSupportCell(IntVec3 origin,Map map,HashSet<IntVec3> roofCells,int radius)
        {
            foreach(IntVec3 p in GenRadial.RadialCellsAround(origin,radius,true).OrderBy(p=>p.DistanceToSquared(origin)))
                if(roofCells.Contains(p) && CanPlace(SupportColumn,p,Rot4.North,map) && !p.GetThingList(map).Any(t=>t.def.category==ThingCategory.Item)) return p;
            return IntVec3.Invalid;
        }

        private static void DecorateCourtyard(Map map,Faction faction,CellRect r,IntVec3 c)
        {
            // Illuminated inner service ring.
            for(int x=r.minX+8;x<=r.maxX-8;x+=12)
            {
                Exact(D("StandingLamp"),new IntVec3(x,0,r.minZ+7),Rot4.North,map,faction);
                Exact(D("StandingLamp"),new IntVec3(x,0,r.maxZ-7),Rot4.North,map,faction);
            }
            for(int z=r.minZ+10;z<=r.maxZ-10;z+=12)
            {
                Exact(D("StandingLamp"),new IntVec3(r.minX+7,0,z),Rot4.North,map,faction);
                Exact(D("StandingLamp"),new IntVec3(r.maxX-7,0,z),Rot4.North,map,faction);
            }
            // North-east landing/service pad.
            IntVec3 pad=c+new IntVec3(25,0,22); TerrainDef metal=T("MetalTile"),paved=T("PavedTile");
            for(int dx=-6;dx<=6;dx++) for(int dz=-6;dz<=6;dz++)
                if(Math.Abs(dx)<=5||Math.Abs(dz)<=5) map.terrainGrid.SetTerrain(pad+new IntVec3(dx,0,dz),Math.Abs(dx)<=1||Math.Abs(dz)<=1?metal:paved);
            Exact(D("EA_DroneChargingPlatform"),pad+new IntVec3(-4,0,-4),Rot4.North,map,faction);
            Exact(D("EA_DroneChargingPlatform"),pad+new IntVec3(4,0,-4),Rot4.North,map,faction);
            Exact(D("EA_DroneChargingPlatform"),pad+new IntVec3(-4,0,4),Rot4.South,map,faction);
            Exact(D("EA_DroneChargingPlatform"),pad+new IntVec3(4,0,4),Rot4.South,map,faction);
            Exact(D("EA_DroneRelay"),pad+new IntVec3(0,0,5),Rot4.North,map,faction);
            foreach(IntVec3 p in new[]{pad+new IntVec3(-6,0,-6),pad+new IntVec3(6,0,-6),pad+new IntVec3(-6,0,6),pad+new IntVec3(6,0,6)})
                Exact(D("StandingLamp"),p,Rot4.North,map,faction);

            // Three functional service islands fill the otherwise empty courtyard without
            // blocking the four main roads.  They provide visible drone logistics and a
            // second defensive line around the station core.
            BuildServiceIsland(map,faction,c+new IntVec3(-25,0,22),false);
            BuildServiceIsland(map,faction,c+new IntVec3(-25,0,-22),true);
            BuildServiceIsland(map,faction,c+new IntVec3(25,0,-22),true);
            BuildInnerCheckpoint(map,faction,c+new IntVec3(0,0,18),true);
            BuildInnerCheckpoint(map,faction,c+new IntVec3(0,0,-18),true);
            BuildInnerCheckpoint(map,faction,c+new IntVec3(-22,0,0),false);
            BuildInnerCheckpoint(map,faction,c+new IntVec3(22,0,0),false);
            // Compact loading point outside the drone workshop.
            Exact(D("Shelf"),c+new IntVec3(-34,0,-5),Rot4.East,map,faction,Steel);
            Exact(D("Shelf"),c+new IntVec3(-34,0,5),Rot4.East,map,faction,Steel);
        }

        private static void BuildServiceIsland(Map map,Faction faction,IntVec3 center,bool storage)
        {
            TerrainDef metal=T("MetalTile")??T("PavedTile");
            for(int dx=-4;dx<=4;dx++)for(int dz=-3;dz<=3;dz++)
                map.terrainGrid.SetTerrain(center+new IntVec3(dx,0,dz),metal);
            Exact(D("EA_DroneChargingPlatform"),center+new IntVec3(-2,0,0),Rot4.East,map,faction);
            Exact(D("EA_DroneChargingPlatform"),center+new IntVec3(2,0,0),Rot4.West,map,faction);
            Exact(D("EA_DroneRelay"),center,Rot4.North,map,faction);
            Exact(D("StandingLamp"),center+new IntVec3(0,0,2),Rot4.North,map,faction);
            if(storage)
            {
                Exact(D("Shelf"),center+new IntVec3(-3,0,-2),Rot4.East,map,faction,Steel);
                Exact(D("Shelf"),center+new IntVec3(3,0,-2),Rot4.East,map,faction,Steel);
            }
        }

        private static void BuildInnerCheckpoint(Map map,Faction faction,IntVec3 center,bool horizontal)
        {
            IntVec3 side=horizontal?new IntVec3(1,0,0):new IntVec3(0,0,1);
            for(int i=-3;i<=3;i++)if(Math.Abs(i)>1)B(D("Barricade"),Steel,center+side*i,map,faction);
            IntVec3 rear=center+(horizontal?new IntVec3(0,0,2):new IntVec3(2,0,0));
            Exact(D("EA_VIKSentryTurret"),rear,Rot4.North,map,faction);
        }

        private static void BuildPowerNetwork(Map map,Faction faction,IntVec3 c)
        {
            // Main cross-bus through the four sector connections.
            for(int x=c.x-27;x<=c.x+27;x++) Cable(new IntVec3(x,0,c.z),map,faction);
            for(int z=c.z-23;z<=c.z+23;z++) Cable(new IntVec3(c.x,0,z),map,faction);
            // Each room gets a perimeter loop and one central branch instead of a random-looking floor grid.
            foreach(CellRect r in new[]{new CellRect(c.x-8,c.z-8,17,17),new CellRect(c.x-11,c.z+11,23,13),new CellRect(c.x-27,c.z-11,17,23),new CellRect(c.x+11,c.z-11,17,23),new CellRect(c.x-11,c.z-23,23,13)}) WireRoom(r,map,faction);
            // Redundant station ring: it powers the four armored perimeter gates from either direction.
            WireRoom(new CellRect(c.x-42,c.z-36,85,73),map,faction);

            // Two independent feeds to the north-east drone landing and relay pad.
            IntVec3 pad=c+new IntVec3(25,0,22);
            CableRoute(c,pad,map,faction,true); CableRoute(c,pad,map,faction,false);
            for(int x=pad.x-5;x<=pad.x+5;x++) Cable(new IntVec3(x,0,pad.z-4),map,faction);
            for(int z=pad.z-4;z<=pad.z+5;z++) Cable(new IntVec3(pad.x,0,z),map,faction);

            // The three outer service islands used to have conduits only beneath their
            // machines. Give each island a visible trunk back to the station bus and a
            // short local distribution rail so its chargers and compact power unit form
            // one real grid rather than several isolated micro-grids.
            foreach(IntVec3 service in new[]{
                c+new IntVec3(-25,0,22),
                c+new IntVec3(-25,0,-22),
                c+new IntVec3(25,0,-22)})
            {
                CableRoute(c,service,map,faction,true);
                for(int x=service.x-4;x<=service.x+4;x++) Cable(new IntVec3(x,0,service.z),map,faction);
                for(int z=service.z-3;z<=service.z+3;z++) Cable(new IntVec3(service.x,0,z),map,faction);
            }

            // Every powered object receives a conduit beneath its occupied footprint.
            foreach(Thing t in map.listerThings.AllThings.Where(t=>t.Spawned && t.Position.DistanceToSquared(c)<=50*50 && t.TryGetComp<CompPowerTrader>()!=null).ToList())
                foreach(IntVec3 p in t.OccupiedRect()) Cable(p,map,faction);
        }

        private static void CableRoute(IntVec3 from,IntVec3 to,Map map,Faction faction,bool horizontalFirst)
        {
            IntVec3 cur=from;
            if(horizontalFirst)
            {
                while(cur.x!=to.x){cur+=new IntVec3(Math.Sign(to.x-cur.x),0,0);Cable(cur,map,faction);}
                while(cur.z!=to.z){cur+=new IntVec3(0,0,Math.Sign(to.z-cur.z));Cable(cur,map,faction);}
            }
            else
            {
                while(cur.z!=to.z){cur+=new IntVec3(0,0,Math.Sign(to.z-cur.z));Cable(cur,map,faction);}
                while(cur.x!=to.x){cur+=new IntVec3(Math.Sign(to.x-cur.x),0,0);Cable(cur,map,faction);}
            }
        }

        private static void WireRoom(CellRect room,Map map,Faction faction)
        {
            CellRect loop=room.ContractedBy(1); foreach(IntVec3 p in loop.EdgeCells) Cable(p,map,faction);
            for(int x=loop.minX;x<=loop.maxX;x++) Cable(new IntVec3(x,0,loop.CenterCell.z),map,faction);
            for(int z=loop.minZ;z<=loop.maxZ;z++) Cable(new IntVec3(loop.CenterCell.x,0,z),map,faction);
        }

        private static void Cable(IntVec3 c,Map map,Faction faction)
        {
            if(Conduit==null || !c.InBounds(map))return;
            if(generatedCableCells!=null && !generatedCableCells.Add(c))return;
            if(c.GetThingList(map).Any(t=>t.def==Conduit || t.TryGetComp<CompPowerTransmitter>()!=null))return;
            Thing wire=ThingMaker.MakeThing(Conduit); GenSpawn.Spawn(wire,c,map,WipeMode.Vanish); wire.SetFaction(faction);
        }

        private static void BuildDefences(Map map,Faction faction,CellRect r)
        {
            int mx=r.CenterCell.x,mz=r.CenterCell.z;
            foreach(IntVec3 p in new[]{new IntVec3(r.minX+7,0,r.minZ+7),new IntVec3(r.maxX-8,0,r.minZ+7),new IntVec3(r.minX+7,0,r.maxZ-8),new IntVec3(r.maxX-8,0,r.maxZ-8)})
                Exact(D("EA_VIKHeavySentry"),p,Rot4.North,map,faction);
            foreach(IntVec3 p in new[]{new IntVec3(mx-7,0,r.minZ+5),new IntVec3(mx+7,0,r.minZ+5),new IntVec3(mx-7,0,r.maxZ-5),new IntVec3(mx+7,0,r.maxZ-5),new IntVec3(r.minX+5,0,mz-7),new IntVec3(r.minX+5,0,mz+7),new IntVec3(r.maxX-5,0,mz-7),new IntVec3(r.maxX-5,0,mz+7)})
                Exact(D("EA_VIKSentryTurret"),p,Rot4.North,map,faction);
            foreach(IntVec3 p in new[]{new IntVec3(mx,0,r.minZ-5),new IntVec3(mx,0,r.maxZ+5),new IntVec3(r.minX-5,0,mz),new IntVec3(r.maxX+5,0,mz)})
                for(int i=-4;i<=4;i+=4) B(D("TrapSpike"),Steel,p+(p.x==mx?new IntVec3(i,0,0):new IntVec3(0,0,i)),map,faction);
        }

        private static void ValidateConnections(Map map,Faction faction,CellRect perimeter,IntVec3 center,CellRect dorm,CellRect works,CellRect power,CellRect farm)
        {
            IntVec3[] targets={
                new IntVec3(dorm.CenterCell.x,0,dorm.maxZ),new IntVec3(works.minX,0,works.CenterCell.z),
                new IntVec3(power.maxX,0,power.CenterCell.z),new IntVec3(farm.CenterCell.x,0,farm.minZ),
                new IntVec3(perimeter.CenterCell.x,0,perimeter.maxZ),new IntVec3(perimeter.CenterCell.x,0,perimeter.minZ),
                new IntVec3(perimeter.minX,0,perimeter.CenterCell.z),new IntVec3(perimeter.maxX,0,perimeter.CenterCell.z)};
            foreach(IntVec3 target in targets) if(!WalkablePathExists(center,target,map,perimeter.ExpandedBy(2))) CarveServicePath(center,target,map,faction);
        }

        private static void ValidateInfrastructure(Map map,Faction faction,CellRect perimeter,IntVec3 center,CellRect dorm,CellRect works,CellRect power,CellRect farm)
        {
            TerrainDef concrete=T("Concrete")??TerrainDefOf.Sand;
            foreach(IntVec3 cell in perimeter)
            {
                if(!cell.InBounds(map))continue;
                map.terrainGrid.RemoveTempTerrain(cell,false,false);
                map.snowGrid.SetDepth(cell,0f);
                TerrainDef terrain=map.terrainGrid.TerrainAt(cell);
                string name=terrain?.defName??string.Empty;
                if(name.IndexOf("Water",StringComparison.OrdinalIgnoreCase)>=0 || name.IndexOf("Ice",StringComparison.OrdinalIgnoreCase)>=0 || name.IndexOf("Marsh",StringComparison.OrdinalIgnoreCase)>=0)
                    map.terrainGrid.SetTerrain(cell,concrete);
            }

            // Correct the directional cooler convention from the actual generated room, not an assumed sprite orientation.
            foreach(Building cooler in map.listerThings.AllThings.OfType<Building>().Where(b=>b.def.defName=="Cooler" && farm.Contains(b.Position)))
                cooler.Rotation=Rot4.West;

            // Reassert cabling beneath all station equipment after every decorative building has spawned.
            foreach(Thing t in map.listerThings.AllThings.Where(t=>t.Spawned && perimeter.Contains(t.Position) && t.TryGetComp<CompPowerTrader>()!=null).ToList())
                foreach(IntVec3 p in t.OccupiedRect()) Cable(p,map,faction);

            // A second roof audit covers columns displaced by furniture and unusual modded footprints.
            HashSet<IntVec3> roofCells=new HashSet<IntVec3>();
            foreach(IntVec3 p in perimeter) if(map.roofGrid.RoofAt(p)!=null) roofCells.Add(p);
            EnsureRoofSupports(map,faction,roofCells);
            foreach(IntVec3 p in roofCells)
            {
                if(RoofCollapseUtility.WithinRangeOfRoofHolder(p,map,true))
                    map.roofGrid.SetRoof(p,RoofDefOf.RoofConstructed);
                else
                    map.roofGrid.SetRoof(p,null);
            }

            // Make certain every hydroponics basin has both a crop assignment and visible growth.
            foreach(Building_PlantGrower grower in map.listerThings.AllThings.OfType<Building_PlantGrower>().Where(g=>farm.Contains(g.Position)))
            {
                ThingDef crop=grower.GetPlantDefToGrow()??D("Plant_Rice"); grower.SetPlantDefToGrow(crop);
                if(crop==null)continue;
                foreach(IntVec3 p in grower.OccupiedRect()) if(p.GetPlant(map)==null)
                {
                    Plant plant=ThingMaker.MakeThing(crop) as Plant;if(plant==null)continue;plant.Growth=Rand.Range(0.35f,0.85f);GenSpawn.Spawn(plant,p,map,WipeMode.Vanish);
                }
            }
        }

        private static bool WalkablePathExists(IntVec3 from,IntVec3 to,Map map,CellRect bounds)
        {
            Queue<IntVec3> open=new Queue<IntVec3>(); HashSet<IntVec3> seen=new HashSet<IntVec3>(); open.Enqueue(from);seen.Add(from);
            while(open.Count>0)
            {
                IntVec3 cur=open.Dequeue(); if(cur==to)return true;
                foreach(IntVec3 d in GenAdj.CardinalDirections)
                {
                    IntVec3 n=cur+d;if(!bounds.Contains(n)||!n.InBounds(map)||seen.Contains(n)||!n.Walkable(map))continue;seen.Add(n);open.Enqueue(n);
                }
            }
            return false;
        }

        private static void CarveServicePath(IntVec3 from,IntVec3 to,Map map,Faction faction)
        {
            IntVec3 cur=from; int guard=0;
            while(cur.x!=to.x && guard++<200){cur+=new IntVec3(Math.Sign(to.x-cur.x),0,0);OpenCell(cur,map,faction);}
            while(cur.z!=to.z && guard++<400){cur+=new IntVec3(0,0,Math.Sign(to.z-cur.z));OpenCell(cur,map,faction);}
        }

        private static void OpenCell(IntVec3 c,Map map,Faction faction)
        {
            Building edifice=c.GetEdifice(map); if(edifice?.def?.building?.isWall==true){edifice.Destroy(DestroyMode.Vanish);B(Door,null,c,map,faction);}
            map.terrainGrid.SetTerrain(c,T("MetalTile")??T("PavedTile")); Cable(c,map,faction);
        }

        private static void ReinforceGarrison(Map map,Faction faction,IntVec3 center)
        {
            foreach (var frame in new[]{"VIKGhost","VIKArchitect","VIKValkyrie","VIKPaladin","VIKPrometheus", Rand.Bool ? "VIKArk" : "VIKEye"})
                Ensure(map,faction,"EA_"+frame+"Drone",1,center);
            Ensure(map,faction,"EA_VIK_Security",10,center); Ensure(map,faction,"EA_VIK_HeavySecurity",4,center);
            Ensure(map,faction,"EA_VIK_CombatDrone",6,center); Ensure(map,faction,"EA_VIK_DefenseDrone",4,center); Ensure(map,faction,"EA_VIK_EngineeringDrone",3,center);
        }

        private static void Ensure(Map map,Faction faction,string kindName,int minimum,IntVec3 center)
        {
            PawnKindDef kind=DefDatabase<PawnKindDef>.GetNamedSilentFail(kindName); if(kind==null)return;
            int count=map.mapPawns.AllPawnsSpawned.Count(p=>p.Faction==faction&&p.kindDef==kind); Lord lord=map.lordManager.lords.FirstOrDefault(l=>l.faction==faction);
            while(count++<minimum){Pawn p=PawnGenerator.GeneratePawn(kind,faction);GenSpawn.Spawn(p,CellFinder.RandomClosewalkCellNear(center,map,18),map);lord?.AddPawn(p);}
        }

        private static Thing Exact(ThingDef def,IntVec3 c,Rot4 rot,Map map,Faction faction,ThingDef stuff=null)
        {
            if(def==null || !CanPlace(def,c,rot,map)) return null; return B(def,stuff,c,map,faction,rot);
        }

        private static bool CanPlace(ThingDef def,IntVec3 c,Rot4 rot,Map map)
        { return GenAdj.OccupiedRect(c,rot,def.Size).All(p=>p.InBounds(map)&&p.GetEdifice(map)==null&&p.GetFirstPawn(map)==null); }

        private static Thing B(ThingDef def,ThingDef stuff,IntVec3 c,Map map,Faction faction,Rot4? rot=null)
        {
            if(def==null||!c.InBounds(map)||c.GetEdifice(map)!=null)return null;
            Thing t=ThingMaker.MakeThing(def,def.MadeFromStuff?(stuff??Steel):null);GenSpawn.Spawn(t,c,map,rot??Rot4.North,WipeMode.Vanish);t.SetFaction(faction);return t;
        }
    }
}
