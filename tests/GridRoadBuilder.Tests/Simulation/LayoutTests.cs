using System;
using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private GridSpec Pattern(LayoutKind layout,bool swap=false,bool mirror=false) => new GridSpec {
            LengthPointB=new Vec2(320,0),WidthPointC=new Vec2(320,mirror?-240:240),SpacingZCells=10,
            Pattern=layout,MainAlongV=swap,QuarterTurns=swap?1:0,BranchCells=10,Stagger=24
        };

        private static GridNode[] Junctions(GridPlan grid)
        {
            var degree=new int[grid.Nodes.Count];
            foreach(var edge in grid.Segments)
            {
                degree[edge.StartNodeIndex]++;
                degree[edge.EndNodeIndex]++;
            }
            return grid.Nodes.Where(n=>degree[n.Index]>=3).ToArray();
        }

        private static void CheckJunctionSpacing(GridPlan grid,float minimum)
        {
            Assert.True(grid.IsValid,grid.InvalidReason);
            var junctions=Junctions(grid);
            Assert.True(junctions.Length>=2);
            for(int i=0;i<junctions.Length;i++)
            for(int j=0;j<i;j++)
            {
                float distance=Vec2.Distance(junctions[i].Position,junctions[j].Position);
                Assert.True(distance>=minimum-.01f,$"{grid.Pattern} 路口间距仅 {distance:F2} 米，要求 {minimum} 米");
            }
        }

        [Theory]
        [InlineData(LayoutKind.Staggered)]
        [InlineData(LayoutKind.Fishbone)]
        [InlineData(LayoutKind.DeadEnds)]
        public void BothSidesAndPerimeterRespectMinimumEvenWithOldSettings(LayoutKind pattern)
        {
            foreach(bool swap in new[]{false,true})
            foreach(int cells in new[]{10,4,14,30})
            {
                var spec=Pattern(pattern,swap,true);
                spec.BranchCells=cells;
                spec.Stagger=cells==10?32:16;
                spec.LengthPointB=new Vec2(524,0);
                spec.WidthPointC=new Vec2(524,-368);
                spec.SpacingZCells=spec.SpacingXCells=6;
                var grid=GridLayoutCalculator.Calculate(spec);
                CheckJunctionSpacing(grid,80);
                var preview=Snapshot().Validate(grid,road,road,false,false);
                Assert.Null(preview.BuildError);
                Assert.DoesNotContain("内部断开",preview.SummaryText);
            }
        }

        [Theory]
        [InlineData(LayoutKind.Staggered)]
        [InlineData(LayoutKind.Fishbone)]
        [InlineData(LayoutKind.DeadEnds)]
        public void ExtremeOffsetsPreserveJunctionSpacingAndConnectivityWithPartialFrames(LayoutKind kind)
        {
            for(int mask=0;mask<=15;mask++)
            {
                var spec=Pattern(kind,mask%2==1);
                spec.LengthPointB=new Vec2(480,360);
                spec.WidthPointC=new Vec2(720,40);
                spec.BranchCells=40;
                spec.Stagger=160;
                spec.Edges=(GridEdges)mask;
                var grid=GridLayoutCalculator.Calculate(spec);
                CheckJunctionSpacing(grid,80);
                var preview=Snapshot().Validate(grid,road,road,false,true);
                Assert.DoesNotContain("内部断开",preview.SummaryText);
                Assert.Null(preview.BuildError);
            }
        }

        [Theory]
        [InlineData(LayoutKind.Staggered)]
        [InlineData(LayoutKind.Fishbone)]
        [InlineData(LayoutKind.DeadEnds)]
        public void SmallFootprintsDoNotSqueezeJunctionsIntoOneBlock(LayoutKind pattern)
        {
            var spec=Pattern(pattern);
            spec.LengthPointB=new Vec2(128,0);
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.False(grid.IsValid);
            Assert.Contains("路口",grid.InvalidReason);
            Assert.Empty(grid.Segments);
        }

        [Theory]
        [InlineData(LayoutKind.Staggered,false,false)]
        [InlineData(LayoutKind.Staggered,true,true)]
        [InlineData(LayoutKind.Fishbone,false,true)]
        [InlineData(LayoutKind.Fishbone,true,false)]
        [InlineData(LayoutKind.DeadEnds,false,false)]
        [InlineData(LayoutKind.DeadEnds,true,true)]
        public void AlternativePatternsConnectAndUndo(LayoutKind kind,bool swap,bool mirror)
        {
            var grid=GridLayoutCalculator.Calculate(Pattern(kind,swap,mirror));
            Assert.True(grid.IsValid,grid.InvalidReason);
            Assert.All(grid.Segments,s=>Assert.InRange(s.LengthMeters,15.99f,96.01f));
            var degree=new int[grid.Nodes.Count];
            foreach (var s in grid.Segments) { degree[s.StartNodeIndex]++; degree[s.EndNodeIndex]++; }
            Assert.All(grid.Nodes,n=>Assert.Equal(n.IntendedEnd,degree[n.Index]==1));
            if (kind==LayoutKind.Staggered)
            {
                Assert.Contains(3,degree);
                Assert.DoesNotContain(4,degree);
            }
            if (kind==LayoutKind.Fishbone)
                Assert.Contains(grid.Segments,s=>{
                    var delta=grid.Nodes[s.StartNodeIndex].Position-grid.Nodes[s.EndNodeIndex].Position;
                    return Math.Abs(delta.X)>1 && Math.Abs(delta.Z)>1;
                });
            if (kind==LayoutKind.DeadEnds) Assert.Contains(1,degree);
            economy.Balance=1000000;
            var preview=Snapshot().Validate(grid,road,road,false,true);
            Assert.DoesNotContain("内部断开",preview.SummaryText);
            Assert.DoesNotContain("意外断路",preview.SummaryText);
            if (kind==LayoutKind.DeadEnds) Assert.Contains("预期尽头",preview.SummaryText);
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.ResidentialLow,false,history,
                (ok,msg)=>built=ok);
            Assert.True(built);
            Assert.True(Undo());
            AssertUntouched(1000000);
        }

        [Fact]
        public void RejectOneWayBranchesEvenWithSkipAndReportUnexpectedBreaks()
        {
            var grid=GridLayoutCalculator.Calculate(Pattern(LayoutKind.DeadEnds));
            var single=new NetInfo {m_hasForwardVehicleLanes=false};
            var preview=Snapshot().Validate(grid,road,single,false,false);
            Assert.Contains("双向",preview.SummaryText);
            bool built=true;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,single,GridZoneMode.None,true,history,(ok,msg)=>built=ok);
            Assert.False(built);
            AssertUntouched();
            Areas.LockedAt=120;
            Assert.Contains("意外断路",Snapshot().Validate(grid,road,road,false,false).SummaryText);
        }

        [Fact]
        public void StaggeredGridWithoutPerimeterCannotCollapseToDisconnectedParallelRoads()
        {
            var spec=Pattern(LayoutKind.Staggered);
            spec.Edges=GridEdges.None;
            spec.WidthPointC=new Vec2(320,92);
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.False(grid.IsValid);
            Assert.Contains("外围",grid.InvalidReason);
        }

        [Fact]
        public void SkipShortConnectorBetweenTwoIntersectionsButKeepTerminalLink()
        {
            var grid=GridLayoutCalculator.Calculate(Pattern(LayoutKind.DeadEnds));
            Existing(new UnityEngine.Vector3(-32,0,0),new UnityEngine.Vector3(-32,0,-80),
                new UnityEngine.Vector3(0,0,-1),new UnityEngine.Vector3(0,0,1));
            var terminal=Snapshot().Validate(grid,road,road,false,true);
            Assert.Single(terminal.AutoConnectors);
            net.CreateNode(out ushort c,ref sim.m_randomizer,road,new UnityEngine.Vector3(-32,0,80),10);
            net.CreateSegment(out _,ref sim.m_randomizer,road,1,c,new UnityEngine.Vector3(0,0,1),
                new UnityEngine.Vector3(0,0,-1),11,0,false);
            var junction=Snapshot().Validate(grid,road,road,false,true);
            Assert.Empty(junction.AutoConnectors);
            Assert.Contains("接路过近",junction.SummaryText);
            Assert.Equal(terminal.EstimatedCost-3200,junction.EstimatedCost);
            Assert.Null(junction.BuildError);
        }

        [Fact]
        public void SnappingCannotShortenTheGapBetweenTwoSpineJunctions()
        {
            var grid=GridLayoutCalculator.Calculate(Pattern(LayoutKind.DeadEnds));
            Existing(new UnityEngine.Vector3(90,0,120),new UnityEngine.Vector3(90,0,160),
                new UnityEngine.Vector3(0,0,1),new UnityEngine.Vector3(0,0,-1));
            var preview=Snapshot().Validate(grid,road,road,false,true);
            Assert.Contains(new Vec2(90,120),preview.SnappedPositions);
            Assert.Contains("路口间距",preview.BuildError);
            bool? built=null;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,true,history,(ok,msg)=>built=ok);
            Assert.False(built);
            Assert.Equal(2u,net.m_segments.ItemCount());
            Assert.Equal(100000,economy.Balance);
        }

        [Theory]
        [InlineData(LayoutKind.Staggered)]
        [InlineData(LayoutKind.Fishbone)]
        [InlineData(LayoutKind.DeadEnds)]
        public void LargerJunctionSettingAndWideRoadsIncreaseSpacing(LayoutKind kind)
        {
            var spec=Pattern(kind);
            spec.FixedLength=720;
            spec.FixedWidth=448;
            spec.JunctionCells=15;
            CheckJunctionSpacing(GridLayoutCalculator.Calculate(spec),120);
            spec.JunctionCells=6;
            spec.CollectorHalfWidth=32;
            CheckJunctionSpacing(GridLayoutCalculator.Calculate(spec),96);
            spec.CollectorHalfWidth=8;
            CheckJunctionSpacing(GridLayoutCalculator.Calculate(spec),48);
        }

        [Fact]
        public void BranchControlsAffectSpacingAndPersistInPresets()
        {
            var spec=Pattern(LayoutKind.Staggered);
            var first=GridLayoutCalculator.Calculate(spec);
            Assert.Equal(160,first.BranchSpacingMeters);
            Assert.Equal(80,first.StaggerMeters);
            Assert.Contains(Junctions(first),n=>Math.Abs(n.Position.X-160)<.01f);
            spec.Stagger=104;
            spec.BranchCells=30;
            var next=GridLayoutCalculator.Calculate(spec);
            Assert.Equal(240,next.BranchSpacingMeters);
            Assert.Equal(104,next.StaggerMeters);
            Assert.Contains(Junctions(next),n=>Math.Abs(n.Position.X-184)<.01f);
            Assert.DoesNotContain(Junctions(next),n=>Math.Abs(n.Position.X-160)<.01f);
            var preset=Assert.Single(PresetLibrary.Templates(null),p=>p.Name=="低密郊区");
            Assert.Equal(LayoutKind.DeadEnds,preset.Pattern);
            Assert.Equal(12,preset.JunctionCells);
            var lib=new PresetLibrary();
            lib.Save(preset,false);
            var xml=lib.Encode();
            var saved=PresetLibrary.Read(xml).Items[0];
            Assert.Equal(LayoutKind.DeadEnds,saved.Pattern);
            Assert.Equal(12,saved.JunctionCells);
            var legacy=xml.Replace("<JunctionCells>12</JunctionCells>","");
            Assert.Equal(10,PresetLibrary.Read(legacy).Items[0].JunctionCells);
            Assert.Throws<ArgumentException>(()=>lib.Save(new LayoutPreset{Name="无效下限",JunctionCells=1},false));
        }

        [Fact]
        public void CrossLayoutDoesNotInheritBranchMinimum()
        {
            var spec=Pattern(LayoutKind.Cross);
            spec.SpacingXCells=4;
            spec.JunctionCells=20;
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.True(grid.IsValid);
            Assert.Equal(0,grid.MinJunctionMeters);
            Assert.Contains(grid.Segments,s=>Math.Abs(s.LengthMeters-32)<.01f);
            Assert.Null(Snapshot().Validate(grid,road,road,false,true).BuildError);
        }

        [Fact]
        public void TinyBranchesAreNeverBuilt()
        {
            var spec=Pattern(LayoutKind.DeadEnds);
            spec.WidthPointC=new Vec2(320,48);
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.True(!grid.IsValid || grid.ShortSegments>0);
            Assert.DoesNotContain(grid.Segments,s=>s.LengthMeters<16);
        }
    }
}
