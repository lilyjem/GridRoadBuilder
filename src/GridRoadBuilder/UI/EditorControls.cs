using ColossalFramework.UI;

namespace GridRoadBuilder.UI
{
    public sealed partial class GridSettingsPanel
    {
        private UIButton _advanced, _commitEdit, _cancelEdit;
        private UIDropDown _editAction, _zoneAction;
        private int _editorPage;

        internal void OpenEditor()
        {
            _pageSelector.selectedIndex = _editorPage;
            RefreshControls();
        }

        private void BuildEditorPage()
        {
            _editorPage = _pages.Count - 1;
            _advanced = CreateSmallButton("",14,46,340,28);
            _advanced.eventClick += (c,p) =>
            {
                ModSettings.AdvancedEdit.value = !ModSettings.AdvancedEdit.value;
                RefreshControls();
            };
            _editAction = CreateDropDown(14,85,340,27);
            _editAction.items = new[] { "拖动平移", "拖动角点", "移除计划路段", "替换为主干道", "替换为次干道", "替换为支路", "更改临街分区" };
            _editAction.selectedIndex = _tool.EditAction;
            _editAction.eventSelectedIndexChanged += (c,i) => { if (i >= 0) _tool.EditAction = i; };
            _zoneAction = CreateDropDown(14,119,340,27);
            _zoneAction.items = new[] { "跟随全局分区", "预留空地", "低密住宅", "高密住宅", "低密商业", "高密商业", "工业", "办公" };
            _zoneAction.selectedIndex = _tool.ZoneAction;
            _zoneAction.eventSelectedIndexChanged += (c,i) =>
            {
                if (i < 0) return;
                _tool.ZoneAction = i;
                _editAction.selectedIndex = 6;
            };
            CreateSmallButton("旋转 −15°",14,154,165,27).eventClick += (c,p) => _tool.RotateEdit(-15);
            CreateSmallButton("旋转 +15°",189,154,165,27).eventClick += (c,p) => _tool.RotateEdit(15);
            _commitEdit = CreateSmallButton("确认建造",14,194,165,30);
            _commitEdit.eventClick += (c,p) => _tool.ConfirmEdit();
            _cancelEdit = CreateSmallButton("取消编辑",189,194,165,30);
            _cancelEdit.eventClick += (c,p) => _tool.ResetDrawing();
            var help = CreateLabel("三点矩形开启后，第三次点击锁定预览。先选操作，再在地图上拖动或点击道路。局部分区作用于选中新路两侧的有效空地。Enter 确认，右键或 Esc 取消。",14,247,340);
            help.wordWrap = true;
            help.height = 135;
        }
    }
}
