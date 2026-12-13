using GridRoadBuilder.Game;
using GridRoadBuilder.Core;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public class CatalogTests
    {
        private readonly NetInfo basic=new NetInfo();
        private readonly NetInfo wide=new NetInfo { name="Workshop.Wide|A", Title="林荫大道", m_halfWidth=16 };
        private readonly RoadPrefabCatalog catalog=new RoadPrefabCatalog();

        public CatalogTests()
        {
            PrefabCollection<NetInfo>.Assets=new[]{wide,basic};
            ModSettings.Favorites.value="";
            ModSettings.CollectorRoadName.value="";
            ModSettings.InteriorRoadName.value="Basic Road";
            ModSettings.PerimeterRoadName.value="Basic Road";
            catalog.Refresh();
        }

        [Fact]
        public void SearchBothNamesAndRestoreFavoritesByPrefab()
        {
            int id=Assert.Single(catalog.Search("林荫",false));
            Assert.Equal(id,Assert.Single(catalog.Search("wide",false)));
            catalog.ToggleFavorite(id);
            var another=new RoadPrefabCatalog();
            another.Refresh();
            Assert.Equal(id,Assert.Single(another.Search("",true)));
            another.ToggleFavorite(id);
            Assert.Empty(another.Search("",true));
        }

        [Fact]
        public void PickAffectsOnlySelectedRole()
        {
            Assert.True(catalog.Pick(wide,true));
            Assert.Same(wide,catalog.PerimeterRoad);
            Assert.Same(basic,catalog.InteriorRoad);
            Assert.False(catalog.Pick(new NetInfo(),false));
            Assert.Same(basic,catalog.InteriorRoad);
        }

        [Fact]
        public void AcceptOneWayRoadsButRejectRoadsWithoutVehicleLanes()
        {
            wide.m_hasForwardVehicleLanes=false;
            basic.m_hasForwardVehicleLanes=basic.m_hasBackwardVehicleLanes=false;
            catalog.Refresh();
            Assert.Contains("单行",Assert.Single(catalog.GetDisplayNames()));
        }

        [Fact]
        public void MissingPresetRoadRetainsCurrentChoiceAndReportsReplacement()
        {
            var msg=catalog.Apply(new LayoutPreset { Arterial="Missing", Collector=wide.name, Local=basic.name });
            Assert.Same(basic,catalog.PerimeterRoad);
            Assert.Same(wide,catalog.CollectorRoad);
            Assert.Contains("Missing",msg);
            Assert.Contains("Basic Road",msg);
        }

        [Fact]
        public void CollectorChoiceSurvivesRefreshIndependently()
        {
            catalog.SelectCollectorIndex(Assert.Single(catalog.Search("林荫",false)));
            catalog.Refresh();
            Assert.Same(wide,catalog.CollectorRoad);
            Assert.Same(basic,catalog.InteriorRoad);
            Assert.Same(basic,catalog.PerimeterRoad);
        }

        [Fact]
        public void MissingAssetIsReportedAndChoicePreserved()
        {
            ModSettings.InteriorRoadName.value="Uninstalled";
            var another=new RoadPrefabCatalog();
            another.Refresh();
            another.SelectPerimeterIndex(1);
            Assert.Equal("Uninstalled",ModSettings.InteriorRoadName.value);
            Assert.Contains("Uninstalled",another.Missing);
        }
    }
}
