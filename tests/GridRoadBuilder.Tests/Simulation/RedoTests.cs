using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private bool Redo()
        {
            bool? ok=null;
            GridRoadBuilderExecutor.RedoLastAsync(history,(success,msg)=>ok=success);
            return ok.Value;
        }

        [Fact]
        public void ReplayTwoAdjacentBatchesInOrderAndRecheckFunding()
        {
            Assert.True(Build());
            var next=GridLayoutCalculator.Calculate(GridExtension.Pick(plan,new Vec2(40,80))
                .Extend(new GridSpec { SpacingZCells=10 },new Vec2(40,160)));
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(next,Snapshot().Validate(next,road,road,false,true),
                road,road,GridZoneMode.Office,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            Assert.True(Undo());
            Assert.True(Undo());
            AssertUntouched();
            Assert.Equal(2,history.RedoCount);
            economy.Balance=10;
            Assert.False(Redo());
            AssertUntouched(10);
            economy.Balance=100000;
            Assert.True(Redo());
            Assert.True(Redo());
            Assert.False(Redo());
            Assert.Equal(44000,economy.Balance);
            Assert.Equal(2,history.Count);
            Assert.True(Undo());
            Assert.True(Undo());
            AssertUntouched();
        }

        [Fact]
        public void PendingReplayCannotDuplicateOrSurviveHistoryClear()
        {
            Assert.True(Build());
            Assert.True(Undo());
            sim.Delay=true;
            bool? first=null,second=null;
            GridRoadBuilderExecutor.RedoLastAsync(history,(ok,msg)=>first=ok);
            GridRoadBuilderExecutor.RedoLastAsync(history,(ok,msg)=>second=ok);
            Assert.Null(first);
            Assert.False(second);
            history.Clear();
            sim.Pending();
            Assert.False(first);
            AssertUntouched();
            Assert.Equal(0,history.RedoCount);
        }

        [Fact]
        public void RedoOnlyRetainsHistoryWithinCapacity()
        {
            var log=new UndoHistory(2);
            for(int i=0;i<3;i++)
            {
                var record=new GridBuildRecord();
                record.SegmentIds.Add((ushort)(i+1));
                log.Push(record);
            }
            Assert.True(log.BeginUndo());
            log.FinishUndo(true);
            Assert.True(log.BeginUndo());
            log.FinishUndo(true);
            Assert.False(log.BeginUndo());
            Assert.Equal(2,log.RedoCount);
            Assert.Equal(2,log.BeginRedo().SegmentIds[0]);
        }

        [Fact]
        public void NewBuildClearsRedoButFailedRedoDoesNot()
        {
            Assert.True(Build());
            Assert.True(Undo());
            Terrain.Level=10;
            Assert.False(Redo());
            Assert.Equal(1,history.RedoCount);
            AssertUntouched();
            Assert.True(Build());
            Assert.Equal(0,history.RedoCount);
            Assert.False(Redo());
        }

        [Fact]
        public void ManualEditsAreNotOverwrittenAndSwitchingCityDropsHistory()
        {
            Assert.True(Build(skip:true));
            Assert.True(Undo());
            Along(0,80);
            Assert.False(Redo());
            Assert.Equal(2u,net.m_segments.ItemCount());
            Assert.Equal(100000,economy.Balance);
            history.Clear();
            Assert.Equal(0,history.RedoCount);
            Assert.False(Redo());
        }

        [Fact]
        public void ReplayUsesSnapshotAndCanRetryAfterAllocationFailure()
        {
            Assert.True(Build(zone:GridZoneMode.Office));
            Assert.True(Undo());
            plan.Segments.Clear();
            net.FailSegment=net.SegmentAttempts+2;
            Assert.False(Redo());
            AssertUntouched();
            Assert.True(Redo());
            Assert.Equal(5u,net.m_segments.ItemCount());
            Assert.Equal(ItemClass.Zone.Office,Blocks[net.m_segments.m_buffer[1].m_blockStartLeft].GetZone(3,0));
            Assert.Equal(68000,economy.Balance);
        }

        [Fact]
        public void RevalidateEnclosureWhenRestorationReallocatesSegmentIds()
        {
            Ring();
            var checker=Snapshot();
            var grid=checker.EnclosureAt(new Vec2(80,80)).Fill(PolygonSpec,0);
            var preview=checker.Validate(grid,road,road,false,true);
            bool success=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,false,history,(ok,msg)=>success=ok);
            Assert.True(success);
            Along(-200,-120);
            Assert.True(Undo());
            Assert.True(Redo());
            Assert.Equal(68000,economy.Balance);
        }

        [Fact]
        public void RedoSplitsRestoredRoadAndReinstatesWater()
        {
            EnablePipes();
            Along(-40,120);
            Assert.True(Build());
            int balance=economy.Balance;
            Assert.True(Undo());
            Assert.True(Redo());
            Assert.Equal(balance,economy.Balance);
            Assert.True(Undo());
            Assert.Equal(2u,net.m_segments.ItemCount());
            Assert.Equal(100000,economy.Balance);
        }
    }
}
