using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public sealed class CollisionMathTests
    {
        [Fact]
        public void PointToSegmentDistanceSq_CoversEndpointsAndProjection()
        {
            Vec2 a = new Vec2(0f, 0f);
            Vec2 b = new Vec2(10f, 0f);

            Assert.Equal(9f, CollisionMath.PointToSegmentDistanceSq(new Vec2(5f, 3f), a, b), 3);
            Assert.Equal(25f, CollisionMath.PointToSegmentDistanceSq(new Vec2(-3f, 4f), a, b), 3);
            Assert.Equal(25f, CollisionMath.PointToSegmentDistanceSq(new Vec2(13f, -4f), a, b), 3);
        }

        [Fact]
        public void SegmentsIntersect_DetectsCrossingAndParallelSegments()
        {
            Assert.True(CollisionMath.SegmentsIntersect(
                new Vec2(0f, 0f), new Vec2(10f, 10f),
                new Vec2(0f, 10f), new Vec2(10f, 0f)));

            Assert.False(CollisionMath.SegmentsIntersect(
                new Vec2(0f, 0f), new Vec2(10f, 0f),
                new Vec2(0f, 5f), new Vec2(10f, 5f)));
        }

        [Fact]
        public void ObstacleSpatialIndex_DetectsRoadAndBuildingOverlapAcrossGridCells()
        {
            ObstacleSpatialIndex index = new ObstacleSpatialIndex();
            // Long existing road crossing multiple 64m spatial hash cells
            index.AddRoadSegment(new Vec2(0f, 64f), new Vec2(200f, 64f), 8f);
            index.AddBuilding(new Vec2(300f, 150f), 16f);

            Assert.Equal(1, index.RoadCount);
            Assert.Equal(1, index.BuildingCount);

            // Crossing road should trigger RoadOverlap
            SegmentCollisionFlags crossFlags = index.CheckSegmentCollision(new Vec2(100f, 20f), new Vec2(100f, 100f), 8f);
            Assert.True((crossFlags & SegmentCollisionFlags.RoadOverlap) != 0);
            Assert.True((crossFlags & SegmentCollisionFlags.BuildingOverlap) == 0);

            // Parallel road within combined half-widths (8 + 8 + 0.5 = 16.5m) -> overlap
            SegmentCollisionFlags closeParallel = index.CheckSegmentCollision(new Vec2(10f, 78f), new Vec2(90f, 78f), 8f);
            Assert.True((closeParallel & SegmentCollisionFlags.RoadOverlap) != 0);

            // Parallel road far enough away (20m apart > 16.5m) -> clear
            SegmentCollisionFlags clearParallel = index.CheckSegmentCollision(new Vec2(10f, 85f), new Vec2(90f, 85f), 8f);
            Assert.Equal(SegmentCollisionFlags.None, clearParallel);

            // Segment passing near building -> BuildingOverlap
            SegmentCollisionFlags bldFlags = index.CheckSegmentCollision(new Vec2(280f, 140f), new Vec2(320f, 140f), 8f);
            Assert.True((bldFlags & SegmentCollisionFlags.BuildingOverlap) != 0);
        }
    }
}
