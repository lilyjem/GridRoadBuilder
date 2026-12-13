using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Theory]
        [InlineData(80,64,4,0)]
        [InlineData(72,56,2,24)]
        public void CountNonOverlappingLotsAndRoadFootprint(int length,int cells,int lots,int scraps)
        {
            var grid=GridLayoutCalculator.Calculate(new GridSpec { LengthPointB=new Vec2(0,length),
                WidthPointC=new Vec2(80,length), SpacingZCells=10 });
            var preview=new GridCollisionChecker().Validate(grid,road,road,false,false);
            var zones=ZonePreview.Estimate(preview,GridZoneMode.Office);
            Assert.Equal(length*80/64,zones.TotalCells);
            Assert.Equal(zones.TotalCells-cells,zones.RoadCells);
            Assert.Equal(cells,zones.Available);
            Assert.Equal(lots,zones.Lots);
            Assert.Equal(scraps,zones.Fragments);
            Assert.All(zones.Spans,s=>Assert.Equal(GridZoneMode.Office,s.Mode));
            Assert.Contains("选区",zones.Description);
        }

        [Fact]
        public void PreviewChangesColorWithZoneAndActualCountComesFromLiveBlock()
        {
            plan.Segments.RemoveRange(1,3);
            var preview=Preview();
            var residential=ZonePreview.Estimate(preview,GridZoneMode.ResidentialLow);
            Assert.Equal(40,residential.Available);
            Assert.All(residential.Spans,s=>Assert.Equal(GridZoneMode.ResidentialLow,s.Mode));
            var mixed=ZonePreview.Estimate(preview,GridZoneMode.MixedOuterComLowInnerResLow);
            Assert.All(mixed.Spans,s=>Assert.Equal(GridZoneMode.CommercialLow,s.Mode));
            Assert.True(Build(preview,zone:GridZoneMode.MixedOuterComLowInnerResLow));
            Assert.Contains("实际分区 8 格",history.Peek().Summary);
        }

        [Fact]
        public void ReuseCountsOnlyRealVacantValidCellsInsideSelection()
        {
            plan.Segments.RemoveRange(1,3);
            var block=net.m_segments.m_buffer[Along(0,80)].m_blockStartLeft;
            Blocks[block].m_valid=0x0f0f;
            Blocks[block].m_occupied1=1UL<<10;
            Blocks[block].SetZone(3,0,ItemClass.Zone.Industrial);
            var preview=Preview();
            var zones=ZonePreview.Estimate(preview,GridZoneMode.Office);
            Assert.Equal(2,zones.Available);
            Assert.True(Build(preview,zone:GridZoneMode.Office));
            Assert.Contains("实际分区 2 格",history.Peek().Summary);
            Assert.Equal(ItemClass.Zone.Industrial,Blocks[block].GetZone(3,0));
        }

        [Fact]
        public void ExcludeBridgesAndNonZoningRoadsAndRecalculateWidth()
        {
            road.m_halfWidth=16;
            Assert.Equal(36,ZonePreview.Estimate(Preview(),GridZoneMode.ResidentialLow).Available);
            road.m_netAI.m_enableZoning=false;
            Assert.Equal(0,ZonePreview.Estimate(Preview(),GridZoneMode.Office).Available);
            Terrain.Flooded=true;
            road.m_netAI.m_bridgeInfo=new NetInfo();
            var preview=new GridCollisionChecker().Validate(plan,road,road,true,false);
            var zones=ZonePreview.Estimate(preview,GridZoneMode.Office);
            Assert.Equal(0,zones.Available);
            Assert.Equal(0,zones.RoadCells);
        }
    }
}
