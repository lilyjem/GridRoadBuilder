using System;
using System.Collections.Generic;

namespace GridRoadBuilder.Core
{
    public enum LayoutKind { Cross, Staggered, Fishbone, DeadEnds }

    internal sealed class BranchLayout
    {
        private readonly GridPlan _plan;
        private readonly float _length, _depth, _gap, _spacing, _shift;
        private readonly List<float> _rows;
        private readonly List<float>[] _cuts;
        private readonly Dictionary<Vec2,int> _nodes = new Dictionary<Vec2,int>();
        private readonly bool _vertical, _left, _right, _bottom, _top;
        private int _branches;

        internal BranchLayout(GridPlan plan, GridSpec spec)
        {
            _plan = plan;
            _vertical = spec.MainAlongV;
            _length = _vertical ? plan.WidthMeters : plan.LengthMeters;
            _depth = _vertical ? plan.LengthMeters : plan.WidthMeters;
            _left = spec.HasEdge(!_vertical,false);
            _right = spec.HasEdge(!_vertical,true);
            _bottom = spec.HasEdge(_vertical,false);
            _top = spec.HasEdge(_vertical,true);

            // 两侧交替接入时，一次同侧间距里有两个路口间距。
            _gap = JunctionGap(spec);
            _spacing = Math.Max(2 * _gap, GridSpec.ClampSpacing(spec.BranchCells) * GridSpec.CellSizeMeters);
            _rows = LayoutRows();
            float room = Math.Min(_spacing - _gap, _length - 2 * _gap);
            if (plan.Pattern == LayoutKind.Staggered && _rows.Count > 2)
                _shift = Math.Max(_gap, Math.Min(spec.Stagger, room));
            else if (plan.Pattern == LayoutKind.Fishbone)
                _shift = Math.Min(Math.Min(spec.Stagger, _depth * .325f), room * .5f);
            plan.MinJunctionMeters = _gap;
            plan.BranchSpacingMeters = _spacing;
            plan.StaggerMeters = _shift;
            _cuts = _rows.ConvertAll(z => new List<float> { 0, _length }).ToArray();
        }

        private static float JunctionGap(GridSpec spec)
        {
            int cells = Math.Max(GridSpec.MinJunctionCells, Math.Min(GridSpec.MaxJunctionCells, spec.JunctionCells));
            float widest = Math.Max(spec.RoadHalfWidthMeters, spec.CollectorHalfWidth);
            if (spec.IncludePerimeter && spec.Edges != GridEdges.None)
                widest = Math.Max(widest, spec.PerimeterHalfWidth);
            // 扣除两端各半幅路面后，至少保留四格直路。
            int widthCells = (int)Math.Ceiling(2 * widest / GridSpec.CellSizeMeters);
            return Math.Max(cells, widthCells + 4) * GridSpec.CellSizeMeters;
        }

        private List<float> LayoutRows()
        {
            if (_plan.Pattern != LayoutKind.Staggered) return new List<float> { 0, _depth * .5f, _depth };
            var offsets = _vertical ? _plan.UOffsets : _plan.VOffsets;
            // 末排余量不足或旧预设行距过密时，减少排数并均分，保留选区边界。
            for (int i = 1; i < offsets.Length; i++)
            {
                if (offsets[i] - offsets[i-1] >= _gap - .001f && _length >= 3 * _gap) continue;
                int count = _length < 3 * _gap ? 1 : Math.Max(1, Math.Min(offsets.Length - 1, (int)(_depth / _gap)));
                offsets = new float[count + 1];
                for (int j = 1; j < count; j++) offsets[j] = _depth * j / count;
                offsets[count] = _depth;
                if (_vertical) { _plan.UOffsets = offsets; _plan.Columns = offsets.Length; }
                else { _plan.VOffsets = offsets; _plan.Rows = offsets.Length; }
                break;
            }
            return new List<float>(offsets);
        }

