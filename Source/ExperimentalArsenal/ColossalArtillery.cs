using System.Collections.Generic;
using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public class CompProperties_PackedArtilleryCrate : CompProperties
    {
        public ThingDef ammoDef;
        public ThingDef emptyCrateDef;
        public int roundCount = 1;

        public CompProperties_PackedArtilleryCrate()
        {
            compClass = typeof(CompPackedArtilleryCrate);
        }
    }

    public class CompPackedArtilleryCrate : ThingComp
    {
        private CompProperties_PackedArtilleryCrate Props => (CompProperties_PackedArtilleryCrate)props;

        public override string CompInspectStringExtra()
        {
            return "EA_ColossalCrate_Contents".Translate(Props.roundCount, Props.ammoDef.LabelCap);
        }

        public override IEnumerable<Gizmo> CompGetGizmosExtra()
        {
            if (!parent.Spawned || parent.Map == null) yield break;

            yield return new Command_Action
            {
                defaultLabel = "EA_ColossalCrate_Unpack".Translate(),
                defaultDesc = "EA_ColossalCrate_UnpackDesc".Translate(Props.roundCount, Props.ammoDef.LabelCap),
                icon = ContentFinder<Texture2D>.Get("Things/Item/Resource/EA_ArtilleryAmmoCrateOpen", true),
                action = Unpack
            };
        }

        private void Unpack()
        {
            if (!parent.Spawned || parent.Map == null || Props.ammoDef == null) return;

            Map map = parent.Map;
            IntVec3 position = parent.Position;
            bool forbidden = parent.IsForbidden(Faction.OfPlayer);
            parent.Destroy(DestroyMode.Vanish);

            int remaining = Props.roundCount;
            while (remaining > 0)
            {
                Thing ammo = ThingMaker.MakeThing(Props.ammoDef);
                ammo.stackCount = Mathf.Min(remaining, Props.ammoDef.stackLimit);
                remaining -= ammo.stackCount;
                GenPlace.TryPlaceThing(ammo, position, map, ThingPlaceMode.Near);
                ammo.SetForbidden(forbidden, false);
            }

            if (Props.emptyCrateDef != null)
            {
                Thing emptyCrate = ThingMaker.MakeThing(Props.emptyCrateDef);
                GenPlace.TryPlaceThing(emptyCrate, position, map, ThingPlaceMode.Near);
                emptyCrate.SetForbidden(forbidden, false);
            }
        }
    }

    [StaticConstructorOnStartup]
    public class Building_ArtilleryAmmoCrate : Building_Storage, IThingHolder
    {
        private ThingOwner<Thing> packedShells;
        private static Graphic closedGraphic;

        public Building_ArtilleryAmmoCrate()
        {
            packedShells = new ThingOwner<Thing>(this, false, LookMode.Deep, false);
        }

        public int PackedShellCount => packedShells?.TotalStackCount ?? 0;

        public override Graphic Graphic
        {
            get
            {
                if (Spawned) return base.Graphic;
                if (closedGraphic == null)
                {
                    closedGraphic = GraphicDatabase.Get<Graphic_Single>(
                        "Things/Item/Resource/EA_ArtilleryAmmoCrateClosed",
                        ShaderDatabase.Cutout,
                        new Vector2(1.65f, 1.15f),
                        Color.white);
                }
                return closedGraphic;
            }
        }

        public override void SpawnSetup(Map map, bool respawningAfterLoad)
        {
            base.SpawnSetup(map, respawningAfterLoad);
            if (packedShells != null && packedShells.Any)
            {
                RestorePackedShells(map);
            }
        }

        public override void DeSpawn(DestroyMode mode = DestroyMode.Vanish)
        {
            if (Spawned && mode == DestroyMode.Vanish)
            {
                StoreShellsForTransport();
            }
            base.DeSpawn(mode);
        }

        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref packedShells, "packedArtilleryShells", this);
            if (packedShells == null)
            {
                packedShells = new ThingOwner<Thing>(this, false, LookMode.Deep, false);
            }
        }

        public ThingOwner GetDirectlyHeldThings()
        {
            return packedShells;
        }

        public void GetChildHolders(List<IThingHolder> outChildren)
        {
            ThingOwnerUtility.AppendThingHoldersFromThings(outChildren, packedShells);
        }

        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach (Gizmo gizmo in base.GetGizmos())
            {
                if (gizmo is Command command && command.defaultLabel == "DesignatorUninstall".Translate())
                {
                    command.defaultLabel = "EA_ArtilleryRack_Prepare".Translate();
                    command.defaultDesc = "EA_ArtilleryRack_PrepareDesc".Translate();
                    command.icon = ContentFinder<Texture2D>.Get("Things/Item/Resource/EA_ArtilleryAmmoCrateClosed", true);
                }
                yield return gizmo;
            }
        }

        public string PackedContentsSummary()
        {
            return "EA_ArtilleryRack_PackedContents".Translate(PackedShellCount);
        }

        private void StoreShellsForTransport()
        {
            Map map = Map;
            if (map == null) return;

            List<Thing> shells = new List<Thing>();
            foreach (IntVec3 cell in GenAdj.OccupiedRect(this))
            {
                List<Thing> things = cell.GetThingList(map);
                for (int i = 0; i < things.Count; i++)
                {
                    Thing thing = things[i];
                    if (IsColossalArtilleryShell(thing.def)) shells.Add(thing);
                }
            }

            for (int i = 0; i < shells.Count; i++)
            {
                Thing shell = shells[i];
                if (shell.Spawned) shell.DeSpawn(DestroyMode.Vanish);
                packedShells.TryAdd(shell, true);
            }
        }

        private void RestorePackedShells(Map map)
        {
            List<Thing> shells = new List<Thing>(packedShells.InnerListForReading);
            for (int i = 0; i < shells.Count; i++)
            {
                Thing shell = shells[i];
                packedShells.Remove(shell);
                bool placed = false;

                foreach (IntVec3 cell in GenAdj.OccupiedRect(this))
                {
                    int itemStacks = 0;
                    List<Thing> things = cell.GetThingList(map);
                    for (int j = 0; j < things.Count; j++)
                    {
                        if (things[j].def.category == ThingCategory.Item) itemStacks++;
                    }

                    if (itemStacks < def.building.maxItemsInCell &&
                        GenPlace.TryPlaceThing(shell, cell, map, ThingPlaceMode.Direct))
                    {
                        placed = true;
                        break;
                    }
                }

                if (!placed)
                {
                    GenPlace.TryPlaceThing(shell, Position, map, ThingPlaceMode.Near);
                }
            }
        }

        public static bool IsColossalArtilleryShell(ThingDef def)
        {
            if (def == null) return false;
            return def.defName == "EA_Ammo_890mmSiegeBomb" ||
                   def.defName == "EA_Ammo_600mmBombardShot" ||
                   def.defName == "EA_Ammo_914mmMalletShell" ||
                   def.defName == "EA_Ammo_600mmKarlShell" ||
                   def.defName == "EA_Ammo_800mmDoraHE" ||
                   def.defName == "EA_Ammo_800mmDoraPenetrator" ||
                   def.defName == "EA_Ammo_210mmParisShell";
        }
    }

    [StaticConstructorOnStartup]
    public class Building_StrategicAmmoContainer : Building_ArtilleryAmmoCrate
    {
        private static Graphic strategicClosedGraphic;

        public override Graphic Graphic
        {
            get
            {
                if (Spawned) return base.Graphic;
                if (strategicClosedGraphic == null)
                {
                    strategicClosedGraphic = GraphicDatabase.Get<Graphic_Single>(
                        "Things/Item/Resource/EA_StrategicAmmoContainerClosed",
                        ShaderDatabase.Cutout,
                        new Vector2(2.8f, 2f),
                        Color.white);
                }
                return strategicClosedGraphic;
            }
        }
    }

    public class MinifiedArtilleryAmmoCrate : MinifiedThing
    {
        public override Graphic Graphic => DefaultGraphic;

        public override string GetInspectString()
        {
            string text = base.GetInspectString();
            if (InnerThing is Building_ArtilleryAmmoCrate crate && crate.PackedShellCount > 0)
            {
                if (!text.NullOrEmpty()) text += "\n";
                text += crate.PackedContentsSummary();
            }
            return text;
        }
    }
}
