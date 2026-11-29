using System.Collections.Generic;
using UnityEngine;
using Verse;

namespace DragonianMix
{
    /// <summary>
    /// 复用原版气体渲染层；同材质的气体共用一个子网格。
    /// </summary>
    public class SectionLayer_CustomGas : SectionLayer_Gas
    {
        private CustomGasGrid grid;
        private CustomGasTypeDef currentGas;

        public SectionLayer_CustomGas(Section section) : base(section)
        {
        }

        public override Color ColorAt(IntVec3 cell)
        {
            // 着色器按通道总和归一化；透明贴图通道补足剩余权重。
            float visibleWeight = Mathf.Lerp(0.35f, 1f, grid.DensityPercentAt(cell, currentGas));
            return new Color(visibleWeight, 1f - visibleWeight, 0f, 0f);
        }

        public override void Regenerate()
        {
            ClearSubMeshes(MeshParts.All);
            grid = base.Map.CustomGasGrid();
            if (grid == null || !grid.AnyGasEverAdded)
            {
                return;
            }
            float altitude = AltitudeLayer.Gas.AltitudeFor();
            List<CustomGasTypeDef> defs = DefDatabase<CustomGasTypeDef>.AllDefsListForReading;
            for (int i = 0; i < defs.Count; i++)
            {
                currentGas = defs[i];
                LayerSubMesh subMesh = null;
                int index = section.botLeft.x;
                foreach (IntVec3 cell in section.CellRect)
                {
                    if (grid.DensityAt(cell, currentGas) > 0)
                    {
                        if (subMesh == null)
                        {
                            subMesh = GetSubMesh(currentGas.Material);
                        }
                        AddCell(cell, index, subMesh.verts.Count, subMesh, altitude);
                    }
                    index++;
                }
            }
            FinalizeMesh(MeshParts.All);
            currentGas = null;
        }
    }
}
