using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Fact]
        public void RoadPickerReturnsOnlyTheNearbyLivePrefab()
        {
            ushort id=Along(-40,40);
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            Assert.Same(road,checker.PickRoad(Vec2.Zero));
            Assert.Null(checker.PickRoad(new Vec2(0,60)));
            net.ReleaseSegment(id,false);
            Assert.Null(checker.PickRoad(Vec2.Zero));
        }

        [Fact]
        public void CloserElevatedNodeDoesNotMaskGroundTarget()
        {
            Along(0,80,12);
            Along(-5,80,0);
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            Assert.True(checker.TrySnapCursorToExistingRoad(Vec2.Zero,out var snapped));
            Assert.Equal(new Vec2(-5,0),snapped);
        }

        [Fact]
        public void NeverSnapToBridgeCenterlineAboveTerrain()
        {
            Along(-40,40,16);
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            Assert.False(checker.TrySnapCursorToExistingRoad(Vec2.Zero,out _));
        }

        [Fact]
        public void CustomLimitsAffectQuoteAndSimulationRecheck()
        {
            Along(-95,-20);
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            var none=checker.Validate(plan,road,road,false,true,5,18);
            Assert.Empty(none.AutoConnectors);
            Assert.True(Build(none));
            Assert.True(Undo());
            var snap=checker.Validate(plan,road,road,false,true,22,30);
            Assert.True(snap.SnappedNodeCount>0);
            Assert.Empty(snap.AutoConnectors);
            Assert.True(Build(snap));
        }
    }
}
