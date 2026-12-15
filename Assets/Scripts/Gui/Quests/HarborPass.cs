using UnityEngine;
using UnityEngine.UI;

namespace Gui.Quests
{
    // 206 / Radio. A silent, vector-drawn tracking shot. No timeline or animation assets.
    // World coordinates are measured in 1080-high frames around a fixed optical axis.
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class HarborPass : MaskableGraphic
    {
        private HarborShot _shot;
        private Vector2 _center;
        private float _scale;
        private VertexHelper _mesh;
        private static readonly Color32 Night = C(3,10,22);
        private static readonly Color32 Ink = C(5,15,27);
        private static readonly Color32 Edge = C(71,101,124);
        private static readonly Color32 Skin = C(27,45,62);
        private static readonly Color32 Shade = C(12,27,41);
        private static readonly Color32 Rust = C(162,87,49);
        private static readonly Color32 Copper = C(233,151,85);
        private static Color32 C(byte r,byte g,byte b,byte a=255) => new Color32(r,g,b,a);
        private static Vector2 V(float x,float y) => new Vector2(x,y);

        internal void Seek(HarborShot shot) { _shot=shot; SetVerticesDirty(); }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var area=rectTransform.rect;
            if (area.width<1 || area.height<1) return;
            _mesh=mesh;
            _center=area.center;
            _scale=Mathf.Min(area.height/1080f,area.width/1360f);
            Sky();
            Station(V(1090f-924f*_shot.Station,115f-22f*_shot.Pan));
            Pilot(V(310f-750f*_shot.Pan,-109f+60f*_shot.Pan));
            Foreground(V(620f-2260f*_shot.Near,-46f+80f*_shot.Near));
            _mesh=null;
        }

        private void Sky()
        {
            float dx=24*_shot.Pan;
            Box(V(0,0),4500,1800,Night);
            // Diffuse atmospheric limb and a narrow reflected terminator beneath the orbit.
            for(int k=0;k<11;k++)
                Oval(V(-615-dx,-1570),2220-k*16,1840-k*17,C(30,89,128,(byte)(5+k)),48);
            Oval(V(-615-dx,-1570),2050,1650,C(15,45,69),60);
            Oval(V(-615-dx,-1578),2048,1650,C(8,25,42),60);
            for(int i=0;i<210;i++)
            {
                float x=(i*977%3349)-1660-dx*(1+i%3*.3f);
                float y=(i*2717%1171)-478;
                float size=(i%31==0?3.7f:i%7==0?2.8f:1.75f);
                if(y<0 && x<690) continue;
                Box(V(x,y),size,size,C(192,219,244,(byte)(68+i*137%170)));
                if(i%31==0)
                {
                    Box(V(x,y),12,1,C(160,207,247,125));
                    Box(V(x,y),1,12,C(160,207,247,125));
                }
            }
        }

        private void Station(Vector2 hub)
        {
            // The outer berths are blacked out; structure reads by reflected light alone.
            for(int k=0;k<8;k++)
            {
                float a=k*Mathf.PI*.25f;
                var arm=V(169*Mathf.Cos(a),225*Mathf.Sin(a));
                var near=hub+V(53,11);
                var far=hub+arm;
                Line(near,far,23,Ink);Line(near+V(0,8),far+V(0,8),3,Edge);
                Line(near,far,7,Skin);
            }
            var rear=hub+V(31,2);
            Ring(rear,169,225,37,Ink);
            Ring(rear,169,225,5,C(44,65,82));
            Ring(hub,169,225,33,Skin);
            Ring(hub,183,239,3,Edge);
            Ring(hub,154,210,4,Ink);
            for(int k=0;k<24;k++)
            {
                float a=k*Mathf.PI/12f;
                var n=V(Mathf.Cos(a),Mathf.Sin(a));
                var p=hub+V(169*n.x,225*n.y);
                Line(p-n*15,p+n*16,4,Ink);
                if(k%3!=0) continue;
                var h=p+n*19;
                Box(h,52,36,Ink);Box(h+V(-4,5),42,26,Skin);
                Box(h+V(-4,16),42,3,Edge);Box(h+V(4,5),16,12,Shade);
            }
            // Unpowered arrays and a service truss.
            Line(hub+V(0,9),hub+V(546,-26),32,Ink);
            Line(hub+V(0,20),hub+V(546,-15),3,Edge);
            for(int k=0;k<7;k++)
            {
                var p=hub+V(205+47*k,-5-3*k);
                Line(p+V(0,9),p+V(36,-14),5,Skin);
                Line(p+V(0,-11),p+V(36,7),5,Skin);
            }
            for(int j=0;j<2;j++)
            {
                var p=hub+V(359+116*j,-19-7*j);
                Line(p-V(0,118),p+V(0,126),14,Shade);
                for(int k=0;k<2;k++)
                {
                    var tile=p+V(0,k==0?90:-90);
                    Box(tile,98,135,Ink);Box(tile,92,129,C(18,43,66));
                    for(int i=0;i<4;i++) Box(tile+V(-34+22*i,0),2,129,C(36,61,83));
                    for(int i=0;i<5;i++) Box(tile+V(0,-49+24*i),92,2,Ink);
                    Box(tile+V(0,64),92,3,Edge);
                }
            }
            // Pressurised spine, dark window runs, a single open approach channel.
            var nose=hub+V(-110,3);
            Box(hub+V(-145,0),367,108,Ink);
            Box(hub+V(-146,19),356,57,Skin);
            Box(hub+V(-145,48),358,4,Edge);
            Box(hub+V(-145,-28),358,24,Shade);
            for(int k=0;k<11;k++)
            {
                Box(hub+V(-284+k*26,11),17,9,Ink);
                Box(hub+V(-284+k*26,-23),17,9,Ink);
                if(k%4==0) Box(hub+V(-296+k*26,1),5,105,Ink);
            }
            Box(nose+V(-58,65),88,37,Shade);Box(nose+V(-58,82),89,5,Edge);
            Box(nose+V(-65,68),44,7,Ink);
            var tip=hub+V(-328,0);
            Oval(tip,43,59,Shade,24);Oval(tip+V(-4,2),37,52,Edge,24);
            Oval(tip+V(-8,0),35,48,Ink,24);Oval(tip+V(-5,1),21,34,C(3,9,16),20);
            Box(tip+V(4,-46),21,6,Rust);
            var mast=hub+V(-188,180);
            Line(mast-V(0,122),mast,5,Edge);Line(mast-V(43,100),mast-V(0,45),4,Shade);
            Line(mast+V(22,-100),mast-V(0,65),4,Skin);Box(mast-V(0,11),18,22,Skin);
            Box(mast,17,5,Rust);
            float b=_shot.Beacon;
            if (b>.005f)
            {
                // One unhurried contact. No repeated flashing or strobe.
                for(int i=0;i<6;i++) Oval(mast,94-i*14,94-i*14,
                    C(255,155,74,(byte)(b*(10+5*i))),22);
                Box(mast,155,3,C(255,166,83,(byte)(145*b)));
                Box(mast,23,13,C(255,234,185,(byte)(255*b)));
                float sweep=_shot.Scan;
                if (sweep>0 && sweep<1)
                {
                    float x=hub.x-338+440*sweep;
                    Box(V(x,hub.y+5),2,94,C(124,207,229,(byte)(100*4*sweep*(1-sweep))));
                }
            }
        }

