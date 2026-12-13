using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using ColossalFramework;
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
        public void JunctionsStoreHeightAboveTerrainAndOnlyOriginalEndpointsKeepYield()
        {
            Terrain.Level=20;
            var id=Along(-40,120,23);
            var roads=net.m_segments.m_buffer;
            var nodes=net.m_nodes.m_buffer;
            roads[id].Info=new NetInfo { m_netAI=new RoadAI { Overground=true } };
            var yield=NetSegment.Flags.YieldStart | NetSegment.Flags.YieldEnd;
            roads[id].m_flags|=NetSegment.Flags.Original|yield;
            nodes[1].m_flags|=NetNode.Flags.Original;
            nodes[2].m_flags|=NetNode.Flags.Original;
            Assert.True(Build());
            var record=(RoadBuildRecord)history.Peek();
            Assert.Equal(2,record.Junctions.Count);
            foreach(ushort node in record.Junctions)
            {
                Assert.Equal(3,nodes[node].m_elevation);
                Assert.True((nodes[node].m_flags&NetNode.Flags.Original)!=0);
                Assert.False((nodes[node].m_flags&NetNode.Flags.OnGround)!=0);
            }
            Assert.Equal(NetSegment.Flags.YieldStart,roads[record.Replacements[0]].m_flags&yield);
            Assert.Equal(0,(int)(roads[record.Replacements[1]].m_flags&yield));
            Assert.Equal(NetSegment.Flags.YieldEnd,roads[record.Replacements[2]].m_flags&yield);
            foreach(ushort child in record.Replacements)
                Assert.True((roads[child].m_flags&NetSegment.Flags.Original)!=0);
            Assert.True(Undo());
            var restored=Assert.Single(roads,r=>r.m_flags!=0);
            Assert.Equal(yield,restored.m_flags&yield);
            Assert.True((restored.m_flags&NetSegment.Flags.Original)!=0);
        }

        [Fact]
        public void UndoPreservesYieldChangedAtNewJunction()
        {
            Along(-40,120);
            Assert.True(Build());
            var record=(RoadBuildRecord)history.Peek();
            var child=record.Replacements[0];
            net.m_segments.m_buffer[child].m_flags|=NetSegment.Flags.YieldEnd;
            Assert.False(Undo());
            Assert.Equal(1,history.Count);
            Assert.True((net.m_segments.m_buffer[child].m_flags&NetSegment.Flags.YieldEnd)!=0);
        }

        [Fact]
        public void GroundRoadNodesAndSplitsAreMarkedOnGround()
        {
            Along(-40,120);
            Assert.True(Build());
            var record=(RoadBuildRecord)history.Peek();
            foreach(ushort node in record.Junctions)
                Assert.True((net.m_nodes.m_buffer[node].m_flags&NetNode.Flags.OnGround)!=0);
            foreach(ushort node in record.NodeIds)
                Assert.True((net.m_nodes.m_buffer[node].m_flags&NetNode.Flags.OnGround)!=0);
        }

        [Fact]
        public void SplitPreservesStreetIdentityAndZoningEvenWhenToolHasZoningOff()
        {
            NetTool.m_zoneGridFlags=NetSegment.Flags2.ZoneLeft;
            ushort id=Along(-40,120);
            var segments=net.m_segments.m_buffer;
            segments[id].m_flags2|=NetSegment.Flags2.BollardEnterStart;
            segments[id].m_flags|=NetSegment.Flags.CustomName;
            segments[id].m_nameSeed=42;
            segments[id].m_condition=71;
            var trees=segments[id].TreeInfo=new TreeInfo();
            var names=Singleton<InstanceManager>.instance;
            names.SetName(new InstanceID { NetSegment=id },"滨江路");
            Blocks[segments[id].m_blockStartLeft].SetZone(2,1,ItemClass.Zone.Office);
            NetTool.m_zoneGridFlags=NetSegment.Flags2.ZoneNone;
            Assert.True(Build());
            var record=(RoadBuildRecord)history.Peek();
            Assert.Equal(3,record.Replacements.Count);
            foreach(ushort piece in record.Replacements)
            {
                Assert.Equal(NetSegment.Flags2.ZoneLeft,segments[piece].m_flags2);
                Assert.NotEqual(0,segments[piece].m_blockStartLeft);
                Assert.NotEqual(0UL,Blocks[segments[piece].m_blockStartLeft].m_valid);
                Assert.Equal(42,segments[piece].m_nameSeed);
                Assert.Equal(71,segments[piece].m_condition);
                Assert.Same(trees,segments[piece].TreeInfo);
                Assert.True((segments[piece].m_flags & NetSegment.Flags.CustomName)!=0);
                Assert.Equal("滨江路",names.GetName(new InstanceID { NetSegment=piece }));
            }
            foreach(ushort created in record.SegmentIds)
                Assert.Equal(NetSegment.Flags2.ZoneNone,segments[created].m_flags2);
            Assert.True(Undo());
            ushort restored=(ushort)System.Array.FindIndex(segments,s=>s.m_flags!=0);
            Assert.Equal("滨江路",names.GetName(new InstanceID { NetSegment=restored }));
            Assert.Same(trees,segments[restored].TreeInfo);
            Assert.Equal(NetSegment.Flags2.ZoneLeft|NetSegment.Flags2.BollardEnterStart,segments[restored].m_flags2);
            Assert.Equal(ItemClass.Zone.Office,Blocks[segments[restored].m_blockStartLeft].GetZone(2,1));
            Assert.Equal(NetSegment.Flags2.ZoneNone,NetTool.m_zoneGridFlags);
        }

        [Fact]
        public void FailedSplitRestoresTheToolsZoningChoice()
        {
            ushort id=Along(-40,120);
            NetTool.m_zoneGridFlags=NetSegment.Flags2.ZoneRight;
            net.FailSegment=net.SegmentAttempts+2;
            net.ThrowAfterAllocation=true;
            Assert.False(Build());
            Assert.Equal(NetSegment.Flags2.ZoneRight,NetTool.m_zoneGridFlags);
            Assert.Equal(NetSegment.Flags2.ZoneBoth,net.m_segments.m_buffer[id].m_flags2);
            Assert.Equal(2u,net.m_segments.ItemCount());
        }

        [Fact]
        public void UndoProtectsLaterCustomNameAndZoningChanges()
        {
            Assert.True(Build());
            var segments=net.m_segments.m_buffer;
            ushort id=history.Peek().SegmentIds[0];
            segments[id].m_flags2=NetSegment.Flags2.ZoneLeft;
            Assert.False(Undo());
            segments[id].m_flags2=NetSegment.Flags2.ZoneBoth;
            segments[id].m_flags|=NetSegment.Flags.CustomName;
            Singleton<InstanceManager>.instance.SetName(new InstanceID { NetSegment=id },"新路名");
            Assert.False(Undo());
            Assert.Equal(5u,net.m_segments.ItemCount());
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
