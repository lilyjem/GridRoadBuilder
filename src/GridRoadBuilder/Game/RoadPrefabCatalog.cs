using System;
using System.Collections.Generic;
using System.Linq;
using GridRoadBuilder.Core;

namespace GridRoadBuilder.Game
{
    /// <summary>
    /// Discovers loaded ground road prefabs and manages separate perimeter (arterial) and interior road selections.
    /// </summary>
    public sealed class RoadPrefabCatalog
    {
        private readonly List<NetInfo> _roads = new List<NetInfo>();

        private readonly HashSet<string> _favorites = new HashSet<string>(StringComparer.Ordinal);
        public string Missing
        {
            get
            {
                var saved = new[] { ModSettings.PerimeterRoadName.value, ModSettings.InteriorRoadName.value, ModSettings.CollectorRoadName.value };
                var missing = saved.Concat(_favorites).Where(n => !string.IsNullOrEmpty(n) && FindByNameOrDefault(n,-1) < 0);
                return string.Join("、", missing.Distinct().ToArray());
            }
        }

        public bool Favorite(int index) => index >= 0 && index < Count && _favorites.Contains(_roads[index].name);

        public int[] Search(string text, bool favoritesOnly)
        {
            string term = (text ?? "").Trim();
            return Enumerable.Range(0, Count).Where(i => (!favoritesOnly || Favorite(i)) &&
                (GetDisplayName(_roads[i]).IndexOf(term, StringComparison.CurrentCultureIgnoreCase) >= 0 ||
                 _roads[i].name.IndexOf(term, StringComparison.OrdinalIgnoreCase) >= 0)).ToArray();
        }

        public void ToggleFavorite(int index)
        {
            if (index < 0 || index >= Count) return;
            string name = _roads[index].name;
            if (!_favorites.Add(name)) _favorites.Remove(name);
            ModSettings.Favorites.value = string.Join("\n", _favorites.ToArray());
        }

        public bool Pick(NetInfo road, bool perimeter)
        {
            int index = _roads.IndexOf(road);
            if (index < 0) return false;
            if (perimeter) SelectPerimeterIndex(index);
            else SelectInteriorIndex(index);
            return true;
        }

        internal string FirstOneWay => _roads.FirstOrDefault(r => RoadTraffic.LaneDirection(r) != 0)?.name;

        internal string Apply(LayoutPreset preset)
        {
            var missing = new List<string>();
            ApplyChoice(preset.Arterial, PerimeterRoad, SelectPerimeterIndex, missing);
            ApplyChoice(preset.Collector, CollectorRoad, SelectCollectorIndex, missing);
            ApplyChoice(preset.Local, InteriorRoad, SelectInteriorIndex, missing);
            return string.Join("。", missing.ToArray());
        }

        private void ApplyChoice(string name, NetInfo current, Action<int> choose, List<string> missing)
        {
            if (string.IsNullOrEmpty(name)) return;
            int index = FindByNameOrDefault(name,-1);
            if (index >= 0) choose(index);
            else missing.Add("缺少 " + name + "，沿用 " + GetDisplayName(current));
        }

        public int Count
        {
            get { return _roads.Count; }
        }

        public int PerimeterIndex { get; private set; }
        public int CollectorIndex { get; private set; }
        public NetInfo CollectorRoad => GetAt(CollectorIndex);

        public void SelectCollectorIndex(int index)
        {
            if (index < 0 || index >= Count) return;
            CollectorIndex = index;
            ModSettings.CollectorRoadName.value = CollectorRoad.name;
        }

        public int InteriorIndex { get; private set; }

        public NetInfo PerimeterRoad
        {
            get { return GetAt(PerimeterIndex); }
        }

        public NetInfo InteriorRoad
        {
            get { return GetAt(InteriorIndex); }
        }

        public NetInfo CurrentRoad
        {
            get { return InteriorRoad; }
        }

        public void Refresh()
        {
            string prevPerim = ModSettings.PerimeterRoadName.value;
            string prevInter = ModSettings.InteriorRoadName.value;
            _favorites.Clear();
            foreach (var name in (ModSettings.Favorites.value ?? "").Split('\n'))
                if (name.Length > 0) _favorites.Add(name);
            _roads.Clear();

            int loadedCount = PrefabCollection<NetInfo>.LoadedCount();
            for (uint i = 0; i < loadedCount; i++)
            {
                NetInfo info = PrefabCollection<NetInfo>.GetLoaded(i);
                if (!IsSelectableGroundRoad(info))
                {
                    continue;
                }

                _roads.Add(info);
            }

            _roads.Sort(CompareRoads);

            PerimeterIndex = FindByNameOrDefault(prevPerim, 0);
            InteriorIndex = FindByNameOrDefault(prevInter, 0);
            CollectorIndex = FindByNameOrDefault(ModSettings.CollectorRoadName.value, InteriorIndex);
        }

        public void SelectNextPerimeter()
        {
            if (_roads.Count == 0) return;
            SelectPerimeterIndex((PerimeterIndex + 1) % _roads.Count);
        }

