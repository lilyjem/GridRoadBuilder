using System;
using System.Collections.Generic;
using System.Diagnostics;
using GridRoadBuilder.Core;

// 在项目根目录执行 dotnet run -c Release --project benchmarks/SpatialQueries
var plan = GridLayoutCalculator.Calculate(new GridSpec { LengthPointB = new Vec2(800,0), WidthPointC = new Vec2(0,720) });
Console.WriteLine($"网格 {plan.Nodes.Count} 节点，{plan.Segments.Count} 路段。分别计量重建索引和预热后的三类查询。");
foreach (bool crossing in new[] { false, true })
foreach (int size in new[] { 1000, 10000, 20000 })
{
    var nodes = new List<ExistingRoadNode>();
    var edges = new List<ExistingRoadSegment>();
    var nodeIndex = new SpatialCandidates<ExistingRoadNode>();
    var edgeIndex = new SpatialCandidates<ExistingRoadSegment>();
    var obstacles = new ObstacleSpatialIndex();
    for (int i=0; i<size; i++)
    {
        // 保留原来的全远景数据，再把其中若干行平移到选区内，覆盖负坐标、端点平局和连续复用。
        var start = crossing && i<1000
            ? new Vec2(-120+i%40*40,-80+i/40*40)
            : new Vec2(1000+i%100*40,i/100*40);
        var end = start + new Vec2(40,0);
        var id = (ushort)(i+1);
        nodes.Add(new ExistingRoadNode { NodeId=id, Position=start });
        edges.Add(new ExistingRoadSegment { SegmentId=id,StartId=id,EndId=(ushort)(id+1),StartPos=start,EndPos=end,HalfWidth=8 });
    }
    Console.WriteLine($"{(crossing?"穿过选区":"远处道路")} {size} 条");
    Measure("重建节点、路段、碰撞索引", () =>
    {
        nodeIndex.Clear();
        edgeIndex.Clear();
        obstacles.Clear();
        foreach (var node in nodes) nodeIndex.Add(node,node.Position,node.Position,0);
        foreach (var edge in edges)
        {
            edgeIndex.Add(edge,edge.StartPos,edge.EndPos,edge.HalfWidth);
            obstacles.AddRoadSegment(edge.StartPos,edge.EndPos,edge.HalfWidth,edge.SegmentId,edge.StartId,edge.EndId);
        }
    });

    var expected = new (ushort Node,ushort Segment,Vec2 Point,float Height,float T)[plan.Nodes.Count];
    var coverage = new bool[plan.Segments.Count];
    foreach (bool indexed in new[] { false, true })
    {
        var projections = indexed ? new (ushort,ushort,Vec2,float,float)[expected.Length] : expected;
        var reused = indexed ? new bool[coverage.Length] : coverage;
        var intervals = indexed ? new List<RoadCoverage>() : null;
        Measure(indexed?"空间索引":"全量扫描", () =>
        {
            for (int i=0; i<plan.Nodes.Count; i++)
            {
                Vec2 p = plan.Nodes[i].Position;
                var candidates = indexed?nodeIndex.Query(p,p,14):nodes;
                int n = GridAutomation.FindNearestExistingNode(p,candidates,0,14);
                var roads = indexed?edgeIndex.Query(p,p,3.5f):edges;
                int r = GridAutomation.FindClosestSegmentPoint(p,roads,3.5f,out var point,out float height,out float t);
                projections[i]=(n<0?(ushort)0:candidates[n].NodeId, r<0?(ushort)0:roads[r].SegmentId,point,height,t);
            }
            for (int i=0; i<plan.Segments.Count; i++)
            {
                var seg=plan.Segments[i];
                Vec2 a=plan.Nodes[seg.StartNodeIndex].Position,b=plan.Nodes[seg.EndNodeIndex].Position;
                reused[i]=GridAutomation.IsSegmentCoveredByExistingRoad(a,b,indexed?edgeIndex.Query(a,b,3.5f):edges,scratch: intervals);
            }
        });
        if (!expected.AsSpan().SequenceEqual(projections) || !coverage.AsSpan().SequenceEqual(reused))
            throw new Exception("节点、投影或路段复用结果与全量扫描不同");
    }
    int nodeHits=Array.FindAll(expected,x=>x.Node!=0).Length;
    int edgeHits=Array.FindAll(expected,x=>x.Segment!=0).Length;
    int covered=Array.FindAll(coverage,x=>x).Length;
    if (crossing && (nodeHits==0 || edgeHits==0 || covered==0 || covered==coverage.Length))
        throw new Exception("样本未覆盖有效命中和部分复用");
    Console.WriteLine($"逐项一致，节点命中 {nodeHits}，投影命中 {edgeHits}，复用 {covered} 段");
}

static void Measure(string name,Action action)
{
    var durations = new double[9];
    long bytes = 0;
    for (int run=-2; run<9; run++)
    {
        long before = GC.GetAllocatedBytesForCurrentThread();
        long tick = Stopwatch.GetTimestamp();
        action();
        var elapsed=Stopwatch.GetElapsedTime(tick);
        bytes=GC.GetAllocatedBytesForCurrentThread()-before;
        if (run>=0) durations[run]=elapsed.TotalMilliseconds;
    }
    Array.Sort(durations);
    Console.WriteLine($"{name}，中位数 {durations[4]:F3} 毫秒，末次分配 {bytes} 字节");
}
