using ColossalFramework;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private TerrainManager Terrain => Singleton<TerrainManager>.instance;

        [Fact]
        public void DetectNarrowRiverBetweenMidpointAndBankAndRespectClearance()
        {
            Terrain.NarrowRiver=true;
            Terrain.RiverLevel=6;
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            var blocked=checker.Validate(plan,road,road,true,false);
            Assert.Equal(4,blocked.ConflictCount);
            Assert.False(Build(blocked));
            AssertUntouched();
            road.m_netAI.m_elevatedInfo=new NetInfo();
            Assert.Equal(2,checker.Validate(plan,road,road,true,false).ConflictCount);
            road.m_netAI.m_bridgeInfo=new NetInfo { m_netAI=new RoadAI { Overground=true } };
            road.m_netAI.m_elevatedInfo.m_netAI.Overground=true;
            var preview=checker.Validate(plan,road,road,true,false,clearance:10);
            Assert.Equal(2,preview.ElevatedSegmentCount);
            Assert.Equal(2,preview.BridgeSegmentCount);
            Assert.Equal(16,preview.NodeHeights[0],3);
            Assert.True(Build(preview));
            Assert.Equal(16,net.m_nodes.m_buffer[1].m_position.y,3);
            Assert.Equal(16,net.m_nodes.m_buffer[1].m_elevation);
            Assert.Same(road.m_netAI.m_bridgeInfo,net.m_segments.m_buffer[1].Info);
        }

        [Fact]
        public void CustomSlopeControlsActualHeightAndFlagsUnsupportedElevatedRoads()
        {
            Terrain.Cliff=20;
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            Assert.Equal(2,checker.Validate(plan,road,road,false,false,maximumSlope:.10f).ConflictCount);
            Assert.True(checker.Validate(plan,road,road,true,false,targetSlope:.10f).HasConflicts);
            road.m_netAI.m_elevatedInfo=new NetInfo();
            var preview=checker.Validate(plan,road,road,true,false,maximumSlope:.20f,targetSlope:.10f);
            Assert.Equal(12,preview.NodeHeights[0],3);
            Assert.True(Build(preview));
            Assert.Equal(12,net.m_nodes.m_buffer[1].m_position.y,3);
        }

        [Theory]
        [InlineData(-1,2,0,.01f,.01f,1)]
        [InlineData(1,-1,80,.5f,.01f,64)]
        [InlineData(.25f,.18f,8,.25f,.18f,8)]
        public void TerrainLimitsAreValidated(float max,float target,float clearance,float m,float t,float h)
        {
            var preview=new GridCollisionChecker().Validate(plan,road,road,true,false,
                maximumSlope:max,targetSlope:target,clearance:clearance);
            Assert.Equal(m,preview.MaximumSlope);
            Assert.Equal(t,preview.TargetSlope);
            Assert.Equal(h,preview.Clearance);
        }

        [Fact]
        public void SnappedBankCannotMoveToMeetBridgeClearance()
        {
            Terrain.NarrowRiver=true;
            Terrain.RiverLevel=3;
            road.m_netAI.m_bridgeInfo=new NetInfo();
            Along(-80,0);
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            var result=checker.Validate(plan,road,road,true,true);
            Assert.Equal(0,result.NodeHeights[0]);
            Assert.True((result.SegmentFlags[0]&SegmentCollisionFlags.Water)!=0);
            Assert.False(Build(result));
        }
    }
}
