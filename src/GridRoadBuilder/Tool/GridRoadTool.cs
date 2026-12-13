using System;
using System.Collections.Generic;
using ColossalFramework;
using ColossalFramework.Math;
using ColossalFramework.UI;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using GridRoadBuilder.UI;
using UnifiedUI.Helpers;
using UnityEngine;

namespace GridRoadBuilder.Tool
{
    /// <summary>
    /// Interactive 3-point grid road placement tool with live overlay preview, collision check, V0.2 automation, and undo.
    /// </summary>
    public sealed partial class GridRoadTool : ToolBase
    {
        public static GridRoadTool Instance { get; private set; }

        private readonly GridDrawStateMachine _stateMachine = new GridDrawStateMachine();
        private readonly PolygonDraft _draft = new PolygonDraft();
        internal int AreaMode { get; private set; }
        private GridPlan _previousGrid;
        private GridExtension _extension;
        internal bool ChoosingEdge => _previousGrid != null && _extension == null;
        private RoadEnclosure _enclosure;
        internal float AreaAngle { get; private set; }
        private GridDrawStage Stage => _draft.Closed ? GridDrawStage.SelectingWidth : _stateMachine.Stage;
        internal string AreaHint => AreaMode == 2 && !_draft.Closed ? "左键点击同层道路围合区内的空地" :
            _draft.Closed ? "已闭合 · 左键或 Enter 建造，右键回退" :
            "左键加点，点击首点或 Enter 闭合，右键回退";
        private readonly RoadPrefabCatalog _catalog = new RoadPrefabCatalog();
        private readonly GridCollisionChecker _collisionChecker = new GridCollisionChecker();
        private readonly UndoHistory _undoHistory = new UndoHistory(20);
        private readonly Queue<Action> _mainThreadActions = new Queue<Action>();
        private readonly object _actionLock = new object();

        private Texture2D _iconTexture;
        private UIComponent _uuiButton;
        private GridPlan _currentPlan;
        private GridValidationResult _currentValidation;
        private string _feedbackMessage;
        private bool _feedbackIsError;
        private bool _isBuilding;
        private BuildControl _activeBuild;
        private bool? _pickingPerimeter;
        private bool _cursorSnappedToRoad;

        public void StartPicker(bool perimeter)
        {
            if (_isBuilding) return;
            _pickingPerimeter = perimeter;
            _feedbackMessage = "左键拾取" + (perimeter ? "外围" : "内部") + "道路，右键取消";
            _feedbackIsError = false;
            UpdatePanelStatus();
        }
        public int FixedLength { get; private set; }
        public int FixedWidth { get; private set; }
        private int _turns;
        private float _previewWidth;
        private GridFit _previewFit;
        private float _nextWorldCheck;
        private uint _buildIndex;
        private int _segmentCount, _buildingCount;

        public RoadPrefabCatalog Catalog
        {
            get { return _catalog; }
        }

        public UndoHistory History
        {
            get { return _undoHistory; }
        }

        public static GridRoadTool Create()
        {
            if (Instance != null)
            {
                return Instance;
            }

            if (ToolsModifierControl.toolController == null)
            {
                return null;
            }

            GridRoadTool existing = ToolsModifierControl.toolController.gameObject.GetComponent<GridRoadTool>();
            if (existing != null)
            {
                Instance = existing;
                return existing;
            }

            Instance = ToolsModifierControl.toolController.gameObject.AddComponent<GridRoadTool>();
            return Instance;
        }

        public static void DestroyInstance()
        {
            if (Instance != null)
            {
                if (Instance._activeBuild != null) Instance._activeBuild.Cancelled = true;
                Instance.History.Clear();
                Destroy(Instance);
                Instance = null;
            }
        }

        protected override void Awake()
        {
            base.Awake();
            Instance = this;

            try
            {
                _iconTexture = IconGenerator.CreateGridIcon();
                UUIHotKeys hotkeys = new UUIHotKeys
                {
                    ActivationKey = ModSettings.ActivationHotkey
                };
                _uuiButton = UUIHelpers.RegisterToolButton(
                    name: "GridRoadBuilderButton",
                    groupName: null,
                    tooltip: "Grid Road Builder (Ctrl+Shift+G)",
                    tool: this,
                    icon: _iconTexture,
                    hotkeys: hotkeys);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GridRoadBuilder] UnifiedUI button registration failed: " + ex.Message);
            }

            // Do not hijack the active tool when attached on level load
            enabled = false;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            _catalog.Refresh();
            ApplyOptimalSpacingIfEnabled();
            _collisionChecker.RefreshSnapshot();
            _pickingPerimeter = null;
            _turns = 0;
            _stateMachine.Reset();
            _draft.Clear();
            _enclosure = null;
            _previousGrid = null;
            _extension = null;
            ClearEditor();
            _currentPlan = null;
            _currentValidation = null;
            _feedbackMessage = null;
            _feedbackIsError = false;
            _cursorSnappedToRoad = false;

            GridSettingsPanel panel = GridSettingsPanel.ShowFor(this);
            if (panel != null)
            {
                panel.UpdateLiveStatus(_stateMachine.Stage, null, null, null, false);
            }
        }

        protected override void OnDisable()
        {
            if (_activeBuild != null) _activeBuild.Cancelled = true;
            _pickingPerimeter = null;
            _turns = 0;
            _stateMachine.Reset();
            _draft.Clear();
            _enclosure = null;
            _previousGrid = null;
            _extension = null;
            ClearEditor();
            _currentPlan = null;
            _currentValidation = null;
            _cursorSnappedToRoad = false;
            GridSettingsPanel.HidePanel();
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            try
            {
                GridSettingsPanel.DestroyPanel();

                if (_uuiButton != null)
                {
                    _uuiButton.Destroy();
                    _uuiButton = null;
                }

                if (_iconTexture != null)
                {
                    Destroy(_iconTexture);
                    _iconTexture = null;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GridRoadBuilder] OnDestroy cleanup error: " + ex.Message);
            }

            if (Instance == this)
            {
                Instance = null;
            }

            base.OnDestroy();
        }

