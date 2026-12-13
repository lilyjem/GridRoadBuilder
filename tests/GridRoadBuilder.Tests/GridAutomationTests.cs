using System;
using System.Collections.Generic;
using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public sealed class GridAutomationTests
    {
        [Theory]
        [InlineData(8f, 8f, 10, 18)]   // Basic 2-lane + 2-lane -> 2 + 8 = 10, 2 + 16 = 18
        [InlineData(16f, 8f, 11, 19)]  // 6-lane arterial (16m half) + 2-lane interior (8m half) -> 3 + 8 = 11, 3 + 16 = 19
        [InlineData(16f, 16f, 12, 20)] // 6-lane + 6-lane -> 4 + 8 = 12, 4 + 16 = 20
        [InlineData(12f, 8f, 11, 19)]  // 4-lane (12m half) + 2-lane (8m half) -> ceil(20/8)=3 -> 11, 19
        public void ComputeOptimalSpacingCells_MatchesBackToBackFourCellZoning(
            float perimHalf,
            float interHalf,
            int expectedX,
            int expectedZ)
        {
            int x, z;
            GridAutomation.ComputeOptimalSpacingCells(perimHalf, interHalf, out x, out z);
            Assert.Equal(expectedX, x);
            Assert.Equal(expectedZ, z);
        }

        [Fact]
        public void AdaptTerrainHeights_SmoothsSteepCliffIntoElevatedSegments()
        {
            GridSpec spec = new GridSpec
            {
                OriginA = new Vec2(0f, 0f),
                LengthPointB = new Vec2(160f, 0f),
                WidthPointC = new Vec2(0f, 80f),
                SpacingXCells = 10,
                SpacingZCells = 10,
                IncludePerimeter = true
            };
            GridPlan plan = GridLayoutCalculator.Calculate(spec);
            Assert.True(plan.IsValid);

            float[] raw = new float[plan.Nodes.Count];
            float[] water = new float[plan.Nodes.Count];
            bool[] nodeWater = new bool[plan.Nodes.Count];
            bool[] segWater = new bool[plan.Segments.Count];

            for (int i = 0; i < plan.Nodes.Count; i++)
            {
                raw[i] = plan.Nodes[i].Position.X >= 79f ? 50f : 20f;
                water[i] = raw[i];
            }

            float[] adapted;
            SegmentElevationMode[] modes;
            GridAutomation.AdaptTerrainHeights(
                plan,
                raw,
                water,
                nodeWater,
                segWater,
                0.18f,
                8f,
                3.5f,
                out adapted,
                out modes);

            for (int i = 0; i < plan.Nodes.Count; i++)
            {
                Assert.True(adapted[i] >= raw[i] - 1e-3f);
            }

            bool hasElevated = false;
            for (int i = 0; i < plan.Segments.Count; i++)
            {
                GridSegment seg = plan.Segments[i];
                float slope = Math.Abs(adapted[seg.EndNodeIndex] - adapted[seg.StartNodeIndex]) / seg.LengthMeters;
                Assert.True(slope <= 0.181f, "Adapted slope exceeded limit: " + slope);
                if (modes[i] == SegmentElevationMode.Elevated)
                {
                    hasElevated = true;
                }
            }

            Assert.True(hasElevated);
        }

        [Fact]
        public void AdaptTerrainHeights_ElevatesWaterCrossingAsBridge()
        {
            GridSpec spec = new GridSpec
            {
                OriginA = new Vec2(0f, 0f),
                LengthPointB = new Vec2(80f, 0f),
                WidthPointC = new Vec2(0f, 80f),
                SpacingXCells = 10,
                SpacingZCells = 10,
                IncludePerimeter = true
            };
            GridPlan plan = GridLayoutCalculator.Calculate(spec);
            Assert.True(plan.IsValid);

            float[] raw = new float[plan.Nodes.Count];
            float[] water = new float[plan.Nodes.Count];
            bool[] nodeWater = new bool[plan.Nodes.Count];
            bool[] segWater = new bool[plan.Segments.Count];

            for (int i = 0; i < plan.Nodes.Count; i++)
            {
                raw[i] = 10f;
                water[i] = 15f;
            }
            segWater[0] = true;

            float[] adapted;
            SegmentElevationMode[] modes;
            GridAutomation.AdaptTerrainHeights(
                plan,
                raw,
                water,
                nodeWater,
                segWater,
                0.18f,
                8f,
                3.5f,
                out adapted,
                out modes);

            Assert.Equal(SegmentElevationMode.Bridge, modes[0]);
            GridSegment s0 = plan.Segments[0];
            Assert.True(adapted[s0.StartNodeIndex] >= 22.9f);
            Assert.True(adapted[s0.EndNodeIndex] >= 22.9f);
        }

        [Fact]
        public void FindNearestExistingNode_RespectsMinAndMaxRadius()
        {
            List<ExistingRoadNode> nodes = new List<ExistingRoadNode>
            {
                new ExistingRoadNode { NodeId = 10, Position = new Vec2(5f, 0f), Height = 20f },
                new ExistingRoadNode { NodeId = 20, Position = new Vec2(25f, 0f), Height = 20f },
                new ExistingRoadNode { NodeId = 30, Position = new Vec2(60f, 0f), Height = 20f }
            };

            int snapIdx = GridAutomation.FindNearestExistingNode(new Vec2(0f, 0f), nodes, 0f, 14f);
            Assert.Equal(0, snapIdx);

            int connIdx = GridAutomation.FindNearestExistingNode(new Vec2(0f, 0f), nodes, 14f, 36f);
            Assert.Equal(1, connIdx);

            int noneIdx = GridAutomation.FindNearestExistingNode(new Vec2(100f, 100f), nodes, 0f, 36f);
            Assert.Equal(-1, noneIdx);
        }

        [Fact]
        public void IsSegmentCoveredByExistingRoad_ReusesCollinearEdgeButRejectsPerpendicularCrossing()
        {
            List<ExistingRoadSegment> existing = new List<ExistingRoadSegment>
            {
                new ExistingRoadSegment
                {
                    SegmentId = 1,
                    StartPos = new Vec2(0f, 0f),
                    EndPos = new Vec2(80f, 0f),
                    StartHeight = 10f,
                    EndHeight = 10f,
                    HalfWidth = 8f
                },
                new ExistingRoadSegment
                {
                    SegmentId = 2,
                    StartPos = new Vec2(80f, 0f),
                    EndPos = new Vec2(160f, 0f),
                    StartHeight = 10f,
                    EndHeight = 10f,
                    HalfWidth = 8f
                }
            };

            // Collinear segment right along the existing road -> should reuse
            Assert.True(GridAutomation.IsSegmentCoveredByExistingRoad(
                new Vec2(0f, 1f),
                new Vec2(160f, 1f),
                existing));

            // Perpendicular road crossing the existing road -> must NOT be treated as reused
            Assert.False(GridAutomation.IsSegmentCoveredByExistingRoad(
                new Vec2(80f, -40f),
                new Vec2(80f, 40f),
                existing));

            // Parallel road 80m away in open land -> not covered
            Assert.False(GridAutomation.IsSegmentCoveredByExistingRoad(
                new Vec2(0f, 80f),
                new Vec2(160f, 80f),
                existing));
        }

        [Fact]
        public void FindClosestSegmentPoint_ProjectsOntoExistingRoadCenterline()
        {
            List<ExistingRoadSegment> existing = new List<ExistingRoadSegment>
            {
                new ExistingRoadSegment
                {
                    SegmentId = 42,
                    StartPos = new Vec2(0f, 0f),
                    EndPos = new Vec2(100f, 0f),
                    StartHeight = 10f,
                    EndHeight = 20f,
                    HalfWidth = 8f
                }
            };

            Vec2 proj;
            float projH;
            float t;
            int idx = GridAutomation.FindClosestSegmentPoint(new Vec2(50f, 4f), existing, 3.5f, out proj, out projH, out t);
            Assert.Equal(0, idx);
            Assert.InRange(proj.X, 49.9f, 50.1f);
            Assert.InRange(proj.Z, -0.1f, 0.1f);
            Assert.InRange(projH, 14.9f, 15.1f);
            Assert.InRange(t, 0.49f, 0.51f);
        }

        [Theory]
        [InlineData(GridZoneMode.MixedOuterComLowInnerResLow, true, GridZoneMode.CommercialLow)]
        [InlineData(GridZoneMode.MixedOuterComLowInnerResLow, false, GridZoneMode.ResidentialLow)]
        [InlineData(GridZoneMode.MixedOuterComHighInnerResHigh, true, GridZoneMode.CommercialHigh)]
        [InlineData(GridZoneMode.MixedOuterComHighInnerResHigh, false, GridZoneMode.ResidentialHigh)]
        [InlineData(GridZoneMode.MixedInnerComLowOuterResLow, true, GridZoneMode.ResidentialLow)]
        [InlineData(GridZoneMode.MixedInnerComLowOuterResLow, false, GridZoneMode.CommercialLow)]
        [InlineData(GridZoneMode.MixedInnerComHighOuterResHigh, true, GridZoneMode.ResidentialHigh)]
        [InlineData(GridZoneMode.MixedInnerComHighOuterResHigh, false, GridZoneMode.CommercialHigh)]
        [InlineData(GridZoneMode.MixedOuterOfficeInnerResHigh, true, GridZoneMode.Office)]
        [InlineData(GridZoneMode.MixedOuterOfficeInnerResHigh, false, GridZoneMode.ResidentialHigh)]
        public void ResolveSegmentZone_MapsMixedModesCorrectly(
            GridZoneMode mode,
            bool isPerimeter,
            GridZoneMode expected)
        {
            Assert.Equal(expected, GridAutomation.ResolveSegmentZone(mode, isPerimeter));
        }
    }
}
