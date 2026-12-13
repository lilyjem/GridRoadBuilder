using System;
using System.Collections.Generic;
using System.Diagnostics;
using GridRoadBuilder.Core;

// 在项目根目录执行 dotnet run -c Release --project benchmarks/SpatialQueries
var plan = GridLayoutCalculator.Calculate(new GridSpec { LengthPointB = new Vec2(800,0), WidthPointC = new Vec2(0,720) });
Console.WriteLine($"网格 {plan.Nodes.Count} 节点，{plan.Segments.Count} 路段。计时不包含建索引。");
foreach (int size in new[] { 1000, 10000, 20000 })
{
    var nodes = new List<ExistingRoadNode>();
    var edges = new List<ExistingRoadSegment>();
    var nodeIndex = new SpatialCandidates<ExistingRoadNode>();
    var edgeIndex = new SpatialCandidates<ExistingRoadSegment>();
    for (int i=0; i<size; i++)
    {
        var start = new Vec2(1000+i%100*40,i/100*40);
        var end = start + new Vec2(40,0);
        var node = new ExistingRoadNode { Position=start };
        var edge = new ExistingRoadSegment { StartPos=start,EndPos=end,HalfWidth=8 };
        edges.Add(edge);
        nodes.Add(node);
        nodeIndex.Add(node,start,start,0);
        edgeIndex.Add(edge,start,end,8);
    }
    int? baseline = null;
    foreach (bool indexed in new[] { false, true })
    {
        var durations = new double[9];
        long bytes = 0;
        for (int run=-2; run<9; run++)
        {
            int count = 0;
            long before = GC.GetAllocatedBytesForCurrentThread();
            long tick = Stopwatch.GetTimestamp();
            foreach (var node in plan.Nodes)
            {
                Vec2 p = node.Position;
                if (GridAutomation.FindNearestExistingNode(p,indexed?nodeIndex.Query(p,p,14):nodes,0,14)>=0) count++;
                if (GridAutomation.FindClosestSegmentPoint(p,indexed?edgeIndex.Query(p,p,3.5f):edges,3.5f,out _,out _,out _)>=0) count++;
            }
            foreach (var seg in plan.Segments)
            {
                Vec2 a=plan.Nodes[seg.StartNodeIndex].Position,b=plan.Nodes[seg.EndNodeIndex].Position;
                if (GridAutomation.IsSegmentCoveredByExistingRoad(a,b,indexed?edgeIndex.Query(a,b,3.5f):edges)) count++;
            }
            var elapsed=Stopwatch.GetElapsedTime(tick);
            bytes=GC.GetAllocatedBytesForCurrentThread()-before;
            if (run>=0) durations[run]=elapsed.TotalMilliseconds;
            baseline ??= count;
            if (count!=baseline) throw new Exception("查询结果不同");
        }
        Array.Sort(durations);
        Console.WriteLine($"{size} 条，{(indexed?"空间索引":"全量扫描")}，中位数 {durations[4]:F3} 毫秒，末次分配 {bytes} 字节");
    }
}