        public void DeactivateTool()
        {
            ToolsModifierControl.SetTool<DefaultTool>();
        }

        internal void SetAreaMode(int mode)
        {
            if (_isBuilding) return;
            AreaMode = mode;
            AreaAngle = 0;
            ResetDrawing();
            _feedbackMessage = null;
            SyncPanelFromSettings();
        }

        internal void SetAreaAngle(float angle)
        {
            AreaAngle = (angle % 180 + 180) % 180;
            SyncPanelFromSettings();
        }

        private void UpdateDraft()
        {
            _feedbackMessage = _draft.Error;
            _feedbackIsError = _draft.Error != null;
            RecomputePreview();
            UpdatePanelStatus();
        }

        private void EditPolygon(Vec2 p, bool confirm)
        {
            if (_draft.Closed) { TryCommitBuild(); return; }
            if (AreaMode == 2)
            {
                if (confirm) return;
                _collisionChecker.RefreshSnapshot();
                var area = _collisionChecker.EnclosureAt(p);
                if (area.Error != null)
                {
                    _feedbackMessage = area.Error;
                    _feedbackIsError = true;
                    UpdatePanelStatus();
                    return;
                }
                _enclosure = area;
                _draft.Points.AddRange(area.Points);
                _draft.Close();
                AreaAngle = area.Angle;
                GridSettingsPanel.Instance?.RefreshControls();
                UpdateDraft();
                return;
            }
            if (confirm || (_draft.Points.Count >= 3 && Vec2.Distance(_draft.Points[0],p) < 10))
                _draft.Close();
            else _draft.Add(p);
            UpdateDraft();
        }

        public void SetDimensions(int length, int width)
        {
            FixedLength = length;
            FixedWidth = width;
            NotifySettingsChanged();
        }

        public void RotateQuarter()
        {
            if (Editing) { RotateEdit(90); return; }
            if (_extension != null) return;
            if (_stateMachine.Stage != GridDrawStage.SelectingWidth) return;
            _turns = (_turns + 1) % 4;
            NotifySettingsChanged();
        }

        public void ResetDrawing()
        {
            _pickingPerimeter = null;
            _turns = 0;
            _stateMachine.Reset();
            _draft.Clear();
            _enclosure = null;
            _previousGrid = null;
            _extension = null;
            ClearEditor();
            _currentPlan = null;
            _currentValidation = null;
            _cursorSnappedToRoad = false;
            _feedbackMessage = "已重置绘制 / Reset";
            _feedbackIsError = false;
            UpdatePanelStatus();
        }

        public void ApplyOptimalSpacingIfEnabled()
        {
            if (!ModSettings.AutoOptimalSpacing.value)
            {
                return;
            }

            NetInfo inter = _catalog.InteriorRoad;
            float iHalf = inter != null ? inter.m_halfWidth : GridSpec.DefaultRoadHalfWidthMeters;

            int optX, optZ;
            GridAutomation.ComputeOptimalSpacingCells(iHalf, iHalf, out optX, out optZ);
            ModSettings.SpacingXCells.value = ModSettings.SwapAxes.value ? optZ : optX;
            ModSettings.SpacingZCells.value = ModSettings.SwapAxes.value ? optX : optZ;
        }

        public void NotifySettingsChanged()
        {
            RecomputePreview();
            UpdatePanelStatus();
        }

        public void SyncPanelFromSettings()
        {
            if (GridSettingsPanel.Instance != null)
            {
                GridSettingsPanel.Instance.RefreshControls();
            }

            NotifySettingsChanged();
        }

        public void TriggerRedo()
        {
            if (_isBuilding || _undoHistory.RedoCount == 0) return;
            if (_previousGrid != null) ResetDrawing();
            _isBuilding = true;
            _activeBuild = new BuildControl
            {
                NextFrame = action => ColossalFramework.Threading.ThreadHelper.dispatcher.Dispatch(action),
                Progress = (done,total) => EnqueueMainThread(() =>
                {
                    _feedbackMessage = string.Format("正在重做 {0}/{1} 段 · Esc 取消",done,total);
                    UpdatePanelStatus();
                })
            };
            GridRoadBuilderExecutor.RedoLastAsync(_undoHistory,(ok,message)=>EnqueueMainThread(() =>
            {
                _isBuilding = false;
                _activeBuild = null;
                _collisionChecker.RefreshSnapshot();
                _feedbackIsError = !ok;
                _feedbackMessage = ok ? "已重做 · " + message : message;
                SyncPanelFromSettings();
            }),_activeBuild);
        }

        public void TriggerUndo()
        {
            if (_isBuilding || _undoHistory.Count == 0)
            {
                return;
            }

            _isBuilding = true;
            if (_previousGrid != null) ResetDrawing();
            string failure = null;
            GridRoadBuilderExecutor.UndoLastAsync(_undoHistory, released =>
            {
                EnqueueMainThread(() =>
                {
                    _isBuilding = false;
                    _collisionChecker.RefreshSnapshot();
                    RecomputePreview();
                    _feedbackMessage = released > 0
                        ? "已撤销上次建造 (" + released + " 项，已退款)"
                        : "撤销未完成，" + (failure ?? "无可撤销项目");
                    _feedbackIsError = released == 0;
                    if (GridSettingsPanel.Instance != null)
                    {
                        GridSettingsPanel.Instance.RefreshControls();
                    }
                    UpdatePanelStatus();
                });
            }, reason => failure = reason);
        }

