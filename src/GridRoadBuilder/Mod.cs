using System;
using GridRoadBuilder.Core;
using GridRoadBuilder.Tool;
using ICities;
using ColossalFramework.UI;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GridRoadBuilder
{
    /// <summary>
    /// Entry point for the Cities: Skylines Grid Road Builder mod.
    /// </summary>
    public sealed class GridRoadBuilderMod : IUserMod
    {
        public const string ModVersion = "0.9.0";

        public string Name
        {
            get { return "Grid Road Builder"; }
        }

        public string Description
        {
            get
            {
                return "3-point rotated road grids, polygon & enclosure fill, 3-tier & one-way roads, staggered/herringbone/cul-de-sac layouts, auto-connect, auto-zoning, water pipes, terrain/bridge adaptation, cost & upkeep preview, and safe undo/redo (v" +
                       ModVersion + ").";
            }
        }

        public void OnEnabled()
        {
            try
            {
                string scene = SceneManager.GetActiveScene().name;
                if (scene != "IntroScreen" && scene != "Startup" && ToolsModifierControl.toolController != null)
                {
                    GridRoadTool.Create();
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GridRoadBuilder] OnEnabled warning: " + ex.Message);
            }
        }

        public void OnDisabled()
        {
            try
            {
                GridRoadTool.DestroyInstance();
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[GridRoadBuilder] OnDisabled warning: " + ex.Message);
            }
        }

        private static void SetSlider(ColossalFramework.SavedInt setting, float value)
        {
            setting.value = Mathf.RoundToInt(value);
            GridRoadTool.Instance?.NotifySettingsChanged();
        }

        public void OnSettingsUI(UIHelperBase helper)
        {
            UIHelperBase group = helper.AddGroup("Grid Road Builder v" + ModVersion);

            group.AddSlider("最大坡度（%）", 1, 50, 1, ModSettings.MaximumSlope.value,
                value => SetSlider(ModSettings.MaximumSlope, value));
            group.AddSlider("目标坡度（%，最高取最大坡度）", 1, 50, 1, ModSettings.TargetSlope.value,
                value => SetSlider(ModSettings.TargetSlope, value));
            group.AddSlider("桥梁净空（米）", 1, 64, 1, ModSettings.Clearance.value,
                value => SetSlider(ModSettings.Clearance, value));

            var radius = group.AddSlider("节点吸附半径（米）", 1, 40, 1, ModSettings.SnapRadius.value,
                value => SetSlider(ModSettings.SnapRadius, value)) as UISlider;
            var length = group.AddSlider("最长自动连接距离（米，0 关闭连接线）", 0, 96, 1, ModSettings.ConnectorLength.value,
                value => SetSlider(ModSettings.ConnectorLength, value)) as UISlider;
            var angle = group.AddSlider("Shift 角度步进（度）", 1, 90, 1, ModSettings.SnapDegrees.value,
                value => SetSlider(ModSettings.SnapDegrees, value)) as UISlider;
            group.AddButton("恢复吸附默认值", () =>
            {
                SetSlider(ModSettings.SnapRadius, 14);
                SetSlider(ModSettings.ConnectorLength, 36);
                SetSlider(ModSettings.SnapDegrees, 15);
                if (radius != null) radius.value = 14;
                if (length != null) length.value = 36;
                if (angle != null) angle.value = 15;
            });

            int initialX = GridSpec.ClampSpacing(ModSettings.SpacingXCells.value);
            group.AddSlider(
                "默认横向间距 / Default X Spacing (" + initialX + " cells)",
                GridSpec.MinSpacingCells,
                GridSpec.MaxSpacingCells,
                1f,
                initialX,
                val =>
                {
                    int clamped = GridSpec.ClampSpacing(Mathf.RoundToInt(val));
                    ModSettings.SpacingXCells.value = clamped;
                    if (GridRoadTool.Instance != null)
                    {
                        GridRoadTool.Instance.SyncPanelFromSettings();
                    }
                });

            int initialZ = GridSpec.ClampSpacing(ModSettings.SpacingZCells.value);
            group.AddSlider(
                "默认纵向间距 / Default Z Spacing (" + initialZ + " cells)",
                GridSpec.MinSpacingCells,
                GridSpec.MaxSpacingCells,
                1f,
                initialZ,
                val =>
                {
                    int clamped = GridSpec.ClampSpacing(Mathf.RoundToInt(val));
                    ModSettings.SpacingZCells.value = clamped;
                    if (GridRoadTool.Instance != null)
                    {
                        GridRoadTool.Instance.SyncPanelFromSettings();
                    }
                });

            group.AddCheckbox(
                "默认包含外围道路 / Include Perimeter Roads",
                ModSettings.IncludePerimeter.value,
                isChecked =>
                {
                    ModSettings.IncludePerimeter.value = isChecked;
                    if (GridRoadTool.Instance != null)
                    {
                        GridRoadTool.Instance.SyncPanelFromSettings();
                    }
                });

            group.AddCheckbox(
                "自动计算最佳分区间距 / Auto Optimal Zoning Spacing",
                ModSettings.AutoOptimalSpacing.value,
                isChecked =>
                {
                    ModSettings.AutoOptimalSpacing.value = isChecked;
                    if (GridRoadTool.Instance != null)
                    {
                        GridRoadTool.Instance.ApplyOptimalSpacingIfEnabled();
                        GridRoadTool.Instance.SyncPanelFromSettings();
                    }
                });

            group.AddCheckbox(
                "自动连接已有道路 / Auto-Connect Existing Roads",
                ModSettings.AutoConnectRoads.value,
                isChecked =>
                {
                    ModSettings.AutoConnectRoads.value = isChecked;
                    if (GridRoadTool.Instance != null)
                    {
                        GridRoadTool.Instance.SyncPanelFromSettings();
                    }
                });

            group.AddCheckbox(
                "地形适配（坡度平滑与自动桥梁/高架） / Terrain Adaptation",
                ModSettings.TerrainAdaptation.value,
                isChecked =>
                {
                    ModSettings.TerrainAdaptation.value = isChecked;
                    if (GridRoadTool.Instance != null)
                    {
                        GridRoadTool.Instance.SyncPanelFromSettings();
                    }
                });

            group.AddCheckbox(
                "检测到碰撞时阻止建造 / Block Placement on Collision",
                ModSettings.BlockOnCollision.value,
                isChecked =>
                {
                    ModSettings.BlockOnCollision.value = isChecked;
                    if (GridRoadTool.Instance != null)
                    {
                        GridRoadTool.Instance.SyncPanelFromSettings();
                    }
                });

            group.AddCheckbox(
                "自动分区时同时填充新建外围道路的外侧",
                ModSettings.ZoneOutsidePerimeter.value,
                value => ModSettings.ZoneOutsidePerimeter.value = value);

            group.AddButton(
                "重置悬浮面板位置 / Reset Panel Position",
                () =>
                {
                    ModSettings.PanelPosX.value = -1f;
                    ModSettings.PanelPosY.value = -1f;
                });

            group.AddSpace(6);
            group.AddButton(
                "默认快捷键 / Hotkey: Ctrl+Shift+G (可在 UnifiedUI 中修改)",
                () => { });
        }
    }
}
