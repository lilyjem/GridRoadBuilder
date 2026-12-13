using System;
using System.Collections.Generic;
using System.IO;
using System.Xml.Serialization;

namespace GridRoadBuilder.Core
{
    // 使用资源名而非目录序号。仅保存绘制参数，避免把城市节点、坐标或撤销记录带入另一张地图。
    public sealed class LayoutPreset
    {
        public string Name, Arterial, Collector, Local;
        public int X = 10, Z = 18, Rows, Columns, Access = 1;
        public int BlocksX, BlocksZ, Length, Width;
        public bool Optimal, Swap, Reverse, Outside;
        public bool Terrain = true, Connect = true, StopOnCollision = true;
        public int MaxSlope = 25, TargetSlope = 18, Clearance = 8;
        public int Snap = 14, Connector = 36, SnapAngle = 15;
        public GridEdges Edges = GridEdges.All;
        public bool MainAlongV;
        public int Stagger = 32, BranchCells = GridSpec.DefaultBranchCells, JunctionCells = GridSpec.DefaultJunctionCells;
        public LayoutKind Pattern;
        public bool Pipes;
        public TrafficPattern Traffic;
        public GridFit Fit;
        public GridZoneMode Zone = GridZoneMode.ResidentialLow;
        public int[] Percent = { 60,20,0,10,10 };

        internal void Validate()
        {
            Name = (Name ?? "").Trim();
            if (Name.Length == 0) throw new ArgumentException("请输入预设名称");
            if (JunctionCells < GridSpec.MinJunctionCells || JunctionCells > GridSpec.MaxJunctionCells ||
                BranchCells != GridSpec.ClampSpacing(BranchCells) || Stagger < 16 || Stagger > 160 || X != GridSpec.ClampSpacing(X) || Z != GridSpec.ClampSpacing(Z) ||
                !GridSpec.ValidSpan(Length) || !GridSpec.ValidSpan(Width) || Rows < 0 || Rows > 100 ||
                Columns < 0 || Columns > 100 || Access < 1 || Access > 100 ||
                BlocksX < 0 || BlocksX > 100 || BlocksZ < 0 || BlocksZ > 100 ||
                MaxSlope < 1 || MaxSlope > 50 || TargetSlope < 1 || TargetSlope > 50 ||
                Clearance < 1 || Clearance > 64 || Snap < 1 || Snap > 40 || Connector < 0 ||
                Connector > 96 || SnapAngle < 0 || SnapAngle > 90 || Zone != GridAutomation.ClampZoneMode((int)Zone))
                throw new ArgumentException("预设参数超出有效范围");
            if (Percent == null || Percent.Length != 5 ||
                !new ZoneMix(Percent[0],Percent[1],Percent[2],Percent[3],Percent[4]).Valid)
                throw new ArgumentException("请检查五类分区比例，合计应为 100%");
        }
    }

    internal sealed class PresetLibrary
    {
        internal readonly List<LayoutPreset> Items = new List<LayoutPreset>();
        private static readonly XmlSerializer Serializer = new XmlSerializer(typeof(List<LayoutPreset>));

        internal static List<LayoutPreset> Templates(string oneWay)
        {
            var templates = new List<LayoutPreset>
            {
                new LayoutPreset { Name = "标准住宅 10×18" },
                new LayoutPreset { Name = "紧凑住宅 10×10", Z = 10 },
                new LayoutPreset { Name = "工业区", X = 14, Z = 22, Zone = GridZoneMode.Industrial },
                new LayoutPreset { Name = "商业中心", Z = 14, Zone = GridZoneMode.CommercialHigh, Rows = 3, Columns = 3 },
                new LayoutPreset { Name = "超级街区", Rows = 4, Columns = 4, Access = 2, Zone = GridZoneMode.ByRoad },
                new LayoutPreset { Name = "低密郊区", Pattern = LayoutKind.DeadEnds, BranchCells = 24, JunctionCells = 12, Z = 20 },
                new LayoutPreset { Name = "美式棋盘格", X = 12, Z = 20, Fit = GridFit.Whole, Zone = GridZoneMode.MixedOuterComLowInnerResLow }
            };
            if (!string.IsNullOrEmpty(oneWay))
                templates.Add(new LayoutPreset { Name = "单行循环", Arterial = oneWay, Local = oneWay, Collector = oneWay,
                    Traffic = TrafficPattern.Loop, Z = 10 });
            return templates;
        }

        internal void Save(LayoutPreset preset, bool replace)
        {
            preset.Validate();
            int index = Items.FindIndex(p => p.Name == preset.Name);
            if (index < 0) Items.Add(preset);
            else if (replace) Items[index] = preset;
            else throw new ArgumentException("该名称已存在，请修改名称后另存");
        }

        internal void Remove(string name) => Items.RemoveAll(p => p.Name == name);

        internal string Encode()
        {
            using (var writer = new StringWriter())
            {
                Serializer.Serialize(writer, Items);
                return writer.ToString();
            }
        }

        internal static PresetLibrary Read(string text)
        {
            var library = new PresetLibrary();
            if (string.IsNullOrEmpty(text)) return library;
            using (var reader = new StringReader(text))
            {
                var saved = (List<LayoutPreset>)Serializer.Deserialize(reader);
                if (saved == null) throw new InvalidOperationException("预设文件无效");
                foreach (var item in saved)
                {
                    if (item == null) throw new InvalidOperationException("预设内容缺失");
                    library.Save(item,false);
                }
            }
            return library;
        }
    }
}
