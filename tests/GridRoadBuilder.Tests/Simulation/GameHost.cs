// 游戏客户端依赖 Unity 原生运行时。测试仅替换游戏边界，直接编译并执行 Game 下的生产代码。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace UnityEngine
{
    public struct Vector2 { public float x,y; public Vector2(float x, float y) { this.x=x; this.y=y; } }
    public struct Vector3
    {
        public float x, y, z;
        public Vector3(float x, float y, float z) { this.x=x; this.y=y; this.z=z; }
        public float sqrMagnitude => Dot(this, this);
        public static float Dot(Vector3 a, Vector3 b) => a.x*b.x+a.y*b.y+a.z*b.z;
        public static Vector3 operator -(Vector3 a, Vector3 b) => new Vector3(a.x-b.x,a.y-b.y,a.z-b.z);
        public static Vector3 operator -(Vector3 a) => new Vector3(-a.x,-a.y,-a.z);
        public static Vector3 operator +(Vector3 a, Vector3 b) => a - (-b);
        public static Vector3 operator *(Vector3 a, float s) => new Vector3(a.x*s,a.y*s,a.z*s);
        public static float Distance(Vector3 a, Vector3 b) => (float)Math.Sqrt((a-b).sqrMagnitude);
        public void Normalize() { this = this * (1 / (float)Math.Sqrt(sqrMagnitude)); }
    }
    public static class Debug
    {
        public static void LogException(Exception e) { }
        public static void LogWarning(string s) { }
    }
}

