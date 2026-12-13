using ColossalFramework.UI;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder.UI
{
    public sealed partial class GridSettingsPanel
    {
        private UIDropDown _pattern, _junctionCells, _branchCells, _shift;
        private UIButton _mainAxis;

        private void RefreshLayoutPage()
        {
            _pattern.selectedIndex = Mathf.Clamp(ModSettings.Pattern.value,0,3);
            _junctionCells.selectedIndex = Mathf.Clamp(ModSettings.JunctionCells.value,
                GridSpec.MinJunctionCells,GridSpec.MaxJunctionCells)-GridSpec.MinJunctionCells;
            _branchCells.selectedIndex = GridSpec.ClampSpacing(ModSettings.BranchCells.value)-GridSpec.MinSpacingCells;
            _shift.selectedIndex = Mathf.Clamp(ModSettings.Stagger.value,16,160)-16;
            _mainAxis.text = ModSettings.MainAlongV.value ? "主方向 · 沿 AD" : "主方向 · 沿 AB";
            _mainAxis.isEnabled = _branchCells.isEnabled = _junctionCells.isEnabled = _pattern.selectedIndex != 0;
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
            _junctionCells = SpacingMenu("路口最小间距",119,GridSpec.MinJunctionCells,GridSpec.MaxJunctionCells,ModSettings.JunctionCells);
            _junctionCells.tooltip = "按相邻路口中心计算，包含对侧支路。车流量大时可试 12 至 15 格。";
            _branchCells = SpacingMenu("同侧支路间距",155,GridSpec.MinSpacingCells,GridSpec.MaxSpacingCells,ModSettings.BranchCells);
            _branchCells.tooltip = "两侧交替接入时，同侧间距至少为路口最小间距的两倍。";
            CreateLabel("目标错位",14,196,102);
            _shift = CreateDropDown(120,191,234,27);
            var distances = new string[145];
            for (int i = 0; i < distances.Length; i++) distances[i] = (i+16) + " 米";
            _shift.items = distances;
            _shift.eventSelectedIndexChanged += (c,i) => { if (i >= 0) SetFit(ModSettings.Stagger,i+16); };
            var help = CreateLabel("主方向使用次干道。两侧交替接入时，优先保证路口间距。宽路会增加间距，选区边缘会减少支路，生效值见下方预览。",14,230,340);
            help.wordWrap = true;
            help.height = 68;
            var warning = CreateLabel("内部使用双向道路，外围单行道请选择外围循环。多边形和围合填充保留标准十字布局。",14,302,340);
            warning.wordWrap = true;
            warning.height = 64;
            CreateLabel("金色圆点为预期尽头，红色圆点为意外断路。",14,371,340);
        }

        private UIDropDown SpacingMenu(string label, float y, int min, int max, ColossalFramework.SavedInt setting)
        {
            CreateLabel(label,14,y+5,102);
            var menu = CreateDropDown(120,y,234,27);
            var items = new string[max-min+1];
            for (int i = 0; i < items.Length; i++)
                items[i] = (i+min) + " 格 · " + ((i+min)*GridSpec.CellSizeMeters) + " 米";
            menu.items = items;
            menu.eventSelectedIndexChanged += (c,i) => { if (i >= 0) SetFit(setting,i+min); };
            return menu;
        }
    }
}
