using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public class SpacingTests
    {
        private readonly GridSpec spec = new GridSpec {
            AutoSpacing=true, PerimeterHalfWidth=16, RoadHalfWidthMeters=8, Fit=GridFit.Whole,
            SpacingXCells=11, SpacingZCells=19,
            LengthPointB=new Vec2(256,0),WidthPointC=new Vec2(0,304)
        };

        [Fact]
        public void ArterialsOnlyAffectAdjacentBlocks()
        {
            Assert.Equal(new float[]{0,88,168,256},GridLayoutCalculator.AxisOffsets(spec,true,256));
            Assert.Equal(new float[]{0,96},GridLayoutCalculator.AxisOffsets(spec,true,96));
            Assert.Equal(new float[]{0,152,304},GridLayoutCalculator.AxisOffsets(spec,false,304));
            spec.SwapAxes=true;
            Assert.Equal(new float[]{0,88,168,256},GridLayoutCalculator.AxisOffsets(spec,false,256));
        }

        [Fact]
        public void DisabledPerimeterIgnoresArterialAndManualSpacingIgnoresWidths()
        {
            spec.IncludePerimeter=false;
            Assert.Equal(new float[]{0,80,160,240},GridLayoutCalculator.AxisOffsets(spec,true,240));
            spec.AutoSpacing=false;
            Assert.Equal(new float[]{0,88,176,264},GridLayoutCalculator.AxisOffsets(spec,true,240));
        }

        [Fact]
        public void FractionalWidthsPreserveExactClearanceAndFreeModeReportsRemainder()
        {
            spec.PerimeterHalfWidth=12;
            Assert.Equal(new float[]{0,84,164,248},GridLayoutCalculator.AxisOffsets(spec,true,248));
            spec.Fit=GridFit.Free;
            var plan=GridLayoutCalculator.Calculate(spec);
            Assert.Equal(8f,plan.RemainderX);
            Assert.Equal(8f,plan.RemainderZ);
            Assert.Equal(256f,plan.LengthMeters);
        }

        [Fact]
        public void NarrowPerimeterAndWideInteriorShareSameClearance()
        {
            spec.PerimeterHalfWidth=8;
            spec.RoadHalfWidthMeters=16;
            Assert.Equal(new float[]{0,88,184,272},GridLayoutCalculator.AxisOffsets(spec,true,272));
        }
    }
}
