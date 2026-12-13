using GridRoadBuilder.Core;
using GridRoadBuilder.UI;
using UnityEngine;

namespace GridRoadBuilder.Tool
{
    public sealed partial class GridRoadTool
    {
        private PlanEditor _editor;
        private GridPlan _dragSource;
        private Vec2 _dragPoint;
        private int _corner;
        internal bool Editing => _editor != null;
        internal int EditAction { get; set; }
        internal int ZoneAction { get; set; }

        private void ClearEditor()
        {
            _editor = null;
            _dragSource = null;
        }

        private void LockOrBuild()
        {
            if (!ModSettings.AdvancedEdit.value) { TryCommitBuild(); return; }
            RecomputePreview();
            if (_currentValidation == null)
            {
                _feedbackMessage = _currentPlan?.InvalidReason ?? "无法锁定当前方案";
                _feedbackIsError = true;
                UpdatePanelStatus();
                return;
            }
            _editor = new PlanEditor(_currentValidation.SourcePlan);
            GridSettingsPanel.Instance?.OpenEditor();
            Edited(true);
        }

        internal void ConfirmEdit()
        {
            if (Editing && !_isBuilding) TryCommitBuild();
        }

        internal void RotateEdit(int degrees)
        {
            if (Editing) Edited(_editor.Rotate(degrees));
        }

        private void Edited(bool valid)
        {
            _feedbackIsError = !valid;
            _feedbackMessage = valid ? null : "请选中一条计划道路或有效角点，路段需至少 16 米";
            NotifySettingsChanged();
        }

        private bool EditInput(Event e)
        {
            if (e.type == EventType.mouseUp && _dragSource != null)
            {
                _dragSource = null;
                e.Use();
                return true;
            }
            if (!IsMouseOverWorld()) return false;
            if (e.type == EventType.keyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter))
            {
                ConfirmEdit();
                e.Use();
                return true;
            }
            if (e.type != EventType.mouseDown && e.type != EventType.mouseDrag) return false;
            if (e.button == 1) ResetDrawing();
            else if (e.button == 0 && TryGetTerrainPoint(out var point))
            {
                if (e.type == EventType.mouseDrag)
                {
                    if (_dragSource == null) return true;
                    var copy = new PlanEditor(_dragSource);
                    bool ok = _corner < 0 ? copy.Move(point-_dragPoint) : copy.DragCorner(_corner,point);
                    if (ok) _editor = copy;
                    Edited(ok);
                }
                else if (EditAction < 2)
                {
                    _corner = EditAction == 1 ? _editor.CornerAt(point) : -1;
                    if (EditAction == 1 && _corner < 0) Edited(false);
                    else
                    {
                        _dragSource = _editor.Plan;
                        _dragPoint = point;
                    }
                }
                else if (EditAction == 2) Edited(_editor.DeleteAt(point));
                else if (EditAction <= 5) Edited(_editor.ReplaceAt(point,(RoadTier)(6-EditAction)));
                else Edited(_editor.ZoneAt(point,ZoneAction == 0 ? (GridZoneMode?)null : (GridZoneMode)(ZoneAction-1)));
            }
            e.Use();
            return true;
        }
    }
}
