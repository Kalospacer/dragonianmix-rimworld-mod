using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using RimWorld;
using UnityEngine;
using Verse;

namespace DragonianMix
{
    [HarmonyPatch(typeof(MouseoverReadout), nameof(MouseoverReadout.MouseoverReadoutOnGUI))]
    public static class Patch_MouseoverReadout_MouseoverReadoutOnGUI
    {
        public static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            List<CodeInstruction> codes = new List<CodeInstruction>(instructions);
            MethodInfo anyGasAt = AccessTools.Method(typeof(GasGrid), nameof(GasGrid.AnyGasAt), new[] { typeof(IntVec3) });
            MethodInfo drawGas = AccessTools.Method(typeof(MouseoverReadout), "DrawGas");
            MethodInfo drawCustomGases = AccessTools.Method(typeof(Patch_MouseoverReadout_MouseoverReadoutOnGUI), nameof(DrawCustomGases));
            if (anyGasAt != null && drawGas != null && drawCustomGases != null)
            {
                int gasCheck = codes.FindIndex(code => code.Calls(anyGasAt));
                if (gasCheck > 0 && gasCheck + 1 < codes.Count)
                {
                    CodeInstruction branch = codes[gasCheck + 1];
                    CodeInstruction loadCell = codes[gasCheck - 1];
                    if ((branch.opcode == OpCodes.Brfalse || branch.opcode == OpCodes.Brfalse_S)
                        && branch.operand is Label afterVanillaGas
                        && loadCell.IsLdloc() && loadCell.opcode != OpCodes.Ldloca && loadCell.opcode != OpCodes.Ldloca_S)
                    {
                        int afterGas = codes.FindIndex(gasCheck + 2, code => code.labels.Contains(afterVanillaGas));
                        int vanillaDraw = codes.FindIndex(gasCheck + 2, code => code.Calls(drawGas));
                        if (vanillaDraw > gasCheck + 2 && vanillaDraw < afterGas && codes[afterGas].blocks.Count == 0)
                        {
                            CodeInstruction loadOffset = codes[vanillaDraw - 1];
                            if (loadOffset.opcode == OpCodes.Ldloca || loadOffset.opcode == OpCodes.Ldloca_S)
                            {
                                // 有无原版气体都从这里继续绘制，共用原版的行偏移。
                                CodeInstruction first = new CodeInstruction(loadCell.opcode, loadCell.operand);
                                first.labels.AddRange(codes[afterGas].labels);
                                codes[afterGas].labels.Clear();
                                codes.InsertRange(afterGas, new[]
                                {
                                    first,
                                    new CodeInstruction(loadOffset.opcode, loadOffset.operand),
                                    new CodeInstruction(OpCodes.Call, drawCustomGases)
                                });
                                return codes;
                            }
                        }
                    }
                }
            }

            Log.Warning("[DragonianMix] 未能在 MouseoverReadoutOnGUI 中定位气体显示位置，自定义气体悬停提示已跳过。");
            return codes;
        }

        public static void DrawCustomGases(IntVec3 cell, ref float curYOffset)
        {
            CustomGasGrid grid = Find.CurrentMap?.CustomGasGrid();
            if (grid == null || !grid.AnyGasEverAdded)
            {
                return;
            }
            List<CustomGasTypeDef> defs = DefDatabase<CustomGasTypeDef>.AllDefsListForReading;
            for (int i = 0; i < defs.Count; i++)
            {
                CustomGasTypeDef gas = defs[i];
                byte density = grid.DensityAt(cell, gas);
                if (density == 0)
                {
                    continue;
                }
                // 沿用原版悬停栏的左下角坐标和行距。
                Rect rect = new Rect(15f, (float)UI.screenHeight - 65f - curYOffset, 999f, 999f);
                Widgets.Label(rect, gas.LabelCap + " " + (density / 255f).ToStringPercent("F0"));
                curYOffset += 19f;
            }
        }
    }

    /// <summary>
    /// 把原版气体网格的生命周期钩子转发给 CustomGasGrid，
    /// 使自定义气体与原版气体共享暴露节奏、建筑清空、通风口平衡与调试清空。
    /// </summary>
    [HarmonyPatch(typeof(GasUtility), nameof(GasUtility.PawnGasEffectsTickInterval), new[] { typeof(Pawn), typeof(int) })]
    public static class Patch_GasUtility_PawnGasEffectsTickInterval
    {
        public static void Postfix(Pawn pawn, int delta)
        {
            if (pawn.Spawned && pawn.IsHashIntervalTick(50, delta))
            {
                pawn.Map.CustomGasGrid()?.ApplyPawnEffects(pawn);
            }
        }
    }

    [HarmonyPatch(typeof(GasGrid), nameof(GasGrid.Notify_ThingSpawned), new[] { typeof(Thing) })]
    public static class Patch_GasGrid_Notify_ThingSpawned
    {
        public static void Postfix(Thing thing)
        {
            thing.Map?.CustomGasGrid()?.Notify_ThingSpawned(thing);
        }
    }

    [HarmonyPatch(typeof(GasGrid), nameof(GasGrid.EqualizeGasThroughBuilding), new[] { typeof(Building), typeof(bool) })]
    public static class Patch_GasGrid_EqualizeGasThroughBuilding
    {
        public static void Postfix(Building b, bool twoWay)
        {
            b.Map?.CustomGasGrid()?.EqualizeGasThroughBuilding(b, twoWay);
        }
    }

    [HarmonyPatch(typeof(GasGrid), nameof(GasGrid.ClearCellUnsafe), new[] { typeof(IntVec3) })]
    public static class Patch_GasGrid_ClearCellUnsafe
    {
        private static readonly AccessTools.FieldRef<GasGrid, Map> mapRef = AccessTools.FieldRefAccess<GasGrid, Map>("map");

        public static void Postfix(GasGrid __instance, IntVec3 cell)
        {
            mapRef(__instance)?.CustomGasGrid()?.ClearCellUnsafe(cell);
        }
    }

    [HarmonyPatch(typeof(GasGrid), nameof(GasGrid.Debug_ClearAll))]
    public static class Patch_GasGrid_Debug_ClearAll
    {
        private static readonly AccessTools.FieldRef<GasGrid, Map> mapRef = AccessTools.FieldRefAccess<GasGrid, Map>("map");

        public static void Postfix(GasGrid __instance)
        {
            Map map = mapRef(__instance);
            CustomGasGrid grid = map?.CustomGasGrid();
            if (grid != null)
            {
                grid.ClearAll();
                map.mapDrawer.WholeMapChanged(RimWorld.MapMeshFlagDefOf.Gas);
            }
        }
    }
}
