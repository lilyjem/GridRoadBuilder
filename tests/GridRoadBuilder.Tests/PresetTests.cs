using System;
using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public class PresetTests
    {
        [Fact]
        public void TemplatesAndConditionalLoopMatchTheirLayouts()
        {
            var list=PresetLibrary.Templates(null);
            Assert.Contains(list,p=>p.Name.Contains("标准住宅")&&p.X==10&&p.Z==18);
            Assert.Contains(list,p=>p.Name.Contains("紧凑住宅")&&p.X==10&&p.Z==10);
            Assert.Contains(list,p=>p.Zone==GridZoneMode.Industrial);
            Assert.Contains(list,p=>p.Zone==GridZoneMode.CommercialHigh);
            Assert.Contains(list,p=>p.Name=="超级街区"&&p.Access>1);
            Assert.Contains(list,p=>p.Name=="美式棋盘格");
            Assert.DoesNotContain(list,p=>p.Traffic==TrafficPattern.Loop);
            var loop=Assert.Single(PresetLibrary.Templates("one"),p=>p.Traffic==TrafficPattern.Loop);
            Assert.Equal("one",loop.Arterial);
        }

        [Fact]
        public void SaveAsLoadOverwriteAndDeleteDoNotChangeOtherPresets()
        {
            var lib=new PresetLibrary();
            var first=new LayoutPreset { Name="城区 <A> & B", Arterial="A", Local="C", Collector="B",
                X=12, Z=14, Rows=4, Columns=3, Access=2, Zone=GridZoneMode.Proportional,
                Percent=new[]{40,20,20,10,10}, MaxSlope=14, TargetSlope=7, Clearance=20, Reverse=true,
                Edges=GridEdges.CD|GridEdges.DA, Length=400, Width=800, Fit=GridFit.Equal, BlocksX=5 };
            lib.Save(first,false);
            Assert.Throws<ArgumentException>(()=>lib.Save(first,false));
            lib.Save(new LayoutPreset { Name="城区二" },false);
            var copy=PresetLibrary.Read(lib.Encode());
            var p=copy.Items[0];
            Assert.Equal(first.Name,p.Name);
            Assert.Equal("B",p.Collector);
            Assert.Equal(4,p.Rows);
            Assert.Equal(GridEdges.CD|GridEdges.DA,p.Edges);
            Assert.Equal(20,p.Clearance);
            Assert.Equal(7,p.TargetSlope);
            Assert.Equal(5,p.BlocksX);
            Assert.Equal(800,p.Width);
            Assert.Equal(first.Percent,p.Percent);
            Assert.True(p.Reverse);
            copy.Save(new LayoutPreset { Name="城区二", X=24 },true);
            copy.Remove(p.Name);
            Assert.Equal(24,Assert.Single(PresetLibrary.Read(copy.Encode()).Items).X);
        }

        [Fact]
        public void RejectBlankNamesInvalidMixAndCorruptStorage()
        {
            var lib=new PresetLibrary();
            Assert.Throws<ArgumentException>(()=>lib.Save(new LayoutPreset { Name=" " },false));
            Assert.Throws<ArgumentException>(()=>lib.Save(new LayoutPreset { Name="测试",Zone=GridZoneMode.Proportional,
                Percent=new[]{10,1,1,1,1} },false));
            Assert.Throws<InvalidOperationException>(()=>PresetLibrary.Read("<invalid>"));
            Assert.Empty(lib.Items);
        }
    }
}
