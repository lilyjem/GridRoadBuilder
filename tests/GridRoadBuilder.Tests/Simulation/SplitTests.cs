using GridRoadBuilder.Core;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private ushort Existing(Vector3 start, Vector3 end, Vector3 startDir, Vector3 endDir, bool invert=false)
        {
            net.CreateNode(out ushort a,ref sim.m_randomizer,road,start,sim.m_currentBuildIndex++);
            net.CreateNode(out ushort b,ref sim.m_randomizer,road,end,sim.m_currentBuildIndex++);
            net.CreateSegment(out ushort id,ref sim.m_randomizer,road,a,b,startDir,endDir,sim.m_currentBuildIndex++,0,invert);
            return id;
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void MultipleJunctionsFollowOriginalRoadOrder(bool invert)
        {
            var original=Existing(new Vector3(120,2,0),new Vector3(-40,2,0),
                new Vector3(-1,0,0),new Vector3(1,0,0),invert);
            var preview=Preview();
            Assert.Equal(2,preview.SplitJunctionCount);
            Assert.True(Build(preview));
            Assert.Equal(0,(int)net.m_segments.m_buffer[original].m_flags);
            ushort start=1;
            foreach (int expectedX in new[]{80,0,-40})
            {
                var piece=Assert.Single(net.m_segments.m_buffer,s=>s.m_startNode==start && s.m_startDirection.x < -0.99f);
                Assert.Equal(invert,(piece.m_flags & NetSegment.Flags.Invert)!=0);
                Assert.Same(road,piece.Info);
                start=piece.m_endNode;
                var end=net.m_nodes.m_buffer[start].m_position;
                Assert.Equal(expectedX,end.x,2);
                Assert.Equal(2,end.y,2);
            }
            Assert.Equal(2,start);
        }

        [Fact]
        public void NearbyEntriesShareOneJunction()
        {
            Existing(new Vector3(-40,0,0),new Vector3(120,0,0),
                new Vector3(1,0,0),new Vector3(-1,0,0));
            // 两个支路端点投影仅差两米，另外两个端点远离原路。
            plan.Nodes[1].Position=new Vec2(2,0);
            plan.Nodes[2].Position=new Vec2(-20,80);
            plan.Nodes[3].Position=new Vec2(20,80);
            plan.Segments.RemoveAt(0);
            var preview=Preview();
            Assert.Equal(preview.SnappedPositions[0],preview.SnappedPositions[1]);
            Assert.True(Build(preview));
            var piece=Assert.Single(net.m_segments.m_buffer,s=>s.m_startNode==1);
            Assert.Equal(4,net.m_nodes.m_buffer[piece.m_endNode].CountSegments());
        }

        [Fact]
        public void SnapAndSplitUseTheSameCurvedCenterline()
        {
            // 控制点为 (-40,-20)、(-20,6.667)、(20,6.667)、(40,-20)，中点正好在原点。
            var begin=new Vector3(.6f,0,.8f);
            var end=new Vector3(-.6f,0,.8f);
            Existing(new Vector3(-40,0,-20),new Vector3(40,0,-20),begin,end,true);
            var preview=Preview();
            Assert.Equal(1,preview.SplitJunctionCount);
            Assert.True(Build(preview,true));
            var left=Assert.Single(net.m_segments.m_buffer,s=>s.m_startNode==1);
            var right=Assert.Single(net.m_segments.m_buffer,s=>s.m_endNode==2);
            Assert.Equal(begin,left.m_startDirection);
            Assert.Equal(end,right.m_endDirection);
            Assert.Equal(left.m_endNode,right.m_startNode);
            Assert.InRange(net.m_nodes.m_buffer[left.m_endNode].m_position.sqrMagnitude,0f,.01f);
            Assert.True(left.m_endDirection.x<-.99f && right.m_startDirection.x>.99f);
            Assert.True((right.m_flags & NetSegment.Flags.Invert)!=0);
        }
    }
}
