using System;
using System.Collections.Generic;
using System.Linq;
using RimWorld;
using Verse;
using UnityEngine;

namespace ExperimentalArsenal
{
    public interface IAssemblyIntake
    {
        bool HasProject { get; }
        bool ReadyToAssemble { get; }
        Dictionary<ThingDef,int> MissingRequirements();
        bool AcceptResource(Thing carried);
    }

    public sealed class FabricationOrder : IExposable
    {
        public RecipeDef recipe;
        public ThingDef frame;
        public int batches = 1;
        public ThingDef Product => frame ?? recipe.products[0].thingDef;
        public int Yield => frame != null ? 1 : recipe.products[0].count;
        public int Duration => frame != null ? frame.GetModExtension<HeavyDroneAssemblyExtension>().assemblyTicks :
            Math.Max(1, Mathf.CeilToInt(recipe.WorkAmountForStuff(null)));
        public bool Available => frame != null ? DroneArchives.ForFrame(frame).IsFinished : recipe != null && recipe.AvailableNow;
        public Dictionary<ThingDef,int> Costs()
        {
            var need = new Dictionary<ThingDef,int>();
            void Add(ThingDef item,int n) => need[item] = need.GetValueOrDefault(item) + n;
            if (frame != null) foreach (var c in frame.costList) Add(c.thingDef,c.count);
            else foreach (var i in recipe.ingredients) Add(i.FixedIngredient, Mathf.CeilToInt(i.GetBaseCount()));
            return need;
        }
        public string Name => frame != null ? frame.LabelCap.ToString() : recipe.LabelCap.ToString();
        public void ExposeData()
        {
            Scribe_Defs.Look(ref recipe,"recipe");
            Scribe_Defs.Look(ref frame,"frame");
            Scribe_Values.Look(ref batches,"batches",1);
        }
    }

    public sealed class Building_MultiConstructor : Building, IAssemblyIntake, IThingHolder
    {
        List<FabricationOrder> orders = new();
        ThingOwner<Thing> stock;
        int progress;
        bool paused, refund;
        public Building_MultiConstructor() => stock = new ThingOwner<Thing>(this);
        FabricationOrder Current => orders.Count == 0 ? null : orders[0];
        public bool HasProject => Current != null && !paused && !refund && Current.Available;
        public bool ReadyToAssemble => HasProject && MissingRequirements().Count == 0;
        public ThingOwner GetDirectlyHeldThings() => stock;
        public void GetChildHolders(List<IThingHolder> children) => ThingOwnerUtility.AppendThingHoldersFromThings(children,stock);
        public override void ExposeData()
        {
            base.ExposeData();
            Scribe_Deep.Look(ref stock,"supply",this);
            Scribe_Collections.Look(ref orders,"productionQueue",LookMode.Deep);
            Scribe_Values.Look(ref progress,"work");
            Scribe_Values.Look(ref paused,"pause");
            Scribe_Values.Look(ref refund,"returnMaterials");
            if (Scribe.mode == LoadSaveMode.PostLoadInit)
            {
                stock ??= new ThingOwner<Thing>(this);
                orders ??= new List<FabricationOrder>();
                if (orders.RemoveAll(o=>o==null || (o.frame==null && o.recipe==null))>0)
                { refund=true; progress=0; }
            }
        }