        private void Pilot(Vector2 p)
        {
            Quad(p+V(-34,0),p+V(-6,10),p+V(28,7),p+V(28,-7),Shade);
            Line(p+V(-28,3),p+V(-6,11),3,C(170,189,196));
            Box(p+V(-8,8),13,6,Edge);
            Box(p+V(14,13),17,8,Skin);
            Box(p+V(14,-9),17,8,Skin);
            Box(p+V(27,0),7,12,C(105,155,184));
            Box(p+V(34,0),11,6,C(183,227,244,163));
            Box(p+V(5,8),7,5,Copper);
        }

        private void Foreground(Vector2 p)
        {
            if(p.x < -1550) return;
            // A snapped buoy slides right to left. The camera never crosses the hull.
            var a=p+V(-278,-760);var b=p+V(272,780);
            Line(a,b,158,C(2,7,14));Line(a+V(-62,0),b+V(-62,0),11,C(24,46,61));
            Line(a+V(66,0),b+V(66,0),7,Skin);
            for(int i=-3;i<=3;i++)
            {
                var q=p+V(57*i,160*i);
                Line(q+V(-61,-26),q+V(88,62),26,Ink);
                Line(q+V(-66,-20),q+V(84,68),4,Skin);
            }
            var casing=p+V(28,78);
            Quad(casing+V(-192,-99),casing+V(-150,123),casing+V(161,80),casing+V(148,-107),Ink);
            Line(casing+V(-150,121),casing+V(159,78),6,Edge);
            Box(casing+V(-78,0),171,114,Shade);
            Box(casing+V(-78,3),143,87,Night);
            for(int i=0;i<5;i++) Line(casing+V(-117+i*21,-38),casing+V(-100+i*21,38),5,Skin);
            Line(casing+V(74,86),casing+V(133,78),16,Rust);
            Line(casing+V(-178,-108),casing+V(-213,-173),8,Skin);
            Line(casing+V(-213,-173),casing+V(-250,-164),5,Skin);
            Line(casing+V(-146,-102),casing+V(-169,-153),6,Skin);
        }

        private void Box(Vector2 p,float w,float h,Color32 color)
        {
            var x=V(w*.5f,0);var y=V(0,h*.5f);
            Quad(p-x-y,p-x+y,p+x+y,p+x-y,color);
        }
        private void Line(Vector2 a,Vector2 b,float width,Color32 color)
        {
            var v=b-a;
            var n=V(-v.y,v.x).normalized*(width*.5f);
            Quad(a-n,a+n,b+n,b-n,color);
        }
        private void Ring(Vector2 p,float w,float h,float thickness,Color32 color)
        {
            var previous=p+V(w,0);
            for(int i=1;i<=64;i++)
            {
                float angle=i*Mathf.PI/32f;
                var next=p+V(w*Mathf.Cos(angle),h*Mathf.Sin(angle));
                Line(previous,next,thickness,color); previous=next;
            }
        }
        private void Oval(Vector2 p,float w,float h,Color32 color,int steps)
        {
            int start=_mesh.currentVertCount;
            Vertex(p,color);
            for(int i=0;i<steps;i++)
            {
                float angle=-2*i*Mathf.PI/steps;
                Vertex(p+V(w*Mathf.Cos(angle),h*Mathf.Sin(angle)),color);
            }
            for(int i=0;i<steps;i++) _mesh.AddTriangle(start,start+i+1,start+1+(i+1)%steps);
        }
        private void Quad(Vector2 a,Vector2 b,Vector2 c,Vector2 d,Color32 color)
        {
            int at=_mesh.currentVertCount;
            Vertex(a,color); Vertex(b,color); Vertex(c,color); Vertex(d,color);
            _mesh.AddTriangle(at,at+1,at+2);
            _mesh.AddTriangle(at,at+2,at+3);
        }
        private void Vertex(Vector2 point,Color32 color) =>
            _mesh.AddVert(_center + point*_scale,color,Vector2.zero);
    }
}
