using GridRoadBuilder.Core;
using System.Linq;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public class FitTests
    {
        [Theory]
        [InlineData(180,160)]
        [InlineData(200,240)]
        [InlineData(240,240)]
        [InlineData(16,80)]
        public void WholeRoundsToNearestBlockTiesUp(float dragged,float expected)
        {
            var plan=GridLayoutCalculator.Calculate(new GridSpec {
                Fit=GridFit.Whole, SpacingZCells=10,
                LengthPointB=new Vec2(dragged,0), WidthPointC=new Vec2(0,-dragged)
            });
            Assert.True(plan.IsValid);
            Assert.Equal(expected,plan.LengthMeters);
            Assert.Equal(new Vec2(expected,-expected),plan.CornerC);
            Assert.All(plan.Segments,s=>Assert.Equal(80f,s.LengthMeters));
        }

        [Fact]
        public void EqualPreservesRotatedExtentAndUsesExplicitCounts()
        {
            var plan=GridLayoutCalculator.Calculate(new GridSpec {
                Fit=GridFit.Equal, BlocksX=3, BlocksZ=4,
                LengthPointB=new Vec2(120,160), WidthPointC=new Vec2(144,-108)
            });
            Assert.True(plan.IsValid);
            Assert.Equal(200f,plan.LengthMeters,3);
            Assert.Equal(180f,plan.WidthMeters,3);
            Assert.Equal(-1,plan.WidthSign);
            Assert.Equal(4,plan.Columns);
            Assert.Equal(5,plan.Rows);
            Assert.All(plan.Segments,s=>Assert.Equal(s.IsHorizontal ? 66.66667f : 45,s.LengthMeters,3));
        }

        [Fact]
        public void TooManyBlocksForTheDragIsInvalid()
        {
            var plan=GridLayoutCalculator.Calculate(new GridSpec { Fit=GridFit.Equal,BlocksX=6,
                LengthPointB=new Vec2(80,0),WidthPointC=new Vec2(0,80) });
            Assert.False(plan.IsValid);
        }

        [Fact]
        public void FreeKeepsTrailingBlockAndEqualAutoCountsRoundUp()
        {
            var spec=new GridSpec { LengthPointB=new Vec2(200,0),WidthPointC=new Vec2(0,144) };
            var free=GridLayoutCalculator.Calculate(spec);
            Assert.Equal(new float[]{80,80,40},free.Segments.Where(s=>s.IsHorizontal).Take(3).Select(s=>s.LengthMeters));
            spec.Fit=GridFit.Equal;
            Assert.All(GridLayoutCalculator.Calculate(spec).Segments.Where(s=>s.IsHorizontal),
                s=>Assert.Equal(66.66667f,s.LengthMeters,3));
        }
    }
}
