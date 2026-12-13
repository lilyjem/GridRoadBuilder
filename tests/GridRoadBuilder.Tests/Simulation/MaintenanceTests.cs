using GridRoadBuilder.Game;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        [Fact]
        public void ExcludeSkippedAndReusedRoadsFromMaintenance()
        {
            Assert.Equal(1.60m, Preview().WeeklyMaintenance);
            Along(0,80);
            Assert.Equal(1.20m, Preview().WeeklyMaintenance);
            Areas.LockedAt=30;
            Assert.Equal(.80m, Preview().WeeklyMaintenance);
        }

        [Fact]
        public void WeeklyEstimateMatchesSixteenIntegerBillingsPerSegment()
        {
            // 每条路 10 格，单段费率 110。15 次各计 1 分，另一次计 2 分。
            road.m_netAI.MaintenancePerCell=11;
            Assert.Equal(.68m,Preview().WeeklyMaintenance);
            Along(0,80);
            Assert.Equal(.51m,Preview().WeeklyMaintenance);
        }

        [Fact]
        public void ConnectorHasItsOwnFractionalMaintenanceCharge()
        {
            road.m_netAI.MaintenancePerCell=11;
            Existing(new Vector3(-32,0,0),new Vector3(-112,0,0),new Vector3(-1,0,0),new Vector3(1,0,0));
            var preview=Preview();
            Assert.Single(preview.AutoConnectors);
            // 4 格接路线单独计 7 分。
            Assert.Equal(.75m,preview.WeeklyMaintenance);
        }

        [Fact]
        public void ExtraLinkChangesWeeklyEstimate()
        {
            Existing(new Vector3(-32,0,0),new Vector3(-112,0,0),new Vector3(-1,0,0),new Vector3(1,0,0));
            Assert.Equal(1.76m, Preview().WeeklyMaintenance);
        }

        [Fact]
        public void MaintenanceUsesActualBridgeAndElevatedRates()
        {
            Terrain.NarrowRiver=true;
            road.m_netAI.m_bridgeInfo=new NetInfo();
            road.m_netAI.m_bridgeInfo.m_netAI.MaintenancePerCell=100;
            road.m_netAI.m_elevatedInfo=new NetInfo();
            road.m_netAI.m_elevatedInfo.m_netAI.MaintenancePerCell=50;
            var preview=new GridCollisionChecker().Validate(plan,road,road,true,false);
            Assert.Equal(4.8m,preview.WeeklyMaintenance);
        }

        [Fact]
        public void UnavailableMaintenanceIsExplainedAndDoesNotBlockConstruction()
        {
            road.m_netAI.MaintenancePerCell=-1;
            var preview=Preview();
            Assert.Null(preview.WeeklyMaintenance);
            Assert.Contains("道路未提供",preview.MaintenanceText);
            Assert.True(Build(preview));
            Assert.Equal(68000,economy.Balance);
        }
    }
}
