using GridRoadBuilder.Core;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private void Approach(float halfWidth, float slope = 0)
        {
            Existing(new Vector3(-40,0,-40*slope),new Vector3(40,0,40*slope),
                new Vector3(1,0,slope),new Vector3(-1,0,-slope));
            net.m_segments.m_buffer[1].Info=new NetInfo { m_halfWidth=halfWidth };
            plan.Segments.RemoveRange(0,2);
            plan.Segments.RemoveAt(1);
        }

        [Theory]
        [InlineData(8,0)]
        [InlineData(12,0)]
        [InlineData(16,0)]
        [InlineData(12,.75f)]
        [InlineData(16,-1)]
        public void TIntersectionOnlyExemptsTargetRoad(float halfWidth,float slope)
        {
            Approach(halfWidth,slope);
            var preview=Preview();
            Assert.Equal(SegmentCollisionFlags.None,preview.SegmentFlags[0]);
            Assert.True(Build(preview));
            Assert.Equal(4u,net.m_segments.ItemCount());
        }

        [Fact]
        public void ApproachMustStillCheckBuildingsInsideJunction()
        {
            Approach(8);
            AddObstacle();
            buildings.m_buildings.m_buffer[1].m_position=new Vector3(0,0,3);
            Assert.Equal(SegmentCollisionFlags.BuildingOverlap,Preview().SegmentFlags[0]);
        }

        [Fact]
        public void OtherRoadAtJunctionIsNotExempt()
        {
            Approach(8);
            Existing(new Vector3(-35,0,-2),new Vector3(35,0,-2),
                new Vector3(1,0,0),new Vector3(-1,0,0));
            Assert.Equal(SegmentCollisionFlags.RoadOverlap,Preview().SegmentFlags[0]);
        }

        [Fact]
        public void UnattachedParallelRoadCannotOverlap()
        {
            Approach(8);
            plan.Nodes[0].Position=new Vec2(-35,14);
            plan.Nodes[2].Position=new Vec2(35,14);
            Assert.Equal(SegmentCollisionFlags.RoadOverlap,Preview(false).SegmentFlags[0]);
        }
    }
}
