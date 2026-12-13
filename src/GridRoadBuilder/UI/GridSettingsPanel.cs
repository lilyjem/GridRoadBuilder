using System;
using System.Collections.Generic;
using ColossalFramework.UI;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using GridRoadBuilder.Tool;
using UnityEngine;

namespace GridRoadBuilder.UI
{
    /// <summary>
    /// In-game floating configuration and status panel for Grid Road Builder V0.2.
    /// </summary>
    public sealed partial class GridSettingsPanel : UIPanel
    {
        public static GridSettingsPanel Instance { get; private set; }

        private GridRoadTool _tool;
        private readonly List<List<UIComponent>> _pages = new List<List<UIComponent>>();
        private List<UIComponent> _buildingPage;
        private UIDropDown _pageSelector, _collectorRoad, _rowPeriod, _columnPeriod, _accessPeriod;

        private void BeginPage()
        {
            _buildingPage = new List<UIComponent>();
            _pages.Add(_buildingPage);
        }

        private void ShowPage(int selected)
        {
            for (int i = 0; i < _pages.Count; i++)
                foreach (var component in _pages[i]) component.isVisible = i == selected;
        }

        private UIDropDown _perimeterRoadDropDown;
        private UIDropDown _interiorRoadDropDown;
        private UILabel _spacingXValueLabel;
        private UILabel _spacingZValueLabel;
        private UIDropDown _fit, _cols, _rows;
        private UITextField _search;
        private UIButton _filter, _outerStar, _innerStar;
        private bool _favoritesOnly;
        private int[] _matches = new int[0];

        public void ClearFilter()
        {
            _favoritesOnly = false;
            _search.text = "";
            RefreshControls();
        }
        private UIButton _autoSpacingButton;
        private UILabel _zoneStats, _mixStatus, _distribution;
        private readonly UITextField[] _percent = new UITextField[5];
        private UIDropDown _zoneChoice, _areaMode;
        private UITextField _areaAngle;
        private UIButton _showZones, _continuous, _pipeToggle;
        private UILabel _pipeStatus;
        private UIDropDown _traffic;
        private UIButton _reverse;
        private UIButton _perimeterButton;
        private readonly UIButton[] _edges = new UIButton[4];
        private UIButton _autoConnectButton;
        private UIButton _terrainAdaptButton;
        private UIDropDown _zoneModeDropDown;
        private UIButton _collisionBlockButton;
        private UILabel _stageLabel;
        private UILabel _metricsLabel;
        private UILabel _costLabel;
        private UILabel _validationLabel;
        private UIButton _undoButton, _redoButton;
        private UIButton _resetButton;
        private bool _suppressDropdownEvents;

        public static GridSettingsPanel ShowFor(GridRoadTool tool)
        {
            if (Instance == null)
            {
                UIView view = UIView.GetAView();
                if (view == null)
                {
                    return null;
                }

                Instance = view.AddUIComponent(typeof(GridSettingsPanel)) as GridSettingsPanel;
            }

            if (Instance != null)
            {
                Instance._tool = tool;
                Instance.isVisible = true;
                Instance.BringToFront();
                Instance.RefreshControls();
            }

            return Instance;
        }

        public static void HidePanel()
        {
            if (Instance != null)
            {
                Instance.isVisible = false;
            }
        }

        public static void DestroyPanel()
        {
            if (Instance != null)
            {
                Destroy(Instance.gameObject);
                Instance = null;
            }
        }

        public override void Start()
        {
            base.Start();

            name = "GridRoadBuilderPanel";
            backgroundSprite = "MenuPanel2";
            canFocus = true;
            isInteractive = true;
            width = 368f;
            height = 677f;

            UIView view = GetUIView();
            float viewW = view != null ? view.fixedWidth : 1920f;
            float viewH = view != null ? view.fixedHeight : 1080f;
            float x = ModSettings.PanelPosX.value >= 0f ? ModSettings.PanelPosX.value : viewW - width - 30f;
            float y = ModSettings.PanelPosY.value >= 0f ? ModSettings.PanelPosY.value : 90f;
            relativePosition = new Vector3(
                Mathf.Clamp(x, 10f, Math.Max(10f, viewW - width - 10f)),
                Mathf.Clamp(y, 10f, Math.Max(10f, viewH - height - 10f)));

            BuildHeader();
            BuildControls();
            RefreshControls();
        }

        public override void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }

