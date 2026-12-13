using GridRoadBuilder.Core;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private ushort Along(float left,float right,float y=0,float z=0)
        {
            return Existing(new Vector3(left,y,z),new Vector3(right,y,z),
                new Vector3(1,0,0),new Vector3(-1,0,0));
        }

        [Theory]
        [InlineData(true,2000,1)]
        [InlineData(false,4000,2)]
        public void OnlyMissingIntervalsAreBuiltAndCharged(bool gap,int cost,int count)
        {
            plan.Segments.RemoveRange(1,3);
            if (gap) { Along(0,30); Along(50,80); }
            else Along(20,60);
            var preview=Preview();
            Assert.Equal(cost,preview.EstimatedCost);
            Assert.Equal(count,preview.BuildSegments.Count);
            Assert.True(Build(preview));
            Assert.Equal(100000-cost,economy.Balance);
            Assert.Equal(4u,net.m_segments.ItemCount());
            Assert.Equal(2,net.m_nodes.m_buffer[2].CountSegments());
            if (gap) Assert.Equal(2,net.m_nodes.m_buffer[3].CountSegments());
            else Assert.Equal(2,net.m_nodes.m_buffer[1].CountSegments());
            Assert.True(Undo());
            Assert.Equal(100000,economy.Balance);
            Assert.Equal(gap ? 3u : 2u,net.m_segments.ItemCount());
        }

        [Fact]
        public void TouchingButDisconnectedEndsMustNotBeTreatedAsContinuous()
        {
            plan.Segments.RemoveRange(1,3);
            Along(0,40);
            Along(40,80);
            var preview=Preview();
            Assert.True(preview.HasConflicts);
            Assert.Equal(0,preview.ReusedSegmentCount);
        }

        [Fact]
        public void ContinuousChainCostsNothing()
        {
            plan.Segments.RemoveRange(1,3);
            Along(0,40);
            net.CreateNode(out ushort end,ref sim.m_randomizer,road,new Vector3(80,0,0),10);
            net.CreateSegment(out _,ref sim.m_randomizer,road,2,end,new Vector3(1,0,0),new Vector3(-1,0,0),11,0,false);
            var preview=Preview();
            Assert.Empty(preview.BuildSegments);
            Assert.False(preview.HasConflicts);
            Assert.Equal(0,preview.EstimatedCost);
            Assert.False(Build(preview));
            Assert.Equal(100000,economy.Balance);
        }

        [Theory]
        [InlineData(12,0)]
        [InlineData(0,16)]
        [InlineData(0,8)]
        public void DifferentLevelOrParallelOffsetCannotSubstituteRoad(float y,float z)
        {
            plan.Segments.RemoveRange(1,3);
            Along(0,80,y,z);
            var preview=Preview();
            Assert.Equal(0,preview.ReusedSegmentCount);
            Assert.Equal(0,preview.SnappedNodeCount);
            Assert.Empty(preview.AutoConnectors);
        }

        [Fact]
        public void ShortGapIsReportedInsteadOfBeingSilentlySkipped()
        {
            plan.Segments.RemoveRange(1,3);
            Along(0,38);
            Along(42,80);
            var preview=Preview();
            Assert.True(preview.HasConflicts);
            Assert.Empty(preview.BuildSegments);
            Assert.False(Build(preview,true));
        }
    }
}