        protected override void OnToolUpdate()
        {
            base.OnToolUpdate();
            DrainMainThreadActions();
            ShowToolInfo(false, null, Vector3.zero);

            // 购地时鼠标常在面板上，冻结预览也不能继续显示购买前的越界结果。
            if (!_isBuilding && _currentValidation != null && _currentValidation.AreasChanged)
            {
                if (_feedbackIsError && _currentValidation.AreaConflict)
                {
                    _feedbackMessage = null;
                    _feedbackIsError = false;
                }
                NotifySettingsChanged();
            }

            if (_isBuilding || !IsMouseOverWorld())
            {
                return;
            }

            Vec2 hitXZ;
            if (!TryGetTerrainPoint(out hitXZ))
            {
                return;
            }

            if (_pickingPerimeter.HasValue)
            {
                ShowAt(hitXZ, RoadPrefabCatalog.GetDisplayName(_collisionChecker.PickRoad(hitXZ)));
                return;
            }
            if (_currentValidation != null && _currentValidation.HasConflicts && Input.GetKey(KeyCode.Space))
            {
                var reason = _currentValidation.ConflictNear(hitXZ, ModSettings.BlockOnCollision.value);
                var point = new Vector3(hitXZ.X, 0, hitXZ.Z);
                point.y = Singleton<TerrainManager>.instance.SampleRawHeightSmooth(point);
                ShowToolInfo(reason != null, reason, point);
                return;
            }
            bool stale = RefreshChangedWorld();
            if (Editing)
            {
                if (stale) NotifySettingsChanged();
                ShowAt(hitXZ,"已锁定 · 编辑后按 Enter 确认");
                return;
            }
            float angleSnap = ResolveCursor(ref hitXZ, out string target);
            _cursorSnappedToRoad = target != null;
            if (ChoosingEdge)
            {
                _stateMachine.UpdateHover(hitXZ, 0);
                var edge = GridExtension.Pick(_previousGrid, hitXZ);
                ShowAt(hitXZ, edge == null ? "点选上一片网格的一条边，右键退出" : "沿 " + edge.Edge + " 向外扩建");
                return;
            }
            if (AreaMode != 0)
            {
                _stateMachine.UpdateHover(hitXZ, 0);
                if (_draft.Closed && stale) RecomputePreview();
                ShowAt(hitXZ, _draft.Closed || AreaMode == 2 ? AreaHint : "已选 " + _draft.Points.Count + " 点 · " + AreaHint);
                UpdatePanelStatus();
                return;
            }
            if (!_isBuilding && _stateMachine.Stage == GridDrawStage.SelectingWidth &&
                !_stateMachine.HoverPoint.Equals(hitXZ)) _feedbackMessage = null;
            _stateMachine.UpdateHover(hitXZ, angleSnap);
            if (target != null) ShowAt(hitXZ, target);

            if (_stateMachine.Stage == GridDrawStage.SelectingWidth)
            {
                RecomputePreview(!stale);
                if (_currentPlan != null && _currentPlan.IsValid)
                {
                    var p = _currentPlan;
                    ShowAt(hitXZ, string.Format("{0:0.#} × {1:0.#} 米 · {2:0.#}°\n{3} 列 × {4} 行街区",
                        p.LengthMeters, p.WidthMeters, p.RotationDegrees, p.Columns - 1, p.Rows - 1));
                }
            }
            else if (_stateMachine.Stage == GridDrawStage.SelectingLength)
            {
                Vec2 delta = _stateMachine.HoverPoint - _stateMachine.PointA;
                var ticks = GridLayoutCalculator.AxisOffsets(CurrentSpec(), true, delta.Length);
                if (delta.Length >= GridSpec.MinDragLengthMeters && ticks.Count > 1)
                    ShowAt(hitXZ, (target == null ? "" : target + " · ") + string.Format("{0:0.#} 米 · {1:0.#}° · {2} 列街区",
                        ticks[ticks.Count - 1], (Math.Atan2(delta.Z,delta.X)*180/Math.PI+360)%360, ticks.Count-1));
            }

            UpdatePanelStatus();
        }

        private void ShowAt(Vec2 xz, string text)
        {
            var point = new Vector3(xz.X, 0, xz.Z);
            point.y = Singleton<TerrainManager>.instance.SampleRawHeightSmooth(point);
            ShowToolInfo(true, text, point);
        }

        protected override void OnToolGUI(Event e)
        {
            base.OnToolGUI(e);

            if (e == null)
            {
                return;
            }

            if (_isBuilding)
            {
                if (e.type == EventType.keyDown && e.keyCode == KeyCode.Escape && _activeBuild != null)
                {
                    _activeBuild.Cancelled = true;
                    e.Use();
                }
                if (e.type == EventType.mouseDown && IsMouseOverWorld()) e.Use();
                return;
            }

            if (_pickingPerimeter.HasValue)
            {
                if ((e.type == EventType.keyDown && e.keyCode == KeyCode.Escape) ||
                    (e.type == EventType.mouseDown && e.button == 1))
                {
                    _pickingPerimeter = null;
                    _feedbackMessage = null;
                    UpdatePanelStatus();
                    e.Use();
                }
                else if (e.type == EventType.mouseDown && e.button == 0 && IsMouseOverWorld() &&
                    TryGetTerrainPoint(out Vec2 location))
                {
                    var road = _collisionChecker.PickRoad(location);
                    if (_catalog.Pick(road, _pickingPerimeter.Value))
                    {
                        _pickingPerimeter = null;
                        _feedbackMessage = null;
                        ApplyOptimalSpacingIfEnabled();
                        GridSettingsPanel.Instance?.ClearFilter();
                        SyncPanelFromSettings();
                    }
                    else
                    {
                        _feedbackMessage = road == null ? "请点击道路中心线" : "该预设不支持，请选择可建造的地面道路";
                        _feedbackIsError = true;
                        UpdatePanelStatus();
                    }
                    e.Use();
                }
                return;
            }
            if (Editing && EditInput(e)) return;
            if (e.type == EventType.keyDown)
            {
                if (e.keyCode == KeyCode.Escape)
                {
                    if (_previousGrid != null || _stateMachine.Stage != GridDrawStage.Idle || _draft.Points.Count != 0)
                    {
                        ResetDrawing();
                    }
                    else
                    {
                        DeactivateTool();
                    }
                    e.Use();
                    return;
                }

                if (AreaMode != 0 && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter) && IsMouseOverWorld())
                {
                    EditPolygon(_stateMachine.HoverPoint, true);
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Y && (e.control || e.command))
                {
                    TriggerRedo();
                    e.Use();
                    return;
                }
                if (e.keyCode == KeyCode.Z && (e.control || e.command))
                {
                    TriggerUndo();
                    e.Use();
                    return;
                }
            }

