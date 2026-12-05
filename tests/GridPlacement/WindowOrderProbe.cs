using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;
using UnityEngine;

// The standalone Mono fixture supplies the three Transform hierarchy reads used by the mod.
public static class WindowOrderProbe
{
    public static RectTransform Root, OtherRoot;
    public static int ChildCount, SiblingWrites;
    private static RectTransform Rect(int id)
    {
        var rect = (RectTransform)FormatterServices.GetUninitializedObject(typeof(RectTransform));
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(rect, new IntPtr(id));
        return rect;
    }

    private static PixelWindow Window(int id, bool movable)
    {
        var w = (PixelWindow)FormatterServices.GetUninitializedObject(typeof(PixelWindow));
        AccessTools.Field(typeof(PixelWindow), "canMove").SetValue(w, movable);
        var handler = (TreeNodeRender)FormatterServices.GetUninitializedObject(typeof(TreeNodeRender));
        AccessTools.Property(typeof(TreeNodeRender), "rectTransform").SetValue(handler, Rect(id));
        AccessTools.Property(typeof(PixelWindow), "handler").SetValue(w, handler);
        return w;
    }

    public static string Run(Assembly mod, Harmony harmony)
    {
        var type = mod.GetType("ProbablyMouseTweaks.Targeting.DropWindowOrder", true);
        var phases = mod.GetType("ProbablyMouseTweaks.Features.DropPhases", true);
        harmony.CreateClassProcessor(type).Patch();
        harmony.CreateClassProcessor(phases).Patch();
        var instructions = typeof(PatchProcessor).GetMethods().Single(m => m.Name == "GetCurrentInstructions" &&
            m.GetParameters()[1].ParameterType == typeof(int));
        foreach (var entry in new[] { AccessTools.Method(typeof(ItemMouseDragHandler), "EndDrag"),
            AccessTools.Method(typeof(ItemMultiSelectHandler), "EndGroupDrag") })
        {
            var il = (List<CodeInstruction>)instructions.Invoke(null, new object[] { entry, int.MaxValue, null });
            foreach (string part in new[] { "Placement", "Transfer", "FindWindows", "FocusWindows", "Cleanup" })
                if (!il.Any(i => i.Calls(AccessTools.Method(phases, part))))
                    throw new Exception("Missing drop timing: " + entry.Name + "/" + part);
        }
        var during = AccessTools.Field(type, "DuringDropFocus");
        var stock = AccessTools.Field(type, "StockAdopt");
        var choose = (Func<List<PixelWindow>,PixelWindow,RectTransform,List<PixelWindow>>)
            AccessTools.Method(type, "WindowsToMove").CreateDelegate(typeof(Func<List<PixelWindow>,PixelWindow,RectTransform,List<PixelWindow>>));
        Root = Rect(100);
        OtherRoot = Rect(101);
        ChildCount = 5;
        var children = Enumerable.Range(1, ChildCount).Select(id => Window(id, true)).ToList();
        var focused = children[2];
        if (!ReferenceEquals(choose(children, focused, Root), children)) throw new Exception("Optimized outside drop");
        during.SetValue(null, true);
        stock.SetValue(null, true);
        int cases = 0, hits = 0;
        var visible = new List<PixelWindow>();
        void Move(List<PixelWindow> order, PixelWindow w) { order.Remove(w); order.Add(w); }
        void Check()
        {
            foreach (var focus in children)
            {
                var expected = new List<PixelWindow>(children);
                foreach (var w in visible) if (w != focus && w.canMove) Move(expected, w);
                Move(expected, focus);
                var actual = new List<PixelWindow>(children);
                var chosen = choose(visible, focus, Root);
                foreach (var w in chosen) if (w != focus && w.canMove) Move(actual, w);
                Move(actual, focus);
                if (!actual.SequenceEqual(expected)) throw new Exception("Sibling order differs");
                if (visible.Any(w => w != focus) && chosen.Count == 0) hits++;
                cases++;
            }
            foreach (var w in children)
            {
                if (visible.Contains(w)) continue;
                visible.Add(w); Check(); visible.RemoveAt(visible.Count - 1);
            }
        }
        Check();
        if (hits == 0) throw new Exception("Window fast path never selected");
        visible.Add(Window(-1,true));
        if (choose(visible, focused, Root) != visible) throw new Exception("Would skip window reparenting");
        visible.Clear(); visible.Add(Window(-2,false)); visible.Add(children[4]);
        if (choose(visible, focused, Root).Count != 0) throw new Exception("Fixed window blocked matching suffix");
        stock.SetValue(null, false);
        if (choose(visible, focused, Root) != visible) throw new Exception("External Adopt patch bypassed");
        stock.SetValue(null, true);
        // Execute the game's patched entry point as well as the order comparison.
        var canvas = (Canvas)FormatterServices.GetUninitializedObject(typeof(Canvas));
        var handler = (WindowsHandler)FormatterServices.GetUninitializedObject(typeof(WindowsHandler));
        foreach (var obj in new UnityEngine.Object[] { canvas, handler })
            AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(obj, new IntPtr(1));
        AccessTools.Field(typeof(UIFamilyLayer), "floatingRoot").SetValue(null, Root);
        AccessTools.Field(typeof(UIFamilyLayer), "floatingCanvas").SetValue(null, canvas);
        WindowsHandler.current = handler;
        ChildCount = 25;
        var windows = Enumerable.Range(1, ChildCount).Select(id => Window(id, true)).ToList();
        AccessTools.Property(typeof(WindowsHandler), "visibleWindows").SetValue(handler, windows);
        during.SetValue(null, false);
        SiblingWrites = 0;
        UIFamilyLayer.BringWindowsToFront(windows[12]);
        int baseline = SiblingWrites;
        during.SetValue(null, true);
        SiblingWrites = 0;
        UIFamilyLayer.BringWindowsToFront(windows[12]);
        if (baseline != 25 || SiblingWrites != 1) throw new Exception($"Unexpected hierarchy writes {baseline}/{SiblingWrites}");
        during.SetValue(null, false);
        WindowsHandler.current = null;
        AccessTools.Field(typeof(UIFamilyLayer), "floatingCanvas").SetValue(null, null);
        AccessTools.Field(typeof(UIFamilyLayer), "floatingRoot").SetValue(null, null);
        return $"{cases} window orders, {hits} redundant passes skipped, 25 -> 1 hierarchy writes";
    }
}
