using System;
using System.Collections.Generic;
using GridRoadBuilder.Core;

namespace GridRoadBuilder.Game
{
    /// <summary>
    /// Discovers loaded two-way ground road prefabs and manages separate perimeter (arterial) and interior road selections.
    /// </summary>
    public sealed class RoadPrefabCatalog
    {
        private readonly List<NetInfo> _roads = new List<NetInfo>();

        public int Count
        {
            get { return _roads.Count; }
        }

        public int PerimeterIndex { get; private set; }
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
            string prevPerim = PerimeterRoad != null ? PerimeterRoad.name : ModSettings.PerimeterRoadName.value;
            string prevInter = InteriorRoad != null ? InteriorRoad.name : ModSettings.InteriorRoadName.value;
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
            SaveSelections();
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
            SaveSelections();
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

            if (mode == SegmentElevationMode.Bridge)
            {
                if (roadAI.m_bridgeInfo != null) return roadAI.m_bridgeInfo;
                if (roadAI.m_elevatedInfo != null) return roadAI.m_elevatedInfo;
            }
            else if (mode == SegmentElevationMode.Elevated)
            {
                if (roadAI.m_elevatedInfo != null) return roadAI.m_elevatedInfo;
                if (roadAI.m_bridgeInfo != null) return roadAI.m_bridgeInfo;
            }

            return baseRoad;
        }

        public static bool SupportsElevationMode(NetInfo baseRoad, SegmentElevationMode mode)
        {
            if (mode == SegmentElevationMode.Ground)
            {
                return baseRoad != null;
            }

            RoadAI roadAI = baseRoad != null ? baseRoad.m_netAI as RoadAI : null;
            if (roadAI == null)
            {
                return false;
            }

            return roadAI.m_bridgeInfo != null || roadAI.m_elevatedInfo != null;
        }

        public static string GetDisplayName(NetInfo info)
        {
            if (info == null)
            {
                return "未找到道路 / No Road";
            }

            string title = info.GetLocalizedTitle();
            if (!string.IsNullOrEmpty(title))
            {
                return title;
            }

            return info.name;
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

        private void SaveSelections()
        {
            if (PerimeterRoad != null)
            {
                ModSettings.PerimeterRoadName.value = PerimeterRoad.name;
            }

            if (InteriorRoad != null)
            {
                ModSettings.InteriorRoadName.value = InteriorRoad.name;
            }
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

            if (!info.m_hasForwardVehicleLanes || !info.m_hasBackwardVehicleLanes)
            {
                return false;
            }

            return true;
        }

        private static int CompareRoads(NetInfo a, NetInfo b)
        {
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
