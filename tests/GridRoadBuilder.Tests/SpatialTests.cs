using GridRoadBuilder.Core;
using System.Collections.Generic;
using Xunit;

namespace GridRoadBuilder.Tests
{
    public class SpatialTests
    {
        [Fact]
        public void WholeModeReusesFootprintUntilCrossingThresholdOrMirroring()
        {
            var spec=new GridSpec { Fit=GridFit.Whole, LengthPointB=new Vec2(160,0), SpacingZCells=10 };
            spec.WidthPointC=new Vec2(41,170);
            Assert.Equal(160,GridLayoutCalculator.PreviewWidth(spec));
            spec.WidthPointC=new Vec2(99,199);
            Assert.Equal(160,GridLayoutCalculator.PreviewWidth(spec));
            spec.WidthPointC=new Vec2(0,200);
            Assert.Equal(240,GridLayoutCalculator.PreviewWidth(spec));
            spec.WidthPointC=new Vec2(0,-200);
            Assert.Equal(-240,GridLayoutCalculator.PreviewWidth(spec));
            spec.Fit=GridFit.Free;
            Assert.Equal(-200,GridLayoutCalculator.PreviewWidth(spec));
        }

        [Fact]
        public void BucketCrossingsAreUniqueOrderedAndLocal()
        {
            var index=new SpatialCandidates<int>();
            index.Add(1,new Vec2(-200,-68),new Vec2(200,-68),10);
            index.Add(2,new Vec2(-60,-45),new Vec2(-60,-45),0);
            index.Add(3,new Vec2(6000,0),new Vec2(6010,0),10);
            Assert.Equal(new[]{1,2},index.Query(new Vec2(-64,-60),new Vec2(64,-60),20));
            Assert.Equal(new[]{1},index.Query(new Vec2(-161,-59),new Vec2(-161,-59),0));
            index.Clear();
            Assert.Empty(index.Query(Vec2.Zero,Vec2.Zero,500));
        }

        [Fact]
        public void ReusedIntervalBufferIsResetBetweenCoveredAndUncoveredEdges()
        {
            var scratch = new List<RoadCoverage>();
            var roads = new[] { new ExistingRoadSegment { StartPos=Vec2.Zero,EndPos=new Vec2(80,0) } };
            bool Covered(int z) => GridAutomation.IsSegmentCoveredByExistingRoad(
                new Vec2(0,z),new Vec2(80,z),roads,1.5f,scratch);
            Assert.True(Covered(0));
            Assert.False(Covered(8));
            long before=System.GC.GetAllocatedBytesForCurrentThread();
            int count=0;
            for(int i=0;i<256;i++)
                if(Covered((i%2)*8)) count++;
            long allocated=System.GC.GetAllocatedBytesForCurrentThread()-before;
            Assert.Equal(128,count);
            Assert.True(allocated<1024,$"重复覆盖查询分配了 {allocated} 字节");
        }

        [Fact]
        public void RebuildingSameSizeIndexesReusesStorageAndDropsPreviousCells()
        {
            var candidates=new SpatialCandidates<int>();
            var obstacles=new ObstacleSpatialIndex();
            void Populate(int offset)
            {
                candidates.Clear();
                obstacles.Clear();
                for(int i=0;i<512;i++)
                {
                    var a=new Vec2(offset+i%32*128,i/32*128);
                    var b=a+new Vec2(80,0);
                    candidates.Add(i,a,b,8);
                    obstacles.AddRoadSegment(a,b,8);
                    obstacles.AddBuilding(a,12);
                }
            }
            Populate(-4096);
            Populate(-4096);
            long before=System.GC.GetAllocatedBytesForCurrentThread();
            Populate(0);
            long allocated=System.GC.GetAllocatedBytesForCurrentThread()-before;
            var old=new Vec2(-4096,0);
            Assert.Empty(candidates.Query(old,old,16));
            Assert.Equal(SegmentCollisionFlags.None,obstacles.CheckSegmentCollision(old,old+new Vec2(24,0),8));
            Assert.Equal(new[]{0},candidates.Query(Vec2.Zero,Vec2.Zero,8));
            Assert.Equal(SegmentCollisionFlags.RoadOverlap|SegmentCollisionFlags.BuildingOverlap,
                obstacles.CheckSegmentCollision(Vec2.Zero,new Vec2(24,0),8));
            Assert.True(allocated<1024,$"预热后的同规模重建分配了 {allocated} 字节");
        }

        [Fact]
        public void LocalCandidatesMatchBruteForceForNegativeCoordinatesAndLongSegments()
        {
            var index=new SpatialCandidates<ExistingRoadSegment>();
            var roads=new List<ExistingRoadSegment>();
            for (int i=-200;i<200;i+=7)
            {
                var road=new ExistingRoadSegment { SegmentId=(ushort)(i+201),StartPos=new Vec2(i,-100),
                    EndPos=new Vec2(i+100,120),HalfWidth=12 };
                roads.Add(road);
                index.Add(road,road.StartPos,road.EndPos,road.HalfWidth);
            }
            for(int x=-240;x<=300;x+=9)
            {
                var point=new Vec2(x,-66);
                var candidates=index.Query(point,point,4);
                int expected=GridAutomation.FindClosestSegmentPoint(point,roads,4,out _,out _,out _);
                int hit=GridAutomation.FindClosestSegmentPoint(point,candidates,4,out _,out _,out _);
                Assert.Equal(expected<0?0:roads[expected].SegmentId,hit<0?0:candidates[hit].SegmentId);
            }
        }
    }
}
