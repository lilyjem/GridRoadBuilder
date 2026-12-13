using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Theory]
        [InlineData(GridEdges.AB,1,80)]
        [InlineData(GridEdges.BC,2,-80)]
        [InlineData(GridEdges.CD,3,-80)]
        [InlineData(GridEdges.DA,0,80)]
        public void OneEdgeFollowsCornersAfterRotationAndReflection(GridEdges edge,int turns,int width)
        {
            var grid=GridLayoutCalculator.Calculate(new GridSpec { LengthPointB=new Vec2(80,0),
                WidthPointC=new Vec2(80,width), QuarterTurns=turns, Edges=edge });
            var part=Assert.Single(grid.Segments);
            var points=grid.Nodes.Select(n=>n.Position).ToArray();
            Assert.Equal(2,points.Length);
            Assert.Contains(edge==GridEdges.AB || edge==GridEdges.DA?grid.CornerA:grid.CornerC,points);
            Assert.Contains(edge==GridEdges.AB || edge==GridEdges.BC?grid.CornerB:grid.CornerD,points);
            Assert.Equal(8000,new GridCollisionChecker().Validate(grid,road,road,false,false).EstimatedCost);
        }

        [Fact]
        public void OnlyEnabledEdgesAddToOptimalSpacing()
        {
            var spec=new GridSpec { Edges=GridEdges.CD|GridEdges.DA, Fit=GridFit.Whole,AutoSpacing=true,
                PerimeterHalfWidth=16 };
            Assert.Equal(new float[]{0,88,168},GridLayoutCalculator.AxisOffsets(spec,true,168));
            Assert.Equal(new float[]{0,144,296},GridLayoutCalculator.AxisOffsets(spec,false,296));
        }

        [Fact]
        public void MissingEdgeStillAllowsLocalEndpointToSplitExistingRoad()
        {
            Along(-40,200);
            var grid=GridLayoutCalculator.Calculate(new GridSpec { Edges=GridEdges.None, SpacingZCells=10,
                LengthPointB=new Vec2(160,0),WidthPointC=new Vec2(160,160),LocalAccessEvery=2 });
            Assert.Equal(5,grid.Nodes.Count);
            Assert.Equal(4,grid.Segments.Count);
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            var preview=checker.Validate(grid,road,road,false,true);
            Assert.Equal(1,preview.SplitJunctionCount);
            Assert.Equal(32000,preview.EstimatedCost);
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            Assert.True(Undo());
            Assert.Equal(2u,net.m_segments.ItemCount());
            Assert.Equal(100000,economy.Balance);
        }
    }
}