            if (!IsMouseOverWorld() || e.type != EventType.mouseDown)
            {
                return;
            }

            if (e.button == 0)
            {
                if (Input.GetKey(KeyCode.Space) && _currentValidation != null && _currentValidation.HasConflicts)
                {
                    e.Use();
                    return;
                }
                Vec2 hitXZ;
                if (!TryGetTerrainPoint(out hitXZ))
                {
                    return;
                }

                float angleSnap = ResolveCursor(ref hitXZ, out _);
                if (AreaMode != 0)
                {
                    EditPolygon(hitXZ, false);
                    e.Use();
                    return;
                }
                if (_previousGrid != null)
                {
                    if (ChoosingEdge)
                    {
                        _extension = GridExtension.Pick(_previousGrid, hitXZ);
                        if (_extension != null)
                        {
                            _stateMachine.BeginExtension(_extension);
                            _feedbackMessage = "向外移动鼠标确定新区宽度";
                            RecomputePreview();
                            UpdatePanelStatus();
                        }
                    }
                    else
                    {
                        _stateMachine.UpdateHover(hitXZ, 0);
                        TryCommitBuild();
                    }
                    e.Use();
                    return;
                }
                PrimaryClickOutcome outcome = _stateMachine.HandlePrimaryClick(hitXZ, angleSnap, FixedWidth);

                if (outcome == PrimaryClickOutcome.LockedA || outcome == PrimaryClickOutcome.LockedB)
                {
                    _feedbackMessage = null;
                    _feedbackIsError = false;
                    RecomputePreview();
                    UpdatePanelStatus();
                }
                else if (outcome == PrimaryClickOutcome.CommitBuild)
                {
                    LockOrBuild();
                }

                e.Use();
            }
            else if (e.button == 1)
            {
                if (_previousGrid != null)
                {
                    ResetDrawing();
                    e.Use();
                    return;
                }
                if (AreaMode != 0)
                {
                    if (AreaMode == 2) { _draft.Clear(); _enclosure = null; }
                    else _draft.Undo();
                    UpdateDraft();
                    e.Use();
                    return;
                }
                if (_stateMachine.HandleSecondaryClick())
                {
                    _turns = 0;
                    _currentPlan = null;
                    _currentValidation = null;
                    _feedbackMessage = null;
                    _feedbackIsError = false;
                    UpdatePanelStatus();
                    e.Use();
                }
            }
        }

        public override void RenderOverlay(RenderManager.CameraInfo cameraInfo)
        {
            base.RenderOverlay(cameraInfo);

            OverlayEffect overlay = Singleton<RenderManager>.instance != null
                ? Singleton<RenderManager>.instance.OverlayEffect
                : null;
            if (overlay == null)
            {
                return;
            }

            TerrainManager tm = Singleton<TerrainManager>.instance;
            Color accentColor = new Color(0.25f, 0.85f, 1f, 0.85f);
            Color perimeterColor = new Color(0.12f, 0.95f, 0.68f, 0.84f);
            Color interiorColor = new Color(0.22f, 0.88f, 0.42f, 0.74f);
            Color elevatedColor = new Color(0.35f, 0.65f, 1f, 0.86f);
            Color reuseColor = new Color(0.35f, 0.9f, 1f, 0.45f);
            Color connectorColor = new Color(1f, 0.78f, 0.2f, 0.9f);
            Color errorColor = new Color(1f, 0.25f, 0.25f, 0.85f);

            if (ChoosingEdge)
            {
                var edge = GridExtension.Pick(_previousGrid,_stateMachine.HoverPoint);
                if (edge != null) DrawLineXZ(overlay, tm, cameraInfo, edge.A, edge.B, 8f, accentColor);
                return;
            }
            if (AreaMode != 0)
            {
                for (int i = 0; i < _draft.Points.Count; i++)
                {
                    var point = _draft.Points[i];
                    var next = i + 1 < _draft.Points.Count ? _draft.Points[i+1] :
                        _draft.Closed ? _draft.Points[0] : _stateMachine.HoverPoint;
                    DrawLineXZ(overlay, tm, cameraInfo, point, next, 2f, accentColor);
                    DrawCircleXZ(overlay, tm, cameraInfo, point, i == 0 ? 12 : 6, accentColor);
                }
                if (!_draft.Closed) return;
            }
            if (Stage == GridDrawStage.Idle)
            {
                if (IsMouseOverWorld())
                {
                    DrawCircleXZ(
                        overlay,
                        tm,
                        cameraInfo,
                        _stateMachine.HoverPoint,
                        _cursorSnappedToRoad ? 12f : 8f,
                        _cursorSnappedToRoad ? connectorColor : accentColor);
                }
                return;
            }

            if (AreaMode == 0) DrawCircleXZ(overlay, tm, cameraInfo, _stateMachine.PointA, 10f, accentColor);

            if (_stateMachine.Stage == GridDrawStage.SelectingLength)
            {
                Vec2 b = _stateMachine.HoverPoint;
                Vec2 delta = b - _stateMachine.PointA;
                float len = delta.Length;
                if (len >= GridSpec.MinDragLengthMeters)
                {
                    Vec2 dir = delta / len;
                    var ticks = GridLayoutCalculator.AxisOffsets(CurrentSpec(), true, len);
                    if (ticks.Count > 1) b = _stateMachine.PointA + dir * ticks[ticks.Count - 1];
                    for (int i = 1; i < ticks.Count - 1; i++)
                        DrawCircleXZ(overlay, tm, cameraInfo, _stateMachine.PointA + dir * ticks[i], 4.5f, interiorColor);
                }
                DrawCircleXZ(overlay, tm, cameraInfo, b, _cursorSnappedToRoad ? 12f : 10f,
                    _cursorSnappedToRoad ? connectorColor : accentColor);
                DrawLineXZ(overlay, tm, cameraInfo, _stateMachine.PointA, b, 4f, accentColor);
                return;
            }

            if (Stage == GridDrawStage.SelectingWidth && _currentPlan != null && _currentPlan.IsValid)
            {
                NetInfo perimRoad = _catalog.PerimeterRoad;
                NetInfo interRoad = _catalog.InteriorRoad ?? perimRoad;
                float perimWidth = perimRoad != null ? perimRoad.m_halfWidth * 2f : GridSpec.DefaultRoadHalfWidthMeters * 2f;
                float interWidth = interRoad != null ? interRoad.m_halfWidth * 2f : GridSpec.DefaultRoadHalfWidthMeters * 2f;

                var zones = _currentValidation?.Zoning;
                if (zones != null && cameraInfo.m_height < 900f)
                {
                    foreach (var span in zones.Spans)
                    {
                        Color fill = ZoneColor(span.Mode);
                        fill.a = .45f;
                        DrawLineXZ(overlay, tm, cameraInfo, span.From, span.To, 7.6f, fill);
                    }
                }

                for (int i = 0; i < _currentPlan.Segments.Count; i++)
                {
                    GridSegment seg = _currentPlan.Segments[i];
                    Vec2 p0 = GetNodeXZ(seg.StartNodeIndex);
                    Vec2 p1 = GetNodeXZ(seg.EndNodeIndex);
                    float h0 = GetNodeHeight(seg.StartNodeIndex, tm, p0);
                    float h1 = GetNodeHeight(seg.EndNodeIndex, tm, p1);

                    bool reuseExisting = _currentValidation != null &&
                                         _currentValidation.SegmentReuseExisting != null &&
                                         i < _currentValidation.SegmentReuseExisting.Length &&
                                         _currentValidation.SegmentReuseExisting[i];

                    bool hasConflict = _currentValidation != null &&
                                       _currentValidation.SegmentFlags != null &&
                                       i < _currentValidation.SegmentFlags.Length &&
                                       _currentValidation.SegmentFlags[i] != SegmentCollisionFlags.None;

                    SegmentElevationMode elev = _currentValidation != null &&
                                                _currentValidation.SegmentElevations != null &&
                                                i < _currentValidation.SegmentElevations.Length
                        ? _currentValidation.SegmentElevations[i]
                        : SegmentElevationMode.Ground;

                    Color segColor;
                    if (reuseExisting)
                    {
                        segColor = reuseColor;
                    }
                    else if (hasConflict)
                    {
                        segColor = ModSettings.BlockOnCollision.value ? errorColor : new Color(1f, .46f, .08f, .5f);
                    }
                    else if (elev != SegmentElevationMode.Ground)
                    {
                        segColor = elevatedColor;
                    }
                    else
                    {
                        segColor = seg.Tier == RoadTier.Arterial ? perimeterColor : seg.Tier == RoadTier.Collector ? new Color(.96f,.65f,1f,.9f) : interiorColor;
                    }

                    var actualRoad = _currentValidation?.SegmentRoads?[i];
                    float segWidth = actualRoad != null ? actualRoad.m_halfWidth * 2f : seg.IsPerimeter ? perimWidth : interWidth;
                    var start = new Vector3(p0.X, h0, p0.Z);
                    var end = new Vector3(p1.X, h1, p1.Z);
                    DrawLine3D(overlay, cameraInfo, start, end, segWidth, segColor);
                    if (!hasConflict && _currentValidation != null)
                        DrawDirection(overlay, cameraInfo, start, end, _currentValidation.Directions[i]);
                }

                // Draw auto-connector previews in amber
                if (_currentValidation != null && _currentValidation.AutoConnectors.Count > 0)
                {
                    for (int i = 0; i < _currentValidation.AutoConnectors.Count; i++)
                    {
                        ConnectorLink link = _currentValidation.AutoConnectors[i];
                        Vec2 pA = GetNodeXZ(link.GridNodeIndex);
                        float hA = GetNodeHeight(link.GridNodeIndex, tm, pA);
                        Vector3 vA = new Vector3(pA.X, hA, pA.Z);
                        Vector3 vB = new Vector3(link.ExistingPosition.X, link.ExistingHeight, link.ExistingPosition.Z);
                        DrawLine3D(overlay, cameraInfo, vA, vB, perimWidth * 0.85f, connectorColor);
                        DrawDirection(overlay, cameraInfo, vA, vB, link.Direction);
                        DrawCircleXZ(overlay, tm, cameraInfo, link.ExistingPosition, 10f, connectorColor);
                    }
                }

                var pipes = _currentValidation?.Pipes;
                if (pipes != null)
                {
                    foreach (var pipe in pipes.Links)
                        DrawLineXZ(overlay, tm, cameraInfo, RoadCurve.XZ(pipe.Start), RoadCurve.XZ(pipe.End),
                            4f, new Color(.04f,.36f,1f,.92f));
                    foreach (var gap in pipes.Gaps)
                        DrawCircleXZ(overlay, tm, cameraInfo, gap, 6f, errorColor);
                }
                bool far = cameraInfo.m_height > 600f;
                for (int i = 0; !far && i < _currentPlan.Nodes.Count; i++)
                {
                    GridNode node = _currentPlan.Nodes[i];
                    Vec2 nodeXZ = GetNodeXZ(i);
                    bool isAttached = _currentValidation != null &&
                                      ((_currentValidation.SnappedNodeIds != null &&
                                        i < _currentValidation.SnappedNodeIds.Length &&
                                        _currentValidation.SnappedNodeIds[i] != 0) ||
                                       (_currentValidation.SplitTargetSegmentIds != null &&
                                        i < _currentValidation.SplitTargetSegmentIds.Length &&
                                        _currentValidation.SplitTargetSegmentIds[i] != 0));

                    if (isAttached)
                    {
                        DrawCircleXZ(overlay, tm, cameraInfo, nodeXZ, 12f, connectorColor);
                    }
                    else if (_currentValidation?.UnexpectedEnds != null && _currentValidation.UnexpectedEnds[i])
                    {
                        DrawCircleXZ(overlay, tm, cameraInfo, nodeXZ, 16f, errorColor);
                    }
                    else if (node.IntendedEnd)
                    {
                        DrawCircleXZ(overlay, tm, cameraInfo, nodeXZ, 14f, new Color(1f,.72f,.12f,.96f));
                    }
                    else if (node.IsIntersection)
                    {
                        DrawCircleXZ(overlay, tm, cameraInfo, nodeXZ, interWidth * 0.65f, accentColor);
                    }
                }

                if (AreaMode != 0) return;
                DrawCircleXZ(overlay, tm, cameraInfo, _currentPlan.CornerA, 10f, accentColor);
                DrawCircleXZ(overlay, tm, cameraInfo, _currentPlan.CornerB, 10f, accentColor);
                DrawCircleXZ(overlay, tm, cameraInfo, _currentPlan.CornerC, 10f, accentColor);
                DrawCircleXZ(overlay, tm, cameraInfo, _currentPlan.CornerD, 10f, accentColor);
            }
        }

        private void TryCommitBuild()
        {
            if (_isBuilding)
            {
                return;
            }

            NetInfo perimRoad = _catalog.PerimeterRoad;
            NetInfo interRoad = _catalog.InteriorRoad ?? perimRoad;
            if (perimRoad == null)
            {
                _feedbackMessage = "未找到可用的地面道路预设 / No road prefab found";
                _feedbackIsError = true;
                UpdatePanelStatus();
                return;
            }

            _collisionChecker.RefreshSnapshot();
            RecomputePreview();

            if (_currentPlan == null || !_currentPlan.IsValid)
            {
                _feedbackMessage = _currentPlan != null ? _currentPlan.InvalidReason : "无效网格";
                _feedbackIsError = true;
                UpdatePanelStatus();
                return;
            }

            if (ModSettings.AutoZoneMode.value == (int)GridZoneMode.Proportional && !_currentPlan.Mix.Valid)
            {
                _feedbackMessage = "请在分区预览中将五项比例合计调整为 100%";
                _feedbackIsError = true;
                UpdatePanelStatus();
                return;
            }
            if (_currentValidation?.BuildError != null)
            {
                _feedbackMessage = _currentValidation.BuildError;
                _feedbackIsError = true;
                UpdatePanelStatus();
                return;
            }

            if (_currentValidation != null && !_currentValidation.CanAfford)
            {
                _feedbackMessage = string.Format("资金不足，需要 ₡{0:N2}", _currentValidation.EstimatedCost / 100m);
                _feedbackIsError = true;
                UpdatePanelStatus();
                return;
            }

            bool blockOnCollision = ModSettings.BlockOnCollision.value;
            if (blockOnCollision && _currentValidation != null && _currentValidation.HasConflicts)
            {
                _feedbackMessage = "存在碰撞，已阻止建造: " + _currentValidation.SummaryText;
                _feedbackIsError = true;
                UpdatePanelStatus();
                return;
            }

            _isBuilding = true;
            GridPlan planToBuild = _currentPlan;
            GridValidationResult validationToUse = _currentValidation;
            GridZoneMode zoneMode = GridAutomation.ClampZoneMode(ModSettings.AutoZoneMode.value);
            bool skipConflicting = !blockOnCollision;

            _pickingPerimeter = null;
            _turns = 0;
            _stateMachine.Reset();
            _draft.Clear();
            _enclosure = null;
            _previousGrid = null;
            _extension = null;
            ClearEditor();
            _currentPlan = null;
            _currentValidation = null;
            _feedbackMessage = "正在建造网格道路...";
            _feedbackIsError = false;
            UpdatePanelStatus();

            _activeBuild = new BuildControl
            {
                NextFrame = action => ColossalFramework.Threading.ThreadHelper.dispatcher.Dispatch(action),
                Progress = (done, total) => EnqueueMainThread(() =>
                {
                    _feedbackMessage = string.Format("正在建造 {0}/{1} 段 · Esc 取消", done, total);
                    UpdatePanelStatus();
                })
            };
            GridRoadBuilderExecutor.BuildGridAsync(
                planToBuild,
                validationToUse,
                perimRoad,
                interRoad,
                zoneMode,
                skipConflicting,
                _undoHistory,
                (success, msg) =>
                {
                    EnqueueMainThread(() =>
                    {
                        _isBuilding = false;
                        _activeBuild = null;
                        _collisionChecker.RefreshSnapshot();
                        if (success && enabled && AreaMode == 0 && ModSettings.Continuous.value &&
                            planToBuild.Boundary == null && planToBuild.Edges != GridEdges.None)
                            _previousGrid = planToBuild;
                        _feedbackMessage = msg;
                        _feedbackIsError = !success;
                        if (GridSettingsPanel.Instance != null)
                        {
                            GridSettingsPanel.Instance.RefreshControls();
                        }
                        UpdatePanelStatus();
                    });
                }, ModSettings.ZoneOutsidePerimeter.value, _activeBuild);
        }

        private GridSpec CurrentSpec()
        {
            var interRoad = _catalog.InteriorRoad ?? _catalog.PerimeterRoad;
            var spec = new GridSpec
            {
                Fit = BypassSnap ? GridFit.Free : Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)
                    ? GridFit.Whole : (GridFit)Mathf.Clamp(ModSettings.Fit.value, 0, 2),
                FixedLength = FixedLength, FixedWidth = FixedWidth, QuarterTurns = _turns,
                AutoSpacing = ModSettings.AutoOptimalSpacing.value,
                SwapAxes = ModSettings.SwapAxes.value,
                PerimeterHalfWidth = _catalog.PerimeterRoad != null ? _catalog.PerimeterRoad.m_halfWidth : GridSpec.DefaultRoadHalfWidthMeters,
                CollectorEveryRow = ModSettings.CollectorEveryRow.value,
                CollectorEveryColumn = ModSettings.CollectorEveryColumn.value,
                LocalAccessEvery = ModSettings.LocalAccessEvery.value,
                CollectorHalfWidth = _catalog.CollectorRoad != null ? _catalog.CollectorRoad.m_halfWidth : GridSpec.DefaultRoadHalfWidthMeters,
                BlocksX = ModSettings.BlocksX.value,
                BlocksZ = ModSettings.BlocksZ.value,
                OriginA = _stateMachine.PointA,
                LengthPointB = _stateMachine.PointB,
                WidthPointC = _stateMachine.HoverPoint,
                SpacingXCells = GridSpec.ClampSpacing(ModSettings.SpacingXCells.value),
                SpacingZCells = GridSpec.ClampSpacing(ModSettings.SpacingZCells.value),
                Pattern = (LayoutKind)Mathf.Clamp(ModSettings.Pattern.value, 0, 3),
                BranchCells = ModSettings.BranchCells.value,
                JunctionCells = ModSettings.JunctionCells.value,
                MainAlongV = ModSettings.MainAlongV.value,
                Stagger = ModSettings.Stagger.value,
                Pipes = ModSettings.Pipes.value,
                Mix = ModSettings.Mix,
                Edges = ModSettings.Edges,
                Traffic = (TrafficPattern)Mathf.Clamp(ModSettings.Traffic.value, 0, 2),
                Reverse = ModSettings.Reverse.value,
                RoadHalfWidthMeters = interRoad != null ? interRoad.m_halfWidth : GridSpec.DefaultRoadHalfWidthMeters,
                AngleSnapDegrees = 0f
            };
            return _extension == null ? spec : _extension.Extend(spec,_stateMachine.HoverPoint);
        }

        // 模拟仍会改变地形、水面和可用资金。定期刷新，点击建造时始终强制重验。
        private bool RefreshChangedWorld()
        {
            if (Time.realtimeSinceStartup < _nextWorldCheck) return false;
            _nextWorldCheck = Time.realtimeSinceStartup + 1f;
            var sim = Singleton<SimulationManager>.instance;
            var net = Singleton<NetManager>.instance;
            var buildings = Singleton<BuildingManager>.instance;
            if (sim == null || net == null || buildings == null) return false;
            if (_buildIndex != sim.m_currentBuildIndex || _segmentCount != net.m_segmentCount ||
                _buildingCount != buildings.m_buildingCount || net.m_nodesUpdated || net.m_segmentsUpdated)
            {
                _collisionChecker.RefreshSnapshot();
                _buildIndex = sim.m_currentBuildIndex;
                _segmentCount = net.m_segmentCount;
                _buildingCount = buildings.m_buildingCount;
            }
            else _collisionChecker.InvalidateTerrain();
            return true;
        }

        private void RecomputePreview(bool reuse = false)
        {
            if (Stage != GridDrawStage.SelectingWidth)
            {
                _currentPlan = null;
                _currentValidation = null;
                return;
            }

            NetInfo perimRoad = _catalog.PerimeterRoad;
            NetInfo interRoad = _catalog.InteriorRoad ?? perimRoad;
            GridSpec spec = CurrentSpec();
            float width = GridLayoutCalculator.PreviewWidth(spec);
            bool connect = _extension != null || ModSettings.AutoConnectRoads.value && !BypassSnap;
            if (reuse && _currentPlan != null && spec.Fit == _previewFit && width == _previewWidth &&
                (_currentValidation == null || _currentValidation.AutoConnectRoads == connect)) return;
            _previewWidth = width;
            _previewFit = spec.Fit;
            if (Editing)
            {
                _editor.Plan.Mix = spec.Mix;
                _editor.Plan.Traffic = spec.Traffic;
                _editor.Plan.Reverse = spec.Reverse;
                _editor.Plan.Pipes = spec.Pipes;
            }
            _currentPlan = Editing ? _editor.Plan : _enclosure != null ? _enclosure.Fill(spec,AreaAngle)
                : AreaMode != 0 ? PolygonGrid.Calculate(spec,_draft.Points,AreaAngle)
                : GridLayoutCalculator.Calculate(spec);
            _currentValidation = _currentPlan.IsValid
                ? _collisionChecker.Validate(
                    _currentPlan,
                    perimRoad,
                    interRoad,
                    ModSettings.TerrainAdaptation.value,
                    connect, ModSettings.SnapRadius.value, ModSettings.ConnectorLength.value,
                    ModSettings.MaximumSlope.value / 100f, ModSettings.TargetSlope.value / 100f, ModSettings.Clearance.value, _catalog.CollectorRoad)
                : null;
            if (_currentValidation != null)
            {
                _currentPlan = _currentValidation.EffectivePlan;
                if (ModSettings.ShowZones.value)
                    _currentValidation.Zoning = ZonePreview.Estimate(_currentValidation,
                        GridAutomation.ClampZoneMode(ModSettings.AutoZoneMode.value));
            }
        }

        private void UpdatePanelStatus()
        {
            if (GridSettingsPanel.Instance != null)
            {
                GridSettingsPanel.Instance.UpdateLiveStatus(
                    Stage,
                    _currentPlan,
                    _currentValidation,
                    _feedbackMessage,
                    _feedbackIsError);
            }
        }

        private bool IsMouseOverWorld()
        {
            if (!Cursor.visible || Camera.main == null)
            {
                return false;
            }

            if (UIView.HasModalInput() || UIView.IsInsideUI())
            {
                return false;
            }

            if (UIInput.hoveredComponent != null && UIInput.hoveredComponent.isInteractive)
            {
                return false;
            }

            if (GridSettingsPanel.Instance != null &&
                GridSettingsPanel.Instance.isVisible &&
                GridSettingsPanel.Instance.containsMouse)
            {
                return false;
            }

            return true;
        }

        private bool TryGetTerrainPoint(out Vec2 worldXZ)
        {
            Camera cam = Camera.main;
            if (cam == null)
            {
                worldXZ = Vec2.Zero;
                return false;
            }

            Ray mouseRay = cam.ScreenPointToRay(Input.mousePosition);
            RaycastInput input = new RaycastInput(mouseRay, cam.farClipPlane)
            {
                m_ignoreTerrain = false
            };

            RaycastOutput output;
            if (!RayCast(input, out output))
            {
                worldXZ = Vec2.Zero;
                return false;
            }

            worldXZ = new Vec2(output.m_hitPos.x, output.m_hitPos.z);
            return true;
        }

        private static bool BypassSnap => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

        private float ResolveCursor(ref Vec2 point, out string target)
        {
            target = null;
            if (AreaMode == 2 || BypassSnap) return 0f;
            if (ModSettings.AutoConnectRoads.value && _stateMachine.Stage != GridDrawStage.SelectingWidth &&
                _collisionChecker.TrySnapCursorToExistingRoad(point, out Vec2 snapped, out target, ModSettings.SnapRadius.value))
            {
                point = snapped;
                return 0f;
            }
            return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift) ? ModSettings.SnapDegrees.value : 0f;
        }

        private Vec2 GetNodeXZ(int nodeIndex)
        {
            if (_currentValidation != null &&
                _currentValidation.SnappedPositions != null &&
                nodeIndex >= 0 &&
                nodeIndex < _currentValidation.SnappedPositions.Length)
            {
                return _currentValidation.SnappedPositions[nodeIndex];
            }

            return _currentPlan.Nodes[nodeIndex].Position;
        }

        private float GetNodeHeight(int nodeIndex, TerrainManager tm, Vec2 xz)
        {
            if (_currentValidation != null &&
                _currentValidation.NodeHeights != null &&
                nodeIndex >= 0 &&
                nodeIndex < _currentValidation.NodeHeights.Length)
            {
                return _currentValidation.NodeHeights[nodeIndex];
            }

            return tm != null ? tm.SampleRawHeightSmooth(new Vector3(xz.X, 0f, xz.Z)) : 0f;
        }

        private static void DrawCircleXZ(
            OverlayEffect overlay,
            TerrainManager tm,
            RenderManager.CameraInfo cameraInfo,
            Vec2 xz,
            float size,
            Color color)
        {
            Vector3 pos = new Vector3(xz.X, 0f, xz.Z);
            pos.y = tm != null ? tm.SampleRawHeightSmooth(pos) : 0f;

            Singleton<ToolManager>.instance.m_drawCallData.m_overlayCalls++;
            overlay.DrawCircle(
                cameraInfo: cameraInfo,
                color: color,
                center: pos,
                size: size,
                minY: pos.y - 10f,
                maxY: pos.y + 10f,
                renderLimits: false,
                alphaBlend: true);
        }

        private static void DrawLineXZ(
            OverlayEffect overlay,
            TerrainManager tm,
            RenderManager.CameraInfo cameraInfo,
            Vec2 a,
            Vec2 b,
            float width,
            Color color)
        {
            float ya = tm != null ? tm.SampleRawHeightSmooth(new Vector3(a.X, 0f, a.Z)) : 0f;
            float yb = tm != null ? tm.SampleRawHeightSmooth(new Vector3(b.X, 0f, b.Z)) : 0f;
            DrawLine3D(overlay, cameraInfo, new Vector3(a.X, ya, a.Z), new Vector3(b.X, yb, b.Z), width, color);
        }

        internal static Color ZoneColor(GridZoneMode mode)
        {
            switch (mode)
            {
                case GridZoneMode.ResidentialLow: return new Color(.54f,1f,.28f);
                case GridZoneMode.ResidentialHigh: return new Color(.08f,.75f,.38f);
                case GridZoneMode.CommercialLow: return new Color(.3f,.8f,1f);
                case GridZoneMode.CommercialHigh: return new Color(.22f,.42f,1f);
                case GridZoneMode.Industrial: return new Color(1f,.81f,.18f);
                case GridZoneMode.Office: return new Color(.75f,.44f,1f);
                default: return new Color(.8f,.82f,.85f);
            }
        }

        private static void DrawDirection(OverlayEffect overlay, RenderManager.CameraInfo camera,
            Vector3 a, Vector3 b, int direction)
        {
            if (direction != 1 && direction != -1) return;
            Vector3 along = (b - a).normalized * direction;
            float length = Mathf.Min(9f, Vector3.Distance(a, b) * .32f);
            Vector3 side = new Vector3(-along.z, 0, along.x) * (length * .55f);
            Vector3 mid = (a + b) * .5f + Vector3.up;
            Vector3 tip = mid + along * (length * .5f);
            Vector3 tail = tip - along * length;
            DrawLine3D(overlay, camera, tail + side, tip, 1.8f, Color.white);
            DrawLine3D(overlay, camera, tail - side, tip, 1.8f, Color.white);
        }

        private static void DrawLine3D(
            OverlayEffect overlay,
            RenderManager.CameraInfo cameraInfo,
            Vector3 p0,
            Vector3 p1,
            float width,
            Color color)
        {
            Bezier3 bezier = new Bezier3
            {
                a = p0,
                b = Vector3.Lerp(p0, p1, 1f / 3f),
                c = Vector3.Lerp(p0, p1, 2f / 3f),
                d = p1
            };

            float minY = Mathf.Min(p0.y, p1.y) - 10f;
            float maxY = Mathf.Max(p0.y, p1.y) + 10f;

            Singleton<ToolManager>.instance.m_drawCallData.m_overlayCalls++;
            overlay.DrawBezier(
                cameraInfo: cameraInfo,
                color: color,
                bezier: bezier,
                size: width,
                cutStart: 0f,
                cutEnd: 0f,
                minY: minY,
                maxY: maxY,
                renderLimits: false,
                alphaBlend: true);
        }

        private void EnqueueMainThread(Action action)
        {
            if (action == null)
            {
                return;
            }

            lock (_actionLock)
            {
                _mainThreadActions.Enqueue(action);
            }
        }

        private void DrainMainThreadActions()
        {
            while (true)
            {
                Action next = null;
                lock (_actionLock)
                {
                    if (_mainThreadActions.Count > 0)
                    {
                        next = _mainThreadActions.Dequeue();
                    }
                }

                if (next == null)
                {
                    break;
                }

                next();
            }
        }
    }
}
