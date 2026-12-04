using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

public static class Probe
{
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
        (double median, double p95) RunLayout(int count)
        {
            items.Clear();
            items.AddRange(layout.Take(count));
            return Measure(grid, dragged, count);
        }
        var before = counts.Select(RunLayout).ToArray();
        var mod = Assembly.LoadFrom(Environment.GetEnvironmentVariable("PMT_GRID_DLL"));
        var type = mod.GetType("ProbablyMouseTweaks.Targeting.GridPlacementSearch", true);
        new Harmony("pmt.grid.test").CreateClassProcessor(type).Patch();
        var after = counts.Select(RunLayout).ToArray();
        items.RemoveAll(i => i.modifiedShape.minX >= 14 && i.modifiedShape.minY >= 28);
        var open = grid.TryFindOneValidInventorySlot(dragged, true);
        if (open?.itemGridShape.minX != 14 || open.itemGridShape.minY != 28)
            throw new Exception("Stale blocker after removal");

        var check = (Func<IEnumerable<GameItem>, Func<GameItem, bool>, SlotMarker, bool>)
            AccessTools.DeclaredMethod(type, "IsClear").CreateDelegate(
                typeof(Func<IEnumerable<GameItem>, Func<GameItem, bool>, SlotMarker, bool>));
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
        return "PASS 20000 comparisons; reopened slot (14,28)\n" + string.Join("\n", report);
    }
}
