using ColossalFramework;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private GameAreaManager Areas => Singleton<GameAreaManager>.instance;

        [Fact]
        public void PurchaseInvalidatesStationaryPreviewWithoutReloadingRoads()
        {
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            Areas.MaxX=30;
            var locked=checker.Validate(plan,road,road,false,true);
            Assert.False(locked.AreasChanged);
            Assert.Contains("未解锁区域",locked.SummaryText);
            Areas.m_areaGrid[13]=++Areas.m_areaCount;
            Areas.MaxX=2000;
            Assert.True(locked.AreasChanged);
            var unlocked=checker.Validate(plan,road,road,false,true);
            Assert.False(unlocked.AreasChanged);
            Assert.False(unlocked.HasConflicts);
            Assert.DoesNotContain("未解锁区域",unlocked.SummaryText);
            Assert.Null(unlocked.ConflictNear(new Vec2(80,40),true));
            Assert.True(Build(unlocked));
        }

        [Fact]
        public void ExpandedMapChangesWithSameCountInvalidateAndRecheckRoadWidth()
        {
            Areas.m_areaGrid=new int[81];
            Areas.m_areaGrid[80]=1;
            var first=Preview();
            Areas.m_areaGrid[80]=0;
            Areas.m_areaGrid[79]=1;
            Areas.MaxX=84;
            Assert.True(first.AreasChanged);
            var now=Preview();
            Assert.Equal(1,now.ConflictCount);
            Assert.Contains("边界",now.ConflictNear(new Vec2(80,40),true));
            Assert.False(Build(first));
            AssertUntouched();
        }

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
            Assert.Contains("无法确认可建造范围",preview.ConflictNear(new Vec2(40,0),true));
            Assert.DoesNotContain("未解锁区域",preview.ConflictNear(new Vec2(40,0),true));
            Assert.False(Build(preview,true));
            AssertUntouched();
        }
    }
}