            base.OnDestroy();
        }

        public void RefreshControls()
        {
            if (_perimeterRoadDropDown == null)
            {
                return;
            }

            _suppressDropdownEvents = true;
            try
            {
                if (_tool != null && _tool.Catalog != null)
                {
                    var catalog = _tool.Catalog;
                    string[] names = catalog.GetDisplayNames();
                    _matches = catalog.Search(_search.text, _favoritesOnly);
                    string[] choices = Array.ConvertAll(_matches, i => names[i]);
                    _filter.text = _favoritesOnly ? "仅收藏" : "全部道路";
                    _filter.tooltip = string.IsNullOrEmpty(catalog.Missing) ? "切换收藏筛选" : "缺失资产 " + catalog.Missing;
                    _outerStar.text = catalog.Favorite(catalog.PerimeterIndex) ? "★" : "☆";
                    _innerStar.text = catalog.Favorite(catalog.InteriorIndex) ? "★" : "☆";
                    _collectorRoad.items = names;
                    _collectorRoad.selectedIndex = catalog.CollectorIndex;
                    _rowPeriod.selectedIndex = Mathf.Clamp(ModSettings.CollectorEveryRow.value, 0, 100);
                    _columnPeriod.selectedIndex = Mathf.Clamp(ModSettings.CollectorEveryColumn.value, 0, 100);
                    _accessPeriod.selectedIndex = Mathf.Clamp(ModSettings.LocalAccessEvery.value, 1, 100) - 1;
                    _perimeterRoadDropDown.items = _interiorRoadDropDown.items = choices;
                    _perimeterRoadDropDown.selectedIndex = Array.IndexOf(_matches,catalog.PerimeterIndex);
                    _interiorRoadDropDown.selectedIndex = Array.IndexOf(_matches,catalog.InteriorIndex);
                    _perimeterRoadDropDown.tooltip = RoadPrefabCatalog.GetDisplayName(catalog.PerimeterRoad);
                    _interiorRoadDropDown.tooltip = RoadPrefabCatalog.GetDisplayName(catalog.InteriorRoad);
                    _perimeterRoadDropDown.isEnabled = _interiorRoadDropDown.isEnabled = choices.Length > 0;
                }

                RefreshLayoutPage();
                _advanced.text = ModSettings.AdvancedEdit.value ? "第三次点击锁定 · 开" : "第三次点击锁定 · 关";
                _advanced.isEnabled = !_tool.Editing;
                _pipeToggle.text = ModSettings.Pipes.value ? "自动铺设地下水管 · 开" : "自动铺设地下水管 · 关";
                _continuous.text = ModSettings.Continuous.value ? "连续建造矩形网格 · 开" : "连续建造矩形网格 · 关";
                _areaMode.selectedIndex = _tool?.AreaMode ?? 0;
                _areaAngle.text = (_tool?.AreaAngle ?? 0).ToString("0.##");
                _traffic.selectedIndex = Mathf.Clamp(ModSettings.Traffic.value, 0, 2);
                _reverse.text = ModSettings.Reverse.value ? "方向已反转" : "反转方向";
                _fit.selectedIndex = Mathf.Clamp(ModSettings.Fit.value, 0, 2);
                _cols.selectedIndex = Mathf.Clamp(ModSettings.BlocksX.value, 0, 100);
                _rows.selectedIndex = Mathf.Clamp(ModSettings.BlocksZ.value, 0, 100);
                _cols.isEnabled = _rows.isEnabled = _fit.selectedIndex == (int)GridFit.Equal;
                int zoneIdx = (int)GridAutomation.ClampZoneMode(ModSettings.AutoZoneMode.value);
                _zoneChoice.selectedIndex = zoneIdx;
                int sum = 0;
                for (int i = 0; i < _percent.Length; i++)
                {
                    int percent = ModSettings.ZonePercent[i].value;
                    _percent[i].text = percent.ToString();
                    _percent[i].isEnabled = zoneIdx == (int)GridZoneMode.Proportional;
                    sum += percent;
                }
                _mixStatus.text = zoneIdx == (int)GridZoneMode.Proportional
                    ? "合计 " + sum + "%，按连续地块分配，需合计 100%" : "按等级优先级为主干商业、次干办公、支路住宅";
                _mixStatus.textColor = zoneIdx == (int)GridZoneMode.Proportional && !ModSettings.Mix.Valid
                    ? new Color32(255,130,105,255) : new Color32(220,225,235,255);
                _showZones.text = ModSettings.ShowZones.value ? "预览开" : "预览关";
                if (_zoneModeDropDown != null && _zoneModeDropDown.items != null && _zoneModeDropDown.items.Length > 0)
                {
                    _zoneModeDropDown.selectedIndex = Mathf.Clamp(zoneIdx, 0, _zoneModeDropDown.items.Length - 1);
                }
            }
            finally
            {
                _suppressDropdownEvents = false;
            }

            int sx = GridSpec.ClampSpacing(ModSettings.SpacingXCells.value);
            int sz = GridSpec.ClampSpacing(ModSettings.SpacingZCells.value);
            _spacingXValueLabel.text = sx + " 格 (" + (sx * 8) + "m)";
            _spacingZValueLabel.text = sz + " 格 (" + (sz * 8) + "m)";

            if (ModSettings.AutoOptimalSpacing.value)
            {
                _spacingXValueLabel.text = ModSettings.SwapAxes.value ? "净宽 16 格" : "净宽 8 格";
                _spacingZValueLabel.text = ModSettings.SwapAxes.value ? "净宽 8 格" : "净宽 16 格";
            }
            _autoSpacingButton.text = ModSettings.AutoOptimalSpacing.value ? "最佳间距: 开" : "最佳间距: 关";
            var mask = ModSettings.Edges;
            _perimeterButton.text = "外围道路 " + (mask == GridEdges.All ? "全开" : mask == GridEdges.None ? "全关" : "部分");
            for (int i = 0; i < _edges.Length; i++)
            {
                var edge = (GridEdges)(1 << i);
                _edges[i].text = edge.ToString() + ((edge & mask) != 0 ? " 开" : " 关");
            }
            _autoConnectButton.text = ModSettings.AutoConnectRoads.value ? "自动连路: 开" : "自动连路: 关";
            _terrainAdaptButton.text = ModSettings.TerrainAdaptation.value ? "地形适配: 开" : "地形适配: 关";

            bool block = ModSettings.BlockOnCollision.value;
            _collisionBlockButton.text = block ? "碰撞阻止建造: 开启 (On)" : "跳过冲突路段，建造其余道路";

            int undoCount = _tool != null && _tool.History != null ? _tool.History.Count : 0;
            _undoButton.text = "撤销 (" + undoCount + ")";
            int redoCount = _tool?.History.RedoCount ?? 0;
            _redoButton.text = "重做 (" + redoCount + ")";
            _redoButton.isEnabled = redoCount > 0;
            _undoButton.isEnabled = undoCount > 0;
        }

        public void UpdateLiveStatus(
            GridDrawStage stage,
            GridPlan plan,
            GridValidationResult validation,
            string feedbackMessage,
            bool feedbackError)
        {
            if (_stageLabel == null)
            {
                return;
            }

            _pipeStatus.text = validation?.Pipes?.Status ?? (ModSettings.Pipes.value ? "绘制道路后估算水管费用及覆盖" : "未启用铺管");
            _distribution.text = validation?.Zoning?.Distribution ?? "";
            _zoneStats.text = validation?.Zoning?.Description ??
                (ModSettings.ShowZones.value ? "绘制选区后显示预计分区统计" : "分区预览已关闭");
            switch (stage)
            {
                case GridDrawStage.Idle:
                    _stageLabel.text = "步骤 1/3: 左键点击起点 A (靠近已有路自动吸附)";
                    _metricsLabel.text = "Shift 锁角 · Ctrl 整格 · Alt 关闭吸附 · Ctrl+Z 撤销";
                    _costLabel.text = "预估费用: --";
                    _costLabel.textColor = new Color32(200, 210, 220, 255);
                    break;
                case GridDrawStage.SelectingLength:
                    _stageLabel.text = "步骤 2/3: 沿方向或已有路边移动，左键锁定 B";
                    _metricsLabel.text = "右键返回上一步 | 沿已有路拉开可自动复用边路";
                    _costLabel.text = "预估费用: --";
                    _costLabel.textColor = new Color32(200, 210, 220, 255);
                    break;
                case GridDrawStage.SelectingWidth:
                    _stageLabel.text = "步骤 3/3: 移动确定宽度，左键建造网格";
                    _metricsLabel.text = plan != null && !string.IsNullOrEmpty(plan.InvalidReason)
                        ? plan.InvalidReason : "继续拖动以展开网格宽度";
                    if (validation != null)
                    {
                        _metricsLabel.text = string.Format("{0}×{1} 街区 · {2:F0}×{3:F0}m · {4:F1}°\n需 {5} 节点 · {6} 路段（含临时替换）",
                            plan.Columns - 1, plan.Rows - 1, plan.LengthMeters, plan.WidthMeters, plan.RotationDegrees,
                            validation.RequiredNodes, validation.RequiredSegments);
                        if (plan.Pattern != LayoutKind.Cross)
                            _metricsLabel.text = string.Format("{0} · {1:F0}×{2:F0}m · {3:F1}°\n需 {4} 节点 · {5} 路段（含临时替换）",
                                _pattern.items[(int)plan.Pattern], plan.LengthMeters, plan.WidthMeters, plan.RotationDegrees,
                                validation.RequiredNodes, validation.RequiredSegments);
                        if (Math.Abs(plan.RemainderX) > .01f || Math.Abs(plan.RemainderZ) > .01f)
                            _metricsLabel.text += string.Format("\n最佳跨度余量  横 {0:+0.##;-0.##;0}m  纵 {1:+0.##;-0.##;0}m",
                                plan.RemainderX, plan.RemainderZ);
                        _metricsLabel.tooltip = string.Format("街区按相邻道路之间的间隔计数。计划纵向路 {0} 条，横向路 {1} 条，1 格为 8 米。",
                            plan.VerticalRoads, plan.HorizontalRoads);
                        if (validation.HasConflicts)
                            _stageLabel.text = "按住空格冻结预览，悬停冲突路段查看原因";
                        if (validation.Pipes?.Error != null)
                        {
                            _costLabel.text = validation.Pipes.Error;
                            _costLabel.textColor = new Color32(255, 100, 100, 255);
                        }
                        else if (validation.BoundaryError != null)
                        {
                            _costLabel.text = validation.BoundaryError;
                            _costLabel.textColor = new Color32(255, 100, 100, 255);
                        }
                        else if (validation.CapacityExceeded)
                        {
                            _costLabel.text = "路网容量不足，请缩小范围 · 不扣费";
                            _costLabel.textColor = new Color32(255, 100, 100, 255);
                        }
                        else if (validation.HasConflicts && ModSettings.BlockOnCollision.value)
                        {
                            _costLabel.text = "已阻止整批建造 · 不扣费";
                            _costLabel.textColor = new Color32(255, 100, 100, 255);
                        }
                        else
                        {
                            _costLabel.text = string.Format("{0}建造 ₡{1:N2} · 新增 {2} 复用 {3} 跳过 {4}\n{5}",
                                validation.CanAfford ? "" : "资金不足 ", validation.EstimatedCost / 100m,
                                validation.BuildSegments.Count + validation.AutoConnectors.Count,
                                validation.ReusedSegmentCount, validation.ConflictCount, validation.MaintenanceText);
                            if (validation.Pipes != null)
                                _costLabel.text += string.Format(" · 含水管 ₡{0:N2}", validation.Pipes.Cost / 100m);
                            _costLabel.textColor = validation.CanAfford
                                ? new Color32(255, 220, 110, 255) : new Color32(255, 100, 100, 255);
                        }
                    }
                    else
                    {
                        _costLabel.text = "预估费用: --";
                        _costLabel.textColor = new Color32(200, 210, 220, 255);
                    }
                    break;
            }

            _commitEdit.isEnabled = _cancelEdit.isEnabled = _tool.Editing;
            _advanced.isEnabled = !_tool.Editing;
            if (_tool.Editing) _stageLabel.text = "方案已锁定 · Enter 确认，右键取消";
            else if (ModSettings.AdvancedEdit.value && stage == GridDrawStage.SelectingWidth && _tool.AreaMode == 0)
                _stageLabel.text = "左键锁定方案，编辑后确认建造";
            if (_tool.ChoosingEdge)
            {
                _stageLabel.text = "点击上一片网格的一条边，右键或 Esc 退出";
                _metricsLabel.text = "沿高亮道路向外扩建，共享边不重复扣费。";
            }
            if (_tool.AreaMode != 0)
            {
                _stageLabel.text = _tool.AreaHint;
                if (stage == GridDrawStage.Idle) _metricsLabel.text = "选区内生成支路及次干道，Esc 可取消选区";
            }
            _validationLabel.tooltip = !string.IsNullOrEmpty(feedbackMessage) ? feedbackMessage : validation?.SummaryText ?? "";
            if (!string.IsNullOrEmpty(feedbackMessage))
            {
                _validationLabel.text = feedbackMessage;
                _validationLabel.textColor = feedbackError
                    ? new Color32(255, 110, 110, 255)
                    : new Color32(130, 235, 160, 255);
            }
            else if (stage == GridDrawStage.SelectingWidth && validation != null && !string.IsNullOrEmpty(validation.SummaryText))
            {
                _validationLabel.text = validation.SummaryText;
                _validationLabel.textColor = (validation.HasConflicts || !validation.CanAfford)
                    ? new Color32(255, 110, 110, 255)
                    : new Color32(130, 235, 160, 255);
            }
            else
            {
                string missing = _tool.Catalog.Missing;
                _validationLabel.text = !string.IsNullOrEmpty(missing) ? "缺失道路资产 " + missing :
                    (_matches.Length == 0 ? "没有匹配的道路" : "就绪");
                _validationLabel.textColor = new Color32(190, 220, 240, 255);
            }
        }

        private void BuildHeader()
        {
            UIDragHandle drag = AddUIComponent<UIDragHandle>();
            drag.target = this;
            drag.relativePosition = Vector3.zero;
            drag.size = new Vector2(width, 38f);
            drag.constrainToScreen = true;
            drag.eventPositionChanged += (c, pos) =>
            {
                ModSettings.PanelPosX.value = relativePosition.x;
                ModSettings.PanelPosY.value = relativePosition.y;
            };

            UILabel title = AddUIComponent<UILabel>();
            title.text = "格网道路";
            title.tooltip = "Grid Road Builder v" + GridRoadBuilderMod.ModVersion;
            _pageSelector = CreateDropDown(101, 6, 138, 26);
            _pageSelector.items = new[] { "基本绘制", "路网设置", "分区预览", "选区方式", "布局预设", "地下水管", "高级编辑", "道路布局" };
            _pageSelector.selectedIndex = 0;
            _pageSelector.eventSelectedIndexChanged += (c, index) => ShowPage(index);
            title.textScale = 0.92f;
            title.textColor = new Color32(255, 214, 92, 255);
            title.relativePosition = new Vector3(14f, 11f);

            var swap = CreateSmallButton("交换横纵", width - 122f, 7f, 84f, 24f);
            swap.eventClick += (c, p) =>
            {
                int oldX = ModSettings.SpacingXCells.value;
                ModSettings.SpacingXCells.value = ModSettings.SpacingZCells.value;
                ModSettings.SpacingZCells.value = oldX;
                if (ModSettings.AutoOptimalSpacing.value) ModSettings.SwapAxes.value = !ModSettings.SwapAxes.value;
                _tool?.SyncPanelFromSettings();
            };

            UIButton closeBtn = AddUIComponent<UIButton>();
            closeBtn.size = new Vector2(24f, 24f);
            closeBtn.relativePosition = new Vector3(width - 32f, 7f);
            closeBtn.normalBgSprite = "buttonclose";
            closeBtn.hoveredBgSprite = "buttonclosehover";
            closeBtn.pressedBgSprite = "buttonclosepressed";
            closeBtn.eventClick += (c, p) =>
            {
                if (_tool != null)
                {
                    _tool.DeactivateTool();
                }
                else
                {
                    isVisible = false;
                }
            };
        }

        private void BuildControls()
        {
            float y = 46f;
            const float rowStep = 33f;
            float controlX = 98f;
            float controlW = width - controlX - 14f;
            float rightBtnX = width - 42f;
            float valueW = rightBtnX - (controlX + 34f);
            float halfBtnW = (width - 36f) * 0.5f;

            BeginPage();
            CreateLabel("搜索道路", 14, y+4, 80);
            _search = NumberField(98, y);
            _search.width = 162;
            _search.tooltip = "按显示名或预设名筛选，不改变当前选择";
            _search.eventTextChanged += (c,v) => { if (_fit != null) RefreshControls(); };
            _filter = CreateSmallButton("全部道路", 266, y, 88, 27);
            _filter.eventClick += (c,p) => { _favoritesOnly = !_favoritesOnly; RefreshControls(); };
            y += rowStep;
            // Perimeter (Arterial) road dropdown
            CreateLabel("主干道(外)", 14f, y + 5f, 80f);
            _perimeterRoadDropDown = CreateDropDown(controlX, y, controlW - 84, 27f);
            _outerStar = CreateSmallButton("☆", 274, y, 28, 27);
            _outerStar.tooltip = "收藏或取消收藏当前道路";
            _outerStar.eventClick += (c,p) => { _tool.Catalog.ToggleFavorite(_tool.Catalog.PerimeterIndex); RefreshControls(); };
            CreateSmallButton("拾取", 306, y, 48, 27).eventClick += (c,p) => _tool.StartPicker(true);
            _perimeterRoadDropDown.eventSelectedIndexChanged += (c, index) =>
            {
                if (_suppressDropdownEvents || _tool == null) return;
                if (index < 0 || index >= _matches.Length) return;
                _tool.Catalog.SelectPerimeterIndex(_matches[index]);
                _tool.ApplyOptimalSpacingIfEnabled();
                _tool.NotifySettingsChanged();
                RefreshControls();
            };

            // Interior road dropdown
            y += rowStep;
            CreateLabel("内部道路", 14f, y + 5f, 80f);
            _interiorRoadDropDown = CreateDropDown(controlX, y, controlW - 84, 27f);
            _innerStar = CreateSmallButton("☆", 274, y, 28, 27);
            _innerStar.tooltip = "收藏或取消收藏当前道路";
            _innerStar.eventClick += (c,p) => { _tool.Catalog.ToggleFavorite(_tool.Catalog.InteriorIndex); RefreshControls(); };
            CreateSmallButton("拾取", 306, y, 48, 27).eventClick += (c,p) => _tool.StartPicker(false);
            _interiorRoadDropDown.eventSelectedIndexChanged += (c, index) =>
            {
                if (_suppressDropdownEvents || _tool == null) return;
                if (index < 0 || index >= _matches.Length) return;
                _tool.Catalog.SelectInteriorIndex(_matches[index]);
                _tool.ApplyOptimalSpacingIfEnabled();
                _tool.NotifySettingsChanged();
                RefreshControls();
            };

            // Horizontal spacing X
            y += rowStep;
            CreateLabel("横向间距", 14f, y + 5f, 80f);
            UIButton minusX = CreateSmallButton("-", controlX, y, 28f, 26f);
            minusX.eventClick += (c, p) => AdjustSpacingX(-1);
            _spacingXValueLabel = CreateLabel("10 格 (80m)", controlX + 32f, y + 5f, valueW);
            _spacingXValueLabel.textAlignment = UIHorizontalAlignment.Center;
            UIButton plusX = CreateSmallButton("+", rightBtnX, y, 28f, 26f);
            plusX.eventClick += (c, p) => AdjustSpacingX(1);

            // Vertical spacing Z
            y += rowStep;
            CreateLabel("纵向间距", 14f, y + 5f, 80f);
            UIButton minusZ = CreateSmallButton("-", controlX, y, 28f, 26f);
            minusZ.eventClick += (c, p) => AdjustSpacingZ(-1);
            _spacingZValueLabel = CreateLabel("18 格 (144m)", controlX + 32f, y + 5f, valueW);
            _spacingZValueLabel.textAlignment = UIHorizontalAlignment.Center;
            UIButton plusZ = CreateSmallButton("+", rightBtnX, y, 28f, 26f);
            plusZ.eventClick += (c, p) => AdjustSpacingZ(1);

            y += rowStep;
            _fit = CreateDropDown(14, y, 130, 27);
            _fit.items = new[] { "自由间距", "整街区吸附", "等距均分" };
            _fit.tooltip = "按住 Ctrl 临时整格吸附，半格向上取整。最小拖动 16 米。";
            _cols = CreateDropDown(150, y, 98, 27);
            _rows = CreateDropDown(254, y, 100, 27);
            string[] cols = new string[101], rows = new string[101];
            cols[0] = "自动列数";
            rows[0] = "自动行数";
            for (int i = 1; i <= 100; i++) { cols[i] = i + " 列"; rows[i] = i + " 行"; }
            _cols.items = cols;
            _rows.items = rows;
            _fit.eventSelectedIndexChanged += (c, i) => SetFit(ModSettings.Fit, i);
            _cols.eventSelectedIndexChanged += (c, i) => SetFit(ModSettings.BlocksX, i);
            _rows.eventSelectedIndexChanged += (c, i) => SetFit(ModSettings.BlocksZ, i);

            y += rowStep;
            CreateLabel("总长/宽 米", 14, y+4, 85);
            var length = _lengthField = NumberField(98, y);
            var breadth = _widthField = NumberField(178, y);
            length.text = _tool.FixedLength.ToString();
            breadth.text = _tool.FixedWidth.ToString();
            length.eventTextSubmitted += (c,v) => CommitSpan(length, true);
            breadth.eventTextSubmitted += (c,v) => CommitSpan(breadth, false);
            var rotate = CreateSmallButton("旋转 90°", 258, y, 96, 27);
            rotate.tooltip = "确定方向后绕起点旋转，保留绘制范围";
            rotate.eventClick += (c,p) => _tool.RotateQuarter();

            // Toggle row 1: Auto Optimal Spacing | Include Perimeter
            y += rowStep + 3f;
            _autoSpacingButton = CreateWideButton("最佳间距: 开", 14f, y, halfBtnW, 28f);
            _autoSpacingButton.eventClick += (c, p) =>
            {
                ModSettings.AutoOptimalSpacing.value = !ModSettings.AutoOptimalSpacing.value;
                if (_tool != null)
                {
                    _tool.ApplyOptimalSpacingIfEnabled();
                    _tool.NotifySettingsChanged();
                }
                RefreshControls();
            };

            _perimeterButton = CreateWideButton("外围道路: 开", 22f + halfBtnW, y, halfBtnW, 28f);
            _perimeterButton.eventClick += (c, p) =>
            {
                SetEdges(ModSettings.Edges == GridEdges.All ? GridEdges.None : GridEdges.All);
            };

            // Toggle row 2: Auto-Connect Roads | Terrain Adaptation
            y += 34f;
            _autoConnectButton = CreateWideButton("自动连路: 开", 14f, y, halfBtnW, 28f);
            _autoConnectButton.eventClick += (c, p) =>
            {
                ModSettings.AutoConnectRoads.value = !ModSettings.AutoConnectRoads.value;
                if (_tool != null) _tool.NotifySettingsChanged();
                RefreshControls();
            };

            _terrainAdaptButton = CreateWideButton("地形适配: 开", 22f + halfBtnW, y, halfBtnW, 28f);
            _terrainAdaptButton.eventClick += (c, p) =>
            {
                ModSettings.TerrainAdaptation.value = !ModSettings.TerrainAdaptation.value;
                if (_tool != null) _tool.NotifySettingsChanged();
                RefreshControls();
            };

            // Auto-Zone dropdown
            y += 34f;
            CreateLabel("自动分区", 14f, y + 5f, 80f);
            _zoneModeDropDown = CreateDropDown(controlX, y, controlW, 27f);
            string[] zoneLabels = new string[GridAutomation.ZoneModeCount];
            for (int i = 0; i < zoneLabels.Length; i++)
            {
                zoneLabels[i] = GridAutomation.GetZoneModeLabel((GridZoneMode)i);
            }
            _zoneModeDropDown.items = zoneLabels;
            _zoneModeDropDown.eventSelectedIndexChanged += (c, index) => SetZoneMode(index);

            // Collision block toggle
            y += 34f;
            _collisionBlockButton = CreateWideButton("碰撞阻止建造: 开启", 14f, y, width - 28f, 28f);
            _collisionBlockButton.eventClick += (c, p) =>
            {
                ModSettings.BlockOnCollision.value = !ModSettings.BlockOnCollision.value;
                RefreshControls();
            };

            BeginPage();
            BuildNetworkPage();
            BeginPage();
            BuildZonePage(zoneLabels);
            BeginPage();
            BuildAreaPage();
            BeginPage();
            BuildPresetPage();
            BeginPage();
            _pipeToggle = CreateSmallButton("",14,46,340,28);
            _pipeToggle.eventClick += (c,p) =>
            {
                ModSettings.Pipes.value = !ModSettings.Pipes.value;
                _tool.SyncPanelFromSettings();
            };
            _pipeStatus = CreateLabel("",14,91,340);
            _pipeStatus.height = 65;
            _pipeStatus.wordWrap = true;
            var pipeHelp = CreateLabel("蓝线为计划新铺的地下水管，红点为未覆盖的采样位置。按 90 米半径估算覆盖，每隔最多 32 米采样。优先接入附近可用的同类管网节点。",14,167,340);
            pipeHelp.wordWrap = true;
            pipeHelp.height = 105;
            var pipeCost = CreateLabel("总建造费已含管线费用。道路和水管一起撤销。管线相连不代表已有水源、水压和排污能力。",14,284,340);
            pipeCost.wordWrap = true;
            pipeCost.height = 85;
            BeginPage();
            BuildEditorPage();
            BeginPage();
            BuildLayoutPage();
            _buildingPage = null;
            ShowPage(0);

            // Status / live telemetry labels
            y += 36f;
            _stageLabel = CreateLabel("步骤 1/3: 左键点击起点 A (靠近已有路自动吸附)", 14f, y, width - 28f);
            _stageLabel.textColor = new Color32(135, 215, 255, 255);
            _stageLabel.wordWrap = true;
            _stageLabel.height = 30f;

            y += 30f;
            _metricsLabel = CreateLabel("", 14f, y, width - 28f);
            _metricsLabel.textScale = 0.78f;
            _metricsLabel.textColor = new Color32(225, 225, 225, 255);
            _metricsLabel.wordWrap = true;
            _metricsLabel.height = 50f;

            y += 50f;
            _costLabel = CreateLabel("预估费用: --", 14f, y, width - 28f);
            _costLabel.textScale = 0.78f;
            _costLabel.textColor = new Color32(255, 220, 110, 255);
            _costLabel.height = 40f;
            _costLabel.tooltip = "新增路段含连接线。每周维护费按新路的路型和位置估算，实际以城市账单为准。";

            y += 42f;
            _validationLabel = CreateLabel("就绪 / Ready", 14f, y, width - 28f);
            _validationLabel.textScale = 0.8f;
            _validationLabel.wordWrap = true;
            _validationLabel.height = 46f;

            // Undo & Reset buttons
            float bottomY = height - 42f;
            _undoButton = CreateWideButton("撤销 (0)", 14f, bottomY, 108, 30f);
            _undoButton.tooltip = "Ctrl+Z 撤销上一批建造";
            _redoButton = CreateWideButton("重做 (0)",130f,bottomY,108,30f);
            _redoButton.tooltip = "Ctrl+Y 重新检查并建造已撤销的方案";
            _redoButton.eventClick += (c,p) => _tool?.TriggerRedo();
            _undoButton.eventClick += (c, p) =>
            {
                if (_tool != null) _tool.TriggerUndo();
            };

            _resetButton = CreateWideButton("重置绘制", 246f, bottomY, 108, 30f);
            _resetButton.eventClick += (c, p) =>
            {
                if (_tool != null) _tool.ResetDrawing();
            };
        }

        private UIDropDown Interval(string label, float y, ColossalFramework.SavedInt setting, bool canDisable)
        {
            CreateLabel(label, 14, y + 5, 153);
            var menu = CreateDropDown(170, y, 184, 27);
            var options = new string[canDisable ? 101 : 100];
            for (int i = 0; i < options.Length; i++)
                options[i] = canDisable ? (i == 0 ? "关闭" : "每 " + i + " 个街区")
                    : (i == 0 ? "每条接入" : "每 " + (i + 1) + " 条接入");
            menu.items = options;
            menu.eventSelectedIndexChanged += (c, i) => { if (i >= 0) SetFit(setting, canDisable ? i : i + 1); };
            return menu;
        }

        private void BuildAreaPage()
        {
            CreateLabel("绘制方式", 14, 51, 84);
            _areaMode = CreateDropDown(98, 46, 256, 27);
            _areaMode.items = new[] { "三点矩形", "多边形", "已有道路围合填充" };
            _areaMode.eventSelectedIndexChanged += (c,i) =>
            {
                if (!_suppressDropdownEvents && i >= 0) _tool.SetAreaMode(i);
            };
            CreateLabel("网格角度", 14, 84, 84);
            _areaAngle = NumberField(98, 79);
            _areaAngle.tooltip = "多边形网格相对地图横轴的角度，0 至 179 度";
            _areaAngle.eventTextSubmitted += (c,v) =>
            {
                if (float.TryParse(v,out float value) && !float.IsNaN(value) && !float.IsInfinity(value)) _tool.SetAreaAngle(value);
                else _areaAngle.text = _tool.AreaAngle.ToString();
            };
            CreateSmallButton("−15°",178,79,82,27).eventClick += (c,p) => _tool.SetAreaAngle(_tool.AreaAngle-15);
            CreateSmallButton("+15°",266,79,88,27).eventClick += (c,p) => _tool.SetAreaAngle(_tool.AreaAngle+15);
            var instructions = CreateLabel("多边形可沿河岸或现有道路逐点勾选。点击首点或按 Enter 闭合并预览，调整角度和间距后再左键建造。右键回退，Esc 取消。",14,122,340);
            instructions.wordWrap = true;
            instructions.height = 92;
            var limit = CreateLabel("多边形以边界限定道路中心线与分区，不另建外围道路。固定长宽仅用于矩形。",14,214,340);
            limit.wordWrap = true;
            limit.height = 68;
            var enclosure = CreateLabel("围合填充按最长边设置主方向，可另调角度。工具将自动启用接路，复用边界并在接入点拆分原路。右键可重新选择。",14,288,340);
            enclosure.wordWrap = true;
            enclosure.height = 76;
            _continuous = CreateSmallButton("", 14, 372, 340, 28);
            _continuous.eventClick += (c,p) =>
            {
                ModSettings.Continuous.value = !ModSettings.Continuous.value;
                if (!ModSettings.Continuous.value) _tool.ResetDrawing();
                RefreshControls();
            };
        }

        private void SetZoneMode(int index)
        {
            if (_suppressDropdownEvents || index < 0) return;
            ModSettings.AutoZoneMode.value = (int)GridAutomation.ClampZoneMode(index);
            _tool?.SyncPanelFromSettings();
        }

        private void BuildZonePage(string[] labels)
        {
            _zoneChoice = CreateDropDown(14, 46, 245, 27);
            _zoneChoice.items = labels;
            _zoneChoice.eventSelectedIndexChanged += (c,i) => SetZoneMode(i);
            _showZones = CreateSmallButton("", 265, 46, 89, 27);
            _showZones.eventClick += (c,p) =>
            {
                ModSettings.ShowZones.value = !ModSettings.ShowZones.value;
                _tool?.SyncPanelFromSettings();
            };
            string[] legend = { "空地", "低密住宅", "高密住宅", "低密商业", "高密商业", "工业", "办公" };
            for (int i = 0; i < legend.Length; i++)
            {
                var label = CreateLabel(legend[i], 14 + i % 4 * 86, 82 + (i / 4) * 21, 84);
                label.textColor = GridRoadTool.ZoneColor((GridZoneMode)i);
            }
            _zoneStats = CreateLabel("", 14, 131, 340);
            _zoneStats.height = 44;
            var detail = CreateLabel("比例以选区内完整的 8 米格为分母。碎格为未拼成同用途 4×4 地块的格子。实际分区受地形、建筑与路口影响。", 14, 178, 340);
            detail.wordWrap = true;
            detail.height = 60;
            string[] fields = { "住宅%", "商业%", "工业%", "办公%", "留空%" };
            for (int i = 0; i < fields.Length; i++)
            {
                int index = i;
                CreateLabel(fields[i], 14 + 69 * i, 241, 64);
                var input = _percent[i] = NumberField(14 + 69 * i, 265);
                input.width = 62;
                input.tooltip = "输入 0 到 100 的整数，按比例模式生效";
                input.eventTextSubmitted += (c, v) =>
                {
                    if (int.TryParse(v, out int percent) && percent >= 0 && percent <= 100)
                        ModSettings.ZonePercent[index].value = percent;
                    else input.text = ModSettings.ZonePercent[index].value.ToString();
                    _tool?.SyncPanelFromSettings();
                };
            }
            _mixStatus = CreateLabel("", 14, 301, 340);
            _distribution = CreateLabel("", 14, 326, 340);
            _distribution.textScale = .76f;
            _distribution.tooltip = "预计分配比例按可用格数统计，优先保留连续 4×4 地块，建造后报告实际分配。";
            detail.tooltip = "按地面道路两侧各四格估算，不计桥梁、高架及选区外。缩近地图可见着色。建造后报告实际写入格数。";
        }

        private void SetEdges(GridEdges mask)
        {
            ModSettings.Edges = mask;
            _tool?.SyncPanelFromSettings();
        }

        private void BuildNetworkPage()
        {
            CreateLabel("次干道", 14, 51, 80);
            _collectorRoad = CreateDropDown(98, 46, 256, 27);
            _collectorRoad.eventSelectedIndexChanged += (c, i) =>
            {
                if (_suppressDropdownEvents || _tool == null || i < 0) return;
                _tool.Catalog.SelectCollectorIndex(i);
                _tool.NotifySettingsChanged();
            };
            _rowPeriod = Interval("横向次干道", 79, ModSettings.CollectorEveryRow, true);
            _columnPeriod = Interval("纵向次干道", 112, ModSettings.CollectorEveryColumn, true);
            _accessPeriod = Interval("支路接入主干道", 145, ModSettings.LocalAccessEvery, false);
            CreateLabel("青绿为主干道，紫色为次干道，绿色为支路", 14, 181, 340);
            CreateLabel("接入间隔只计算支路，次干道始终接入。", 14, 203, 340);
            CreateLabel("外围道路（AB 为基线）", 14, 236, 196);
            CreateSmallButton("全开", 218, 231, 64, 27).eventClick += (c, p) => SetEdges(GridEdges.All);
            CreateSmallButton("全关", 290, 231, 64, 27).eventClick += (c, p) => SetEdges(GridEdges.None);
            for (int i = 0; i < _edges.Length; i++)
            {
                var edge = (GridEdges)(1 << i);
                _edges[i] = CreateSmallButton("", 14 + 86 * i, 264, 82, 27);
                _edges[i].eventClick += (c,p) => SetEdges(ModSettings.Edges ^ edge);
            }

            CreateLabel("单行方向", 14, 306, 80);
            _traffic = CreateDropDown(98, 301, 150, 27);
            _traffic.items = new[] { "沿绘制方向", "横纵交替", "外围循环" };
            _traffic.eventSelectedIndexChanged += (c, i) => SetFit(ModSettings.Traffic, i);
            _reverse = CreateSmallButton("", 254, 301, 100, 27);
            _reverse.eventClick += (c, p) =>
            {
                ModSettings.Reverse.value = !ModSettings.Reverse.value;
                _tool?.SyncPanelFromSettings();
            };
            CreateLabel("白箭头表示单行方向，双向和已有道路不变。", 14, 335, 340);
            _traffic.tooltip = "外围循环沿 A 到 B 到 C 到 D 返回 A，内部横纵交替。单行连接线在交替及循环模式下交替进出。";
        }

        private UITextField NumberField(float x, float y)
        {
            var field = AddUIComponent<UITextField>();
            _buildingPage?.Add(field);
            field.relativePosition = new Vector3(x,y);
            field.size = new Vector2(74,27);
            field.normalBgSprite = "TextFieldPanel";
            field.focusedBgSprite = "TextFieldPanel";
            field.textScale = .85f;
            field.textColor = Color.white;
            field.selectOnFocus = true;
            field.submitOnFocusLost = true;
            field.tooltip = "16–17280 米，1 格为 8 米。0 跟随鼠标。固定尺寸优先于整格吸附。";
            return field;
        }

        private void CommitSpan(UITextField field, bool length)
        {
            if (!int.TryParse(field.text, out int metres) || !GridSpec.ValidSpan(metres))
            {
                field.text = (length ? _tool.FixedLength : _tool.FixedWidth).ToString();
                field.textColor = new Color32(255,125,100,255);
                return;
            }
            field.textColor = Color.white;
            _tool.SetDimensions(length ? metres : _tool.FixedLength, length ? _tool.FixedWidth : metres);
        }

        private void SetFit(ColossalFramework.SavedInt setting, int index)
        {
            if (_suppressDropdownEvents || index < 0) return;
            setting.value = index;
            RefreshControls();
            _tool?.NotifySettingsChanged();
        }

        private void AdjustSpacingX(int delta)
        {
            ModSettings.AutoOptimalSpacing.value = false;
            ModSettings.SpacingXCells.value = GridSpec.ClampSpacing(ModSettings.SpacingXCells.value + delta);
            if (_tool != null) _tool.NotifySettingsChanged();
            RefreshControls();
        }

        private void AdjustSpacingZ(int delta)
        {
            ModSettings.AutoOptimalSpacing.value = false;
            ModSettings.SpacingZCells.value = GridSpec.ClampSpacing(ModSettings.SpacingZCells.value + delta);
            if (_tool != null) _tool.NotifySettingsChanged();
            RefreshControls();
        }

        private UIDropDown CreateDropDown(float x, float y, float w, float h)
        {
            UIDropDown dd = AddUIComponent<UIDropDown>();
            _buildingPage?.Add(dd);
            dd.size = new Vector2(w, h);
            dd.relativePosition = new Vector3(x, y);
            dd.normalBgSprite = "TextFieldPanel";
            dd.hoveredBgSprite = "TextFieldPanelHovered";
            dd.focusedBgSprite = "TextFieldPanel";
            dd.listBackground = "GenericPanelLight";
            dd.itemHover = "ListItemHover";
            dd.itemHighlight = "ListItemHighlight";
            dd.textScale = 0.8f;
            dd.textColor = new Color32(240, 240, 240, 255);
            dd.popupColor = new Color32(45, 52, 61, 255);
            dd.popupTextColor = new Color32(240, 240, 240, 255);
            dd.itemHeight = 24;
            dd.listWidth = (int)w;
            dd.listHeight = 240;
            dd.listPosition = UIDropDown.PopupListPosition.Below;
            dd.clampListToScreen = true;
            dd.enableMouseWheel = true;
            dd.horizontalAlignment = UIHorizontalAlignment.Left;
            dd.verticalAlignment = UIVerticalAlignment.Middle;
            dd.textFieldPadding = new RectOffset(8, 24, 5, 0);
            dd.itemPadding = new RectOffset(8, 8, 4, 0);
            dd.triggerButton = dd;

            UILabel arrow = dd.AddUIComponent<UILabel>();
            arrow.text = "v";
            arrow.textScale = 0.72f;
            arrow.textColor = new Color32(210, 220, 230, 255);
            arrow.relativePosition = new Vector3(w - 16f, 6f);
            arrow.isInteractive = false;

            return dd;
        }

        private UILabel CreateLabel(string text, float x, float y, float w)
        {
            UILabel lbl = AddUIComponent<UILabel>();
            _buildingPage?.Add(lbl);
            lbl.autoSize = false;
            lbl.size = new Vector2(w, 22f);
            lbl.relativePosition = new Vector3(x, y);
            lbl.text = text;
            lbl.textScale = 0.82f;
            lbl.textColor = new Color32(240, 240, 240, 255);
            return lbl;
        }

        private UIButton CreateSmallButton(string text, float x, float y, float w, float h)
        {
            UIButton btn = AddUIComponent<UIButton>();
            _buildingPage?.Add(btn);
            btn.size = new Vector2(w, h);
            btn.relativePosition = new Vector3(x, y);
            btn.text = text;
            btn.textScale = 0.85f;
            btn.normalBgSprite = "ButtonMenu";
            btn.hoveredBgSprite = "ButtonMenuHovered";
            btn.pressedBgSprite = "ButtonMenuPressed";
            return btn;
        }

        private UIButton CreateWideButton(string text, float x, float y, float w, float h)
        {
            UIButton btn = CreateSmallButton(text, x, y, w, h);
            btn.textScale = 0.8f;
            return btn;
        }
    }
}
