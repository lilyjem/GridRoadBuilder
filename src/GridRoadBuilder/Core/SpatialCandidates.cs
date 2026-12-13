using System;
using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    // 每次刷新清空坐标映射，按新地块的插入顺序复用列表。列表只存索引，不持有旧路网对象。
    internal sealed class SpatialBuckets
    {
        private readonly Dictionary<long,List<int>> _cells = new Dictionary<long,List<int>>();
        private readonly List<List<int>> _storage = new List<List<int>>();

        // Int64 的哈希会异或高低两半。先按奇数倍置换横坐标，避免规则网格集中在少量哈希值上。
        private static long Key(int x,int z) => unchecked(((long)(x * 397) << 32) | (uint)z);

        internal void Clear() => _cells.Clear();

        internal void Add(int x,int z,int index)
        {
            long key = Key(x,z);
            if (!_cells.TryGetValue(key,out var ids))
            {
                int slot = _cells.Count;
                if (slot == _storage.Count) _storage.Add(new List<int>());
                ids = _storage[slot];
                ids.Clear();
                _cells.Add(key,ids);
            }
            ids.Add(index);
        }

        internal bool TryGet(int x,int z,out List<int> ids) => _cells.TryGetValue(Key(x,z),out ids);
    }

    // 查询结果只在下一次 Query 前有效。按插入顺序输出，保留最近距离相同时的选择规则。
    public sealed class SpatialCandidates<T>
    {
        private readonly List<T> _items = new List<T>();
        private readonly SpatialBuckets _cells = new SpatialBuckets();
        private readonly List<int> _hits = new List<int>();
        private readonly List<T> _result = new List<T>();
        private readonly HashSet<int> _seen = new HashSet<int>();
        public int Count => _items.Count;
        private static int Cell(float x) => (int)Math.Floor(x / ObstacleSpatialIndex.CellSize);

        public void Clear()
        {
            _items.Clear();
            _cells.Clear();
            _result.Clear();
        }

        public void Add(T value, Vec2 a, Vec2 b, float radius)
        {
            int index = _items.Count;
            _items.Add(value);
            int maxX = Cell(Math.Max(a.X,b.X)+radius), maxZ = Cell(Math.Max(a.Z,b.Z)+radius);
            for (int x = Cell(Math.Min(a.X,b.X)-radius); x <= maxX; x++)
            for (int z = Cell(Math.Min(a.Z,b.Z)-radius); z <= maxZ; z++)
            {
                _cells.Add(x,z,index);
            }
        }

        public List<T> Query(Vec2 a, Vec2 b, float radius)
        {
            _result.Clear();
            _hits.Clear();
            _seen.Clear();
            int maxX = Cell(Math.Max(a.X,b.X)+radius), maxZ = Cell(Math.Max(a.Z,b.Z)+radius);
            for (int x = Cell(Math.Min(a.X,b.X)-radius); x <= maxX; x++)
            for (int z = Cell(Math.Min(a.Z,b.Z)-radius); z <= maxZ; z++)
            {
                if (!_cells.TryGet(x,z,out var ids)) continue;
                foreach (int id in ids) if (_seen.Add(id)) _hits.Add(id);
            }
            _hits.Sort();
            foreach (int hit in _hits) _result.Add(_items[hit]);
            return _result;
        }
    }
}
