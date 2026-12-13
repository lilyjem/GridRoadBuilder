using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Theory]
        [InlineData(40,0,40,-80)]
        [InlineData(80,40,160,40)]
        [InlineData(40,80,40,160)]
        [InlineData(0,40,-80,40)]
        public void ContinueOnAnySideAndUndoIndependently(int x,int z,int u,int v)
        {
            Assert.True(Build(zone:GridZoneMode.Office));
            var shared=GridExtension.Pick(plan,new Vec2(x,z));
            Assert.NotNull(shared);
            var spec=shared.Extend(new GridSpec {SpacingZCells=10},new Vec2(u,v));
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.True(grid.IsValid,grid.InvalidReason);
            Assert.False(grid.Contains(new Vec2(40,40)));
            var preview=Snapshot().Validate(grid,road,road,false,false);
            Assert.Null(preview.BoundaryError);
            Assert.Equal(1,preview.ReusedSegmentCount);
            Assert.Equal(2,preview.RequiredNodes);
            Assert.Equal(24000,preview.EstimatedCost);
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.ResidentialLow,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            Assert.Equal(44000,economy.Balance);
            Assert.Equal(2,history.Count);
            Assert.Equal(8u,net.m_segments.ItemCount());
            Assert.True(Undo());
            Assert.Equal(68000,economy.Balance);
            Assert.Equal(5u,net.m_segments.ItemCount());
            Assert.True(Undo());
            AssertUntouched();
        }

        [Fact]
        public void PreserveRotatedUnequalIntervalsAndRejectIncompleteEdge()
        {
            var spec=new GridSpec { LengthPointB=new Vec2(0,220),WidthPointC=new Vec2(180,220),
                Edges=GridEdges.AB|GridEdges.BC,SpacingZCells=10 };
            var original=GridLayoutCalculator.Calculate(spec);
            Assert.Null(GridExtension.Pick(original,new Vec2(180,120)));
            var extension=GridExtension.Pick(original,new Vec2(0,80));
            spec.SpacingXCells=15;
            var grid=GridLayoutCalculator.Calculate(extension.Extend(spec,new Vec2(-80,60)));
            Assert.Equal(220,grid.LengthMeters);
            Assert.Equal(original.UOffsets,grid.UOffsets);
            Assert.Equal(-80,grid.CornerD.X,3);
            Assert.NotNull(PreviewMissing(grid));
        }

        private string PreviewMissing(GridPlan grid)
        {
            var preview=Snapshot().Validate(grid,road,road,false,true);
            bool built=true;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,true,history,(ok,msg)=>built=ok);
            Assert.False(built);
            AssertUntouched();
            return preview.BoundaryError;
        }
    }
}
