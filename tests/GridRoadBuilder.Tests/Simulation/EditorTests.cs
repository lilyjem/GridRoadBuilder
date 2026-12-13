using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Fact]
        public void EditMovingRotatingAndResizingKeepsSourceUntouched()
        {
            var editor=new PlanEditor(plan);
            Assert.True(editor.Move(new Vec2(40,20)));
            Assert.True(editor.Rotate(90));
            Assert.Equal(120,editor.Plan.CornerA.X,2);
            Assert.Equal(20,editor.Plan.CornerA.Z,2);
            var anchor=editor.Plan.CornerA;
            Assert.True(editor.DragCorner(2,new Vec2(40,180)));
            Assert.Equal(160,editor.Plan.LengthMeters,2);
            Assert.Equal(80,editor.Plan.WidthMeters,2);
            Assert.Equal(anchor,editor.Plan.CornerA);
            Assert.False(editor.DragCorner(2,anchor));
            Assert.All(editor.Plan.Segments,s=>Assert.InRange(s.LengthMeters,16,96.01f));
            Assert.Equal(6,editor.Plan.Segments.Count);
            Assert.Equal(Vec2.Zero,plan.CornerA);
            Assert.Equal(4,plan.Segments.Count);
            AssertUntouched();
        }

        [Fact]
        public void DeletingTwoLinksReportsDisconnectedPartsAndReducesCost()
        {
            var editor=new PlanEditor(plan);
            Assert.True(editor.DeleteAt(new Vec2(0,40)));
            Assert.True(editor.DeleteAt(new Vec2(80,40)));
            var preview=Snapshot().Validate(editor.Plan,road,road,false,true);
            Assert.Equal(16000,preview.EstimatedCost);
            Assert.Contains("内部断开",preview.SummaryText);
            Assert.True(editor.DeleteAt(new Vec2(40,0)));
            Assert.Equal(2,editor.Plan.Nodes.Count);
            Assert.False(editor.DeleteAt(new Vec2(40,80)));
            AssertUntouched();
        }

        [Fact]
        public void IndividualRoadAndZoneAreAppliedOnlyOnConfirmAndUndoTogether()
        {
            var editor=new PlanEditor(plan);
            Assert.True(editor.ReplaceAt(new Vec2(40,0),RoadTier.Local));
            Assert.True(editor.ZoneAt(new Vec2(40,0),GridZoneMode.Office));
            var local=new NetInfo { m_halfWidth=6 };
            local.m_netAI.CostPerMeter=50;
            var preview=Snapshot().Validate(editor.Plan,road,local,false,false);
            Assert.Equal(28000,preview.EstimatedCost);
            Assert.Equal(GridZoneMode.Office,ZonePreview.Estimate(preview,GridZoneMode.None).At(new Vec2(44,12)));
            AssertUntouched();
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(editor.Plan,preview,road,local,GridZoneMode.None,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            Assert.Same(local,net.m_segments.m_buffer[1].Info);
            Assert.Equal(ItemClass.Zone.Office,Blocks[net.m_segments.m_buffer[1].m_blockStartLeft].GetZone(3,0));
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[net.m_segments.m_buffer[2].m_blockStartLeft].GetZone(3,0));
            Assert.True(Undo());
            AssertUntouched();
        }
    }
}
