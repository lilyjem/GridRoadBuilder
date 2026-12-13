using System;
using System.Collections.Generic;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Fact]
        public void PreviewCountsTemporarySplitCapacity()
        {
            Along(-40,120);
            net.m_segments.m_buffer=Resize(net.m_segments.m_buffer,7);
            var preview=Preview();
            Assert.Equal(4,preview.RequiredNodes);
            Assert.Equal(6,preview.RequiredSegments);
            Assert.True(preview.CapacityExceeded);
            Assert.False(Build(preview));
            Assert.Equal(100000,economy.Balance);
        }

        private static T[] Resize<T>(T[] items,int n)
        {
            Array.Resize(ref items,n);
            return items;
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void RecheckCombinedCostBeforeFirstDebitAfterOtherCityExpenses(bool pipes)
        {
            if (pipes) EnablePipes();
            var grid=GridLayoutCalculator.Calculate(new GridSpec {
                LengthPointB=new Vec2(320,0),WidthPointC=new Vec2(0,320),SpacingZCells=10,Pipes=pipes
            });
            economy.Balance=1000000;
            var preview=Snapshot().Validate(grid,road,road,false,false);
            if (pipes) Assert.True(preview.Pipes.Cost>0);
            var steps=new Queue<Action>();
            var control=new BuildControl { NextFrame=a=>steps.Enqueue(a) };
            bool? built=null;
            string reason=null;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,false,history,
                (ok,msg)=>{built=ok;reason=msg;},control:control);
            Assert.Null(built);
            Assert.NotEmpty(steps);
            int afterExpense=economy.Balance=preview.EstimatedCost-1;
            while(steps.Count!=0) steps.Dequeue()();
            Assert.False(built);
            AssertUntouched(afterExpense);
            Assert.Equal(0,economy.FetchCalls);
            Assert.Contains("资金不足",reason);
        }

        [Theory]
        [InlineData("取消")]
        [InlineData("失败")]
        [InlineData("完成")]
        public void LargeGridSpansFramesAndCommitsOnce(string mode)
        {
            var large=GridLayoutCalculator.Calculate(new GridSpec {
                LengthPointB=new Vec2(480,0),WidthPointC=new Vec2(0,480),SpacingZCells=10
            });
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            var preview=checker.Validate(large,road,road,false,true);
            var steps=new Queue<Action>();
            var progress=new List<int>();
            var control=new BuildControl { NextFrame=a=>steps.Enqueue(a), Progress=(n,total)=>progress.Add(n) };
            economy.Balance=1000000;
            bool? result=null;
            GridRoadBuilderExecutor.BuildGridAsync(large,preview,road,road,GridZoneMode.None,
                false,history,(ok,msg)=>result=ok,control:control);
            Assert.Null(result);
            Assert.NotEmpty(steps);
            Assert.InRange(net.SegmentAttempts,1,83);
            Assert.Equal(0,history.Count);
            if(mode=="取消") control.Cancelled=true;
            if(mode=="失败") net.FailSegment=net.SegmentAttempts+2;
            while(steps.Count!=0) steps.Dequeue()();
            Assert.Equal(mode=="完成",result);
            if(mode=="完成")
            {
                Assert.Equal(1,history.Count);
                Assert.Equal(84,history.Peek().SegmentIds.Count);
                Assert.Equal(84,progress[progress.Count-1]);
                Assert.Equal(328000,economy.Balance);
                Assert.True(Undo());
            }
            AssertUntouched(1000000);
        }
    }
}
