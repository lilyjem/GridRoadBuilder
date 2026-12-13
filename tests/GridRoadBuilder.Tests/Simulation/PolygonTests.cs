using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private readonly Vec2[] concave={
            new Vec2(0,0),new Vec2(320,0),new Vec2(320,320),new Vec2(196,320),
            new Vec2(196,124),new Vec2(124,124),new Vec2(124,320),new Vec2(0,320)
        };
        private GridSpec PolygonSpec => new GridSpec { SpacingZCells=10 };

        [Theory]
        [InlineData(false,0)]
        [InlineData(true,0)]
        [InlineData(true,27)]
        public void ClipNotchAndDeduplicateInteriorIntersections(bool reversed,int angle)
        {
            var points=reversed?concave.Reverse().ToArray():concave;
            var grid=PolygonGrid.Calculate(PolygonSpec,points,angle);
            Assert.True(grid.IsValid,grid.InvalidReason);
            Assert.False(grid.Contains(new Vec2(160,200)));
            Assert.True(grid.Contains(new Vec2(160,100)));
            Assert.Equal(grid.Nodes.Count,grid.Nodes.Select(n=>n.Position).Distinct().Count());
            foreach(var seg in grid.Segments)
            {
                Assert.InRange(seg.LengthMeters,15.99f,96.01f);
                for(int i=0;i<=20;i++)
                    Assert.True(grid.Contains(Vec2.Lerp(grid.Nodes[seg.StartNodeIndex].Position,
                        grid.Nodes[seg.EndNodeIndex].Position,i/20f)));
            }
            if (angle==0)
            {
                Assert.DoesNotContain(grid.Segments,s=>s.IsHorizontal && s.LineIndex==2 && s.LengthMeters>80);
                Assert.Contains(grid.Nodes,n=>n.Position.Equals(new Vec2(80,80)));
            }
        }

        [Fact]
        public void PolygonDrawingCanReopenAndRejectSelfIntersectionAndNarrowSelections()
        {
            var draft=new PolygonDraft();
            draft.Add(new Vec2(0,0));
            draft.Add(new Vec2(160,160));
            draft.Add(new Vec2(0,160));
            draft.Add(new Vec2(160,0));
            Assert.False(draft.Close());
            Assert.Contains("自交",draft.Error);
            draft.Undo();
            Assert.True(draft.Close());
            draft.Undo();
            Assert.False(draft.Closed);
            Assert.Equal(3,draft.Points.Count);
            Assert.False(PolygonGrid.Calculate(PolygonSpec,new[]{new Vec2(0,0),new Vec2(20,0),new Vec2(40,0)},0).IsValid);
            Assert.False(PolygonGrid.Calculate(PolygonSpec,new[]{new Vec2(0,0),new Vec2(240,0),new Vec2(240,6)},0).IsValid);
        }

        [Fact]
        public void PolygonConstructionClipsZoningAndUndo()
        {
            var grid=PolygonGrid.Calculate(PolygonSpec,concave,0);
            net.BlockOrigin=new UnityEngine.Vector3(176,0,200);
            economy.Balance=1000000;
            var preview=new GridCollisionChecker().Validate(grid,road,road,false,false);
            var zones=ZonePreview.Estimate(preview,GridZoneMode.Office);
            Assert.Null(zones.At(new Vec2(160,200)));
            Assert.True(zones.TotalCells<1600);
            Assert.All(zones.Spans,s=>Assert.True(grid.Contains(Vec2.Lerp(s.From,s.To,.5f))));
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.Office,false,history,
                (ok,msg)=>built=ok,true);
            Assert.True(built);
            Assert.All(Blocks,b=>Assert.Equal(0UL,b.m_zone1|b.m_zone2));
            Assert.True(Undo());
            AssertUntouched(1000000);
        }

        [Fact]
        public void SnapsAndCrossingsCannotEscapeConcaveSelection()
        {
            Assert.False(PolygonGrid.Covers(concave,new Vec2(80,200),new Vec2(240,200)));
            var grid=PolygonGrid.Calculate(PolygonSpec,concave,0);
            Along(-90,-6,z:80);
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            var preview=checker.Validate(grid,road,road,false,true);
            Assert.Contains(SegmentCollisionFlags.OutsideSelection,preview.SegmentFlags);
            Assert.Contains("超出选区",preview.SummaryText);
        }

        [Fact]
        public void SlopedBoundarySuppressesTinyStubsAndReportsThem()
        {
            var grid=PolygonGrid.Calculate(PolygonSpec,new[]{new Vec2(0,0),new Vec2(250,0),new Vec2(0,250)},0);
            Assert.True(grid.IsValid);
            Assert.True(grid.ShortSegments>0);
            var preview=new GridCollisionChecker().Validate(grid,road,road,false,true);
            Assert.Contains("过短",preview.SummaryText);
            Assert.All(grid.Nodes,n=>Assert.Contains(grid.Segments,s=>n.Index==s.StartNodeIndex || n.Index==s.EndNodeIndex));
        }
    }
}
