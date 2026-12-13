using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Theory]
        [InlineData(0,0,0,0,0)]
        [InlineData(50,25,25,1,0)]
        [InlineData(-1,40,1,40,20)]
        public void RejectInvalidProportionsBeforeConstruction(int r,int c,int i,int o,int v)
        {
            plan.Mix=new ZoneMix(r,c,i,o,v);
            Assert.False(plan.Mix.Valid);
            Assert.False(Build(zone:GridZoneMode.Proportional));
            AssertUntouched();
        }

        [Fact]
        public void RepeatableWholeLotsAndVacancy()
        {
            plan.Mix=new ZoneMix(50,25,0,0,25);
            var first=ZonePreview.Estimate(Preview(),GridZoneMode.Proportional);
            var second=ZonePreview.Estimate(Preview(),GridZoneMode.Proportional);
            Assert.Equal(4,first.Lots);
            Assert.Equal(first.Spans.Select(s=>s.Mode),second.Spans.Select(s=>s.Mode));
            Assert.Contains("住50%",first.Distribution);
            Assert.Contains("空25%",first.Distribution);
            var points=new[]{new Vec2(12,12),new Vec2(44,12),new Vec2(12,44),new Vec2(44,44)};
            foreach(var point in points)
                Assert.Equal(first.At(point),first.At(point+new Vec2(24,24)));
            Assert.Equal(1,points.Count(p=>first.At(p)==GridZoneMode.None));
            Assert.Equal(2,points.Count(p=>first.At(p)==GridZoneMode.ResidentialLow));
        }

        [Fact]
        public void PreserveExistingAndVacantCellsAndReportActualRatios()
        {
            plan.Mix=new ZoneMix(0,0,0,0,100);
            var id=net.m_segments.m_buffer[Along(0,80)].m_blockStartLeft;
            Blocks[id].m_valid=0x0f0f0f;
            Blocks[id].SetZone(3,0,ItemClass.Zone.Industrial);
            Assert.True(Build(zone:GridZoneMode.Proportional));
            Assert.Equal(ItemClass.Zone.Industrial,Blocks[id].GetZone(3,0));
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[id].GetZone(2,1));
            Assert.Contains("空100%",history.Peek().Summary);
        }

        [Fact]
        public void ReservingEveryReusedLotDoesNotCreateAnEmptyUndoStep()
        {
            plan.Mix=new ZoneMix(0,0,0,0,100);
            plan.Segments.RemoveRange(1,3);
            var id=net.m_segments.m_buffer[Along(0,80)].m_blockStartLeft;
            Blocks[id].m_valid=0x0f0f0f;
            Assert.False(Build(zone:GridZoneMode.Proportional));
            Assert.Equal(0,history.Count);
            Assert.Equal(100000,economy.Balance);
            Assert.Equal(2u,net.m_segments.ItemCount());
        }

        [Fact]
        public void TierRulesUseArterialBeforeCollectorBeforeLocal()
        {
            var grid=GridLayoutCalculator.Calculate(new GridSpec { LengthPointB=new Vec2(320,0),
                WidthPointC=new Vec2(320,320),SpacingZCells=10,CollectorEveryColumn=2 });
            var preview=new GridCollisionChecker().Validate(grid,road,road,false,false);
            var estimate=ZonePreview.Estimate(preview,GridZoneMode.ByRoad);
            Assert.Equal(GridZoneMode.CommercialLow,estimate.At(new Vec2(148,12)));
            Assert.Equal(GridZoneMode.Office,estimate.At(new Vec2(148,68)));
            Assert.Equal(GridZoneMode.ResidentialLow,estimate.At(new Vec2(92,68)));
            plan.Segments[0].IsPerimeter=false;
            plan.Segments[0].IsCollector=true;
            plan.Segments.RemoveRange(1,3);
            Assert.True(Build(zone:GridZoneMode.ByRoad));
            Assert.Equal(ItemClass.Zone.Office,Blocks[net.m_segments.m_buffer[1].m_blockStartLeft].GetZone(3,0));
            Assert.True(Undo());
            AssertUntouched();
        }
    }
}
