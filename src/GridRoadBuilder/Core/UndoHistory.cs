using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    /// <summary>
    /// Stores created segment and node IDs from a single grid build for one-click undo.
    /// </summary>
    public sealed class GridBuildRecord
    {
        public readonly List<ushort> SegmentIds = new List<ushort>();
        public readonly List<ushort> NodeIds = new List<ushort>();
        public int TotalCost;
        public string Summary = string.Empty;
    }

    /// <summary>
    /// Bounded LIFO stack of build records for undoing recent grid placements.
    /// </summary>
    public sealed class UndoHistory
    {
        private readonly int _maxEntries;
        private readonly List<GridBuildRecord> _records = new List<GridBuildRecord>();

        public UndoHistory(int maxEntries = 20)
        {
            _maxEntries = maxEntries > 0 ? maxEntries : 20;
        }

        public int Count
        {
            get { return _records.Count; }
        }

        public void Push(GridBuildRecord record)
        {
            if (record == null)
            {
                return;
            }

            if (record.SegmentIds.Count == 0 && record.NodeIds.Count == 0)
            {
                return;
            }

            if (_records.Count >= _maxEntries)
            {
                _records.RemoveAt(0);
            }

            _records.Add(record);
        }

        public bool TryPop(out GridBuildRecord record)
        {
            if (_records.Count == 0)
            {
                record = null;
                return false;
            }

            int last = _records.Count - 1;
            record = _records[last];
            _records.RemoveAt(last);
            return true;
        }

        public GridBuildRecord Peek()
        {
            if (_records.Count == 0)
            {
                return null;
            }

            return _records[_records.Count - 1];
        }

        public void Clear()
        {
            _records.Clear();
        }
    }
}