        public static IEnumerable<FabricationOrder> Catalog()
        {
            var pack=ThingDef.Named("EA_MultiConstructor").modContentPack;
            foreach(var r in DefDatabase<RecipeDef>.AllDefs)
            {
                if(r.modContentPack != pack || r.defName.StartsWith("EA_Salvage_") || r.defName.StartsWith("EA_Read") ||
                   r.products?.Count!=1 || !r.products[0].thingDef.defName.StartsWith("EA_") ||
                   r.ingredients.Count==0 || !r.ingredients.All(i=>i.IsFixedIngredient && i.GetBaseCount()>0) ||
                   r.products[0].thingDef.MadeFromStuff) continue;
                yield return new FabricationOrder{recipe=r};
            }
            foreach(var dock in new[]{"EA_HeavyDroneAssemblyDock","EA_TitanDock"})
                foreach(var id in Fleet.DockModels(ThingDef.Named(dock)))
                    yield return new FabricationOrder{frame=ThingDef.Named(id)};
        }
        public void Enqueue(FabricationOrder o,int amount)
        {
            if(!o.Available || amount<=0)return;
            orders.Add(new FabricationOrder{recipe=o.recipe,frame=o.frame,batches=amount});
        }
        public Dictionary<ThingDef,int> MissingRequirements()
        {
            if(Current==null)return new();
            var need=Current.Costs();
            foreach(var t in stock)
            {
                if(!need.TryGetValue(t.def,out int left))continue;
                if(left<=t.stackCount) need.Remove(t.def); else need[t.def]=left-t.stackCount;
            }
            return need;
        }
        public bool AcceptResource(Thing t)
        {
            if(!HasProject || t==null || !MissingRequirements().TryGetValue(t.def,out int count))return false;
            if(t.holdingOwner!=null)return t.holdingOwner.TryTransferToContainer(t,stock,Math.Min(count,t.stackCount),true)>0;
            var part=t.SplitOff(Math.Min(count,t.stackCount));
            if(stock.TryAdd(part,true))return true;
            GenPlace.TryPlaceThing(part,InteractionCell,Map,ThingPlaceMode.Near);
            return false;
        }
        public void CancelFirst()
        {
            if(Current==null)return;
            orders.RemoveAt(0); progress=0; refund=true;
            ReturnMaterials();
        }
        void ReturnMaterials()
        {
            stock.TryDropAll(InteractionCell,Map,ThingPlaceMode.Near);
            refund=stock.Count>0;
        }
        public override void DeSpawn(DestroyMode mode=DestroyMode.Vanish)
        {
            if(Spawned && stock.Count>0){ReturnMaterials();progress=0;}
            base.DeSpawn(mode);
        }
        protected override void Tick()
        {
            base.Tick();
            if(!this.IsHashIntervalTick(30))return;
            if(refund)ReturnMaterials();
            var power=GetComp<CompPowerTrader>();
            bool ready=ReadyToAssemble && !this.IsBrokenDown() && FlickUtility.WantsToBeOn(this);
            power.PowerOutput=ready ? -6000f : -250f;
            if(!ready || !power.PowerOn)return;
            progress+=30;
            if(progress<Current.Duration)return;
            var item=ThingMaker.MakeThing(Current.Product);
            item.stackCount=Current.Yield;
            item.TryGetComp<CompQuality>()?.SetQuality(QualityCategory.Normal,ArtGenerationContext.Colony);
            stock.ClearAndDestroyContents();
            stock.TryAdd(item);
            ReturnMaterials();
            progress=0;
            if(--Current.batches<=0) orders.RemoveAt(0);
        }
        static bool Ru=>LanguageDatabase.activeLanguage.folderName.StartsWith("Russian",StringComparison.OrdinalIgnoreCase);
        static string T(string ru,string en)=>Ru?ru:en;
        static string Group(FabricationOrder o)
        {
            var id=o.Product.defName;
            if(o.frame!=null)return T("Док и верфь","Dock and yard");
            if(id.StartsWith("EA_DroneProgramModule_")){
                var p=DefDatabase<DroneProgramDef>.AllDefs.FirstOrDefault(x=>x.moduleDef==o.Product);
                if(p==null)return T("Матрицы","Matrices");
                return p.titanProgram?T("Сверхбольшие матрицы","Titan matrices"):p.largeProgram?T("Большие матрицы","Large matrices"):p.mediumProgram?T("Средние матрицы","Medium matrices"):T("Малые матрицы","Small matrices");
            }
            if(id.StartsWith("EA_DroneChassis_"))return T("Корпуса","Chassis");
            if(id.StartsWith("EA_Gun_"))return T("Оружие","Weapons");
            if(id.StartsWith("EA_Apparel_"))return T("Экипировка","Apparel");
            if(id=="EA_DiskRecord" || id.Contains("Unlock"))return T("Расшифровка дисков","Disk decoding");
            if(o.recipe != null && (o.recipe.defName.StartsWith("EA_Build_") || o.recipe.defName.StartsWith("EA_Legacy_") || o.recipe.defName.StartsWith("EA_Bulk_")))
                return T("Детали дронов","Drone components");
            return T("Боеприпасы","Ammunition");
        }
        void Menu(string title, IEnumerable<ProductionChoice> options, Action back = null)
            => Find.WindowStack.Add(new ProductionWindow(this, title, options, back));
        void SelectOrder()
        {
            var groups = Catalog().GroupBy(Group).OrderBy(g => g.Key);
            Menu(LabelCap, groups.Select(g => new ProductionChoice(
                g.Key + " (" + g.Count(o => o.Available) + "/" + g.Count() + ")", () => ShowGroup(g.Key))));
        }
        void ShowGroup(string name)
        {
            var items = Catalog().Where(o => Group(o) == name).OrderByDescending(o => o.Available).ThenBy(o => o.Name);
            Menu(name, items.Select(o => {
                string label = o.Name + " ×" + o.Yield;
                if (!o.Available)
                {
                    var unlock = o.frame != null ? DroneArchives.ForFrame(o.frame) :
                        o.recipe?.researchPrerequisites?.FirstOrDefault(p => !p.IsFinished) ?? o.recipe?.researchPrerequisite;
                    return new ProductionChoice(label + " — " + (unlock?.LabelCap.ToString() ?? T("закрыто","locked")), null);
                }
                return new ProductionChoice(label, () => ChooseAmount(o));
            }), SelectOrder);
        }
        static string Parts(Dictionary<ThingDef,int> costs)=>string.Join(", ",costs.Select(p=>p.Key.LabelCap+" ×"+p.Value));
        void ChooseAmount(FabricationOrder o)
        {
            var opts=new List<ProductionChoice>{new ProductionChoice(Parts(o.Costs()),null)};
            foreach(int n in new[]{1,5,10,25,100})
                opts.Add(new ProductionChoice(T("Партий","Batches")+" ×"+n+"  →  "+o.Name+" ×"+n*o.Yield,()=>Enqueue(o,n)));
            Menu(o.Name, opts, () => ShowGroup(Group(o)));
        }
        void ShowQueue()
        {
            Menu(T("Очередь","Queue"), orders.Select((o,i)=>new ProductionChoice((i+1)+". "+o.Name+" ×"+o.batches+" — "+T("отменить","cancel"),()=>{
                if(Current==o)CancelFirst();else orders.Remove(o);
            })));
        }
        public override IEnumerable<Gizmo> GetGizmos()
        {
            foreach(var gizmo in base.GetGizmos())yield return gizmo;
            if(Faction!=Faction.OfPlayer)yield break;
            yield return new Command_Action{defaultLabel=T("Новый заказ","New order"),defaultDesc=T("Выберите рецепт и число партий.","Choose a recipe and batch count."),icon=def.uiIcon,action=SelectOrder};
            if(Current!=null)
                yield return new Command_Action{defaultLabel=T("Очередь","Queue")+" ("+orders.Count+")",defaultDesc=T("Выберите заказ для отмены. Загруженные материалы вернутся.","Select an order to cancel it and return loaded materials."),icon=TexCommand.ClearPrioritizedWork,action=ShowQueue};
            yield return new Command_Toggle{defaultLabel=T("Пауза","Pause"),defaultDesc=T("Приостановить доставку и сборку.","Pause delivery and assembly."),icon=TexCommand.ForbidOff,isActive=()=>paused,toggleAction=()=>paused=!paused};
        }
        public override string GetInspectString()
        {
            string s=base.GetInspectString();
            if(refund)return s+"\n"+T("Освободите место для выгрузки","Clear space for unloading");
            if(Current==null)return s+"\n"+T("Нет заказов","Idle");
            var missing=MissingRequirements();
            s+="\n"+Current.Name+" ×"+Current.batches+"   "+(Math.Min(1f,(float)progress/Current.Duration)).ToStringPercent();
            if(paused)return s+"\n"+T("Пауза","Paused");
            if(!Current.Available)return s+"\n"+T("Технология недоступна","Research locked");
            if(missing.Count>0)return s+"\n"+T("Нужно: ","Needs: ")+Parts(missing);
            return s+"\n"+T("Осталось: ","Remaining: ")+Math.Max(0,Current.Duration-progress).ToStringTicksToPeriod();
        }
    }
}