        public void SelectPrevPerimeter()
        {
            if (_roads.Count == 0) return;
            SelectPerimeterIndex((PerimeterIndex - 1 + _roads.Count) % _roads.Count);
        }

        public void SelectPerimeterIndex(int index)
        {
            if (_roads.Count == 0 || index < 0 || index >= _roads.Count) return;
            PerimeterIndex = index;
            ModSettings.PerimeterRoadName.value = PerimeterRoad.name;
        }

        public void SelectNextInterior()
        {
            if (_roads.Count == 0) return;
            SelectInteriorIndex((InteriorIndex + 1) % _roads.Count);
        }

        public void SelectPrevInterior()
        {
            if (_roads.Count == 0) return;
            SelectInteriorIndex((InteriorIndex - 1 + _roads.Count) % _roads.Count);
        }

        public void SelectInteriorIndex(int index)
        {
            if (_roads.Count == 0 || index < 0 || index >= _roads.Count) return;
            InteriorIndex = index;
            ModSettings.InteriorRoadName.value = InteriorRoad.name;
        }

        public string[] GetDisplayNames()
        {
            string[] names = new string[_roads.Count];
            for (int i = 0; i < _roads.Count; i++)
            {
                names[i] = GetDisplayName(_roads[i]);
            }
            return names;
        }

        /// <summary>
        /// Resolves the appropriate elevated or bridge variant for a ground road when terrain adaptation requires it.
        /// </summary>
        public static NetInfo ResolveEffectiveRoad(NetInfo baseRoad, SegmentElevationMode mode)
        {
            if (baseRoad == null || mode == SegmentElevationMode.Ground)
            {
                return baseRoad;
            }

            RoadAI roadAI = baseRoad.m_netAI as RoadAI;
            if (roadAI == null)
            {
                return baseRoad;
            }

            return mode == SegmentElevationMode.Bridge ? roadAI.m_bridgeInfo : roadAI.m_elevatedInfo;
        }

        public static bool SupportsElevationMode(NetInfo baseRoad, SegmentElevationMode mode)
        {
            if (mode == SegmentElevationMode.Ground) return baseRoad != null;
            return baseRoad != null && baseRoad.m_netAI is RoadAI && ResolveEffectiveRoad(baseRoad, mode) != null;
        }

        public static string GetDisplayName(NetInfo info)
        {
            if (info == null)
            {
                return "未找到道路 / No Road";
            }

            string prefix = RoadTraffic.LaneDirection(info) == 0 ? "" : "[单行] ";
            string title = info.GetLocalizedTitle();
            if (!string.IsNullOrEmpty(title))
            {
                return prefix + title;
            }

            return prefix + info.name;
        }

        private NetInfo GetAt(int index)
        {
            if (_roads.Count == 0)
            {
                return null;
            }

            if (index < 0 || index >= _roads.Count)
            {
                return _roads[0];
            }

            return _roads[index];
        }

        private int FindByNameOrDefault(string prefabName, int fallbackIndex)
        {
            if (!string.IsNullOrEmpty(prefabName))
            {
                for (int i = 0; i < _roads.Count; i++)
                {
                    if (string.Equals(_roads[i].name, prefabName, StringComparison.Ordinal))
                    {
                        return i;
                    }
                }
            }

            return fallbackIndex < _roads.Count ? fallbackIndex : 0;
        }

        private static bool IsSelectableGroundRoad(NetInfo info)
        {
            if (info == null || info.m_class == null || info.m_netAI == null)
            {
                return false;
            }

            if (info.m_class.m_service != ItemClass.Service.Road)
            {
                return false;
            }

            if (info.m_netAI.GetType() != typeof(RoadAI))
            {
                return false;
            }

            if (!info.m_hasForwardVehicleLanes && !info.m_hasBackwardVehicleLanes)
            {
                return false;
            }

            return true;
        }

        private static int CompareRoads(NetInfo a, NetInfo b)
        {
            int oneWay = System.Math.Abs(RoadTraffic.LaneDirection(a)) - System.Math.Abs(RoadTraffic.LaneDirection(b));
            if (oneWay != 0) return oneWay;
            int rankA = GetPriorityRank(a);
            int rankB = GetPriorityRank(b);
            if (rankA != rankB)
            {
                return rankA.CompareTo(rankB);
            }

            int widthCmp = a.m_halfWidth.CompareTo(b.m_halfWidth);
            if (widthCmp != 0)
            {
                return widthCmp;
            }

            return string.Compare(GetDisplayName(a), GetDisplayName(b), StringComparison.CurrentCultureIgnoreCase);
        }

        private static int GetPriorityRank(NetInfo info)
        {
            if (info == null || string.IsNullOrEmpty(info.name))
            {
                return 2;
            }

            if (string.Equals(info.name, "Basic Road", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (info.name.IndexOf("Basic Road", StringComparison.OrdinalIgnoreCase) >= 0 ||
                info.name.IndexOf("Two-Lane", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return 1;
            }

            return 2;
        }
    }
}
