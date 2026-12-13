using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Fact]
        public void CollectorSpacingCountsBothAdjacentRoadWidths()
        {
            var spec=new GridSpec { Fit=GridFit.Whole, AutoSpacing=true, PerimeterHalfWidth=16,
                CollectorHalfWidth=12, CollectorEveryRow=4, CollectorEveryColumn=3 };
            Assert.Equal(new float[]{0,88,168,252,336,424},GridLayoutCalculator.AxisOffsets(spec,true,428));
            Assert.Equal(new float[]{0,152,296,440,588,744},GridLayoutCalculator.AxisOffsets(spec,false,744));
            Assert.Equal(new float[]{0,88,168,256},GridLayoutCalculator.AxisOffsets(spec,true,256));
            spec.CollectorEveryColumn=0;
            Assert.Equal(new float[]{0,88,168,248,328,416},GridLayoutCalculator.AxisOffsets(spec,true,428));
        }

        [Fact]
        public void AccessCountsOnlyLocalLinesAndDoesNotAffectCollectors()
        {
            var spec=new GridSpec { LengthPointB=new Vec2(480,0), WidthPointC=new Vec2(480,480),
                SpacingZCells=10,CollectorEveryRow=4,CollectorEveryColumn=3,LocalAccessEvery=2 };
            var grid=GridLayoutCalculator.Calculate(spec);
            Assert.Equal(12,grid.Segments.Count(s=>s.IsCollector));
            Assert.All(grid.Segments.Where(s=>s.IsCollector),s=>Assert.Equal(s.IsHorizontal?4:3,s.LineIndex));
            var fromLeft=grid.Segments.Where(s=>s.IsHorizontal && grid.Nodes[s.StartNodeIndex].ColIndex==0);
            var fromBottom=grid.Segments.Where(s=>!s.IsHorizontal && grid.Nodes[s.StartNodeIndex].RowIndex==0);
            Assert.Equal(new[]{0,2,4,5,6},fromLeft.Select(s=>s.LineIndex));
            Assert.Equal(new[]{0,2,3,5,6},fromBottom.Select(s=>s.LineIndex));
            Assert.All(grid.Nodes,n=>Assert.Contains(grid.Segments,s=>s.StartNodeIndex==n.Index||s.EndNodeIndex==n.Index));
        }

        [Fact]
        public void BuildUsesCollectorPricesAndPreservesZoningAndUndo()
        {
            var grid=GridLayoutCalculator.Calculate(new GridSpec { LengthPointB=new Vec2(240,0),
                WidthPointC=new Vec2(240,160), SpacingZCells=10,CollectorEveryColumn=2 });
            var collector=new NetInfo { name="次干道",m_halfWidth=12 };
            collector.m_netAI.MaintenancePerCell=50;
            collector.m_netAI.CostPerMeter=150;
            economy.Balance=200000;
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            var preview=checker.Validate(grid,road,road,false,false,collectorRoad:collector);
            Assert.Equal(144000,preview.EstimatedCost);
            Assert.Equal(7.60m,preview.WeeklyMaintenance);
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.Office,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            Assert.Equal(56000,economy.Balance);
            var collectors=net.m_segments.m_buffer.Where(s=>s.Info==collector).ToArray();
            Assert.Equal(2,collectors.Length);
            Assert.All(collectors,s=>Assert.Equal(ItemClass.Zone.Office,Blocks[s.m_blockStartLeft].GetZone(3,0)));
            Assert.True(Undo());
            AssertUntouched(200000);
        }
    }
}