        internal GridPlan Build()
        {
            bool staggered = _plan.Pattern == LayoutKind.Staggered;
            float minLength = (staggered ? 2 : 3)*_gap;
            float minDepth = (staggered ? 1 : 2)*_gap;
            if (_length < minLength || _depth < minDepth)
                return GridPlan.Invalid(string.Format("路口间距 {0:0} 米，主方向至少 {1:0} 米，横向至少 {2:0} 米。请扩大选区或调小路口间距",_gap,minLength,minDepth));
            if (staggered && _rows.Count == 2 && !_top && !_bottom)
                return GridPlan.Invalid("没有横向道路连接支路，请开启外围道路或扩大选区");
            if (staggered) Staggered();
            else Spine();
            int lines = 0;
            for (int row = 0; row < _rows.Count; row++)
            {
                if ((row == 0 && !_bottom) || (row == _rows.Count-1 && !_top)) continue;
                var xs = _cuts[row];
                xs.Sort();
                bool edge = row == 0 || row == _rows.Count-1;
                for (int i = 1; i < xs.Count; i++)
                    Emit(new Vec2(xs[i-1],_rows[row]),new Vec2(xs[i],_rows[row]),true,edge,row);
                lines++;
            }
            for (int i = 1; i < _rows.Count; i++)
            {
                if (_left) Emit(new Vec2(0,_rows[i-1]),new Vec2(0,_rows[i]),false,true,0);
                if (_right) Emit(new Vec2(_length,_rows[i-1]),new Vec2(_length,_rows[i]),false,true,1);
            }
            if (_plan.Segments.Count == 0 || _branches == 0)
                return GridPlan.Invalid("没有可用支路，请增大范围或缩短支路间距");
            int transverse = _branches + (_left ? 1 : 0) + (_right ? 1 : 0);
            _plan.VerticalRoads = _vertical ? lines : transverse;
            _plan.HorizontalRoads = _vertical ? transverse : lines;
            var degree = new int[_plan.Nodes.Count];
            foreach (var s in _plan.Segments) { degree[s.StartNodeIndex]++; degree[s.EndNodeIndex]++; }
            foreach (var node in _plan.Nodes) node.IntendedEnd = degree[node.Index] == 1;
            _plan.IsValid = true;
            return _plan;
        }

        private void Staggered()
        {
            for (int band = 0; band+1 < _rows.Count; band++)
            {
                float offset = band % 2 == 0 ? 0 : _shift;
                for (float x = _gap + offset; x <= _length-_gap; x += _spacing)
                {
                    _cuts[band].Add(x);
                    _cuts[band+1].Add(x);
                    Emit(new Vec2(x,_rows[band]),new Vec2(x,_rows[band+1]),false,false,++_branches);
                }
            }
        }

        private void Spine()
        {
            float mid = _depth*.5f;
            float first = Math.Min(_spacing*.5f,_length/3);
            for (int side = 0; side < 2; side++)
            {
                int row = 2*side;
                bool frame = side == 0 ? _bottom : _top;
                bool join = _plan.Pattern == LayoutKind.Fishbone || (frame && !_left && !_right);
                float tipZ = _rows[row];
                float length = mid - Math.Min(32,mid*.4f);
                for (float x = first*(side+1); x <= _length-_gap; x += _spacing)
                {
                    float tipX = x;
                    if (_plan.Pattern == LayoutKind.Fishbone)
                    {
                        // 末端斜支路转向选区内侧，避免在外围道路的转角旁再插入路口。
                        tipX += x+_shift <= _length-_gap ? _shift : -_shift;
                    }
                    if (join && frame) _cuts[row].Add(tipX);
                    _cuts[1].Add(x);
                    float end = join ? tipZ : mid + (side == 0 ? -length : length);
                    Emit(new Vec2(x,mid),new Vec2(tipX,end),false,false,++_branches);
                    if (_plan.Pattern == LayoutKind.DeadEnds) join = false;
                }
            }
        }

        private int Node(Vec2 local)
        {
            if (_nodes.TryGetValue(local,out int index)) return index;
            index = _plan.Nodes.Count;
            Vec2 p = _vertical ? new Vec2(local.Z,local.X) : local;
            _plan.Nodes.Add(new GridNode
            {
                Index = index, IsIntersection = true,
                Position = _plan.CornerA + _plan.AxisU*p.X + _plan.AxisV*(p.Z*_plan.WidthSign),
                ColIndex = p.X == 0 ? 0 : p.X == _plan.LengthMeters ? _plan.Columns-1 : -1,
                RowIndex = p.Z == 0 ? 0 : p.Z == _plan.WidthMeters ? _plan.Rows-1 : -1
            });
            _nodes.Add(local,index);
            return index;
        }

        private void Emit(Vec2 a,Vec2 b,bool along,bool perimeter,int line)
        {
            if (Vec2.Distance(a,b) < GridSpec.MinDragLengthMeters) { _plan.ShortSegments++; return; }
            bool horizontal = along != _vertical;
            int first = _plan.Segments.Count;
            GridLayoutCalculator.EmitSubdividedSegment(_plan,Node(a),Node(b),perimeter,horizontal,GridSpec.MaxSegmentLengthMeters);
            for (int i = first; i < _plan.Segments.Count; i++)
            {
                var s = _plan.Segments[i];
                s.LineIndex = line;
                s.IsCollector = along && !perimeter;
            }
        }
    }
}
