using System;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private bool Undo()
        {
            bool? result=null;
            GridRoadBuilderExecutor.UndoLastAsync(history,count=>result=count>0);
            return result.Value;
        }

        [Fact]
        public void RetryOnlyRefundsRemainingBalance()
        {
            Assert.True(Build());
            economy.RefundLimit=7000;
            Assert.False(Undo());
            Assert.Equal(75000,economy.Balance);
            Assert.Equal(1,history.Count);
            economy.RefundLimit=int.MaxValue;
            Assert.True(Undo());
            AssertUntouched();
        }

        [Fact]
        public void EditedZonePreventsDestructiveUndo()
        {
            Assert.True(Build());
            var blocks=ColossalFramework.Singleton<ZoneManager>.instance.m_blocks;
            blocks.m_buffer[net.m_segments.m_buffer[1].m_blockStartLeft].m_zone2=25;
            Assert.False(Undo());
            Assert.Equal(5u,net.m_segments.ItemCount());
            Assert.Equal(68000,economy.Balance);
        }

        [Fact]
        public void UndoDoesNotDeleteRecycledSegmentOrRefund()
        {
            Assert.True(Build());
            var id=history.Peek().SegmentIds[0];
            net.m_segments.m_buffer[id].m_buildIndex=500;
            Assert.False(Undo());
            Assert.Equal(500u,net.m_segments.m_buffer[id].m_buildIndex);
            Assert.Equal(5u,net.m_segments.ItemCount());
            Assert.Equal(68000,economy.Balance);
            Assert.Equal(1,history.Count);
        }

        [Fact]
        public void UndoProtectsNewConnectionOnGridNode()
        {
            Assert.True(Build());
            net.CreateNode(out ushort a,ref sim.m_randomizer,road,new Vector3(-80,0,0),50);
            net.CreateSegment(out _,ref sim.m_randomizer,road,a,history.Peek().NodeIds[0],
                new Vector3(1,0,0),new Vector3(-1,0,0),51,0,false);
            Assert.False(Undo());
            Assert.Equal(6u,net.m_segments.ItemCount());
            Assert.Equal(68000,economy.Balance);
            Assert.Equal(1,history.Count);
        }

        [Fact]
        public void UndoKeepsFailedOperationForRetryAndRefundsExactlyOnce()
        {
            Assert.True(Build());
            net.FailRelease=2;
            Assert.False(Undo());
            Assert.Equal(1,history.Count);
            Assert.Equal(68000,economy.Balance);
            Assert.True(Undo());
            Assert.False(Undo());
            AssertUntouched();
        }

        [Fact]
        public void UndoRestoresOriginalRoadOnlyWhenReady()
        {
            Existing(new Vector3(-40,0,0),new Vector3(120,0,0),new Vector3(1,0,0),new Vector3(-1,0,0),true);
            var blocks=ColossalFramework.Singleton<ZoneManager>.instance.m_blocks;
            blocks.m_buffer[net.m_segments.m_buffer[1].m_blockStartLeft].m_zone1=1234;
            Assert.True(Build());
            int balance=economy.Balance;
            net.FailSegment=net.SegmentAttempts+1;
            Assert.False(Undo());
            Assert.Equal(balance,economy.Balance);
            Assert.Equal(1,history.Count);
            Assert.True(Undo());
            Assert.Equal(100000,economy.Balance);
            Assert.Equal(3u,net.m_nodes.ItemCount());
            var original=Assert.Single(net.m_segments.m_buffer,s=>s.m_flags!=0);
            Assert.Equal(1,original.m_startNode);
            Assert.Equal(2,original.m_endNode);
            Assert.Equal(3u,original.m_buildIndex);
            Assert.Equal(1234UL,blocks.m_buffer[original.m_blockStartLeft].m_zone1);
            Assert.True((original.m_flags&NetSegment.Flags.Invert)!=0);
        }

        [Fact]
        public void TwoRapidUndoRequestsCannotPopTwoGrids()
        {
            Assert.True(Build());
            foreach (var n in plan.Nodes) n.Position+=new Vec2(300,0);
            Assert.True(Build());
            sim.Delay=true;
            GridRoadBuilderExecutor.UndoLastAsync(history,_=>{});
            GridRoadBuilderExecutor.UndoLastAsync(history,_=>{});
            Assert.Equal(2,history.Count);
            sim.Pending();
            Assert.Equal(1,history.Count);
            Assert.Equal(68000,economy.Balance);
            sim.Delay=false;
            Assert.True(Undo());
            AssertUntouched();
        }

        [Fact]
        public void UndoingAnExtensionAllowsUndoOfTheRestoredEarlierGrid()
        {
            Assert.True(Build());
            foreach (var n in plan.Nodes) n.Position+=new Vec2(40,-80);
            var preview=Preview();
            Assert.True(preview.SplitJunctionCount>0);
            Assert.True(Build(preview,true));
            Assert.True(Undo());
            Assert.True(Undo());
            AssertUntouched();
        }

        [Fact]
        public void TwentyOneBuildsRetainTheMostRecentTwenty()
        {
            for (int i=0;i<21;i++)
            {
                economy.Balance=100000;
                Assert.True(Build());
                foreach (var n in plan.Nodes) n.Position+=new Vec2(300,0);
            }
            Assert.Equal(20,history.Count);
            for(int i=0;i<20;i++) Assert.True(Undo());
            Assert.False(Undo());
            Assert.Equal(5u,net.m_segments.ItemCount());
        }
    }
}
