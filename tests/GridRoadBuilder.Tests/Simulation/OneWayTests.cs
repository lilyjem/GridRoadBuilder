using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Theory]
        [InlineData(false, false, 1, 80)]
        [InlineData(true, false, 0, -80)]
        [InlineData(true, true, 3, 80)]
        [InlineData(false, true, 2, -80)]
        public void LoopUsesFinalLaneDirectionAndMatchesPreview(bool backward,bool reverse,int turns,int width)
        {
            road.m_hasForwardVehicleLanes=!backward;
            road.m_hasBackwardVehicleLanes=backward;
            var grid=GridLayoutCalculator.Calculate(new GridSpec { LengthPointB=new Vec2(80,0),
                WidthPointC=new Vec2(80,width), QuarterTurns=turns, Traffic=TrafficPattern.Loop, Reverse=reverse });
            var preview=new GridCollisionChecker().Validate(grid,road,road,false,false);
            var direction=new[]{1,-1,-1,1}.Select(i=>reverse?-i:i).ToArray();
            Assert.Equal(direction,preview.Directions);
            Assert.DoesNotContain("只能",preview.SummaryText);
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            for (int i=0;i<4;i++)
            {
                var flags=net.m_segments.m_buffer[i+1].m_flags;
                Assert.Equal(backward^(direction[i]<0),(flags&NetSegment.Flags.Invert)!=0);
            }
            Assert.True(Undo());
            AssertUntouched();
        }

        [Fact]
        public void AlternateDirectionsSurviveSubdivisionAndLeaveTwoWayRoadsAlone()
        {
            var grid=GridLayoutCalculator.Calculate(new GridSpec { LengthPointB=new Vec2(240,0),
                WidthPointC=new Vec2(240,240),SpacingXCells=15,SpacingZCells=15,Traffic=TrafficPattern.Alternate });
            var oneWay=new NetInfo {m_hasBackwardVehicleLanes=false};
            var checker=new GridCollisionChecker();
            var all=checker.Validate(grid,oneWay,oneWay,false,false);
            var mixed=checker.Validate(grid,road,oneWay,false,false);
            foreach (var s in grid.Segments)
            {
                int expected=(s.IsHorizontal?1:-1)*(s.LineIndex%2==0?1:-1);
                Assert.Equal(expected,all.Directions[s.Index]);
                Assert.Equal(s.IsPerimeter?0:expected,mixed.Directions[s.Index]);
            }
        }

        [Fact]
        public void WarnAboutOneWayAccessAndRespectReusedTraffic()
        {
            road.m_hasBackwardVehicleLanes=false;
            var start=Preview();
            Assert.Contains("只能进入",start.SummaryText);
            Assert.Contains("只能离开",start.SummaryText);
            var id=Along(0,80);
            net.m_segments.m_buffer[id].m_flags|=NetSegment.Flags.Invert;
            net.m_segments.m_buffer[id].Info=road;
            var preview=Preview();
            Assert.True(preview.SegmentReuseExisting[0]);
            Assert.Equal(-1,preview.Directions[0]);
        }

        [Fact]
        public void ConnectorDirectionIsIncludedInConstructionAndWarnings()
        {
            Along(-112,-32);
            road.m_hasBackwardVehicleLanes=false;
            plan.Traffic=TrafficPattern.Loop;
            plan.Reverse=true;
            var preview=Preview();
            Assert.Equal(-1,Assert.Single(preview.AutoConnectors).Direction);
            Assert.Contains("只能进入",preview.SummaryText);
            Assert.True(Build(preview));
            Assert.True((net.m_segments.m_buffer[6].m_flags&NetSegment.Flags.Invert)!=0);
        }
    }
}
