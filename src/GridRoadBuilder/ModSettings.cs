using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;

namespace GridRoadBuilder
{
    /// <summary>
    /// Persistent user settings backed by Colossal Order's GameSettings store.
    /// </summary>
    public static class ModSettings
    {
        public const string SettingsFileName = "GridRoadBuilder";

        static ModSettings()
        {
            if (GameSettings.FindSettingsFileByName(SettingsFileName) == null)
            {
                GameSettings.AddSettingsFile(new SettingsFile[]
                {
                    new SettingsFile { fileName = SettingsFileName }
                });
            }
        }

        public static readonly SavedInputKey ActivationHotkey = new SavedInputKey(
            "GridRoadBuilder_ActivationHotkey",
            SettingsFileName,
            KeyCode.G,
            true,
            true,
            false,
            true);

        public static readonly SavedBool SwapAxes = new SavedBool("GridRoadBuilder_SwapAxes", SettingsFileName, false, true);
        public static readonly SavedInt MaximumSlope = new SavedInt("GridRoadBuilder_MaxSlope", SettingsFileName, 25, true);
        public static readonly SavedInt TargetSlope = new SavedInt("GridRoadBuilder_TargetSlope", SettingsFileName, 18, true);
        public static readonly SavedInt Clearance = new SavedInt("GridRoadBuilder_Clearance", SettingsFileName, 8, true);
        public static readonly SavedInt SnapRadius = new SavedInt("GridRoadBuilder_SnapRadius", SettingsFileName, 14, true);
        public static readonly SavedInt ConnectorLength = new SavedInt("GridRoadBuilder_ConnectorLength", SettingsFileName, 36, true);
        public static readonly SavedInt SnapDegrees = new SavedInt("GridRoadBuilder_SnapDegrees", SettingsFileName, 15, true);
        public static readonly SavedInt Fit = new SavedInt("GridRoadBuilder_Fit", SettingsFileName, 0, true);
        public static readonly SavedInt BlocksX = new SavedInt("GridRoadBuilder_BlocksX", SettingsFileName, 0, true);
        public static readonly SavedInt BlocksZ = new SavedInt("GridRoadBuilder_BlocksZ", SettingsFileName, 0, true);

        public static readonly SavedInt SpacingXCells = new SavedInt(
            "GridRoadBuilder_SpacingXCells",
            SettingsFileName,
            GridSpec.DefaultSpacingXCells,
            true);

        public static readonly SavedInt SpacingZCells = new SavedInt(
            "GridRoadBuilder_SpacingZCells",
            SettingsFileName,
            GridSpec.DefaultSpacingZCells,
            true);

        public static readonly SavedInt Traffic = new SavedInt("GridRoadBuilder_Traffic", SettingsFileName, 0, true);
        public static readonly SavedBool Reverse = new SavedBool("GridRoadBuilder_Reverse", SettingsFileName, false, true);
        private static readonly SavedInt EdgeMask = new SavedInt("GridRoadBuilder_Edges", SettingsFileName, (int)GridEdges.All, true);
        public static GridEdges Edges
        {
            get => IncludePerimeter.value ? (GridEdges)EdgeMask.value & GridEdges.All : GridEdges.None;
            set
            {
                IncludePerimeter.value = value != GridEdges.None;
                EdgeMask.value = (int)(value == GridEdges.None ? GridEdges.All : value);
            }
        }

        public static readonly SavedBool IncludePerimeter = new SavedBool(
            "GridRoadBuilder_IncludePerimeter",
            SettingsFileName,
            true,
            true);

        public static readonly SavedBool BlockOnCollision = new SavedBool(
            "GridRoadBuilder_BlockOnCollision",
            SettingsFileName,
            true,
            true);

