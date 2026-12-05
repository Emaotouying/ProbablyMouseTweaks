using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class GroupTransfers
{
    internal static string ComparePackage()
    {
        UISettings.current = (UISettings)FormatterServices.GetUninitializedObject(typeof(UISettings));
        UISettings.current.gridSize = 16;
        var mod = System.Reflection.Assembly.LoadFrom(Environment.GetEnvironmentVariable("PMT_GRID_DLL"));
        var harmony = new Harmony("pmt.transfer.benchmark");
        InstallRendererSubstitutes(harmony);
        foreach (string hook in new[] { "GridPlacementSearch", "GridSlotLookupHook", "GridWindowHook", "GridMembershipHook",
            "BatchGridSearch", "ItemInventoryWalk", "ContainerModifiers", "ContainerSprites", "TransferParents", "GridParentLookup" })
        {
            var type = mod.GetType("ProbablyMouseTweaks.Targeting." + hook);
            if (type != null) harmony.CreateClassProcessor(type).Patch();
        }
        var work = mod.GetType("ProbablyMouseTweaks.Features.DropWork");
        if (work != null)
        {
            harmony.CreateClassProcessor(work).Patch();
            AccessTools.Field(mod.GetType("ProbablyMouseTweaks.Features.DropPhases"), "Active").SetValue(null, true);
        }
        AccessTools.Method(mod.GetType("ProbablyMouseTweaks.Targeting.GridPlacementSearch"), "WarmCompatibility").Invoke(null,null);
        var report = Measure(out var outcomes);
        CheckChangingCallbacks();
        CheckReplacedShape();
        using (var hash = System.Security.Cryptography.SHA256.Create())
        {
            byte[] trace = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", outcomes));
            return "PASS " + report + "; callback checks = " + outcomes.Last().Split('/')[1] + "; trace = " + BitConverter.ToString(hash.ComputeHash(trace)).Replace("-", "");
        }
    }

    internal static void CheckChangingCallbacks()
    {
        var fixedGrid = Grid(30, new List<GameItem>());
        var scroll = (GameGridScrollableInventory)FormatterServices.GetUninitializedObject(typeof(GameGridScrollableInventory));
        AccessTools.Property(typeof(GameGridScrollableInventory), "width").SetValue(scroll,16);
        AccessTools.Property(typeof(GameGridScrollableInventory), "height").SetValue(scroll,30);
        foreach (GameInventory grid in new GameInventory[] { fixedGrid, scroll })
        {
            var trace = new List<string>();
            var item = Item(null,0);
            item.mayInventoryAddItemFunc = (i,g) => { trace.Add("item"); return true; };
            Func<GameItem,GameInventory,bool> replacement = (i,g) => { trace.Add("replacement"); return false; };
            grid.mayInventoryAddItemFunc = (i,g) => {
                trace.Add("outer");
                grid.mayInventoryAddItemFunc = replacement;
                if (grid.MayHaveValidInventorySlot(item)) throw new Exception("Stale callback in nested query");
                return true;
            };
            grid.mayInventoryAddItemFunc += (i,g) => { trace.Add("tail"); return false; };
            if (!grid.MayHaveValidInventorySlot(item) || grid.MayHaveValidInventorySlot(item) ||
                string.Join(",",trace) != "item,outer,item,replacement,tail,item,replacement")
                throw new Exception("Changed multicast order or result");
            var failure = new InvalidOperationException();
            grid.mayInventoryAddItemFunc = (i,g) => throw failure;
            grid.mayInventoryAddItemFunc += (i,g) => throw new Exception("Called after failure");
            try { grid.MayHaveValidInventorySlot(item); }
            catch (InvalidOperationException thrown) when (ReferenceEquals(thrown,failure)) { continue; }
            throw new Exception("Did not propagate callback exception");
        }
    }

    private sealed class MoveBlockerOnRead : GridShapeBuilder, GridShape
    {
        internal GridShapeBuilder Blocker;
        internal int Reads;
        byte GridShape.GetLocal(int x, int y)
        {
            Reads++;
            Blocker.SetPosition(15,10);
            return 0;
        }
    }

    private static void CheckReplacedShape()
    {
        var scroll = (GameGridScrollableInventory)FormatterServices.GetUninitializedObject(typeof(GameGridScrollableInventory));
        AccessTools.Property(typeof(GameGridScrollableInventory), "width").SetValue(scroll,16);
        AccessTools.Property(typeof(GameGridScrollableInventory), "height").SetValue(scroll,30);
        var fixedItems = new List<GameItem>();
        var scrollItems = new List<GameItem>();
        AccessTools.Field(typeof(GameGridScrollableInventory),"items").SetValue(scroll,scrollItems);
        foreach (var (grid,residents) in new[] { ((GameInventory)Grid(30,fixedItems),fixedItems), (scroll,scrollItems) })
        {
            residents.AddRange(Enumerable.Range(0,32).Select(i => Item(grid,i)));
            var incoming = Item(null,6);
            SlotMarker ProbeSlot() => grid.TryInventorySlot(incoming,1,incoming.modifiedShape);
            if (ProbeSlot().numTransfer != 0) throw new Exception("Expected an occupied cell");
            var replacement = new MoveBlockerOnRead { Blocker = (GridShapeBuilder)residents[6].modifiedShape };
            replacement.SetDataFill(1,1,0).SetPosition(6,0);
            grid.mayInventoryAddItemFunc = (item, inv) => {
                residents[0].modifiedShape = replacement;
                return true;
            };
            var slot = ProbeSlot();
            if (replacement.Reads != 1 || slot.numTransfer != 1)
                throw new Exception($"Stale blocker after callback: shape reads={replacement.Reads}, accepted={slot.numTransfer}");
        }
    }

    private static bool SkipDrawing() => false;

    private static bool RefreshResidents(List<GameItem> ___items)
    {
        foreach (GameItem resident in ___items) resident.Validate();
        return false;
    }

    internal static void InstallRendererSubstitutes(Harmony harmony)
    {
        var skip = new HarmonyMethod(typeof(GroupTransfers), nameof(SkipDrawing));
        foreach (string method in new[] { "SetRenderingParent", "RemoveRenderingParent" })
            harmony.Patch(AccessTools.Method(typeof(PixelElement), method), prefix: skip);
        harmony.Patch(AccessTools.Method(typeof(GameItemElement), "ValidateSelectLocked"), prefix: skip);
        harmony.Patch(AccessTools.Method(typeof(GameGridInventory), "Validate"),
            prefix: new HarmonyMethod(typeof(GroupTransfers), nameof(RefreshResidents)));
        OverlayHandler.current = (OverlayHandler)FormatterServices.GetUninitializedObject(typeof(OverlayHandler));
    }

    private static GameGridInventory Grid(int height, List<GameItem> items)
    {
        var grid = (GameGridInventory)FormatterServices.GetUninitializedObject(typeof(GameGridInventory));
        AccessTools.Field(typeof(GameGridInventory), "items").SetValue(grid, items);
        AccessTools.Property(typeof(GameGridInventory), "inventoryShape").SetValue(grid,
            new GridShapeBuilder(16, height).SetDataFill(0));
        return grid;
    }

    private static GameItem Item(GameInventory home, int cell)
    {
        var item = (GameItem)FormatterServices.GetUninitializedObject(typeof(GameItemElement));
        item.shape = new GridShapeBuilder(1, 1).SetDataFill(1);
        item.modifiedShape = new GridShapeBuilder(item.shape).SetPosition(cell % 16, cell / 16);
        item.modifiedState = item.state = new TagSystem();
        item.unitCount = 1;
        item.parentInventory = home;
        return item;
    }

    internal static string Measure(out List<string> outcomes)
    {
        outcomes = new List<string>();
        var report = new List<string>();
        foreach (string mode in new[] { "empty", "half", "stack", "limited", "callback" })
        {
            var samples = new List<double>();
            for (int pass = 0; pass < 22; pass++)
            {
                var oldItems = new List<GameItem>();
                var residents = new List<GameItem>();
                var source = Grid(30, oldItems);
                var dest = Grid(mode == "limited" ? 10 : 30, residents);
                int occupied = mode == "empty" ? 0 : mode == "limited" ? 12 : 152;
                var incoming = Enumerable.Range(0, 152).Select(i => Item(source, i)).ToArray();
                oldItems.AddRange(incoming);
                residents.AddRange(Enumerable.Range(0, occupied).Select(i => Item(dest, i)));
                if (mode == "stack")
                {
                    foreach (var item in incoming.Concat(residents))
                        item.mayStackItemFunc = (a,b) => true;
                    dest.maxSlotAmountItemFunc = (item, inv, slot) => 999;
                }
                int checks = 0;
                if (mode == "callback")
                    dest.mayInventoryAddItemFunc = (item, inv) => {
                        if (++checks == 5) ((GridShapeBuilder)residents[0].modifiedShape).SetPosition(15,29);
                        return true;
                    };
                var events = new List<int>();
                for (int i = 0; i < incoming.Length; i++)
                {
                    int id = i;
                    incoming[i].onSlotRemoveItemFunc = (item,inv,slot) => events.Add(id);
                    incoming[i].onSlotAddItemFunc = (item,inv,slot) => events.Add(~id);
                    incoming[i].onChangeAmountItemFunc = item => events.Add(1000 + id);
                }
                long start = Stopwatch.GetTimestamp();
                int moved = 0;
                foreach (var item in incoming) moved += 1 - GraphUtils.TryAcceptAll(dest, item);
                foreach (var item in incoming) item.Validate();
                double elapsed = (Stopwatch.GetTimestamp() - start) * 1000d / Stopwatch.Frequency;
                if (pass > 0) samples.Add(elapsed);
                int expected = mode == "limited" ? 148 : 152;
                if (moved != expected || oldItems.Count != incoming.Length - expected ||
                    residents.Sum(item => item.unitCount) != occupied + expected ||
                    oldItems.Any(item => item.parentInventory != source) || residents.Any(item => item.parentInventory != dest))
                    throw new Exception($"Transfer {mode}: moved={moved} source={oldItems.Count} dest={residents.Count} total={residents.Sum(item => item.unitCount)}");
                if (pass == 0)
                    outcomes.Add(mode + "/" + checks + "/" + string.Join(",", events) + "/" +
                        string.Join(",", residents.Select(item => item.modifiedShape.minX + 16 * item.modifiedShape.minY + ":" + item.unitCount)) +
                        "/" + string.Join(",", incoming.Select(item => item.parentInventory == dest ? item.modifiedShape.minX + 16 * item.modifiedShape.minY : -1)));
            }
            samples.Sort();
            report.Add($"{mode} median/P95 {samples[10]:F2}/{samples[19]:F2} ms");
        }
        return string.Join(", ", report);
    }
}