namespace ColossalFramework
{
    public static class Singleton<T> { [ThreadStatic] public static T instance; }
}
public class ModSettings
{
    public static ModSettings PerimeterRoadName = new ModSettings(), InteriorRoadName = new ModSettings();
    public static ModSettings CollectorRoadName = new ModSettings();
    public static ModSettings Favorites = new ModSettings();
    public string value;
}
public class PrefabCollection<T>
{
    [ThreadStatic] public static T[] Assets;
    public static int LoadedCount() => Assets.Length;
    public static T GetLoaded(uint i) => Assets[i];
}
public class ItemClass
{
    public enum Service { Road, Water }
    public enum SubService { None }
    public enum Level { Level1 }
    public enum Zone { None=15, Unzoned=0, ResidentialLow=2, ResidentialHigh, CommercialLow, CommercialHigh, Industrial, Office }
    public Service m_service;
    public Level m_level;
}
public class NetInfo
{
    public string name = "Basic Road";
    public string Title;
    public string GetLocalizedTitle() => Title ?? name;
    public bool m_hasForwardVehicleLanes = true, m_hasBackwardVehicleLanes = true;
    public RoadAI m_netAI = new RoadAI();
    public float m_halfWidth = 8;
    public ItemClass m_class = new ItemClass();
}
public class RoadAI
{
    public NetInfo m_bridgeInfo, m_elevatedInfo;
    public bool Overground;
    public bool IsOverground() => Overground;
    public bool IsUnderground() => false;
    public bool m_enableZoning=true;
    public int MaintenancePerCell=25, CostPerMeter=100;
    public int GetMaintenanceCost(Vector3 a,Vector3 b)
    {
        if (MaintenancePerCell<0) throw new InvalidOperationException();
        return MaintenancePerCell*(int)Math.Round(Vector3.Distance(a,b)/8);
    }
    public bool ThrowCost;
    public int GetConstructionCost(Vector3 a, Vector3 b, float start, float end)
    {
        if (ThrowCost) throw new InvalidOperationException();
        return (int)Math.Round(Vector3.Distance(a,b)*CostPerMeter);
    }
}
public class WaterPipeAI : RoadAI { }
public class SimulationManager
{
    public uint m_currentBuildIndex = 1;
    public int m_randomizer;
    public Action BeforeAction;
    public Action Pending;
    public bool Delay;
    public void AddAction(Action action) { BeforeAction?.Invoke(); if(Delay) Pending+=action; else action(); }
}
public class TerrainManager
{
    public int Samples;
    public float Level, Cliff, RiverLevel;
    public bool NarrowRiver;
    public float SampleRawHeightSmooth(Vector3 v) { Samples++; return Level+(v.x>=60?Cliff:0); }
    public float SampleRawHeightSmoothWithWater(Vector3 v, bool a, float b) => RiverLevel;
    public bool Flooded, WestWater;
    public bool HasWater(Vector2 p) => Flooded || (NarrowRiver && p.x>=18 && p.x<=22) || (WestWater && p.x < -5);
}
public class Array16<T> where T:struct
{
    public T[] m_buffer = new T[128];
    public uint m_size => (uint)m_buffer.Length;
    public uint ItemCount() => (uint)m_buffer.Count(x=>!x.Equals(default(T)))+1;
    public ushort Free()
    {
        for (ushort i=1; i<m_size; i++) if (m_buffer[i].Equals(default(T))) return i;
        return 0;
    }
}
public struct Building
{
    public enum Flags { Created=1 }
    public Flags m_flags;
    public Vector3 m_position;
    public BuildingInfo Info;
}
public class BuildingInfo { public int m_cellWidth, m_cellLength; }
public class BuildingManager { public Array16<Building> m_buildings = new Array16<Building>(); }
namespace ColossalFramework.Math
{
    public struct Quad2 { public Vector2 a,b,c,d; }
}
public class GameAreaManager
{
    public int m_areaCount=1;
    public int[] m_areaGrid=new int[25];
    public float MaxX=10000, LockedAt=float.PositiveInfinity;
    public bool Throw;
    public bool QuadOutOfArea(ColossalFramework.Math.Quad2 quad)
    {
        if(Throw) throw new InvalidOperationException();
        var xs=new[]{quad.a.x,quad.b.x,quad.c.x,quad.d.x};
        return xs.Min() < MinX || xs.Max() > MaxX || (xs.Min()<LockedAt && xs.Max()>LockedAt);
    }
    public float MinX = -10000;

}
public class EconomyManager
{
    public enum Resource { Construction, RefundAmount }
    public int RefundLimit=int.MaxValue;
    public int Balance = 100000, ChargeLimit = int.MaxValue, WaterLimit = int.MaxValue;
    public int FetchCalls;
    public int PeekResource(Resource r,int amount) => Balance>=amount ? amount : 0;
    public int FetchResource(Resource r,int amount,ItemClass ic)
    {
        // 原版接口先查询可用额，扣除请求金额后返回查询结果。限额用来模拟模组部分扣款。
        FetchCalls++;
        int available=PeekResource(r,amount);
        int charged = Math.Min(amount,ic.m_service == ItemClass.Service.Water ? WaterLimit : ChargeLimit);
        Balance -= charged;
        return Math.Min(charged,available);
    }
    public int AddResource(Resource r,int amount,ItemClass.Service s,ItemClass.SubService sub,ItemClass.Level l)
    { int credit=Math.Min(RefundLimit,amount); Balance+=credit; return credit; }
}
public struct ZoneBlock
{
    public const uint COLUMN_COUNT = 4, FLAG_CREATED=1, FLAG_DELETED=2;
    public uint m_buildIndex;
    public ushort m_segment;
    public Vector3 m_position;
    public float m_angle;
    public ulong m_valid,m_shared,m_occupied1,m_occupied2;
    public void CalculateBlock1(ushort id) { m_valid=0x0f0f0f0f; }
    public void CalculateBlock2(ushort id) { }
    public void CalculateBlock3(ushort id) { }
    public ItemClass.Zone GetZone(int x,int z) =>
        (ItemClass.Zone)(((x<2?m_zone1:m_zone2)>>(8*z+4*(x%2)))&15);
    public uint m_flags;
    public int RowCount;
    public ulong m_zone1, m_zone2;
    public bool SetZone(int x,int z,ItemClass.Zone zone) {
        int shift=8*z+4*(x%2);
        ulong value=(ulong)zone<<shift, mask=~(15UL<<shift);
        if (x<2) m_zone1=(m_zone1&mask)|value;
        else m_zone2=(m_zone2&mask)|value;
        return true;
    }
    public void RefreshZoning(ushort id) { }
}
public class ZoneManager { public Array16<ZoneBlock> m_blocks = new Array16<ZoneBlock>(); }
public struct NetNode
{
    public enum Flags { Created=1, Original=4, Middle=32, OnGround=16384, Underground=524288 }
    public byte m_elevation;
    public Flags m_flags;
    public uint m_buildIndex;
    public Vector3 m_position;
    public List<ushort> Links;
    public int CountSegments() => Links.Count;
    public ushort GetSegment(int i) => i<Links.Count?Links[i]:(ushort)0;
}
public class TreeInfo { }
public static class NetTool { [ThreadStatic] public static NetSegment.Flags2 m_zoneGridFlags; }
public struct InstanceID { public ushort NetSegment; }
public class InstanceManager
{
    private readonly Dictionary<ushort,string> names=new Dictionary<ushort,string>();
    public string GetName(InstanceID id) => names.TryGetValue(id.NetSegment,out string name)?name:null;
    public void SetName(InstanceID id,string value) => names[id.NetSegment]=value;
}
public struct NetSegment
{
    public enum Flags { Created=1, Original=4, Invert=16, CustomName=134217728, YieldStart=1073741824, YieldEnd=int.MinValue }
    public Flags m_flags;
    public uint m_buildIndex, m_modifiedIndex;
    public ushort m_nameSeed;
    public enum Flags2 { ZoneNone=32, ZoneLeft=64, ZoneRight=128, ZoneBoth=192, BollardEnterStart=2 }
    public TreeInfo TreeInfo;
    public byte m_condition,m_wetness;
    public Flags2 m_flags2;
    public NetInfo Info;
    public Vector3 m_startDirection, m_endDirection;
    public ushort m_startNode, m_endNode, m_blockStartLeft, m_blockEndLeft, m_blockStartRight, m_blockEndRight;
    public static void CalculateMiddlePoints(Vector3 a,Vector3 start,Vector3 d,Vector3 end,
        bool smoothStart,bool smoothEnd,out Vector3 b,out Vector3 c)
    {
        float scale=Vector3.Distance(a,d)/3;
        b=a+start*scale;
        c=d+end*scale;
        if (start.z != 0 && start.x != 0)
        {
            b=a+start*(scale*1.25f);
            c=d+end*(scale*1.25f);
        }
    }
}
public class NetManager
{
    public Array16<NetNode> m_nodes = new Array16<NetNode>();
    public Array16<NetSegment> m_segments = new Array16<NetSegment>();
    public Vector3 BlockOrigin=new Vector3(16,0,0);
    public int FailSegment, FailNode, FailRelease, Releases;
    public bool ThrowAfterAllocation;
    public int SegmentAttempts, NodeAttempts;
    public bool CheckLimits() => m_nodes.ItemCount()<m_nodes.m_size && m_segments.ItemCount()<m_segments.m_size;
    public void UpdateSegment(ushort id) { }
    public void UpdateNode(ushort id) { }
    public bool CreateNode(out ushort id,ref int rng,NetInfo info,Vector3 p,uint build)
    {
        id = m_nodes.Free();
        if (++NodeAttempts==FailNode || id==0) { id=0; return false; }
        m_nodes.m_buffer[id]=new NetNode { m_flags=NetNode.Flags.Created,m_position=p,m_buildIndex=build,Links=new List<ushort>() };
        return true;
    }
    public bool CreateSegment(out ushort id,ref int rng,NetInfo info,ushort a,ushort b,Vector3 da,Vector3 db,uint build,uint modified,bool invert)
        => CreateSegment(out id,ref rng,info,null,a,b,da,db,build,modified,invert);
    public bool CreateSegment(out ushort id,ref int rng,NetInfo info,TreeInfo trees,ushort a,ushort b,Vector3 da,Vector3 db,uint build,uint modified,bool invert)
    {
        id=m_segments.Free();
        bool fail=++SegmentAttempts==FailSegment;
        if ((fail && !ThrowAfterAllocation) || id==0 || m_nodes.m_buffer[a].CountSegments()>=8 || m_nodes.m_buffer[b].CountSegments()>=8)
        { id=0; return false; }
        m_nodes.m_buffer[a].Links.Add(id);
        m_nodes.m_buffer[b].Links.Add(id);
        m_segments.m_buffer[id]=new NetSegment { m_flags=NetSegment.Flags.Created|(invert?NetSegment.Flags.Invert:0),
            m_flags2=NetTool.m_zoneGridFlags,TreeInfo=trees,
            m_startNode=a,m_endNode=b,m_startDirection=da,m_endDirection=db,Info=info,m_buildIndex=build,m_modifiedIndex=modified };
        if(NetTool.m_zoneGridFlags==NetSegment.Flags2.ZoneNone)
        {
            if(fail) throw new Exception("模拟路段初始化异常");
            return true;
        }
        var blocks=ColossalFramework.Singleton<ZoneManager>.instance.m_blocks;
        ushort block=blocks.Free();
        blocks.m_buffer[block]=new ZoneBlock { m_flags=1, RowCount=4, m_position=BlockOrigin, m_segment=id,m_buildIndex=build };
        m_segments.m_buffer[id].m_blockStartLeft=block;
        if (fail) throw new Exception("模拟路段初始化异常");
        return true;
    }
    public void ReleaseSegment(ushort id,bool keep)
    {
        if (++Releases == FailRelease) throw new Exception("模拟拆除失败");
        var seg=m_segments.m_buffer[id];
        foreach (var n in new[]{seg.m_startNode,seg.m_endNode})
        {
            m_nodes.m_buffer[n].Links.Remove(id);
            if (!keep && m_nodes.m_buffer[n].CountSegments()==0) ReleaseNode(n);
        }
        ColossalFramework.Singleton<ZoneManager>.instance.m_blocks.m_buffer[seg.m_blockStartLeft]=default(ZoneBlock);
        ColossalFramework.Singleton<InstanceManager>.instance.SetName(new InstanceID { NetSegment=id },null);
        m_segments.m_buffer[id]=default(NetSegment);
    }
    public void ReleaseNode(ushort id)
    {
        if (m_nodes.m_buffer[id].CountSegments()!=0) throw new Exception("节点仍有道路");
        m_nodes.m_buffer[id]=default(NetNode);
    }
}
