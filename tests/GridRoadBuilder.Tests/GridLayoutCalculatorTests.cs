using System;
using System.Collections.Generic;
using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public sealed class GridLayoutCalculatorTests
    {
        [Fact]
        public void Calculate_AxisAlignedGrid_DeduplicatesIntersectionsAndMatchesCounts()
        {
            // 160m x 144m with X=10 cells (80m), Z=18 cells (144m)
            // -> 3 vertical road lines (0, 80, 160), 2 horizontal road lines (0, 144)
            // -> 6 shared intersections; 4 horizontal edges + 3 vertical edges
            GridSpec spec = new GridSpec
            {
                OriginA = new Vec2(0f, 0f),
                LengthPointB = new Vec2(160f, 0f),
                WidthPointC = new Vec2(0f, 144f),
                SpacingXCells = 10,
                SpacingZCells = 18,
                IncludePerimeter = true,
                MaxSegmentLengthMetersLimit = 96f
            };

            GridPlan plan = GridLayoutCalculator.Calculate(spec);

            Assert.True(plan.IsValid);
            Assert.Equal(3, plan.Columns);
            Assert.Equal(2, plan.Rows);
            Assert.Equal(160f, plan.LengthMeters, 2);
            Assert.Equal(144f, plan.WidthMeters, 2);
            Assert.Equal(1f, plan.WidthSign);
            Assert.Equal(0f, plan.RotationDegrees, 2);

            int intersectionCount = 0;
            foreach (GridNode node in plan.Nodes)
            {
                if (node.IsIntersection)
                {
                    intersectionCount++;
                }
            }

            Assert.Equal(6, intersectionCount);

            // Check no duplicate intersection positions
            HashSet<string> uniqueCoords = new HashSet<string>();
            foreach (GridNode node in plan.Nodes)
            {
                if (node.IsIntersection)
                {
                    string key = node.Position.X.ToString("F2") + ":" + node.Position.Z.ToString("F2");
                    Assert.True(uniqueCoords.Add(key), "Duplicate intersection node at " + key);
                }
            }

            // All segments must be <= MaxSegmentLengthMetersLimit (96m)
            foreach (GridSegment seg in plan.Segments)
            {
                Assert.True(seg.LengthMeters <= 96.01f, "Segment exceeded 96m: " + seg.LengthMeters);
                Assert.True(seg.LengthMeters > 0f);
            }

            // 4 horizontal (80m each, not subdivided) + 3 vertical (144m each -> subdivided into 2x 72m = 6) = 10 segments
            Assert.Equal(10, plan.Segments.Count);
        }

        [Theory]
        [InlineData(30f)]
        [InlineData(45f)]
        [InlineData(137f)]
        [InlineData(270f)]
        public void Calculate_ArbitraryRotationAngles_MaintainsOrthogonalAxes(float angleDegrees)
        {
            double rad = angleDegrees * (Math.PI / 180.0);
            Vec2 dirU = new Vec2((float)Math.Cos(rad), (float)Math.Sin(rad));
            Vec2 dirV = dirU.PerpendicularLeft;

            Vec2 a = new Vec2(100f, -50f);
            Vec2 b = a + dirU * 160f;
            Vec2 c = a + dirU * 90f + dirV * 160f; // C does not have to align with A or B

            GridSpec spec = new GridSpec
            {
                OriginA = a,
                LengthPointB = b,
                WidthPointC = c,
                SpacingXCells = 10,
                SpacingZCells = 10,
                IncludePerimeter = true
            };

            GridPlan plan = GridLayoutCalculator.Calculate(spec);

            Assert.True(plan.IsValid);
            Assert.Equal(0f, Vec2.Dot(plan.AxisU, plan.AxisV), 3);
            Assert.Equal(160f, plan.LengthMeters, 1);
            Assert.Equal(160f, plan.WidthMeters, 1);

            float expectedDeg = ((angleDegrees % 360f) + 360f) % 360f;
            Assert.True(Math.Abs(plan.RotationDegrees - expectedDeg) < 0.1f);
            Assert.Equal(0f, Vec2.Distance(plan.CornerA, a), 2);
            Assert.Equal(0f, Vec2.Distance(plan.CornerB, b), 2);
            Assert.Equal(160f, Vec2.Distance(plan.CornerB, plan.CornerC), 1);
            Assert.Equal(160f, Vec2.Distance(plan.CornerD, plan.CornerC), 1);
        }

        [Fact]
        public void Calculate_WidthOnLeftVsRightSide_ProducesMirroredWidthSign()
        {
            Vec2 a = new Vec2(0f, 0f);
            Vec2 b = new Vec2(160f, 0f);

            GridSpec leftSpec = new GridSpec
            {
                OriginA = a,
                LengthPointB = b,
                WidthPointC = new Vec2(80f, 120f),
                SpacingXCells = 10,
                SpacingZCells = 10
            };

            GridSpec rightSpec = new GridSpec
            {
                OriginA = a,
                LengthPointB = b,
                WidthPointC = new Vec2(80f, -120f),
                SpacingXCells = 10,
                SpacingZCells = 10
            };

            GridPlan leftPlan = GridLayoutCalculator.Calculate(leftSpec);
            GridPlan rightPlan = GridLayoutCalculator.Calculate(rightSpec);

            Assert.True(leftPlan.IsValid);
            Assert.True(rightPlan.IsValid);
            Assert.Equal(1f, leftPlan.WidthSign);
            Assert.Equal(-1f, rightPlan.WidthSign);
            Assert.True(leftPlan.CornerC.Z > 0f);
            Assert.True(rightPlan.CornerC.Z < 0f);
            Assert.Equal(leftPlan.Segments.Count, rightPlan.Segments.Count);
        }

        [Fact]
        public void SnapDirectionEndpoint_SnapsTo15DegreeIncrementsAndPreservesDistance()
        {
            Vec2 origin = new Vec2(50f, 50f);
            double rawAngle = 21.0 * (Math.PI / 180.0);
            float dist = 120f;
            Vec2 rawB = new Vec2(
                origin.X + (float)(Math.Cos(rawAngle) * dist),
                origin.Z + (float)(Math.Sin(rawAngle) * dist));

            Vec2 snapped = GridLayoutCalculator.SnapDirectionEndpoint(origin, rawB, 15f);
            float snappedDist = Vec2.Distance(origin, snapped);
            double snappedDeg = Math.Atan2(snapped.Z - origin.Z, snapped.X - origin.X) * (180.0 / Math.PI);

            Assert.Equal(dist, snappedDist, 2);
            Assert.Equal(15.0, snappedDeg, 2);
        }

        [Theory]
        [InlineData(18, 2)] // 144m -> 2 segments (72m each)
        [InlineData(30, 3)] // 240m -> 3 segments (80m each)
        public void Calculate_LongSpacingSubdivision_SplitsSegmentsUnderMaxLength(int spacingCells, int expectedSubSegments)
        {
            float span = spacingCells * GridSpec.CellSizeMeters;
            GridSpec spec = new GridSpec
            {
                OriginA = new Vec2(0f, 0f),
                LengthPointB = new Vec2(span, 0f),
                WidthPointC = new Vec2(0f, 80f),
                SpacingXCells = spacingCells,
                SpacingZCells = 10,
                IncludePerimeter = true,
                MaxSegmentLengthMetersLimit = 96f
            };

            GridPlan plan = GridLayoutCalculator.Calculate(spec);

            Assert.True(plan.IsValid);
            int horizontalCount = 0;
            foreach (GridSegment seg in plan.Segments)
            {
                Assert.True(seg.LengthMeters <= 96.01f);
                if (seg.IsHorizontal)
                {
                    horizontalCount++;
                }
            }

            // 2 horizontal perimeter rows * expectedSubSegments per row
            Assert.Equal(2 * expectedSubSegments, horizontalCount);
        }

        [Fact]
        public void Calculate_IncludePerimeterFalse_OmitsOuterBoundaryAndUnusedCorners()
        {
            // 240m x 240m with 80m spacing -> 4x4 lines (0, 80, 160, 240)
            // Interior only: 2 interior horizontal lines (each 3 spans of 80m) + 2 interior vertical lines (each 3 spans of 80m) = 12 segments
            GridSpec spec = new GridSpec
            {
                OriginA = new Vec2(0f, 0f),
                LengthPointB = new Vec2(240f, 0f),
                WidthPointC = new Vec2(0f, 240f),
                SpacingXCells = 10,
                SpacingZCells = 10,
                IncludePerimeter = false
            };

            GridPlan plan = GridLayoutCalculator.Calculate(spec);

            Assert.True(plan.IsValid);
            Assert.Equal(12, plan.Segments.Count);
            foreach (GridSegment seg in plan.Segments)
            {
                Assert.False(seg.IsPerimeter);
            }

            // Ensure none of the 4 outer corner nodes (0,0), (240,0), (0,240), (240,240) were emitted
            foreach (GridNode node in plan.Nodes)
            {
                bool isCorner =
                    (Math.Abs(node.Position.X) < 0.01f || Math.Abs(node.Position.X - 240f) < 0.01f) &&
                    (Math.Abs(node.Position.Z) < 0.01f || Math.Abs(node.Position.Z - 240f) < 0.01f);
                Assert.False(isCorner, "Corner node should not be emitted when IncludePerimeter is false");
            }
        }

        [Fact]
        public void Calculate_TooSmallOrNullSpec_ReturnsInvalidPlan()
        {
            Assert.False(GridLayoutCalculator.Calculate(null).IsValid);

            GridSpec tooShort = new GridSpec
            {
                OriginA = Vec2.Zero,
                LengthPointB = new Vec2(10f, 0f),
                WidthPointC = new Vec2(0f, 80f)
            };
            Assert.False(GridLayoutCalculator.Calculate(tooShort).IsValid);

            GridSpec tooNarrow = new GridSpec
            {
                OriginA = Vec2.Zero,
                LengthPointB = new Vec2(80f, 0f),
                WidthPointC = new Vec2(0f, 8f)
            };
            Assert.False(GridLayoutCalculator.Calculate(tooNarrow).IsValid);

            GridSpec smallNoPerimeter = new GridSpec
            {
                OriginA = Vec2.Zero,
                LengthPointB = new Vec2(80f, 0f),
                WidthPointC = new Vec2(0f, 80f),
                SpacingXCells = 10,
                SpacingZCells = 10,
                IncludePerimeter = false
            };
            Assert.False(GridLayoutCalculator.Calculate(smallNoPerimeter).IsValid);
        }
    }
}
