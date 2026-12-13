using System.Linq;
using GridRoadBuilder.Core;
using GridRoadBuilder.Game;
using UnityEngine;
using Xunit;

namespace GridRoadBuilder.Tests.Simulation
{
    public partial class ConstructionTests
    {
        private ushort Point(float x,float z,float y=0)
        {
            net.CreateNode(out ushort node,ref sim.m_randomizer,road,new Vector3(x,y,z),sim.m_currentBuildIndex++);
            return node;
        }
        private ushort Edge(ushort a,ushort b,bool curved=false)
        {
            var dir=net.m_nodes.m_buffer[b].m_position-net.m_nodes.m_buffer[a].m_position;
            dir.Normalize();
            net.CreateSegment(out ushort id,ref sim.m_randomizer,road,a,b,
                curved?new Vector3(.8f,0,-.6f):dir,curved?new Vector3(-.8f,0,-.6f):-dir,
                sim.m_currentBuildIndex++,0,false);
            return id;
        }
        private ushort[] Ring(float offset=0,float size=160,bool curved=false)
        {
            var nodes=new[]{Point(offset,offset),Point(offset+size,offset),Point(offset+size,offset+size),Point(offset,offset+size)};
            for(int i=0;i<4;i++) Edge(nodes[i],nodes[(i+1)%4],curved&&i==0);
            return nodes;
        }
        private GridCollisionChecker Snapshot()
        {
            var checker=new GridCollisionChecker();
            checker.RefreshSnapshot();
            return checker;
        }

        [Fact]
        public void FillCreatesFourRealJunctionsAndRestoresOriginalNetwork()
        {
            Ring();
            var checker=Snapshot();
            var area=checker.EnclosureAt(new Vec2(64,64));
            Assert.Null(area.Error);
            var grid=area.Fill(PolygonSpec,0);
            var preview=checker.Validate(grid,road,road,false,true);
            Assert.False(preview.HasConflicts,preview.SummaryText);
            Assert.Equal(4,preview.ReusedRoads.Count);
            Assert.Equal(4,preview.SplitJunctionCount);
            Assert.Equal(32000,preview.EstimatedCost);
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.Office,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            Assert.Equal(4,net.m_nodes.m_buffer.Count(n=>n.Links!=null&&n.CountSegments()==3));
            Assert.Equal(68000,economy.Balance);
            Assert.True(Undo());
            Assert.Equal(5u,net.m_nodes.ItemCount());
            Assert.Equal(5u,net.m_segments.ItemCount());
            Assert.Equal(100000,economy.Balance);
        }

        [Fact]
        public void PickOnlyClickedFaceAndFollowCurvedBoundary()
        {
            var corners=Ring(curved:true);
            ushort e=Point(320,0),f=Point(320,160);
            Edge(corners[1],e); Edge(e,f); Edge(f,corners[2]);
            var checker=Snapshot();
            var left=checker.EnclosureAt(new Vec2(60,60));
            Assert.Null(left.Error);
            Assert.True(left.Points.Length>4);
            var right=checker.EnclosureAt(new Vec2(240,80));
            Assert.Null(right.Error);
            Assert.Equal(4,right.Points.Length);
            Assert.False(right.Fill(PolygonSpec,0).Contains(new Vec2(120,80)));
            var grid=left.Fill(PolygonSpec,0);
            var preview=checker.Validate(grid,road,road,false,true);
            Assert.True(preview.SplitJunctionCount>=3,preview.SummaryText);
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public void FillAndUndoAngledOrCurvedRegion(bool curved)
        {
            if (curved) Ring(curved:true);
            else
            {
                var a=Point(0,0); var b=Point(128,96); var c=Point(32,224); var d=Point(-96,128);
                Edge(a,b); Edge(b,c); Edge(c,d); Edge(d,a);
            }
            var checker=Snapshot();
            var face=checker.EnclosureAt(new Vec2(40,96));
            Assert.Null(face.Error);
            var grid=face.Fill(PolygonSpec,face.Angle);
            var preview=checker.Validate(grid,road,road,false,true);
            Assert.False(preview.HasConflicts,preview.SummaryText);
            Assert.Equal(4,preview.SplitJunctionCount);
            bool built=false;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,false,history,(ok,msg)=>built=ok);
            Assert.True(built);
            Assert.True(Undo());
            Assert.Equal(5u,net.m_segments.ItemCount());
            Assert.Equal(100000,economy.Balance);
        }

        [Fact]
        public void OpenOrElevatedEdgesCannotCloseFace()
        {
            var a=Point(0,0); var b=Point(160,0); var c=Point(160,160); var d=Point(0,160);
            Edge(a,b); Edge(b,c); Edge(c,d);
            Assert.Contains("封闭",Snapshot().EnclosureAt(new Vec2(80,80)).Error);
            Edge(Point(0,160,20),Point(0,0,20));
            Assert.Contains("高架",Snapshot().EnclosureAt(new Vec2(80,80)).Error);
        }

        [Fact]
        public void ChooseInnermostAndRejectAreaWithUnresolvedHole()
        {
            Ring(0,480);
            Ring(80,240);
            var checker=Snapshot();
            var inner=checker.EnclosureAt(new Vec2(120,120));
            Assert.Null(inner.Error);
            Assert.Contains("嵌套",inner.Note);
            Assert.Equal(240,inner.Fill(PolygonSpec,0).LengthMeters,2);
            Assert.Contains("嵌套",checker.EnclosureAt(new Vec2(40,40)).Error);
        }

        [Fact]
        public void ChangedBoundaryCannotBuildEvenWhenSkippingConflicts()
        {
            Ring();
            var checker=Snapshot();
            var grid=checker.EnclosureAt(new Vec2(80,80)).Fill(PolygonSpec,0);
            var preview=checker.Validate(grid,road,road,false,true);
            net.ReleaseSegment(2,true);
            bool built=true;
            GridRoadBuilderExecutor.BuildGridAsync(grid,preview,road,road,GridZoneMode.None,true,history,(ok,msg)=>built=ok);
            Assert.False(built);
            Assert.Equal(100000,economy.Balance);
            Assert.Equal(4u,net.m_segments.ItemCount());
            Assert.Equal(0,history.Count);
        }
    }
}
