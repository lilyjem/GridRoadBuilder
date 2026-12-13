using GridRoadBuilder.Core;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private NetInfo EnablePipes()
        {
            var pipe=new NetInfo { name="Water Pipe", m_netAI=new WaterPipeAI { CostPerMeter=25 },
                m_class=new ItemClass { m_service=ItemClass.Service.Water }, m_halfWidth=1 };
            PrefabCollection<NetInfo>.Assets=new[]{road,pipe};
            plan.Pipes=true;
            return pipe;
        }

        [Fact]
        public void SparseWaterCoverageHasSeparateCostAndUndo()
        {
            Assert.Null(Preview().Pipes);
            var pipe=EnablePipes();
            var preview=Preview();
            Assert.Single(preview.Pipes.Links);
            Assert.Empty(preview.Pipes.Gaps);
            Assert.Equal(2000,preview.Pipes.Cost);
            Assert.Equal(34000,preview.EstimatedCost);
            Assert.Contains("未接入",preview.Pipes.Status);
            Assert.True(Build(preview));
            Assert.Equal(66000,economy.Balance);
            var segment=Assert.Single(net.m_segments.m_buffer,s=>s.Info==pipe);
            var node=net.m_nodes.m_buffer[segment.m_startNode];
            Assert.True((node.m_flags&NetNode.Flags.Underground)!=0);
            Assert.True(node.m_position.y<0);
            Assert.Contains("实际供水",history.Peek().Summary);
            Assert.True(Undo());
            AssertUntouched();
        }

        [Fact]
        public void CoveredGridDoesNotDuplicatePipes()
        {
            var pipe=EnablePipes();
            var id=Along(0,80,-12);
            net.m_segments.m_buffer[id].Info=pipe;
            var preview=Preview();
            Assert.Empty(preview.Pipes.Links);
            Assert.Equal(32000,preview.EstimatedCost);
            Assert.True(Build(preview));
            Assert.True(Undo());
            Assert.Equal(2u,net.m_segments.ItemCount());
            Assert.Same(pipe,net.m_segments.m_buffer[id].Info);
        }

        [Fact]
        public void ConnectNearbyPipeNodeWithoutRemovingExistingPipe()
        {
            var pipe=EnablePipes();
            var id=Along(-120,-40,-12);
            net.m_segments.m_buffer[id].Info=pipe;
            var preview=Preview();
            Assert.True(preview.Pipes.Connected);
            Assert.True(Build(preview));
            Assert.True(net.m_nodes.m_buffer[2].CountSegments()>1);
            Assert.True(Undo());
            Assert.Equal(1,net.m_nodes.m_buffer[2].CountSegments());
            Assert.Equal(100000,economy.Balance);
            Assert.Same(pipe,net.m_segments.m_buffer[id].Info);
        }

        [Fact]
        public void RollBackBothDebitsWhenWaterChargeFallsShort()
        {
            EnablePipes();
            economy.WaterLimit=50;
            Assert.False(Build());
            AssertUntouched();
        }

        [Fact]
        public void PipeFailureRevertsRoadsAndFunds()
        {
            EnablePipes();
            net.FailSegment=5;
            net.ThrowAfterAllocation=true;
            Assert.False(Build());
            AssertUntouched();
        }

        [Fact]
        public void MissingAssetOrLatePipeChangeCannotCharge()
        {
            var pipe=EnablePipes();
            var preview=Preview();
            PrefabCollection<NetInfo>.Assets=new[]{road};
            Assert.False(Build(preview));
            Assert.False(Build());
            AssertUntouched();
        }

        [Fact]
        public void GapsRemainVisibleOnWidePlots()
        {
            EnablePipes();
            var grid=GridLayoutCalculator.Calculate(new GridSpec { LengthPointB=new Vec2(320,0),
                WidthPointC=new Vec2(320,320),SpacingXCells=40,SpacingZCells=40,Pipes=true });
            var preview=Snapshot().Validate(grid,road,road,false,false);
            Assert.NotEmpty(preview.Pipes.Gaps);
            Assert.Contains("缺口",preview.Pipes.Status);
        }
    }
}
