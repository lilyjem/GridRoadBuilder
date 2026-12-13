using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Fact]
        public void TerrainCacheIsLocalToSnapshotAndDoesNotMutatePreviousResults()
        {
            var terrain=Singleton<TerrainManager>.instance;
            var checker=new Game.GridCollisionChecker();
            checker.RefreshSnapshot();
            var first=checker.Validate(plan,road,road,false,true);
            int samples=terrain.Samples;
            checker.Validate(plan,road,road,false,true);
            Assert.Equal(samples,terrain.Samples);
            terrain.Level=7;
            checker.RefreshSnapshot();
            var second=checker.Validate(plan,road,road,false,true);
            Assert.Equal(7,second.NodeHeights[0]);
            Assert.Equal(0,first.NodeHeights[0]);
        }

        [Fact]
        public void InspectingConflictExplainsSkipCostAndBlockMode()
        {
            AddObstacle();
            var result=Preview();
            var reason=result.ConflictNear(new Vec2(30,2),false);
            Assert.Contains("建筑冲突",reason);
            Assert.Contains("跳过 2 段",reason);
            Assert.Contains("₡160",reason);
            Assert.Contains("阻止整批建造",result.ConflictNear(new Vec2(30,2),true));
            Assert.Null(result.ConflictNear(new Vec2(80,80),false));
        }

        [Theory]
        [InlineData("用地")]
        [InlineData("水域")]
        [InlineData("第三条道路")]
        [InlineData("坡度")]
        [InlineData("正常")]
        public void CheckConnectorBeforeAddingItsCost(string kind)
        {
            float x=kind=="坡度"?-15:-32;
            float y=kind=="坡度"?4:0;
            Existing(new Vector3(x,y,0),new Vector3(x-80,y,0),new Vector3(-1,0,0),new Vector3(1,0,0));
            if (kind=="用地") Singleton<GameAreaManager>.instance.MinX=-5;
            if (kind=="水域") Singleton<TerrainManager>.instance.WestWater=true;
            if (kind=="第三条道路")
                Existing(new Vector3(-23,0,-40),new Vector3(-23,0,45),new Vector3(0,0,1),new Vector3(0,0,-1));
            var preview=Preview();
            if (kind=="正常")
            {
                Assert.Single(preview.AutoConnectors);
                Assert.Equal(35200,preview.EstimatedCost);
            }
            else Assert.Empty(preview.AutoConnectors);
        }

        [Fact]
        public void IsolatedGridDiffersFromDisconnectedRows()
        {
            Assert.Contains("未连接外部路网",Preview().SummaryText);
            plan.Segments.RemoveRange(2,2);
            var rows=Preview();
            Assert.Contains("内部断开",rows.SummaryText);
            Along(0,80);
            var partial=Preview();
            Assert.Contains("内部断开",partial.SummaryText);
            Assert.Contains("未连接外部路网",partial.SummaryText);
        }

        [Fact]
        public void ReusedEdgeConnectsTwoNewRoads()
        {
            Along(0,80);
            plan.Segments.RemoveAt(1);
            var preview=Preview();
            Assert.Equal(2,preview.BuildSegments.Count);
            Assert.DoesNotContain("内部断开",preview.SummaryText);
            Assert.DoesNotContain("未连接外部路网",preview.SummaryText);
        }
    }
}
