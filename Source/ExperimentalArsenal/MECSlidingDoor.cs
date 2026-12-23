using RimWorld;
using UnityEngine;
using Verse;

namespace ExperimentalArsenal
{
    public class MECSlidingDoorExtension : DefModExtension
    {
        public Vector2 closedDrawSize = Vector2.one;
    }

    /// <summary>
    /// Vanilla doors reuse one graphic for their closed body and both moving halves.
    /// MEC doors need a complete sealed face while closed and a single narrow leaf
    /// for each moving half, so the two states deliberately use different graphics.
    /// </summary>
    public class Building_MECSlidingDoor : Building_Door
    {
        [Unsaved(false)]
        private Graphic closedGraphic;

        private Graphic ClosedGraphic
        {
            get
            {
                if (closedGraphic == null)
                {
                    GraphicData data = def.graphicData;
                    MECSlidingDoorExtension extension = def.GetModExtension<MECSlidingDoorExtension>();
                    Vector2 closedDrawSize = extension?.closedDrawSize ?? data.drawSize;
                    closedGraphic = GraphicDatabase.Get<Graphic_Single>(
                        data.texPath + "_Closed",
                        Graphic.Shader,
                        closedDrawSize,
                        DrawColor,
                        DrawColorTwo);
                }
                return closedGraphic;
            }
        }

        protected override void DrawAt(Vector3 drawLoc, bool flip = false)
        {
            if (OpenPct <= 0.001f)
            {
                ClosedGraphic.Draw(drawLoc, Rotation, this);
                return;
            }
            base.DrawAt(drawLoc, flip);
        }
    }
}
