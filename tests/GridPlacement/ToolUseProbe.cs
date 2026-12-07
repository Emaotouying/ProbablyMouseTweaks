using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using HarmonyLib;

internal static class ToolUseProbe
{
    private static readonly List<string> Parts = new List<string>();
    private static readonly List<int> CursorVolumes = new List<int>();

    private static T Blank<T>() => (T)FormatterServices.GetUninitializedObject(typeof(T));
    private static GameItemElement Item(string id)
    {
        var item = Blank<GameItemElement>();
        item.identifier = id;
        item.state = item.modifiedState = new TagSystem();
        var render = Blank<TreeNodeRender>();
        AccessTools.Field(typeof(UnityEngine.Object), "m_CachedPtr").SetValue(render,new IntPtr(1));
        AccessTools.Property(typeof(GameItemElement),"handler").SetValue(item,render);
        return item;
    }

    private static bool Eligible(GameItem __instance, GameItem targetItem, ref bool __result)
    {
        __result = __instance.mayThisTargetItemFunc?.Invoke(__instance,targetItem) == true;
        return false;
    }

    private static bool Dispatch(GameItem __instance, GameItem targetItem)
    {
        __instance.onThisTargetItemFunc(__instance,targetItem);
        return false;
    }

    private static bool Destroy(GameItemElement __instance)
    {
        AccessTools.Field(typeof(GameItemElement),"destroyed").SetValue(__instance,true);
        return false;
    }

    private static bool MakePart(string identifier, ref GameItem __result)
    {
        __result = Item(identifier);
        return false;
    }

    private static bool ReceivePart(GameItem item) { Parts.Add(item.identifier); return false; }
    private static bool NoRender() => false;
    private static bool Cursor(GameItem item)
    {
        CursorVolumes.Add(item.state.GetTag("CURRENT_PART_WATER").GetInt());
        return false;
    }

    internal static void Run(Assembly mod)
    {
        var h = new Harmony("pmt.test.tool-use");
        void Patch(MethodInfo method,string hook) =>
            h.Patch(method,prefix:new HarmonyMethod(typeof(ToolUseProbe),hook));
        Patch(AccessTools.Method(typeof(GameItem),"MayTarget"),nameof(Eligible));
        Patch(AccessTools.Method(typeof(GameItem),"CanTarget"),nameof(Eligible));
        Patch(AccessTools.Method(typeof(GameItem),"Target"),nameof(Dispatch));
        Patch(AccessTools.DeclaredMethod(typeof(GameItemElement),"Destroy"),nameof(Destroy));
        Patch(AccessTools.DeclaredMethod(typeof(DirectoryMaster),"Item",new[]{typeof(string),typeof(bool)}),nameof(MakePart));
        Patch(AccessTools.DeclaredMethod(typeof(GraphUtils),"EmporiumTryAdd",new[]{typeof(GraphNodeStorage),typeof(GameItem)}),nameof(ReceivePart));
        Patch(AccessTools.Method(typeof(ItemSelectHandler),"ShowEquipCursor"),nameof(Cursor));
        Patch(AccessTools.Method(typeof(GameItemElement),"UpdateFakeReal"),nameof(NoRender));
        Patch(AccessTools.Method(typeof(GameItemElement),"HandleInnateModSprite"),nameof(NoRender));

        var trigger = mod.GetType("ProbablyMouseTweaks.Features.TriggerKeyApply",true);
        var apply = (Action<GameItemElement,GameItem,int>)AccessTools.Method(trigger,"Apply")
            .CreateDelegate(typeof(Action<GameItemElement,GameItem,int>));
        var endHold = (Action)AccessTools.Method(trigger,"EndHold").CreateDelegate(typeof(Action));
        var tool = Item("screwdriver");
        var dismantle = typeof(ToolDirectory).GetNestedTypes(AccessTools.all).SelectMany(t=>t.GetMethods(AccessTools.all))
            .Single(m=>m.Name.StartsWith("<CreateScrewdriver>") && m.ReturnType == typeof(void) && m.GetParameters().Length == 2);
        tool.onThisTargetItemFunc = (Action<GameItem,GameItem>)dismantle.CreateDelegate(typeof(Action<GameItem,GameItem>),
            Activator.CreateInstance(dismantle.DeclaringType,true));
        tool.mayThisTargetItemFunc = (s,t)=>t.identifier=="system_module_ruined";
        Parts.Clear();
        foreach (bool reversed in new[]{false,true})
        {
            var module = Item("system_module_ruined");
            for (int click=0; click<3; click++)
            {
                apply(reversed ? module : tool,reversed ? tool : module,1);
                endHold();
            }
        }
        var expected = new[]{"common_electronic","printer_plastic","junk"};
        if (!Parts.SequenceEqual(expected.Concat(expected))) throw new Exception("Dismantling duplicated or lost parts");

        var handler = Blank<ItemSelectHandler>();
        var brush = mod.GetType("ProbablyMouseTweaks.Features.EquipBrush",true);
        var brushUse = (Action<ItemSelectHandler,GameItem,GameItem>)AccessTools.Method(brush,"ApplyTool")
            .CreateDelegate(typeof(Action<ItemSelectHandler,GameItem,GameItem>));
        foreach (var id in new[]{"1ml_dropper","5ml_dropper"})
        {
            var dropper = Item(id);
            dropper.state.EnableTag(WaterHelper.LIQUID_CONTAINER_DROPPER_TAG);
            dropper.mayThisTargetItemFunc = (s,t)=>true;
            dropper.onThisTargetItemFunc = (s,t)=>s.state.GetTag("CURRENT_PART_WATER").Enable().SetInt(t.identifier=="fill"?1000:0);
            AccessTools.Field(typeof(ItemSelectHandler),"currentItem").SetValue(handler,dropper);
            AccessTools.Field(typeof(ItemSelectHandler),"isEquipped").SetValue(handler,true);
            var fill = Item("fill");
            CursorVolumes.Clear();
            brushUse(handler,dropper,fill);
            brushUse(handler,dropper,fill);
            brushUse(handler,dropper,Item("empty"));
            if (!CursorVolumes.SequenceEqual(new[]{1000,0})) throw new Exception("Equipped dropper cursor did not track fill and empty");
            endHold();
        }
        h.UnpatchAll(h.Id);
    }
}