        public static readonly SavedString CollectorRoadName = new SavedString("GridRoadBuilder_CollectorRoad", SettingsFileName, "", true);
        public static readonly SavedInt CollectorEveryRow = new SavedInt("GridRoadBuilder_CollectorRow", SettingsFileName, 0, true);
        public static readonly SavedInt CollectorEveryColumn = new SavedInt("GridRoadBuilder_CollectorCol", SettingsFileName, 0, true);
        public static readonly SavedInt LocalAccessEvery = new SavedInt("GridRoadBuilder_LocalAccess", SettingsFileName, 1, true);
        internal static readonly SavedString Presets = new SavedString("GridRoadBuilder_Presets", SettingsFileName, "", true);

        internal static LayoutPreset Capture(string name, Game.RoadPrefabCatalog catalog, int length, int width)
        {
            return new LayoutPreset
            {
                Pattern = (LayoutKind)Pattern.value, BranchCells = BranchCells.value, JunctionCells = JunctionCells.value,
                Stagger = Stagger.value, MainAlongV = MainAlongV.value,
                Name = name, Pipes = Pipes.value, Arterial = catalog.PerimeterRoad?.name, Collector = catalog.CollectorRoad?.name,
                Local = catalog.InteriorRoad?.name, X = SpacingXCells.value, Z = SpacingZCells.value,
                Rows = CollectorEveryRow.value, Columns = CollectorEveryColumn.value, Access = LocalAccessEvery.value,
                Length = length, Width = width, BlocksX = BlocksX.value, BlocksZ = BlocksZ.value,
                Optimal = AutoOptimalSpacing.value, Swap = SwapAxes.value, Reverse = Reverse.value, Edges = Edges,
                Outside = ZoneOutsidePerimeter.value, Terrain = TerrainAdaptation.value, Connect = AutoConnectRoads.value,
                StopOnCollision = BlockOnCollision.value, MaxSlope = MaximumSlope.value, TargetSlope = TargetSlope.value,
                Clearance = Clearance.value, Snap = SnapRadius.value, SnapAngle = SnapDegrees.value, Connector = ConnectorLength.value,
                Traffic = (TrafficPattern)Traffic.value, Fit = (GridFit)Fit.value, Zone = (GridZoneMode)AutoZoneMode.value,
                Percent = System.Array.ConvertAll(ZonePercent, item => item.value)
            };
        }

        internal static void Apply(LayoutPreset preset)
        {
            preset.Validate();
            Pattern.value = (int)preset.Pattern;
            BranchCells.value = preset.BranchCells;
            JunctionCells.value = preset.JunctionCells;
            Stagger.value = preset.Stagger;
            MainAlongV.value = preset.MainAlongV;
            Pipes.value = preset.Pipes;
            SpacingXCells.value = preset.X;
            SpacingZCells.value = preset.Z;
            CollectorEveryRow.value = preset.Rows;
            CollectorEveryColumn.value = preset.Columns;
            LocalAccessEvery.value = preset.Access;
            BlocksX.value = preset.BlocksX;
            BlocksZ.value = preset.BlocksZ;
            AutoOptimalSpacing.value = preset.Optimal;
            SwapAxes.value = preset.Swap;
            Reverse.value = preset.Reverse;
            Edges = preset.Edges;
            ZoneOutsidePerimeter.value = preset.Outside;
            TerrainAdaptation.value = preset.Terrain;
            AutoConnectRoads.value = preset.Connect;
            BlockOnCollision.value = preset.StopOnCollision;
            MaximumSlope.value = preset.MaxSlope;
            TargetSlope.value = preset.TargetSlope;
            Clearance.value = preset.Clearance;
            SnapRadius.value = preset.Snap;
            SnapDegrees.value = preset.SnapAngle;
            ConnectorLength.value = preset.Connector;
            Traffic.value = (int)preset.Traffic;
            Fit.value = (int)preset.Fit;
            AutoZoneMode.value = (int)preset.Zone;
            for (int i = 0; i < ZonePercent.Length; i++) ZonePercent[i].value = preset.Percent[i];
        }

