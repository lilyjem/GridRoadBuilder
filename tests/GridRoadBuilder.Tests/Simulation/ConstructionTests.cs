using System;
using ColossalFramework;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private readonly SimulationManager sim = Singleton<SimulationManager>.instance = new SimulationManager();
        private readonly NetManager net = Singleton<NetManager>.instance = new NetManager();
        private readonly EconomyManager economy = Singleton<EconomyManager>.instance = new EconomyManager();
        private readonly BuildingManager buildings = Singleton<BuildingManager>.instance = new BuildingManager();
        private readonly UndoHistory history = new UndoHistory();
        private readonly NetInfo road = new NetInfo();
        private readonly GridPlan plan = GridLayoutCalculator.Calculate(new GridSpec {
            LengthPointB = new Vec2(80,0), WidthPointC = new Vec2(80,80), SpacingZCells = 10
        });

        public ConstructionTests()
        {
            Singleton<GameAreaManager>.instance = new GameAreaManager();
            Singleton<TerrainManager>.instance = new TerrainManager();
            Singleton<ZoneManager>.instance = new ZoneManager();
            Singleton<InstanceManager>.instance = new InstanceManager();
            NetTool.m_zoneGridFlags=NetSegment.Flags2.ZoneBoth;
        }

        private GridValidationResult Preview(bool connect = true)
        {
            var checker = new GridCollisionChecker();
            checker.RefreshSnapshot();
            return checker.Validate(plan,road,road,false,connect);
        }

        private bool Build(GridValidationResult preview = null, bool skip = false, GridZoneMode zone = GridZoneMode.None)
        {
            bool? result = null;
            GridRoadBuilderExecutor.BuildGridAsync(plan,preview ?? Preview(),road,road,zone,skip,history,
                (ok,msg) => { Assert.Null(result); result=ok; });
            return result.Value;
        }

        private void AssertUntouched(int balance=100000)
        {
            Assert.Equal(balance,economy.Balance);
            Assert.Equal(1u,net.m_nodes.ItemCount());
            Assert.Equal(1u,net.m_segments.ItemCount());
            Assert.Equal(0,history.Count);
        }

        [Theory]
        [InlineData(0,2,false)]
        [InlineData(0,3,true)]
        [InlineData(3,0,false)]
        public void AllocationFailureRestoresNetworkAndMoney(int node,int segment,bool throws)
        {
            net.FailNode=node;
            net.FailSegment=segment;
            net.ThrowAfterAllocation=throws;
            Assert.False(Build());
            AssertUntouched();
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void CapacityCheckedBeforeAllocation(bool nodes)
        {
            if (nodes) net.m_nodes.m_buffer=new NetNode[4];
            else net.m_segments.m_buffer=new NetSegment[4];
            Assert.False(Build());
            Assert.Equal(0,net.NodeAttempts);
            AssertUntouched();
        }

        [Fact]
        public void InsufficientFundsOrShortDebitCannotBuild()
        {
            economy.Balance=31999;
            Assert.False(Build());
            AssertUntouched(31999);
            economy.Balance=100000;
            economy.ChargeLimit=17;
            Assert.False(Build());
            AssertUntouched();
        }

        [Fact]
        public void FailedBuildRecoversShortRefundWithoutUndoHistory()
        {
            economy.ChargeLimit=17;
            economy.RefundLimit=7;
            Assert.False(Build());
            AssertUntouched();
        }

        [Fact]
        public void FailedRefundDoesNotDirectPlayerToUndoAnUnrelatedRoad()
        {
            Assert.True(Build());
            foreach(var node in plan.Nodes) node.Position+=new Vec2(300,0);
            economy.ChargeLimit=17;
            economy.RefundLimit=0;
            string reason=null;
            GridRoadBuilderExecutor.BuildGridAsync(plan,Preview(),road,road,GridZoneMode.None,false,history,
                (ok,msg)=>{ Assert.False(ok); reason=msg; });
            Assert.DoesNotContain("再次撤销",reason);
            Assert.Contains("0.17",reason);
            Assert.Equal(1,history.Count);
            Assert.Equal(5u,net.m_segments.ItemCount());
            Assert.Equal(67983,economy.Balance);
        }

        [Fact]
        public void ExplicitZeroConstructionCostCanBuild()
        {
            road.m_netAI.CostPerMeter=0;
            Assert.True(Build());
            Assert.Equal(100000,economy.Balance);
            Assert.Equal(4,history.Peek().SegmentIds.Count);
        }

        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public void InvalidConstructionCostBlocksBeforeAllocation(bool throws)
        {
            road.m_netAI.CostPerMeter=-1;
            road.m_netAI.ThrowCost=throws;
            var preview=Preview();
            Assert.False(Build(preview,true));
            Assert.Contains("造价",preview.SummaryText);
            Assert.Equal(0,net.NodeAttempts);
            AssertUntouched();
        }

        [Fact]
        public void BrokenQuoteOnSimulationThreadIsNotAFreeRoad()
        {
            road.m_netAI.CostPerMeter=0;
            sim.BeforeAction=()=>road.m_netAI.ThrowCost=true;
            Assert.False(Build());
            AssertUntouched();
        }

        [Fact]
        public void ChargeOnlyBuiltRoads()
        {
            Assert.True(Build());
            Assert.Equal(68000,economy.Balance);
            Assert.Equal(32000,history.Peek().TotalCost);
            Assert.Equal(4,history.Peek().SegmentIds.Count);
        }

        [Fact]
        public void ChangedWorldBeforeSimulationCannotSilentlyAlterThePlan()
        {
            sim.BeforeAction=()=>AddObstacle();
            Assert.False(Build());
            AssertUntouched();
        }

        private void AddObstacle()
        {
            buildings.m_buildings.m_buffer[1]=new Building {
                m_flags=Building.Flags.Created,Info=new BuildingInfo { m_cellWidth=1,m_cellLength=1 }
            };
        }

        [Fact]
        public void ConflictSkipOmitsUnreachableConnectorFromQuoteAndCharge()
        {
            AddObstacle();
            buildings.m_buildings.m_buffer[1].m_position=new UnityEngine.Vector3(40,0,0);
            buildings.m_buildings.m_buffer[2]=buildings.m_buildings.m_buffer[1];
            buildings.m_buildings.m_buffer[2].m_position=new UnityEngine.Vector3(0,0,40);
            net.CreateNode(out ushort a,ref sim.m_randomizer,road,new UnityEngine.Vector3(-30,0,0),10);
            net.CreateNode(out ushort b,ref sim.m_randomizer,road,new UnityEngine.Vector3(-30,0,-80),11);
            net.CreateSegment(out _,ref sim.m_randomizer,road,a,b,new UnityEngine.Vector3(0,0,-1),new UnityEngine.Vector3(0,0,1),12,0,false);
            var preview=Preview();
            Assert.Equal(2,preview.ConflictCount);
            Assert.Empty(preview.AutoConnectors);
            Assert.Equal(16000,preview.EstimatedCost);
            Assert.False(Build(preview));
            Assert.True(Build(preview,true));
            Assert.Equal(84000,economy.Balance);
            Assert.Equal(2,history.Peek().SegmentIds.Count);
        }

        [Theory]
        [InlineData(3)]
        [InlineData(5)]
        public void FailedBuildKeepsOriginalSegment(int failAt)
        {
            net.CreateNode(out ushort a,ref sim.m_randomizer,road,new UnityEngine.Vector3(-40,0,0),10);
            net.CreateNode(out ushort b,ref sim.m_randomizer,road,new UnityEngine.Vector3(40,0,0),11);
            net.CreateSegment(out ushort original,ref sim.m_randomizer,road,a,b,new UnityEngine.Vector3(1,0,0),new UnityEngine.Vector3(-1,0,0),12,0,true);
            net.FailSegment=failAt;
            Assert.False(Build(Preview(),true));
            Assert.Equal(100000,economy.Balance);
            Assert.Equal(3u,net.m_nodes.ItemCount());
            Assert.Equal(2u,net.m_segments.ItemCount());
            Assert.Equal(12u,net.m_segments.m_buffer[original].m_buildIndex);
            Assert.Equal(0,history.Count);
        }
    }
}
