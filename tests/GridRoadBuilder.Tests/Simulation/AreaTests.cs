using ColossalFramework;
using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private GameAreaManager Areas => Singleton<GameAreaManager>.instance;

        [Fact]
        public void UseCurrentMapBoundsForRotatedRoadFootprints()
        {
            foreach (var node in plan.Nodes)
            {
                var p=node.Position;
                node.Position=new Vec2(6000+(p.X-p.Z)*.7071f,(p.X+p.Z)*.7071f);
            }
            Areas.MaxX=4800;
            Assert.Equal(4, Preview().ConflictCount);
            Areas.MaxX=6059;
            Assert.Equal(2, Preview().ConflictCount);
            Areas.MaxX=8640;
            Assert.True(Build());
        }

        [Fact]
        public void InspectWholeRoadAcrossLockedStrip()
        {
            Areas.LockedAt=20;
            Assert.Equal(2,Preview().ConflictCount);
            Assert.False(Build());
            AssertUntouched();
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void UncertainAreaIsReportedAndNeverBuilt(bool missing)
        {
            if(missing) Singleton<GameAreaManager>.instance=null;
            else Areas.Throw=true;
            var preview=Preview();
            Assert.Contains("无法确认可建造范围",preview.SummaryText);
            Assert.False(Build(preview,true));
            AssertUntouched();
        }
    }
}