        public static readonly SavedString Favorites = new SavedString("GridRoadBuilder_Favorites", SettingsFileName, "", true);
        public static readonly SavedString PerimeterRoadName = new SavedString(
            "GridRoadBuilder_PerimeterRoadName",
            SettingsFileName,
            string.Empty,
            true);

        public static readonly SavedString InteriorRoadName = new SavedString(
            "GridRoadBuilder_InteriorRoadName",
            SettingsFileName,
            string.Empty,
            true);

        public static readonly SavedBool AutoOptimalSpacing = new SavedBool(
            "GridRoadBuilder_AutoOptimalSpacing",
            SettingsFileName,
            true,
            true);

        public static readonly SavedBool AutoConnectRoads = new SavedBool(
            "GridRoadBuilder_AutoConnectRoads",
            SettingsFileName,
            true,
            true);

        public static readonly SavedBool TerrainAdaptation = new SavedBool(
            "GridRoadBuilder_TerrainAdaptation",
            SettingsFileName,
            true,
            true);

        public static readonly SavedBool ZoneOutsidePerimeter = new SavedBool(
            "GridRoadBuilder_ZoneOutsidePerimeter", SettingsFileName, false, true);

        public static readonly SavedInt[] ZonePercent = {
            new SavedInt("GridRoadBuilder_Residential", SettingsFileName, ZoneMix.Default[0], true),
            new SavedInt("GridRoadBuilder_Commercial", SettingsFileName, ZoneMix.Default[1], true),
            new SavedInt("GridRoadBuilder_Industrial", SettingsFileName, ZoneMix.Default[2], true),
            new SavedInt("GridRoadBuilder_Office", SettingsFileName, ZoneMix.Default[3], true),
            new SavedInt("GridRoadBuilder_Vacant", SettingsFileName, ZoneMix.Default[4], true)
        };
        public static ZoneMix Mix => new ZoneMix(ZonePercent[0].value, ZonePercent[1].value, ZonePercent[2].value,
            ZonePercent[3].value, ZonePercent[4].value);

        public static readonly SavedInt Pattern = new SavedInt("GridRoadBuilder_Pattern", SettingsFileName, 0, true);
        public static readonly SavedInt BranchCells = new SavedInt("GridRoadBuilder_BranchCells", SettingsFileName, GridSpec.DefaultBranchCells, true);
        public static readonly SavedInt JunctionCells = new SavedInt("GridRoadBuilder_JunctionCells", SettingsFileName, GridSpec.DefaultJunctionCells, true);
        public static readonly SavedInt Stagger = new SavedInt("GridRoadBuilder_Stagger", SettingsFileName, 32, true);
        public static readonly SavedBool MainAlongV = new SavedBool("GridRoadBuilder_MainAlongV", SettingsFileName, false, true);
        public static readonly SavedBool AdvancedEdit = new SavedBool("GridRoadBuilder_AdvancedEdit", SettingsFileName, false, true);
        public static readonly SavedBool Pipes = new SavedBool("GridRoadBuilder_Pipes", SettingsFileName, false, true);
        public static readonly SavedBool Continuous = new SavedBool("GridRoadBuilder_Continuous", SettingsFileName, false, true);
        public static readonly SavedBool ShowZones = new SavedBool("GridRoadBuilder_ShowZones", SettingsFileName, true, true);
        public static readonly SavedInt AutoZoneMode = new SavedInt(
            "GridRoadBuilder_AutoZoneMode",
            SettingsFileName,
            (int)GridZoneMode.None,
            true);

        public static readonly SavedFloat PanelPosX = new SavedFloat(
            "GridRoadBuilder_PanelPosX",
            SettingsFileName,
            -1f,
            true);

        public static readonly SavedFloat PanelPosY = new SavedFloat(
            "GridRoadBuilder_PanelPosY",
            SettingsFileName,
            -1f,
            true);
    }
}
