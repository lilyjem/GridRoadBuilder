using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public class CoverageTests
    {
        private static ExistingRoadSegment Road(float start,float end,float offset=0)
        {
            return new ExistingRoadSegment { StartPos=new Vec2(start,offset),EndPos=new Vec2(end,offset),HalfWidth=8 };
        }

        [Fact]
        public void CoverageRequiresUnbrokenCenterline()
        {
            var a=Vec2.Zero;
            var b=new Vec2(80,0);
            Assert.False(GridAutomation.IsSegmentCoveredByExistingRoad(a,b,new[]{Road(20,60)}));
            Assert.False(GridAutomation.IsSegmentCoveredByExistingRoad(a,b,new[]{Road(0,30),Road(50,80)}));
            Assert.False(GridAutomation.IsSegmentCoveredByExistingRoad(a,b,new[]{Road(0,80,8)}));
            Assert.True(GridAutomation.IsSegmentCoveredByExistingRoad(a,b,new[]{Road(90,35),Road(0,35)}));
        }
    }
}
