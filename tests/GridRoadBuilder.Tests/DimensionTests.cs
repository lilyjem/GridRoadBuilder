using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public class DimensionTests
    {
        private readonly GridSpec spec=new GridSpec {
            OriginA=new Vec2(20,30),LengthPointB=new Vec2(100,30),WidthPointC=new Vec2(40,-70),
            FixedLength=256, FixedWidth=192, BlocksX=4, BlocksZ=3, Fit=GridFit.Equal
        };

        [Theory]
        [InlineData(0,276,-162)]
        [InlineData(1,212,286)]
        [InlineData(2,-236,222)]
        [InlineData(3,-172,-226)]
        public void FixedDimensionsRotateAroundA(int turns,float x,float z)
        {
            spec.QuarterTurns=turns;
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.True(grid.IsValid);
            Assert.Equal(spec.OriginA,grid.CornerA);
            Assert.Equal(new Vec2(x,z),grid.CornerC);
            Assert.Equal(5,grid.Columns);
            Assert.Equal(4,grid.Rows);
            Assert.Equal(256,grid.LengthMeters);
            Assert.Equal(192,grid.WidthMeters);
        }

        [Theory]
        [InlineData(-1)]
        [InlineData(15)]
        [InlineData(999999)]
        public void RejectInvalidSpan(int value)
        {
            spec.FixedWidth=value;
            Assert.False(GridLayoutCalculator.Calculate(spec).IsValid);
        }

        [Fact]
        public void FixedWidthKeepsCorrectSideAtBaselineAndOverridesWholeRounding()
        {
            spec.Fit=GridFit.Whole;
            spec.WidthPointC=spec.OriginA;
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.True(grid.IsValid);
            Assert.Equal(new Vec2(276,222),grid.CornerC);
        }
    }
}
