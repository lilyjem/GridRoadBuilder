using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    /// <summary>
    /// Stores created segment and node IDs from a single grid build for one-click undo.
    /// </summary>
    public class GridBuildRecord
    {
        public readonly List<ushort> SegmentIds = new List<ushort>();
        public readonly List<ushort> NodeIds = new List<ushort>();
        public virtual int ChangeCount => SegmentIds.Count + NodeIds.Count;
        public int TotalCost;
        internal virtual void Remap(ushort oldId, ushort newId, uint buildIndex) { }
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

        private readonly List<GridBuildRecord> _redo = new List<GridBuildRecord>();
        private bool _undoPending, _redoPending;
        internal int Generation { get; private set; }
        internal bool Busy => _undoPending || _redoPending;
        public int RedoCount => _redo.Count;

        internal GridBuildRecord BeginRedo()
        {
            if (Busy || _redo.Count == 0) return null;
            _redoPending = true;
            return _redo[_redo.Count - 1];
        }

        internal void FinishRedo(GridBuildRecord built)
        {
            if (!_redoPending) return;
            if (built != null)
            {
                _redo.RemoveAt(_redo.Count - 1);
                _records.Add(built);
            }
            _redoPending = false;
        }

        internal bool BeginUndo()
        {
            if (Busy || Count == 0) return false;
            _undoPending = true;
            return true;
        }

        internal void FinishUndo(bool success)
        {
            if (success && TryPop(out var record)) _redo.Add(record);
            _undoPending = false;
        }

        internal void Remap(ushort oldId, ushort newId, uint buildIndex)
        {
            foreach (var record in _redo) record.Remap(oldId, newId, buildIndex);
            foreach (var record in _records) record.Remap(oldId, newId, buildIndex);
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

            if (record.ChangeCount == 0)
            {
                return;
            }

            _redo.Clear();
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
            Generation++;
            _records.Clear();
            _redo.Clear();
            _undoPending = _redoPending = false;
        }
    }
}
