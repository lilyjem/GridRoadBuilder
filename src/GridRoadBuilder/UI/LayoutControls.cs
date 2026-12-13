using ColossalFramework.UI;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.UI
{
    public sealed partial class GridSettingsPanel
    {
        private UIDropDown _pattern, _branchCells, _shift;
        private UIButton _mainAxis;

        private void RefreshLayoutPage()
        {
            _pattern.selectedIndex = Mathf.Clamp(ModSettings.Pattern.value,0,3);
            _branchCells.selectedIndex = GridSpec.ClampSpacing(ModSettings.BranchCells.value)-GridSpec.MinSpacingCells;
            _shift.selectedIndex = Mathf.Clamp(ModSettings.Stagger.value,16,160)-16;
            _mainAxis.text = ModSettings.MainAlongV.value ? "主方向 · 沿 AD" : "主方向 · 沿 AB";
            _mainAxis.isEnabled = _branchCells.isEnabled = _pattern.selectedIndex != 0;
            _shift.isEnabled = _pattern.selectedIndex == (int)LayoutKind.Staggered ||
                _pattern.selectedIndex == (int)LayoutKind.Fishbone;
        }

        private void BuildLayoutPage()
        {
            _pattern = CreateDropDown(14,46,340,27);
            _pattern.items = new[] { "标准十字", "交错 T 型", "鱼骨形", "低密度尽头路" };
            _pattern.eventSelectedIndexChanged += (c,i) => SetFit(ModSettings.Pattern,i);
            _mainAxis = CreateSmallButton("",14,82,340,27);
            _mainAxis.eventClick += (c,p) =>
            {
                ModSettings.MainAlongV.value = !ModSettings.MainAlongV.value;
                _tool.SyncPanelFromSettings();
            };
            CreateLabel("支路间距",14,124,102);
            _branchCells = CreateDropDown(120,119,234,27);
            var spacing = new string[GridSpec.MaxSpacingCells-GridSpec.MinSpacingCells+1];
            for (int i = 0; i < spacing.Length; i++) spacing[i] = (i + GridSpec.MinSpacingCells) + " 格";
            _branchCells.items = spacing;
            _branchCells.eventSelectedIndexChanged += (c,i) => { if (i >= 0) SetFit(ModSettings.BranchCells,i+GridSpec.MinSpacingCells); };
            CreateLabel("错位距离",14,160,102);
            _shift = CreateDropDown(120,155,234,27);
            var distances = new string[145];
            for (int i = 0; i < distances.Length; i++) distances[i] = (i+16) + " 米";
            _shift.items = distances;
            _shift.eventSelectedIndexChanged += (c,i) => { if (i >= 0) SetFit(ModSettings.Stagger,i+16); };
            var help = CreateLabel("新布局用于矩形选区。主方向使用次干道，支路间距以同侧为准。错位距离受街区宽度和 16 米最短路段限制。",14,202,340);
            help.wordWrap = true;
            help.height = 82;
            var warning = CreateLabel("内部使用双向道路，外围单行道请在路网设置中选择外围循环。多边形和围合填充保留标准十字布局。",14,287,340);
            warning.wordWrap = true;
            warning.height = 74;
            CreateLabel("金色圆点为预期尽头，红色圆点为意外断路。",14,371,340);
        }
    }
}
