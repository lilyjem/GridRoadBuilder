using ColossalFramework;
using GridRoadBuilder.Core;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private ZoneBlock[] Blocks => Singleton<ZoneManager>.instance.m_blocks.m_buffer;

        [Fact]
        public void BridgeSegmentsNeverReceiveZones()
        {
            Singleton<TerrainManager>.instance.Flooded=true;
            road.m_netAI.m_bridgeInfo=new NetInfo();
            var checker=new Game.GridCollisionChecker();
            checker.RefreshSnapshot();
            var preview=checker.Validate(plan,road,road,true,true);
            Assert.Equal(4,preview.BridgeSegmentCount);
            Assert.True(Build(preview,zone:GridZoneMode.Office));
            foreach (var block in Blocks)
            {
                Assert.Equal(0UL,block.m_zone1);
                Assert.Equal(0UL,block.m_zone2);
            }
        }

        [Fact]
        public void ZoneAnEntirelyReusedRoadWithoutCharging()
        {
            plan.Segments.RemoveRange(1,3);
            Along(0,80);
            var id=net.m_segments.m_buffer[1].m_blockStartLeft;
            Blocks[id].m_valid=0x0f;
            Assert.True(Build(zone:GridZoneMode.Office));
            Assert.Equal(ItemClass.Zone.Office,Blocks[id].GetZone(3,0));
            Assert.Equal(100000,economy.Balance);
            Assert.True(Undo());
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[id].GetZone(3,0));
            Assert.Equal(2u,net.m_segments.ItemCount());
        }

        [Fact]
        public void BothSidesOnlyExpandsNewPerimeterAndKeepsMixedInterior()
        {
            plan.Segments[1].IsPerimeter=false;
            bool built=false;
            Game.GridRoadBuilderExecutor.BuildGridAsync(plan,Preview(),road,road,
                GridZoneMode.MixedOuterComLowInnerResLow,false,history,(ok,msg)=>built=ok,true);
            Assert.True(built);
            var first=Blocks[net.m_segments.m_buffer[1].m_blockStartLeft];
            var second=Blocks[net.m_segments.m_buffer[2].m_blockStartLeft];
            Assert.Equal(ItemClass.Zone.CommercialLow,first.GetZone(0,0));
            Assert.Equal(ItemClass.Zone.Unzoned,second.GetZone(0,0));
            Assert.Equal(ItemClass.Zone.ResidentialLow,second.GetZone(3,0));
        }

        [Theory]
        [InlineData(false, false)]
        [InlineData(true, false)]
        [InlineData(true, true)]
        public void ClipZoneCellsToRotatedOrReversedRectangle(bool rotate,bool reverse)
        {
            Vec2 u=rotate?new Vec2(0,1):new Vec2(1,0);
            Vec2 v=u.PerpendicularLeft*(reverse?-1:1);
            var grid=GridLayoutCalculator.Calculate(new GridSpec {
                LengthPointB=u*80,WidthPointC=u*80+v*80,SpacingZCells=10
            });
            // 测试块中心位于 (16,0)，四列中心 X 分别为 -12、-4、4、12，所有行 Z 为正。
            var checker=new Game.GridCollisionChecker();
            checker.RefreshSnapshot();
            var result=checker.Validate(grid,road,road,false,true);
            bool built=false;
            Game.GridRoadBuilderExecutor.BuildGridAsync(grid,result,road,road,
                GridZoneMode.MixedOuterComLowInnerResLow,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            var block=Blocks[net.m_segments.m_buffer[1].m_blockStartLeft];
            bool negative=rotate && !reverse;
            Assert.Equal(negative?ItemClass.Zone.CommercialLow:ItemClass.Zone.Unzoned,block.GetZone(0,0));
            Assert.Equal(negative?ItemClass.Zone.Unzoned:ItemClass.Zone.CommercialLow,block.GetZone(3,0));
        }

        [Fact]
        public void ReusedBoundaryPreservesExistingAndUnavailableCellsAndUndoesOnlyChanges()
        {
            Along(0,80);
            ushort block=net.m_segments.m_buffer[1].m_blockStartLeft;
            Blocks[block].m_valid=0x0f0f0f0b;
            Blocks[block].SetZone(3,0,ItemClass.Zone.Office);
            Blocks[block].m_occupied1=1UL<<10;
            Blocks[block].m_occupied2=1UL<<11;
            Blocks[block].m_shared=1UL<<18;
            Assert.True(Build(zone:GridZoneMode.MixedOuterComLowInnerResLow));
            Assert.Equal(ItemClass.Zone.CommercialLow,Blocks[block].GetZone(3,2));
            Assert.Equal(ItemClass.Zone.Office,Blocks[block].GetZone(3,0));
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[block].GetZone(2,0));
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[block].GetZone(2,1));
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[block].GetZone(3,1));
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[block].GetZone(2,2));
            Assert.True(Undo());
            Assert.Equal(ItemClass.Zone.Unzoned,Blocks[block].GetZone(3,2));
            Assert.Equal(ItemClass.Zone.Office,Blocks[block].GetZone(3,0));
        }
    }
}
