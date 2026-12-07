using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

public static class Probe
{
    private static void ReversePublicView(List<GameItem> __result) => __result.Reverse();

    private sealed class ObservedShape : GridShapeBuilder, GridShape
    {
        internal int Reads;
        byte GridShape.GetLocal(int x, int y)
        {
            Reads++;
            return GetLocal(x, y);
        }
    }

    private static GameItem Item(int x, int y, int size)
    {
        var item = (GameItem)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        item.modifiedState = new TagSystem();
        item.unitCount = 2;
        item.modifiedShape = new GridShapeBuilder(size, size).SetDataFill(1).SetPosition(x, y);
        return item;
    }

    private static (double median, double p95) Measure(GameGridInventory grid, GameItem dragged, int count)
    {
        var times = new List<double>();
        for (int i = 0; i < 106; i++)
        {
            long start = Stopwatch.GetTimestamp();
            var result = grid.TryFindOneValidInventorySlot(dragged, true);
            if (count == 480 ? result != null :
                result?.itemGridShape.minX != count % 16 || result.itemGridShape.minY != count / 16)
                throw new Exception("Unexpected first available position");
            if (i >= 5)
                times.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
        }
        times.Sort();
        return (times[50], times[95]);
    }

    public static string Run()
    {
        try { return Compare(); }
        catch (Exception e) { return e.ToString(); }
    }

    public static string RunStartup()
    {
        try
        {
            var mod = Assembly.LoadFrom(Environment.GetEnvironmentVariable("PMT_GRID_DLL"));
            var harmony = new Harmony("probably_mouse_tweaks");
            harmony.PatchAll(mod);
            AccessTools.Method(mod.GetType("ProbablyMouseTweaks.Targeting.GridPlacementSearch", true),
                "WarmCompatibility").Invoke(null, null);
            return "PASS complete patch install, targets=" + harmony.GetPatchedMethods().Count();
        }
        catch (Exception e) { return e.ToString(); }
    }

    public static string RunTransfers()
    {
        try { return GroupTransfers.ComparePackage(); }
        catch (Exception e) { return e.ToString(); }
    }

