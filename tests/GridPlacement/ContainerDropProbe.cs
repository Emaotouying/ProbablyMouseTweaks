using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class ContainerDropProbe
{
    private static GraphNodeStorage injectedChild;
    private static int slotReads;
    private static void AddWindowChild(List<GraphNodeStorage> __result) => __result.Add(injectedChild);
    private static void ObserveSlot() => slotReads++;
    private static T Blank<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));

    private static GameItemElement Item(int index)
    {
        var item = Blank<GameItemElement>();
        item.shape = new GridShapeBuilder(1,1).SetDataFill(1);
        item.modifiedShape = new GridShapeBuilder(item.shape).SetPosition(index % 16, index / 16);
        item.modifiedState = item.state = new TagSystem();
        item.unitCount = 1;
        return item;
    }

    private static PixelWindow Window(PixelElement content)
    {
        var w = Blank<PixelWindow>();
        AccessTools.Property(typeof(PixelWindow), "childElement").SetValue(w, content);
        return w;
    }

    private static (double median, double p95) Measure(Action run)
    {
        var samples = new List<double>();
        for (int i=0; i<46; i++)
        {
            long start = Stopwatch.GetTimestamp();
            run();
            if (i >= 5) samples.Add((Stopwatch.GetTimestamp()-start) * 1000d / Stopwatch.Frequency);
        }
        samples.Sort();
        return (samples[20],samples[38]);
    }

    internal static string Run(Assembly mod, Harmony harmony)
    {
        var grid = Blank<GameGridInventory>();
        var contents = Enumerable.Range(0,254).Select(i => (GameItem)Item(i)).ToList();
        AccessTools.Field(typeof(GameGridInventory),"items").SetValue(grid,contents);
        var target = Blank<GameGridScrollableInventory>();
        var windows = Enumerable.Range(0,24).Select(i => {
            var filled = Blank<GameGridInventory>();
            AccessTools.Field(typeof(GameGridInventory),"items").SetValue(filled,contents.ToList());
            return Window(filled);
        }).Append(Window(target)).ToArray();
        windows[0] = Window(grid);
        var owner = Item(0);
        AccessTools.Property(typeof(GameItem),"contentWindow").SetValue(owner,windows[0]);
        void Shape()
        {
            var result = owner.ComputeModifiedShapeState(null,null,null,null,null);
            if (result.Item1.GetLocal(0,0) != 1) throw new Exception("Lost owner shape");
        }
        var lookupType = mod.GetType("ProbablyMouseTweaks.Targeting.DropWindowLookup",true);
        var pred = (Func<GraphNodeStorage,GraphNodeStorage,bool>)AccessTools.Method(lookupType,"ContainsInventory")
            .CreateDelegate(typeof(Func<GraphNodeStorage,GraphNodeStorage,bool>));
        void Lookup(Func<GraphNodeStorage,GraphNodeStorage,bool> match)
        {
            for (int i=0; i<windows.Length;i++)
                if (match(windows[i],target) != (i==24)) throw new Exception("Window ownership mismatch");
        }
        // Trace both modifier passes. An earlier child can enable a later child's callback.
        var trace = new List<string>();
        string Modifiers()
        {
            trace.Clear();
            grid.parentItemStateModifierForItemFunc = (item, inv, slot, shape, state, parent) => {
                trace.Add("state:"+slot.index);
                return null;
            };
            contents[3].parentItemShapeModifierForItemFunc = (item, inv, slot, shape, state, parent) => {
                trace.Add("shape:"+slot.index);
                contents[7].parentItemShapeModifierForItemFunc = (b,g,s,h,t,p) => {trace.Add("later:"+s.index);return null;};
                return null;
            };
            Shape();
            grid.parentItemStateModifierForItemFunc = null;
            contents[3].parentItemShapeModifierForItemFunc = contents[7].parentItemShapeModifierForItemFunc = null;
            return string.Join(",",trace);
        }
        var baselineTrace = Modifiers();
        // A late modifier changes the immediately following child mid-enumeration.
        string LateModifiers()
        {
            trace.Clear();
            contents[249].parentItemStateModifierForItemFunc = (item,inv,slot,shape,state,parent) => {
                trace.Add("enable:"+slot.index);
                contents[250].parentItemShapeModifierForItemFunc = (i,g,s,h,t,p) => { trace.Add("run:"+s.index); return null; };
                return null;
            };
            Shape();
            contents[249].parentItemStateModifierForItemFunc = null;
            contents[250].parentItemShapeModifierForItemFunc = null;
            return string.Join(",",trace);
        }
        string beforeLate = LateModifiers();
        var beforeShape = Measure(Shape);
        var beforeFind = Measure(() => Lookup(GraphUtils.FindChildEqualsIgnoreType<GameItem>));
        harmony.CreateClassProcessor(lookupType).Patch();
        harmony.CreateClassProcessor(mod.GetType("ProbablyMouseTweaks.Targeting.ContainerModifiers",true)).Patch();
        var read = typeof(PatchProcessor).GetMethods().Single(m => m.Name == "GetCurrentInstructions" &&
            m.GetParameters()[1].ParameterType == typeof(int));
        var sites = ((IEnumerable<MethodBase>)AccessTools.Method(lookupType,"TargetMethods").Invoke(null,null)).ToArray();
        if (sites.Length != 3 || sites.Any(site => !((List<CodeInstruction>)read.Invoke(null,
                new object[] { site,int.MaxValue,null })).Any(i => i.Calls(AccessTools.Method(lookupType,"ContainsInventory")))))
            throw new Exception("Missing inventory lookup at drop site");
        AccessTools.Method(mod.GetType("ProbablyMouseTweaks.Targeting.GridPlacementSearch",true),"WarmCompatibility").Invoke(null,null);
        var sprites = mod.GetType("ProbablyMouseTweaks.Targeting.ContainerSprites", true);
        var parents = mod.GetType("ProbablyMouseTweaks.Targeting.TransferParents", true);
        harmony.CreateClassProcessor(sprites).Patch();
        harmony.CreateClassProcessor(parents).Patch();
        var spriteChildren = (Func<GameInventory,List<GameItem>>)AccessTools.Method(sprites,"SpriteChildren")
            .CreateDelegate(typeof(Func<GameInventory,List<GameItem>>));
        var validate = AccessTools.Method(typeof(GameItemElement),"ValidateSelectLocked");
        if (!((List<CodeInstruction>)read.Invoke(null,new object[]{validate,int.MaxValue,null}))
            .Any(i => i.Calls(AccessTools.Method(sprites,"SpriteChildren"))))
            throw new Exception("Missing sprite iterator at ValidateSelectLocked");
        // The headless drawing substitute intercepts ValidateSelectLocked, so exercise both compatibility modes.
        AccessTools.Field(sprites,"Stock").SetValue(null,false);
        if (spriteChildren(grid).Count != contents.Count) throw new Exception("Sprite compatibility fallback");
        AccessTools.Field(sprites,"Stock").SetValue(null,true);
        if (spriteChildren(grid).Count != 0 || contents.Count != 254) throw new Exception("Plain sprite pass");
        contents[249].parentItemSpriteModifierForItemFunc = (a,b,c,d,e,f) => {
            contents[250].parentItemSpriteModifierForItemFunc = (i,j,k,l,m,n) => {trace.Add("next");return null;};
            trace.Add("first");return null;
        };
        trace.Clear();
        foreach (var child in spriteChildren(grid))
            child.parentItemSpriteModifierForItemFunc?.Invoke(child,grid,null,null,null,owner);
        if (string.Join(",",trace) != "first,next") throw new Exception("Sprite callback order");
        grid.parentItemSpriteModifierForItemFunc = contents[249].parentItemSpriteModifierForItemFunc;
        if (spriteChildren(grid).Count != 254) throw new Exception("Inventory sprite callback lost");
        grid.parentItemSpriteModifierForItemFunc = contents[249].parentItemSpriteModifierForItemFunc =
            contents[250].parentItemSpriteModifierForItemFunc = null;
        var defaults = (List<ItemSpriteModifier>)AccessTools.Field(typeof(GameItemElement),"noSpriteModifiers").GetValue(null);
        defaults.Add(default);
        if (spriteChildren(grid).Count != 254) throw new Exception("Shared sprite list ignored");
        defaults.Clear();

        var parentType = mod.GetType("ProbablyMouseTweaks.Targeting.GridParentLookup",true);
        harmony.CreateClassProcessor(parentType).Patch();
        var contains = (Func<GraphNodeStorage,GraphNodeStorage,bool>)AccessTools.Method(parentType,"ContainsParent")
            .CreateDelegate(typeof(Func<GraphNodeStorage,GraphNodeStorage,bool>));
        var prop = AccessTools.Property(typeof(GameInventory),"parent");
        var top = Window(null);
        AccessTools.Property(typeof(PixelWindow),"parentItems").SetValue(top,new List<GameItem>());
        foreach (GraphNodeStorage parent in new GraphNodeStorage[]{null,top,contents[0]})
        {
            prop.SetValue(grid,parent);
            foreach (var needle in new GraphNodeStorage[]{owner,top,contents[0]})
                if (contains(grid,needle) != GraphUtils.FindParentEquals(grid,needle))
                    throw new Exception("Changed insertion parent check");
        }
        prop.SetValue(grid,null);
        owner.parentInventory = grid;
        grid.identifier = "inner";
        var outer = Blank<GameGridInventory>();
        outer.identifier = "outer";
        if (owner.GetParentWithIdentifier("inner") != null) throw new Exception("Parentless root matched itself");
        prop.SetValue(grid,outer);
        foreach (var id in new[]{"inner","outer","missing",null})
            if (owner.GetParentWithIdentifier(id) != GameItem.FindParentWithIdentifier(grid,id))
                throw new Exception("Parent lookup changed: "+id);
        // Multi-parent windows retain stock traversal order.
        var branch = Window(null);
        var secondary = Item(0);
        secondary.parentInventory = outer;
        AccessTools.Property(typeof(PixelWindow),"parentItems").SetValue(branch,new List<GameItem>{Item(0),secondary});
        prop.SetValue(grid,branch);
        if (!contains(grid,secondary)) throw new Exception("Missed custom ancestry");
        if (owner.GetParentWithIdentifier("outer") != outer) throw new Exception("Lost second parent");
        // Time the same stock entry with and without the standard single-parent shortcut.
        var middle = Item(0);
        middle.parentInventory = outer;
        prop.SetValue(grid,middle);
        Action parentsPass = () => {
            for (int i=0; i<1024; i++)
                if (owner.GetParentWithIdentifier("outer") != outer) throw new Exception("Lost outer root");
        };
        var stockParents = AccessTools.Field(parents,"Stock");
        stockParents.SetValue(null,false);
        var beforeParents = Measure(parentsPass);
        stockParents.SetValue(null,true);
        var afterParents = Measure(parentsPass);
        prop.SetValue(grid,null);
        owner.parentInventory = null;
        var sortType = mod.GetType("ProbablyMouseTweaks.Targeting.BatchGridSearch",true);
        var sort = (Action<List<GameItem>,Comparison<GameItem>>)AccessTools.Method(sortType,"SortForSearch")
            .CreateDelegate(typeof(Action<List<GameItem>,Comparison<GameItem>>));
        int comparisons = 0;
        int CompareCells(GameItem a, GameItem b)
        {
            comparisons++;
            int y = a.modifiedShape.minY.CompareTo(b.modifiedShape.minY);
            return y != 0 ? y : a.modifiedShape.minX.CompareTo(b.modifiedShape.minX);
        }
        void CheckSort(List<GameItem> input, bool expectShortcut)
        {
            var expected = input.ToList();
            expected.Sort(CompareCells);
            var enumerator = input.GetEnumerator();
            enumerator.MoveNext();
            comparisons = 0;
            sort(input,CompareCells);
            if (!input.SequenceEqual(expected) || (comparisons == 0) != expectShortcut)
                throw new Exception("Stock sort tie order or shortcut differs");
            try { enumerator.MoveNext(); }
            catch (InvalidOperationException) { return; }
            throw new Exception("Sort no longer invalidates enumerators");
        }
        CheckSort(contents.ToList(),true);
        CheckSort(contents.AsEnumerable().Reverse().ToList(),false);
        CheckSort(contents.Select(i=>(GameItem)Item(0)).ToList(),false);
        var afterShape = Measure(Shape);
        var afterFind = Measure(() => Lookup(pred));
        if (LateModifiers() != beforeLate || beforeLate != "enable:249,run:250" || contents.Count != 254)
            throw new Exception("Changed late modifier or underlying inventory");
        if (Modifiers() != baselineTrace || !trace.Contains("later:7") || !trace.Contains("state:253"))
            throw new Exception("Changed modifier callbacks");
        var scroll = Blank<ScrollElement>();
        AccessTools.Property(typeof(ScrollElement),"childElement").SetValue(scroll,target);
        var slot = Blank<GameSlotInventory>();
        AccessTools.Field(typeof(GameSlotInventory),"stolenUI").SetValue(slot,scroll);
        if (!pred(Window(slot),target)) throw new Exception("Slot-owned UI no longer reachable");
        var tabs = Blank<MachineryTabs>();
        var tabType = AccessTools.Inner(typeof(MachineryTabs),"Tab");
        var pages = (System.Collections.IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(tabType));
        foreach (var page in new PixelElement[] { grid, target })
        {
            object tab = FormatterServices.GetUninitializedObject(tabType);
            AccessTools.Field(tabType,"page").SetValue(tab,page);
            pages.Add(tab);
        }
        AccessTools.Field(typeof(MachineryTabs),"tabs").SetValue(tabs,pages);
        if (!pred(Window(tabs),target) || !pred(Window(tabs),grid))
            throw new Exception("Missing machine page");
        // The original window search never enters a GameItem, even if the item has a window.
        AccessTools.Property(typeof(GameItem),"contentWindow").SetValue(contents[0],Window(target));
        if (pred(windows[0],target)) throw new Exception("Descended into a stored item");
        var external = new Harmony("pmt.test.window-and-slot-extension");
        var childrenGetter = AccessTools.PropertyGetter(typeof(GameGridInventory),"children");
        var slotGetter = AccessTools.Method(typeof(GameGridInventory),"GetIncompleteItemInventorySlot");
        var warm = AccessTools.Method(mod.GetType("ProbablyMouseTweaks.Targeting.GridPlacementSearch",true),"WarmCompatibility");
        external.Patch(childrenGetter,postfix:new HarmonyMethod(typeof(ContainerDropProbe),nameof(AddWindowChild)));
        external.Patch(slotGetter,prefix:new HarmonyMethod(typeof(ContainerDropProbe),nameof(ObserveSlot)));
        warm.Invoke(null,null);
        injectedChild = target;
        if (!pred(windows[0],target)) throw new Exception("External child getter bypassed");
        slotReads = 0;
        Shape();
        if (slotReads != contents.Count * 2) throw new Exception("External slot getter bypassed");
        external.Unpatch(childrenGetter,HarmonyPatchType.All,external.Id);
        external.Unpatch(slotGetter,HarmonyPatchType.All,external.Id);
        warm.Invoke(null,null);
        string Pair((double median,double p95) v) => $"{v.median:F3}/{v.p95:F3}";
        return $"1024 parent lookups median/P95 {Pair(beforeParents)} -> {Pair(afterParents)} ms; window lookup median/P95 {Pair(beforeFind)} -> {Pair(afterFind)} ms; container shape {Pair(beforeShape)} -> {Pair(afterShape)} ms";
    }
}
