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
        public void BranchControlsAffectSpacingAndPersistInPresets()
        {
            var spec=Pattern(LayoutKind.Staggered);
            var first=GridLayoutCalculator.Calculate(spec);
            Assert.Contains(first.Nodes,n=>Math.Abs(n.Position.X-104)<.01f);
            spec.Stagger=32;
            spec.BranchCells=15;
            var next=GridLayoutCalculator.Calculate(spec);
            Assert.Contains(next.Nodes,n=>Math.Abs(n.Position.X-152)<.01f);
            Assert.DoesNotContain(next.Nodes,n=>Math.Abs(n.Position.X-104)<.01f);
            var preset=Assert.Single(PresetLibrary.Templates(null),p=>p.Name=="低密郊区");
            Assert.Equal(LayoutKind.DeadEnds,preset.Pattern);
            var lib=new PresetLibrary();
            lib.Save(preset,false);
            Assert.Equal(LayoutKind.DeadEnds,PresetLibrary.Read(lib.Encode()).Items[0].Pattern);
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