    private static string Compare()
    {
        var grid = (GameGridInventory)FormatterServices.GetUninitializedObject(typeof(GameGridInventory));
        UISettings.current = (UISettings)FormatterServices.GetUninitializedObject(typeof(UISettings));
        UISettings.current.gridSize = 16;
        var items = Enumerable.Range(0, 480).Select(i => Item(i % 16, i / 16, 1)).ToList();
        AccessTools.Field(typeof(GameGridInventory), "items").SetValue(grid, items);
        typeof(GameGridInventory).GetProperty("inventoryShape").SetValue(grid,
            new GridShapeBuilder(16, 30).SetDataFill(0));
        var dragged = Item(0, 0, 2);
        var layout = items.ToArray();
        var counts = new[] { 53, 152, 480 };
        double BatchSearch(int occupied)
        {
            var batch = Enumerable.Range(0, 152).Select(i => Item(i % 16, i / 16, 1)).ToArray();
            var samples = new List<double>();
            for (int pass = 0; pass < 12; pass++)
            {
                items.Clear();
                items.AddRange(layout.Take(occupied));
                long ticks = 0;
                for (int i = 0; i < batch.Length; i++)
                {
                    long start = Stopwatch.GetTimestamp();
                    var result = grid.TryFindOneValidInventorySlot(batch[i]);
                    ticks += Stopwatch.GetTimestamp() - start;
                    int cell = occupied + i;
                    if (result?.itemGridShape.minX != cell % 16 || result.itemGridShape.minY != cell / 16)
                        throw new Exception("Unexpected batch landing at " + cell);
                    batch[i].modifiedShape = new GridShapeBuilder(result.itemGridShape);
                    items.Add(batch[i]);
                }
                if (pass > 0) samples.Add(ticks * 1000d / Stopwatch.Frequency);
            }
            samples.Sort();
            return samples[samples.Count / 2];
        }
        var batchBefore = new[] { BatchSearch(0), BatchSearch(152) };
        (double median, double p95) RunLayout(int count)
        {
            items.Clear();
            items.AddRange(layout.Take(count));
            return Measure(grid, dragged, count);
        }
        var before = counts.Select(RunLayout).ToArray();
        double SlotPass()
        {
            items.Clear();
            items.AddRange(layout.Take(152));
            var times = new List<double>(101);
            for (int pass = 0; pass < 106; pass++)
            {
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < items.Count; i++)
                    if (grid.GetIncompleteItemInventorySlot(items[i]).index != i)
                        throw new Exception("Wrong slot ordinal");
                if (pass < 5) continue;
                times.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
            }
            times.Sort();
            return times[50];
        }
        var slotsBefore = SlotPass();
        double ValidatePass()
        {
            var samples = new List<double>();
            for (int pass = 0; pass < 106; pass++)
            {
                long start = Stopwatch.GetTimestamp();
                foreach (var item in items)
                    if (!grid.CheckInventorySlotStillValid(item, item.modifiedShape, item.modifiedState))
                        throw new Exception("Existing non-overlapping slot became invalid");
                if (pass >= 5)
                    samples.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
            }
            samples.Sort();
            return samples[50];
        }
        var validBefore = ValidatePass();
        double GroupPass()
        {
            var ignored = items.Where((_, i) => (i & 1) == 0).ToList();
            var samples = new List<double>();
            for (int pass = 0; pass < 106; pass++)
            {
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < items.Count; i++)
                    if (grid.CheckShapePlacement(dragged, items[i].modifiedShape, ignored) != ((i & 1) == 0))
                        throw new Exception("Group placement ignored the wrong resident");
                if (pass >= 5)
                    samples.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
            }
            samples.Sort();
            return samples[50];
        }
        var groupBefore = GroupPass();
        var mod = Assembly.LoadFrom(Environment.GetEnvironmentVariable("PMT_GRID_DLL"));
        var type = mod.GetType("ProbablyMouseTweaks.Targeting.GridPlacementSearch", true);
        var harmony = new Harmony("pmt.grid.test");
        harmony.CreateClassProcessor(type).Patch();
        foreach (string hook in new[] { "GridSlotLookupHook", "GridWindowHook", "GridMembershipHook" })
            harmony.CreateClassProcessor(mod.GetType("ProbablyMouseTweaks.Targeting." + hook, true)).Patch();
        var indexType = mod.GetType("ProbablyMouseTweaks.Targeting.GridInventoryIndex", true);
        var readInstructions = typeof(PatchProcessor).GetMethods().Single(
            m => m.Name == "GetCurrentInstructions" && m.GetParameters()[1].ParameterType == typeof(int));
        GroupTransfers.InstallRendererSubstitutes(harmony);
        string transfersBefore = GroupTransfers.Measure(out var referenceTransfers);
        foreach (string hook in new[] { "BatchGridSearch", "ItemInventoryWalk" })
            harmony.CreateClassProcessor(mod.GetType("ProbablyMouseTweaks.Targeting." + hook, true)).Patch();
        AccessTools.Method(type, "WarmCompatibility").Invoke(null, null);
        string windowOrders = WindowOrderProbe.Run(mod, harmony);
        string transfersAfter = GroupTransfers.Measure(out var actualTransfers);
        if (!referenceTransfers.SequenceEqual(actualTransfers)) throw new Exception("Batch transfer callback or placement mismatch");
        string containers = ContainerDropProbe.Run(mod, harmony);
        var windowHook = mod.GetType("ProbablyMouseTweaks.Targeting.GridWindowHook", true);
        var register = AccessTools.Method(windowHook, "AddShownWindow");
        var addWindow = AccessTools.Method(typeof(WindowsHandler), "TryAddWindow");
        var showAt = AccessTools.DeclaredMethod(typeof(PixelWindow), "Show",
            new[] { typeof(UnityEngine.Vector2), typeof(UnityEngine.Vector2), typeof(bool) });
        foreach (var method in typeof(PixelWindow).GetMethods().Where(m => m.Name == "Show" || m.Name == "ToFront"))
        {
            var body = (List<CodeInstruction>)readInstructions.Invoke(null, new object[] { method, int.MaxValue, null });
            bool refocus = method.Name == "ToFront";
            bool forwards = method.Name == "Show" && method.GetParameters().Length == 2;
            if (body.Count(i => i.Calls(register)) != (refocus || forwards ? 0 : 1) ||
                body.Count(i => i.Calls(addWindow)) != (refocus ? 1 : 0) ||
                (forwards && !body.Any(i => i.Calls(showAt))))
                throw new Exception("Unexpected window registration path: " + method);
        }
        foreach (var inventoryType in new[] { typeof(GameGridInventory), typeof(GameGridScrollableInventory) })
            foreach (var name in new[] { "GetIncompleteItemInventorySlot", "GetItemInventorySlot",
                "TryInventorySlot", "CheckInventorySlotStillValid", "CheckShapePlacement" })
            {
                var original = inventoryType.GetMethods(BindingFlags.Instance | BindingFlags.DeclaredOnly |
                    BindingFlags.Public).Single(m => m.Name == name);
                var body = (List<CodeInstruction>)readInstructions.Invoke(null,
                    new object[] { original, int.MaxValue, null });
                var lookup = name.StartsWith("Get");
                if (!body.Any(i => i.operand is MethodInfo m && m.DeclaringType == (lookup ? indexType : type)
                    && m.Name == (lookup ? "Lookup" : name == "CheckShapePlacement" ? "IsGroupClear" : "IsClear")))
                    throw new Exception("Unmodified query: " + inventoryType.Name + "." + name);
            }
        var work = (Action<long>)AccessTools.Method(indexType, "Work").CreateDelegate(typeof(Action<long>));
        var window = (PixelWindow)FormatterServices.GetUninitializedObject(typeof(PixelWindow));
        typeof(PixelWindow).GetProperty("childElement").SetValue(window, grid);
        var walkType = mod.GetType("ProbablyMouseTweaks.Targeting.ItemInventoryWalk", true);
        var find = (Func<GraphNodeStorage, Func<GameInventory,bool>, Func<GameInventory,bool>, List<GameInventory>>)
            AccessTools.Method(walkType, "Inventories").CreateDelegate(
                typeof(Func<GraphNodeStorage, Func<GameInventory,bool>, Func<GameInventory,bool>, List<GameInventory>>));
        var leaf = Item(0, 0, 1);
        foreach (string property in new[] { "contentWindow", "examineWindow" })
        {
            AccessTools.Property(typeof(GameItem), property).SetValue(leaf, window);
            if (!find(leaf, null, null).SequenceEqual(new[] { grid })) throw new Exception("Lost inventory: " + property);
            AccessTools.Property(typeof(GameItem), property).SetValue(leaf, null);
        }
        double EmptyWalk(Func<GraphNodeStorage, Func<GameInventory,bool>, Func<GameInventory,bool>, List<GameInventory>> query)
        {
            var samples = new List<double>();
            for (int pass = 0; pass < 22; pass++)
            {
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < 34732; i++)
                    if (query(leaf, null, null).Count != 0) throw new Exception("Leaf acquired a child");
                if (pass > 0) samples.Add((Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency);
            }
            samples.Sort();
            return samples[10];
        }
        double walkBefore = EmptyWalk(GraphUtils.FindChildrenType<GameInventory>), walkAfter = EmptyWalk(find);
        foreach (var method in new[] { AccessTools.Method(typeof(GameItemElement), "ValidateSelectLocked"),
            AccessTools.Method(typeof(GameItem), "ComputeModifiedShapeState") })
            if (!((List<CodeInstruction>)readInstructions.Invoke(null, new object[] { method, int.MaxValue, null }))
                .Any(i => i.Calls(AccessTools.Method(walkType, "Inventories"))))
                throw new Exception("Missing leaf optimization: " + method);
        var show = (Action<PixelWindow>)AccessTools.Method(indexType, "ScheduleWindow").CreateDelegate(typeof(Action<PixelWindow>));
        var pending = (System.Collections.ICollection)AccessTools.Field(indexType, "Pending").GetValue(null);
        AccessTools.Method(indexType, "BeginLoad").Invoke(null, null);
        show(window);
        if (pending.Count != 0) throw new Exception("Queued during save decoding");
        AccessTools.Method(indexType, "EndLoad").Invoke(null, null);
        show(window);
        show(window);
        if (pending.Count != 1) throw new Exception("Window warmup not deduplicated");
        work(0);
        if (pending.Count != 1) throw new Exception("Single slice rebuilt the whole inventory");
        items.RemoveRange(0, 7);
        items.Reverse();
        work(Stopwatch.Frequency);
        if (pending.Count != 0) throw new Exception("Warmup never finished");
        show(window);
        if (pending.Count != 0) throw new Exception("Refocusing restarted warmup");
        var dirty = (Action<List<GameItem>>)AccessTools.Method(indexType, "MembershipChanged")
            .CreateDelegate(typeof(Action<List<GameItem>>));
        dirty(items);
        work(0);
        items.Reverse();
        dirty(items);
        dirty(items);
        if (pending.Count != 1) throw new Exception("Repeated changes queued multiple builds");
        work(Stopwatch.Frequency);
        if (pending.Count != 0) throw new Exception("Reordered inventory did not finish warming");
        var slotsAfter = SlotPass();
        var validAfter = ValidatePass();
        var groupAfter = GroupPass();
        items.Reverse();
        items.Insert(0, items[17]);
        items.RemoveAt(9);
        for (int i = items.Count - 1; i >= 0; i--)
        {
            GameItem item = items[i];
            int expected = items.IndexOf(item);
            if (grid.GetIncompleteItemInventorySlot(item).index != expected ||
                grid.GetItemInventorySlot(item).index != expected)
                throw new Exception("Stale slot after reorder or duplicate");
        }
        if (grid.GetIncompleteItemInventorySlot(dragged).index != -1)
            throw new Exception("Missing item acquired slot");
        var scrollGrid = (GameGridScrollableInventory)FormatterServices.GetUninitializedObject(typeof(GameGridScrollableInventory));
        AccessTools.Field(typeof(GameGridScrollableInventory), "items").SetValue(scrollGrid, items);
        scrollGrid.overrideLockInsert = true;
        foreach (GameItem item in items)
            if (scrollGrid.GetIncompleteItemInventorySlot(item).index != items.IndexOf(item) ||
                scrollGrid.GetItemInventorySlot(item).index != items.IndexOf(item))
                throw new Exception("Scrollable grid slot mismatch");
        scrollGrid.overrideLockInsert = false;
        typeof(GameGridScrollableInventory).GetProperty("width").SetValue(scrollGrid, 16);
        typeof(GameGridScrollableInventory).GetProperty("height").SetValue(scrollGrid, 30);
        var denseScroll = layout.Take(48).ToList();
        AccessTools.Field(typeof(GameGridScrollableInventory), "items").SetValue(scrollGrid, denseScroll);
        var single = Item(0, 0, 1);
        var scrollLanding = scrollGrid.TryFindOneValidInventorySlot(single);
        if (scrollLanding?.itemGridShape.minX != 0 || scrollLanding.itemGridShape.minY != 3)
            throw new Exception("Scrollable batch landing mismatch");
        denseScroll.RemoveAt(18);
        scrollLanding = scrollGrid.TryFindOneValidInventorySlot(single);
        if (scrollLanding?.itemGridShape.minX != 2 || scrollLanding.itemGridShape.minY != 1)
            throw new Exception("Skipped a hole in the scrollable inventory");
        AccessTools.Field(typeof(GameGridScrollableInventory), "items").SetValue(scrollGrid, items);
        var ignoredAll = new List<GameItem>(items);
        if (!scrollGrid.CheckShapePlacement(dragged, items[0].modifiedShape, ignoredAll) ||
            scrollGrid.CheckShapePlacement(dragged, items[0].modifiedShape, new List<GameItem>()))
            throw new Exception("Scrollable group placement mismatch");
        var batchAfter = new[] { BatchSearch(0), BatchSearch(152) };
        var after = counts.Select(RunLayout).ToArray();
        items.RemoveAll(i => i.modifiedShape.minX >= 14 && i.modifiedShape.minY >= 28);
        var open = grid.TryFindOneValidInventorySlot(dragged, true);
        if (open?.itemGridShape.minX != 14 || open.itemGridShape.minY != 28)
            throw new Exception("Stale blocker after removal");

        var check = (Func<IEnumerable<GameItem>, Func<GameItem, bool>, SlotMarker, bool>)
            AccessTools.DeclaredMethod(type, "IsClear").CreateDelegate(
                typeof(Func<IEnumerable<GameItem>, Func<GameItem, bool>, SlotMarker, bool>));
        var fitsMask = (Func<GridShape,GridShape,Func<byte,byte,bool>,bool>)AccessTools.Method(type,"FitsMask")
            .CreateDelegate(typeof(Func<GridShape,GridShape,Func<byte,byte,bool>,bool>));
        var fitsRect = (Func<GridShape,int,int,Func<byte,byte,bool>,bool>)AccessTools.Method(type,"FitsRect")
            .CreateDelegate(typeof(Func<GridShape,int,int,Func<byte,byte,bool>,bool>));
        var mask = new GridShapeBuilder().SetData(new byte[]{1,0,2,1,0,1},3);
        mask.outside = 2;
        Func<byte,byte,bool> condition = (q,m) => q != 1 || m == 0;
        foreach (var q in new[]{new GridShapeBuilder(1,1),new GridShapeBuilder(2,1)})
        for (int orientation=0; orientation<4; orientation++)
        for (int flags=0; flags<4; flags++)
        for (int x=-2; x<4; x++)
        for (int y=-2; y<4; y++)
        for (byte value=0; value<3; value++)
        {
            q.SetDataFill(value).SetTransform(x,y,(flags&1)!=0,orientation);
            mask.SetTransform(-1,1,(flags&2)!=0,(x+2)%4);
            if (fitsRect(q,3,2,condition) != ((GridShape)q).FullyIntersectsRect(3,2,condition) ||
                fitsMask(q,mask,condition) != ((GridShape)q).FullyIntersects(mask,condition))
                throw new Exception("Cell mask or rectangular bounds changed");
        }
        var random = new Random(23);
        var slot = new SlotMarker();
        int take = 1;
        Func<GameItem, bool> allowed = i => (i == slot.item && take >= i.unitCount) ||
            !slot.itemGridShape.Intersects(i.modifiedShape);
        slot.item = dragged;
        slot.itemGridShape = ((GridShapeBuilder)dragged.modifiedShape).SetPosition(8, 8);
        check(items, allowed, slot);
        var observed = new ObservedShape();
        items[0].modifiedShape = observed;
        bool reference = items.All(allowed);
        int referenceReads = observed.Reads;
        observed.Reads = 0;
        if (check(items, allowed, slot) != reference || observed.Reads != referenceReads || referenceReads == 0)
            throw new Exception("Custom shape callback order changed");
        items[0].modifiedShape = Item(0, 0, 1).modifiedShape;
        var probe = new GridShapeBuilder().SetData(new byte[] { 0, 1, 2, 0, 1, 0 }, 3);
        for (int n = 0; n < 20000; n++)
        {
            if (n % 13 == 0) items.Reverse();
            if (n % 31 == 0) work(0);
            var resident = (GridShapeBuilder)items[random.Next(items.Count)].modifiedShape;
            resident.SetTransform(random.Next(-2, 18), random.Next(-2, 32), n % 2 == 0, n % 4);
            resident.outside = (byte)(n % 3);
            resident.SetDataFill((byte)(n % 3));
            slot.item = items[random.Next(items.Count)];
            take = 1 + n % 2;
            slot.itemGridShape = n % 3 == 0 ? slot.item.modifiedShape :
                probe.SetTransform(random.Next(16), random.Next(30), n % 2 == 0, n % 4);
            if (check(items, allowed, slot) != items.All(allowed))
                throw new Exception("Collision mismatch at " + n);
        }
        var report = counts.Select((count, i) => $"{count} residents: median " +
            $"{before[i].median:F3} -> {after[i].median:F3} ms, P95 {before[i].p95:F3} -> {after[i].p95:F3} ms");
        AccessTools.Method(indexType, "BeginLoad").Invoke(null, null);
        if (pending.Count != 0) throw new Exception("Save switch retained pending inventory");
        harmony.Patch(AccessTools.PropertyGetter(typeof(GameGridInventory), "childItems"),
            postfix: new HarmonyMethod(AccessTools.Method(typeof(Probe), nameof(ReversePublicView))));
        AccessTools.Method(indexType, "EndLoad").Invoke(null, null);
        if (grid.GetIncompleteItemInventorySlot(items[0]).index != items.Count - 1)
            throw new Exception("Patched inventory view was bypassed");
        ToolUseProbe.Run(mod);
        return $"PASS dropper cursor and dismantling; 20000 comparisons; {windowOrders}; {containers}; 152 slot queries: {slotsBefore:F3} -> {slotsAfter:F3} ms; " +
            $"152 full validations: {validBefore:F3} -> {validAfter:F3} ms; " +
            $"152 group placements: {groupBefore:F3} -> {groupAfter:F3} ms; reopened slot (14,28)\n" +
            string.Join("\n", report) + $"\n152 sequential searches (empty / 152 occupied): " +
            $"{batchBefore[0]:F2} -> {batchAfter[0]:F2} ms / {batchBefore[1]:F2} -> {batchAfter[1]:F2} ms\n" +
            $"34732 leaf inventory walks: {walkBefore:F2} -> {walkAfter:F2} ms\n.13 logic: {transfersBefore}\n.14 logic: {transfersAfter}";
    }
}
