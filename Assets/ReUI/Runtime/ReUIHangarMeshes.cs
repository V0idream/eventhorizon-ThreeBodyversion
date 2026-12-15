using System.Collections.Generic;
using UnityEngine;

namespace ReUI
{
    // +Z bow, +Y dorsal. The approved opening shot is the visual guide.
    // Twin annuli, five drives, transverse spars and segmented ivory spine.
    // Pieces are combined at startup; the runtime never creates a per-panel object.
    internal static class ReUIHangarMeshes
    {
        const float Tau = 6.28318530718f;
        static readonly Color Ice = new(.76f,.97f,1f,0f);
        static readonly Color Blue = new(.12f,.69f,1f,0f);
        static readonly Color Port = new(1f,.44f,.21f,0f);
        static readonly Color Pearl = new(.84f,.855f,.87f);
        static readonly Color Alloy = new(.65f,.71f,.77f);
        static readonly Color Steel = new(.39f,.48f,.56f);
        static readonly Color Iron = new(.19f,.25f,.32f);
        static readonly Color Core = new(.085f,.125f,.18f);

        // Alpha encodes surface response; zero is reserved for very small lamps.
        static readonly Color Armor = new(.62f,.68f,.72f,.76f);
        static readonly Color Brushed = new(.36f,.43f,.49f,.54f);
        static readonly Color Titanium = new(.79f,.81f,.81f,.28f);
        static readonly Color Nacelle = new(.225f,.29f,.34f,.80f);
        static readonly Color Glass = new(.081f,.20f,.28f,.15f);
        static readonly Color Seal = new(.083f,.11f,.135f,.87f);
        static readonly Color Brass = new(.59f,.39f,.24f,.59f);
        static readonly Color ShellPearl = new(.79f,.81f,.82f,.52f);
        static readonly Color ShellAlloy = new(.56f,.63f,.685f,.64f);
        static readonly Color ShellSteel = new(.36f,.44f,.48f,.73f);
        static readonly Color Nav = new(1f,.723f,.402f,0f);
        static readonly Color Flux = new(.288f,.728f,.949f,0f);

        internal sealed class Shape
        {
            internal readonly List<Vector3> P;
            internal readonly List<Vector3> N;
            internal readonly List<Vector2> UV;
            internal readonly List<Color32> C;
            internal readonly List<int> I;

            // Measured shape sizes, not limits. Future geometry changes can still
            // grow each stream. Avoid repeatedly copying five expanding buffers.
            internal Shape(int vertices = 0, int indices = 0)
            {
                P = new List<Vector3>(vertices);
                N = new List<Vector3>(vertices);
                UV = new List<Vector2>(vertices);
                C = new List<Color32>(vertices);
                I = new List<int>(indices);
            }

            // Two contiguous vertex ranges: rotating wheel modules and
            // spokes. The keel, bridge, fixed bearing supports and drives
            // remain untagged. No per-frame mesh copies or CPU deformation.
            private int _rear=-1,_front=-1,_fixed=-1;
            internal void BeginWheel(bool front)
            {
                if(front) _front=P.Count;
                else _rear=P.Count;
            }
            internal void EndWheels() => _fixed=P.Count;

            internal Mesh Bake(string name, byte[] daylight=null, int index=0)
            {
                var mesh = new Mesh { name = name, hideFlags = HideFlags.DontSave };
                mesh.SetVertices(P); mesh.SetNormals(N); mesh.SetColors(C);
                mesh.SetUVs(0, UV);
                if(_rear>=0 && _front>_rear && _fixed>_front && _fixed<=P.Count)
                {
                    var wheel=new Vector2[P.Count];
                    for(int i=_rear;i<_front;i++) wheel[i]=Vector2.right;
                    for(int i=_front;i<_fixed;i++) wheel[i]=Vector2.up;
                    mesh.SetUVs(3,wheel);
                }
                else if(index>=3 && index<=5)
                {
                    // Unity may supply nonzero values when a shader declares a
                    // missing stream. Make all three escort meshes unambiguously
                    // stationary; no dependency on transfer data being present.
                    mesh.SetUVs(3,new Vector2[P.Count]);
                }
                if (daylight!=null && index>=0 && index<6 && daylight.Length>=28)
                {
                    int start=28;
                    for (int j=0;j<index;j++) start+=8*System.BitConverter.ToInt32(daylight,4+j*4);
                    int count=System.BitConverter.ToInt32(daylight,4+index*4);
                    if (P.Count==count && start>=28 && count<65536 && start<=daylight.Length-count*8)
                    {
                        var incident=new Vector4[count]; var environment=new Vector4[count];
                        const float k=1f/255f;
                        for (int i=0;i<count;i++)
                        {
                            int at=start+i*8;
                            // Irradiance is stored as sqrt(E); decode BEFORE interpolation.
                            float r=daylight[at]*k,g=daylight[at+1]*k,b=daylight[at+2]*k;
                            incident[i]=new Vector4(r*r,g*g,b*b,daylight[at+3]*k);
                            r=daylight[at+5]*k;g=daylight[at+6]*k;b=daylight[at+7]*k;
                            environment[i]=new Vector4(r*r,g*g,b*b,daylight[at+4]*k);
                        }
                        mesh.SetUVs(1,incident); mesh.SetUVs(2,environment);
                    }
                }
                mesh.SetTriangles(I, 0, true);
                mesh.UploadMeshData(true);
                return mesh;
            }

            internal void V(Vector3 p, Vector3 n, float u, float v, Color c)
            {
                P.Add(p); N.Add(n); UV.Add(new Vector2(u,v)); C.Add(c);
            }

            internal void Face(int a, int b, int c, int d)
            {
                I.Add(a); I.Add(b); I.Add(c);
                I.Add(a); I.Add(c); I.Add(d);
            }

            internal void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
            {
                var n = Vector3.Cross(b-a,d-a).normalized;
                float x = (b-a).magnitude, y = (d-a).magnitude;
                int k = P.Count;
                V(a,n,0,0,color); V(b,n,x,0,color); V(c,n,x,y,color); V(d,n,0,y,color);
                Face(k,k+1,k+2,k+3);
            }

            void Cap(Vector3 center, Vector3 a, Vector3 b, Vector3 normal, Color color)
            {
                int k = P.Count;
                V(center,normal,0,0,color); V(a,normal,1,0,color); V(b,normal,0,1,color);
                I.Add(k); I.Add(k+1); I.Add(k+2);
            }

            internal void Tube(float x,float y,float z0,float z1,float r0,float r1,
                float squash,Color color,int sides=10,bool lids=true)
            {
                Vector3 a=new(x,y,z0), b=new(x,y,z1);
                for (int j=0;j<sides;j++)
                {
                    float u=(j+.5f)*Tau/sides, v=(j+1.5f)*Tau/sides;
                    Vector3 d=new(Mathf.Cos(u),Mathf.Sin(u)*squash,0);
                    Vector3 e=new(Mathf.Cos(v),Mathf.Sin(v)*squash,0);
                    Quad(a+d*r0,a+e*r0,b+e*r1,b+d*r1,color);
                    if (!lids) continue;
                    Cap(a,a+e*r0,a+d*r0,Vector3.back,color);
                    Cap(b,b+d*r1,b+e*r1,Vector3.forward,color);
                }
            }

            // Round cladding and engine surfaces use analytic vertex normals.
            // Cap, panel seam, and adjoining detail pieces retain their own
            // vertices so lighting never melts a bulkhead into a turning hull.
            internal void TubeSmooth(float x,float y,float z0,float z1,float r0,float r1,
                float squash,Color color,int sides=24,bool lids=true)
            {
                Vector3 centerA=new Vector3(x,y,z0),centerB=new Vector3(x,y,z1);
                float slope=(r0-r1)/Mathf.Max(.0001f,z1-z0);
                float around=Tau*.5f*(r0+r1);
                int first=P.Count;
                for(int j=0;j<=sides;j++)
                {
                    float t=j/(float)sides, angle=(j+.5f)*Tau/sides;
                    float cx=Mathf.Cos(angle), sy=Mathf.Sin(angle);
                    Vector3 axis=new Vector3(cx,sy*squash,0);
                    Vector3 normal=new Vector3(cx,sy/squash,slope).normalized;
                    this.V(centerA+axis*r0,normal,around*t,0,color);
                    this.V(centerB+axis*r1,normal,around*t,z1-z0,color);
                }
                for(int j=0;j<sides;j++)
                {
                    int k=first+j*2;
                    Face(k,k+2,k+3,k+1);
                    if(!lids) continue;
                    Cap(centerA,P[k+2],P[k],Vector3.back,color);
                    Cap(centerB,P[k+1],P[k+3],Vector3.forward,color);
                }
            }

            internal void SmoothRing(float inner,float outer,float center,float thick,float bevel,
                Color color,int sides)
            {
                // Eight rounded transitions around the section, straight
                // machined faces between them. Smooth angular and sectional
                // normals for the lip, with separate hard surface panel meshes.
                const int n=16;
                float low=center-thick*.5f,high=center+thick*.5f;
                float b=Mathf.Min(bevel,Mathf.Min(thick,outer-inner)*.36f);
                float[] rr=new float[n],zz=new float[n],nr=new float[n],nz=new float[n];
                for(int corner=0;corner<4;corner++)
                {
                    float R=corner<2?outer-b:inner+b;
                    float Z=(corner==1||corner==2)?high-b:low+b;
                    for(int q=0;q<4;q++)
                    {
                        int k=4*corner+q;
                        float a=(-1f+corner+q/3f)*Tau*.25f;
                        nr[k]=Mathf.Cos(a); nz[k]=Mathf.Sin(a);
                        rr[k]=R+b*nr[k]; zz[k]=Z+b*nz[k];
                    }
                }
                int first=P.Count;
                for(int j=0;j<=sides;j++)
                {
                    float angle=Tau*j/sides;
                    Vector3 axis=new Vector3(Mathf.Cos(angle),Mathf.Sin(angle),0);
                    for(int k=0;k<n;k++)
                    {
                        Vector3 p=axis*rr[k]+Vector3.forward*zz[k];
                        Vector3 normal=axis*nr[k]+Vector3.forward*nz[k];
                        this.V(p,normal,angle*rr[k],k*.09f,color);
                    }
                }
                for(int j=0;j<sides;j++)
                    for(int k=0;k<n;k++)
                    {
                        int a=first+n*j+k,bn=first+n*j+(k+1)%n;
                        Face(a,a+n,bn+n,bn);
                    }
            }

            internal void InsetNozzle(float x,float y,float z,float r,float squash,int sides)
            {
                // Beveled outer cup, open dark throat and a recessed emissive
                // burn surface. None of the exhaust shapes move the actual hull.
                TubeSmooth(x,y,z,z+.17f,r*.96f,r*1.12f,squash,Titanium,sides,false);
                TubeSmooth(x,y,z+.031f,z+.15f,r*.65f,r*.54f,squash,Nacelle,sides,true);
                TubeSmooth(x,y,z+.013f,z+.018f,r*.46f,r*.46f,squash,Ice,sides,true);
                Vector3 center=new Vector3(x,y,z);
                for (int j=0;j<sides;j++)
                {
                    float a=(j+.5f)*Tau/sides,b=(j+1.5f)*Tau/sides;
                    Vector3 q=new Vector3(Mathf.Cos(a),Mathf.Sin(a)*squash,0);
                    Vector3 k=new Vector3(Mathf.Cos(b),Mathf.Sin(b)*squash,0);
                    Quad(center+q*r*.96f,center+q*r*.68f,center+k*r*.68f,center+k*r*.96f,Brushed);
                    Quad(center+q*r*.68f,center+Vector3.forward*.050f+q*r*.61f,
                        center+Vector3.forward*.050f+k*r*.61f,center+k*r*.68f,Nacelle);
                }
            }

            internal void Rail(Vector3 a,Vector3 b,float width,float depth,Color color)
            {
                var axis=(b-a).normalized;
                var u=Vector3.Cross(axis, Mathf.Abs(axis.y)>.9f ? Vector3.right:Vector3.up).normalized*(width*.5f);
                var v=Vector3.Cross(axis,u).normalized*(depth*.5f);
                Quad(a-u-v,a+u-v,b+u-v,b-u-v,color);
                Quad(a+u-v,a+u+v,b+u+v,b+u-v,color);
                Quad(a+u+v,a-u+v,b-u+v,b+u+v,color);
                Quad(a-u+v,a-u-v,b-u-v,b-u+v,color);
                Quad(a-u-v,a-u+v,a+u+v,a+u-v,color);
                Quad(b-u-v,b+u-v,b+u+v,b-u+v,color);
            }
            internal void Box(float x,float y,float z,float w,float h,float length,Color color) =>
                Rail(new Vector3(x,y,z-length*.5f),new Vector3(x,y,z+length*.5f),w,h,color);

            // Chamfered plate. Face normals are local; no camera-facing ship quads.
            internal void BevelBox(float x,float y,float z,float w,float h,float len,
                float chamfer,Color color)
            {
                var v=new Vector3(x,y,z-len*.5f);
                float a=w*.5f,b=h*.5f,c=Mathf.Min(chamfer,Mathf.Min(a,b)*.70f);
                Vector3 d=Vector3.forward*len;
                Vector3[] section={
                    new(-a+c,-b,0),new(a-c,-b,0),new(a,-b+c,0),new(a,b-c,0),
                    new(a-c,b,0),new(-a+c,b,0),new(-a,b-c,0),new(-a,-b+c,0)
                };
                for(int i=0;i<8;i++)
                {
                    Vector3 p=v+section[i],q=v+section[(i+1)&7];
                    Quad(p,q,q+d,p+d,color);
                    Cap(v,q,p,Vector3.back,color);
                    Cap(v+d,p+d,q+d,Vector3.forward,color);
                }
            }

            internal void Exhaust(float x,float y,float z,float girth,float length)
            {
                Vector3 p=new(x,y,z); int k=P.Count;
                var c=new Color(.14f,.59f,1,1);
                for(int i=0;i<2;i++)
                {
                    var side=i==0 ? Vector3.right : Vector3.up;
                    var tail=p-Vector3.forward*length;
                    V(p-side*girth,Vector3.zero,-1,0,c); V(p+side*girth,Vector3.zero,1,0,c);
                    V(tail+side*(girth*.46f),Vector3.zero,1,1,c); V(tail-side*(girth*.46f),Vector3.zero,-1,1,c);
                    Face(k,k+1,k+2,k+3);k+=4;
                }
                float q=girth*1.89f;
                V(p,new Vector3(-q,-q,0),-1,-3,c);V(p,new Vector3(q,-q,0),1,-3,c);
                V(p,new Vector3(q,q,0),1,-1,c);V(p,new Vector3(-q,q,0),-1,-1,c);
                Face(k,k+1,k+2,k+3);
            }
            // A real orthogonal plate, not a decal. R,T,F form a right handed basis.
            // Half extents are kept explicit here: even edge-on plates have thickness.
            internal void Panel(Vector3 p,Vector3 r,Vector3 t,Vector3 f,Color color)
            {
                Quad(p-r-t-f,p-r+t-f,p+r+t-f,p+r-t-f,color);
                Quad(p-r-t+f,p+r-t+f,p+r+t+f,p-r+t+f,color);
                Quad(p-r-t-f,p+r-t-f,p+r-t+f,p-r-t+f,color);
                Quad(p-r+t-f,p-r+t+f,p+r+t+f,p+r+t-f,color);
                Quad(p-r-t-f,p-r-t+f,p-r+t+f,p-r+t-f,color);
                Quad(p+r-t-f,p+r+t-f,p+r+t+f,p+r-t+f,color);
            }

            internal void Radial(Vector3 p,Vector3 r,Vector3 t,float h,float w,float z,Color color)
            {
                Panel(p,r*(h*.5f),t*(w*.5f),Vector3.forward*(z*.5f),color);
            }

            internal void Crown(float z,float radius,float depth,float index,bool detail)
            {
                int n=detail?36:24;
                SmoothRing(radius-.177f,radius+.117f,z,depth,.044f,Seal,detail?72:48);
                SmoothRing(radius-.176f,radius-.092f,z+.013f,depth+.034f,.016f,Brushed,detail?64:40);
                float run=Tau*radius/n;
                for(int j=0;j<n;j++)
                {
                    float a=Tau*j/n+index;
                    Vector3 r=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                    Vector3 t=new Vector3(-r.y,r.x,0);
                    Vector3 p=r*radius+Vector3.forward*z;
                    Color shell=j%12==2?Brass:j%9==0?Brushed:j%4==0?Steel:ShellPearl;
                    Radial(p+r*.136f,r,t,.093f,run*.974f,depth*.89f,shell);
                    Radial(p-r*.169f,r,t,.051f,run*.813f,depth*.84f,Iron);
                    for(int side=-1;side<=1;side+=2)
                    {
                        Vector3 q=p+Vector3.forward*(side*(depth*.5f+.022f));
                        Radial(q,r,t,.315f,run*.924f,.056f,j%6==1?Titanium:Brushed);
                        if(detail)Radial(q+Vector3.forward*(side*.033f),r,t,.214f,run*.782f,.016f,Core);
                        Radial(q+Vector3.forward*(side*.044f)-r*.051f,r,t,.023f,run*.635f,.013f,j%9==0?Nav:Flux);
                    }
                    if(detail)
                    {
                        for(int b=-1;b<=1;b++)
                        {
                            Vector3 q=p+r*.194f+Vector3.forward*(b*depth*.257f);
                            Radial(q,r,t,.044f,run*.739f,depth*.211f,b==0?Nacelle:j%4==2?Brushed:b==1?ShellPearl:Armor);
                        }
                        if(j%3==0)
                        {
                            Radial(p+r*.234f,r,t,.059f,run*.52f,depth*.45f,Nacelle);
                            Radial(p+r*.267f,r,t,.009f,run*.14f,.027f,Nav);
                        }
                    }
                }
                for(int k=0;k<8;k++)
                {
                    float a=Tau*k/8+index+.06f;
                    Vector3 r=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                    Vector3 p=Vector3.forward*z;
                    Rail(p+r*.54f-Vector3.forward*.24f,p+r*(radius-.15f),.128f,.134f,Brushed);
                    Rail(p+r*.66f+Vector3.forward*.18f,p+r*(radius-.15f),.081f,.064f,Armor);
                    if(detail)
                        Rail(p+r*.66f-Vector3.forward*.317f,p+r*(radius-.185f)-Vector3.forward*.091f,.017f,.023f,k%2==0?Brass:Titanium);
                }
            }

            internal void DriveCell(float x,float y,float z,float r,int id,bool detail)
            {
                // Each drive has a ceramic exit collar, a dark throat, a bright core,
                // a wrapped cooling jacket and duller longitudinal service panels.
                int s=detail?24:14;
                Vector3 origin=new Vector3(x,y,z);
                TubeSmooth(x,y,z+.115f,z+.54f,r*.857f,r,1,Brushed,s,false);
                TubeSmooth(x,y,z+.53f,z+2.05f,r,r*.952f,1,Core,s,true);
                TubeSmooth(x,y,z+2.047f,z+2.69f,r*.952f,r*.574f,1,ShellSteel,s,true);
                TubeSmooth(x,y,z+2.68f,z+3.47f,r*.58f,r*.24f,1,Nacelle,s,true);
                InsetNozzle(x,y,z,r*.814f,1,s);
                for(int j=0;j<(detail?3:1);j++)
                {
                    float f=z+.139f+j*.129f;
                    TubeSmooth(x,y,f,f+.037f,r*(.921f+j*.043f),r*(.926f+j*.043f),1,j==0?Alloy:j==1?Seal:Brushed,s,false);
                }
                int nr=detail?10:8;
                for(int j=0;j<nr;j++)
                {
                    float a=Tau*(j+.5f)/nr;
                    Vector3 n=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                    Vector3 t=new Vector3(-n.y,n.x,0);
                    if(detail)
                    {
                        Radial(origin+n*(r*.832f)+Vector3.forward*.078f,n,t,r*.094f,r*.191f,.173f,j%2==0?Brushed:Armor);
                        Radial(origin+n*(r*.692f)-Vector3.forward*.006f,n,t,.022f,r*.121f,.019f,Flux);
                    }
                    int bays=detail?4:2;
                    for(int k=0;k<bays;k++)
                    {
                        float l=1.52f/bays;
                        Vector3 p=origin+n*(r*(.971f-.011f*k))+Vector3.forward*(.517f+(k+.5f)*l);
                        int key=(j*11+k*3+id*5)%13;
                        Radial(p,n,t,.079f,r*(detail ? .539f : .658f),l*.922f,key==2?Armor:key==7?ShellAlloy:key%3==0?Nacelle:ShellSteel);
                        if(detail)
                        {
                            Radial(p+n*.048f,n,t,.019f,r*.097f,l*.642f,key==6?Brass:Seal);
                            if(key%3==1)Radial(p+n*.054f+t*(r*.131f),n,t,.015f,.018f,l*.37f,key>7?Nav:Flux);
                        }
                    }
                }
            }
        }

        internal static Shape Flagship(bool detail=true)
        {
            var m=new Shape(detail ? 63176 : 21792, detail ? 115692 : 45564);
            // Twin annuli and a long tapered prow follow the silhouette in the
            // approved evacuation shot. Only the two drums rotate about local Z.
            m.TubeSmooth(0,0,-4.91f,-3.86f,.60f,.817f,.827f,Nacelle,28);
            m.TubeSmooth(0,0,-3.856f,-1.34f,.814f,.765f,.83f,Core,28);
            m.TubeSmooth(0,0,-1.33f,1.44f,.762f,.642f,.83f,Iron,28);
            m.TubeSmooth(0,0,1.43f,3.58f,.644f,.508f,.833f,Nacelle,28);
            m.TubeSmooth(0,0,3.58f,5.51f,.51f,.201f,.85f,Iron,28);
            m.TubeSmooth(0,0,5.50f,6.13f,.202f,.047f,.85f,ShellAlloy,22);
            m.BeginWheel(false);
            m.Crown(-.44f,1.844f,.446f,.148f,detail);
            m.BeginWheel(true);
            m.Crown(1.02f,1.944f,.368f,.267f,detail);
            m.EndWheels();
            for(int j=0;j<8;j++)
            {
                float a=Tau*j/8+.182f;
                Vector3 r=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                Vector3 b=new Vector3(Mathf.Cos(a+.104f),Mathf.Sin(a+.104f),0);
                Vector3 p=r*1.836f-Vector3.forward*.412f;
                Vector3 q=b*1.938f+Vector3.forward*1.025f;
                m.Rail(p,q,.046f,.062f,Brushed);
                if(detail)m.Rail(p+r*.059f,q+b*.059f,.020f,.025f,Brass);
            }
            // A scale hierarchy: long seams split into removable armour, then
            // dark recessed hatches and a few much smaller illuminated cabin ports.
            int rows=detail?12:8;
            for(int j=0;j<rows;j++)
            {
                float a=Tau*(j+.5f)/rows;
                Vector3 r=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                Vector3 t=new Vector3(-r.y,r.x,0);
                for(int k=0;k<(detail?20:10);k++)
                {
                    float len=detail ? .443f : .886f;
                    float z=-3.67f+(k+.5f)*len;
                    float d=z<-1.34f ? .765f+.023f*(-1.34f-z):z<1.44f ? .762f-.043f*(z+1.34f):z<3.58f ? .644f-.063f*(z-1.44f) : .51f-.157f*(z-3.58f);
                    Vector3 p=new Vector3(d*r.x,d*r.y*.83f,z);
                    int key=(j*5+k*13+(j+k)%3)%19;
                    Color tone=k>10?(key==2?Titanium:key==7?Brushed:key%4==0?Armor:ShellPearl):
                        key==5?Titanium:key==15?Nacelle:key%3==0?Armor:key%5==0?Brushed:ShellAlloy;
                    m.Radial(p,r,t,.082f,d*(detail ? .418f : .632f),len*.947f,tone);
                    if(!detail)continue;
                    if(key%3!=0)m.Radial(p+r*.047f,r,t,.019f,d*(key%2==0?.298f:.142f),len*(key%3==1?.756f:.43f),key==7?Brass:key%2==1?ShellSteel:Armor);
                    if(key%4==1)m.Radial(p+r*.058f+t*(d*.143f),r,t,.014f,.019f,.121f,key>8?Flux:Nav);
                }
            }
            for(int side=-1;side<=1;side+=2)
            {
                // Two separated drive booms on each flank; the long strakes
                // follow the taper of the bow rather than floating over it.
                float x=side*.902f;
                m.Rail(new Vector3(side*.39f,.02f,-1.86f),new Vector3(x,0,-3.28f),.54f,.45f,ShellSteel);
                m.Rail(new Vector3(side*.46f,0,-4.14f),new Vector3(x,0,-4.22f),.36f,.71f,Nacelle);
                for(int b=-1;b<=1;b+=2)
                {
                    float y=b*.389f,z=b>0?-5.201f:-4.94f;
                    m.DriveCell(x,y,z,.384f,side+3*b+7,detail);
                    m.Rail(new Vector3(x,y,-2.84f),new Vector3(side*.498f,y*.54f,-1.43f),.179f,.18f,Brushed);
                }
                for(int j=0;j<3;j++)
                {
                    Vector3 p=new Vector3(side*(.67f+j*.118f),.56f,-3.49f-.184f*j);
                    Vector3 q=new Vector3(side*(1.27f+j*.044f),1.035f,-4.31f-.179f*j);
                    m.Rail(p,q,.081f,.123f,j==1?Nacelle:Armor);
                    m.Rail(q,q-Vector3.forward*.486f,.072f,.069f,Brushed);
                    if(j==2)m.Box(q.x,q.y,q.z-.484f,.062f,.063f,.062f,side<0?Port:Flux);
                }
                m.Rail(new Vector3(side*.587f,.114f,1.15f),new Vector3(side*.061f,.038f,5.963f),.065f,.084f,Titanium);
                m.Rail(new Vector3(side*.64f,-.151f,1.3f),new Vector3(side*.164f,-.073f,5.56f),.074f,.12f,Brushed);
                for(int j=0;j<(detail?13:6);j++)
                {
                    float z=1.47f+j*(detail ? .301f : .65f);
                    float r=z<3.58f ? .647f-.059f*(z-1.4f) : .52f-.151f*(z-3.58f);
                    m.Box(side*(r+.023f),.007f,z,.071f,.125f,detail ? .286f : .619f,j%7==2?Brass:ShellSteel);
                    m.Box(side*(r+.067f),.026f,z,.031f,.024f,j%3==0?.09f:.127f,j%7==3?Nav:j%5==0?Glass:Ice);
                }
                // Broad shadowed service well, inset hatch, brass threshold,
                // hydraulic grab rail and tiny amber safety lights.
                m.BevelBox(side*.686f,-.027f,-1.52f,.314f,.526f,1.22f,.064f,Armor);
                m.Box(side*.855f,-.008f,-1.51f,.039f,.354f,.986f,Seal);
                m.Box(side*.892f,.177f,-1.51f,.089f,.045f,1.05f,Titanium);
                m.Box(side*.893f,-.196f,-1.51f,.102f,.042f,1.05f,Brushed);
                m.Box(side*.904f,-.153f,-1.51f,.026f,.019f,.781f,Brass);
                if(detail)
                {
                    for(int j=0;j<4;j++)
                    {
                        float z=-1.89f+j*.25f;
                        m.Box(side*.879f,.016f,z,.039f,.267f,.23f,j==2?Glass:Nacelle);
                        m.Box(side*.903f,.039f,z,.017f,.049f,.152f,Core);
                        m.Box(side*.932f,-.175f,z,.035f,.021f,.051f,Nav);
                    }
                    m.Rail(new Vector3(side*.949f,-.144f,-1.966f),new Vector3(side*.949f,-.144f,-1.062f),.022f,.021f,Brass);
                    m.Rail(new Vector3(side*.888f,-.176f,-1.966f),new Vector3(side*.949f,-.144f,-1.966f),.022f,.023f,Brass);
                    m.Rail(new Vector3(side*.888f,-.176f,-1.062f),new Vector3(side*.949f,-.144f,-1.062f),.022f,.023f,Brass);
                    for(int j=0;j<3;j++)
                    {
                        float xx=side*(.486f+j*.066f),yy=-.52f+j*.031f;
                        m.Tube(xx,yy,-2.56f,-.627f,.021f,.021f,1,j==2?Brass:Brushed,6,false);
                    }
                }
            }
            m.DriveCell(0,0,-5.545f,.548f,10,detail);
            // The flight deck sits just *ahead* of the ring rather than hidden
            // inside it. Five recessed warm windows beneath the large sun visor.
            m.BevelBox(0,.514f,2.635f,.811f,.309f,1.923f,.083f,ShellAlloy);
            m.BevelBox(0,.722f,2.307f,.691f,.197f,1.313f,.059f,Brushed);
            m.BevelBox(0,.843f,2.134f,.601f,.186f,.922f,.038f,Titanium);
            m.BevelBox(0,.977f,2.171f,.591f,.108f,.739f,.037f,Glass);
            m.BevelBox(0,1.057f,2.145f,.709f,.072f,.826f,.021f,Brushed);
            m.BevelBox(0,1.112f,2.056f,.381f,.064f,.453f,.015f,Armor);
            if(detail)
            {
                for(int j=-2;j<=2;j++)
                {
                    m.Box(j*.101f,.982f,2.545f,.076f,.036f,.025f,Nav);
                    m.Box(j*.101f,.983f,1.793f,.069f,.028f,.022f,Flux);
                    for(int d=-1;d<=1;d+=2)
                        m.Box(d*.301f,.981f,2.16f+j*.123f,.019f,.026f,.085f,Nav);
                }
                for(int i=-1;i<=1;i++)
                    m.Rail(new Vector3(i*.106f,1.112f,1.972f),new Vector3(i*.124f,i==0?1.427f:1.356f,1.867f),.027f,.023f,Titanium);
                m.Box(0,1.427f,1.865f,.033f,.033f,.031f,Port);
                for(int j=0;j<6;j++)
                    m.Box(0,.703f,2.989f+.097f*j,.31f,.057f,.041f,ShellSteel);
            }
            return m;
        }

        // The annular ship has two pressure wheels. Keel, cargo trunks and pump
        // banks sit still between them, so no light or seam slides over the hull.
        // Separate UInt16 batch: low mode can omit it without changing the orbit.
        internal static Shape Superstructure()
        {
            var m=new Shape(23088, 34740);
            Color zircon=new Color(.714f,.735f,.742f,.37f), carbon=new Color(.078f,.116f,.131f,.71f);
            Color gasket=new Color(.118f,.145f,.159f,.48f), oxide=new Color(.666f,.273f,.091f,.58f);
            Color deck=new Color(.442f,.485f,.485f,.67f), brass=new Color(.718f,.536f,.298f,.36f);
            Color warm=new Color(1f,.721f,.357f,0);
            var f=Vector3.forward;
            for(int side=-1;side<=1;side+=2)
            {
                // A stepped observation deck and projecting sun baffles,
                // thermal backbone, signal nursery. No silhouette billboards.
                m.BevelBox(side*.315f,.761f,2.271f,.155f,.224f,1.114f,.038f,ShellAlloy);
                m.BevelBox(side*.428f,.587f,2.526f,.114f,.181f,1.482f,.032f,Brushed);
                m.BevelBox(side*.442f,.683f,2.658f,.116f,.084f,.942f,.021f,zircon);
                m.Box(side*.491f,.595f,2.612f,.026f,.074f,1.142f,Seal);
                for(int j=0;j<11;j++)
                {
                    float z=2.121f+.098f*j;
                    m.Box(side*.509f,.606f,z,.015f,.018f,j%4==0?.035f:.072f,j%4==0?carbon:j%3==0?Nav:Ice);
                    if(j%3==0)m.Box(side*.421f,.722f,z,.137f,.012f,.025f,oxide);
                }
                m.Box(side*.36f,.878f,2.177f,.064f,.035f,.985f,Brushed);
                m.Box(side*.375f,.802f,2.232f,.058f,.044f,.714f,Glass);
                m.Box(side*.323f,1.031f,2.126f,.059f,.021f,.846f,Titanium);
                for(int j=0;j<5;j++)m.Box(side*.396f,.767f,1.88f+.164f*j,.047f,.173f,.027f,zircon);
                m.Rail(new Vector3(side*.224f,1.09f,1.899f),new Vector3(side*.249f,1.317f,1.749f),.046f,.03f,Nacelle);
                m.Rail(new Vector3(side*.249f,1.317f,1.749f),new Vector3(side*.249f,1.585f,1.748f),.012f,.012f,Titanium);
                m.BevelBox(side*.246f,1.324f,1.762f,.061f,.095f,.053f,.013f,ShellAlloy);
                m.Rail(new Vector3(side*.221f,1.110f,2.249f),new Vector3(side*.223f,1.382f,2.218f),.021f,.024f,carbon);
                // The dark loading alcoves acquire real frames, floor plates,
                // lower cable runs, loading rollers and recessed work lights.
                for(int j=0;j<4;j++)
                {
                    float z=-1.89f+j*.25f;
                    m.Box(side*.906f,.108f,z,.022f,.026f,.148f,j==2?warm:Ice);
                    m.Box(side*.913f,.144f,z,.057f,.027f,.215f,deck);
                    m.Box(side*.914f,.010f,z-.107f,.055f,.295f,.021f,Brushed);
                    m.Box(side*.93f,-.093f,z,.021f,.022f,.136f,brass);
                }
                m.Rail(new Vector3(side*.847f,.233f,-2.05f),new Vector3(side*.84f,.222f,-.913f),.061f,.038f,ShellPearl);
                m.Rail(new Vector3(side*.846f,.270f,-2.055f),new Vector3(side*.839f,.251f,-.92f),.023f,.018f,oxide);
                // Staggered sensor blisters, tapering spine and service walkways.
                for(int j=0;j<8;j++)
                {
                    float z=1.545f+.463f*j;
                    float rad=z<3.58f?.648f-.060f*(z-1.4f):.517f-.148f*(z-3.58f);
                    float r=rad+.040f;
                    var a=new Vector3(side*r,.141f,z);
                    var b=new Vector3(side*(r-.018f),.139f,z+.388f);
                    m.Rail(a,b,.061f,.04f,j==1||j==5?brass:ShellAlloy);
                    m.Rail(a-Vector3.up*.289f,b-Vector3.up*.283f,.07f,.052f,j%4==0?zircon:carbon);
                    if(j<3){
                        m.BevelBox(side*(r-.057f),-.289f,z+.105f,.101f,.137f,.318f,.023f,Brushed);
                        m.Box(side*r,-.279f,z+.094f,.031f,.034f,.209f,j==0?Nav:Glass);
                    }
                }
                m.Rail(new Vector3(side*.32f,.233f,4.15f),new Vector3(side*.112f,.111f,5.78f),.142f,.085f,ShellPearl);
                m.Rail(new Vector3(side*.32f,.282f,4.17f),new Vector3(side*.114f,.163f,5.73f),.050f,.032f,Brushed);
                m.Rail(new Vector3(side*.227f,-.244f,4.59f),new Vector3(side*.141f,-.116f,5.83f),.117f,.064f,deck);
                m.Rail(new Vector3(side*.172f,-.041f,5.41f),new Vector3(side*.141f,-.039f,6.137f),.062f,.084f,Titanium);
                m.Rail(new Vector3(side*.142f,-.041f,6.121f),new Vector3(side*.114f,-.041f,6.573f),.018f,.021f,Brushed);
                m.Box(side*.133f,-.037f,6.27f,.024f,.038f,.108f,oxide);
                m.BevelBox(side*.204f,.485f,3.623f,.185f,.061f,.523f,.021f,Armor);
                for(int j=0;j<8;j++)m.Box(side*.204f,.523f,3.434f+j*.054f,.148f,.028f,.025f,j%3==0?Seal:Brushed);

                // Cryogenic pipes bend into the nacelles. A sparse second seam
                // and pipe clamps produce moving highlights instead of extra neon.
                for(int b=-1;b<=1;b+=2)
                {
                    float x=side*.902f,y=b*.389f,z=b>0?-5.201f:-4.94f;
                    for(int j=0;j<7;j++)
                    {
                        float a=(j-3)*.484f;
                        Vector3 r=new Vector3(Mathf.Cos(a)*side,Mathf.Sin(a),0);
                        var t=new Vector3(-r.y,r.x,0);
                        Vector3 p=new Vector3(x,y,z)+r*.427f;
                        float len=j%3==0?1.786f:1.410f, off=.274f+.076f*(j%4);
                        m.Rail(p+f*off,p+f*(off+len)-r*.022f,.028f,.041f,j==1||j==5?brass:deck);
                        if((j&1)==1)
                        {
                            m.Rail(p+t*.046f+f*.59f,p+t*.046f-r*.017f+f*2.1f,.021f,.019f,zircon);
                            m.Rail(p+f*(off+len)-r*.022f,p+f*2.651f-r*.181f,.049f,.057f,gasket);
                            for(int k=0;k<4;k++)m.Radial(p+f*(.68f+k*.374f)-r*(.014f*k/4),r,t,.042f,.132f,.036f,ShellAlloy);
                        }
                    }
                    m.TubeSmooth(x,y,z+.408f,z+.445f,.40f,.41f,1,brass,20,false);
                    m.TubeSmooth(x,y,z+2.171f,z+2.24f,.359f,.343f,1,Brushed,20,false);
                    m.TubeSmooth(x,y,z+2.242f,z+2.26f,.34f,.339f,1,oxide,20,false);
                }
                // A recessed vent spine covering the central engine saddle.
                m.BevelBox(side*.304f,.641f,-2.812f,.244f,.126f,1.473f,.042f,deck);
                m.BevelBox(side*.292f,.712f,-2.894f,.18f,.048f,1.103f,.016f,carbon);
                for(int j=0;j<11;j++)m.Box(side*.288f,.744f,-3.382f+j*.097f,.143f,.026f,.043f,Brushed);
                m.Rail(new Vector3(side*.207f,.683f,-2.301f),new Vector3(side*.205f,.66f,-1.078f),.06f,.083f,zircon);
                m.Rail(new Vector3(side*.173f,.720f,-2.311f),new Vector3(side*.163f,.70f,-1.12f),.018f,.027f,brass);
                // Aft radiator fins and the steering deck, stepped rather than
                // a repeating trapezoidal silhouette.
                for(int j=0;j<3;j++)
                {
                    var a=new Vector3(side*(.67f+j*.118f),.56f,-3.49f-.184f*j);
                    var b=new Vector3(side*(1.27f+j*.044f),1.035f,-4.31f-.179f*j);
                    m.Rail(a+f*.064f,b+f*.064f,.074f,.045f,carbon);
                    m.Rail(b-f*.165f,b-f*.332f,.085f,.096f,j==2?oxide:Alloy);
                }
                m.Rail(new Vector3(side*.60f,.674f,-3.892f),new Vector3(side*.854f,.898f,-3.989f),.077f,.124f,deck);
                m.Rail(new Vector3(side*.854f,.898f,-3.989f),new Vector3(side*.929f,.976f,-4.419f),.058f,.031f,zircon);
            }
            m.BevelBox(0,1.206f,1.931f,.093f,.196f,.091f,.018f,Seal);
            m.Box(0,1.300f,1.901f,.304f,.032f,.047f,Titanium);
            m.Box(0,1.384f,1.873f,.227f,.024f,.035f,Brushed);
            m.BevelBox(0,1.178f,2.12f,.188f,.070f,.187f,.031f,ShellPearl);
            m.BevelBox(0,.626f,3.099f,.232f,.043f,.693f,.017f,Seal);
            m.BevelBox(0,.417f,4.002f,.243f,.109f,.625f,.034f,ShellSteel);
            m.Box(0,.477f,3.974f,.114f,.016f,.42f,Brass);
            // Mechanical linkages between the wheel stations. Alternate
            // vapor return lines, serviced pressure sleeves and hub spokes.
            for(int j=0;j<8;j++)
            {
                float a=Tau*j/8+.182f;
                var r=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                var t=new Vector3(-r.y,r.x,0);
                var p=r*1.813f-f*.373f;
                var q=r*1.926f+t*.176f+f*1.008f;
                m.Rail(p+t*.094f,q+t*.094f,.032f,.046f,deck);
                m.Rail(p-r*.065f,q-r*.073f,.047f,.042f,carbon);
                m.Rail(p-r*.084f+t*.068f,q-r*.064f+t*.043f,.022f,.023f,brass);
                for(int k=0;k<4;k++)
                {
                    var h=Vector3.Lerp(p,q,.248f+k*.167f);
                    m.Radial(h+t*.033f-r*.011f,r,t,.162f,.163f,.051f,k==1?zircon:Brushed);
                }
            }
            for(int ring=0;ring<2;ring++)
            {
                m.BeginWheel(ring!=0);
                float z=ring==0?-.44f:1.02f, rad=ring==0?1.844f:1.944f;
                float depth=ring==0?.446f:.368f, index=ring==0?.148f:.267f;
                for(int j=0;j<36;j++)
                {
                    float a=Tau*j/36+index;
                    var r=new Vector3(Mathf.Cos(a),Mathf.Sin(a),0);
                    var t=new Vector3(-r.y,r.x,0);
                    var p=r*rad+f*z;
                    var d=(ring==0?-1:1)*f;
                    var center=p+d*(depth*.5f+.072f);
                    m.Radial(center+r*.087f,r,t,.041f,.26f,.029f,j%4==3?zircon:deck);
                    m.Radial(center+r*.115f-t*.091f,r,t,.027f,.033f,.052f,brass);
                    m.Radial(center+t*.136f,r,t,.246f,.026f,.052f,Brushed);
                    if((j+ring)%3==1)
                    {
                        m.Radial(center-r*.086f,r,t,.071f,.148f,.047f,Brushed);
                        m.Radial(center-r*.084f+d*.024f,r,t,.028f,.114f,.018f,Glass);
                        m.Radial(center-r*.082f+d*.036f,r,t,.013f,.061f,.012f,Ice);
                    }
                    if(j%3!=0)
                    {
                        var cap=p+r*.217f;
                        m.Radial(cap+t*.088f,r,t,.027f,.046f,depth*.707f,Seal);
                        m.Radial(cap-t*.098f,r,t,.034f,.022f,depth*.748f,j%3==1?zircon:brass);
                        m.Radial(cap-t*.016f,r,t,.015f,.097f,depth*.171f,j%11==1?oxide:ShellSteel);
                    }
                    else
                    {
                        m.Radial(p+r*.248f+t*.096f,r,t,.046f,.048f,.149f,Brushed);
                        m.Radial(p+r*.246f-t*.102f,r,t,.044f,.051f,.106f,zircon);
                    }
                    if((j+ring)%9==1){
                        m.Radial(p-r*.185f,r,t,.100f,.221f,depth*.93f,carbon);
                        m.Radial(p-r*.233f,r,t,.031f,.163f,depth*.69f,Brass);
                        m.Radial(p-r*.246f,r,t,.012f,.155f,.037f,warm);
                    }
                }
            }
            m.EndWheels();
            return m;
        }

        internal static Shape Escort(bool distant)
        {
            var m=new Shape(distant ? 1626 : 6154, distant ? 2544 : 9240);
            m.TubeSmooth(0,0,-2.55f,1.5f,.64f,.464f,.55f,ShellSteel,distant?10:20);
            m.TubeSmooth(0,0,1.5f,3.38f,.467f,.059f,.54f,ShellAlloy,distant?10:20);
            m.Box(0,.25f,-.46f,.59f,.29f,2.43f,Iron);
            m.Box(0,.41f,-.67f,.38f,.09f,1.56f,Alloy);
            m.Box(0,0,-2.58f,.66f,.181f,.10f,Brushed);
            for(int s=-1;s<=1;s+=2)
            {
                m.Rail(new Vector3(.28f*s,0,.81f),new Vector3(s*.94f,-.1f,-1.85f),.44f,.28f,Iron);
                m.TubeSmooth(s*.834f,-.07f,-2.78f,.23f,.281f,.086f,.83f,ShellSteel,distant?10:20);
                m.TubeSmooth(s*.836f,-.07f,-2.826f,-2.709f,.206f,.267f,.84f,Iron,distant?10:18,false);
                // Continuous rails and independently edged aft jacket sections.
                m.Rail(new Vector3(s*.427f,.162f,.94f),new Vector3(s*.067f,.023f,3.258f),.051f,.048f,Armor);
                m.Rail(new Vector3(s*.527f,-.084f,.286f),new Vector3(s*.073f,-.023f,3.20f),.052f,.05f,Brushed);
                m.Box(s*.821f,.073f,-2.268f,.229f,.084f,.504f,ShellSteel);
                int segments=distant?3:7;
                for(int j=0;j<segments;j++)
                {
                    float z=-2.501f+2.114f*(j+.5f)/segments;
                    float w=.811f+.246f-(z+2.41f)*.061f;
                    m.Box(s*w,-.043f,z,.108f,.11f,2.017f/segments,j%4==0?Armor:Brushed);
                    if(!distant || j==0)m.Box(s*(w+.055f),-.027f,z,.015f,.023f,.101f,j%4==0?Nav:Flux);
                    if(!distant)m.Box(s*.811f,.146f-(z+2.41f)*.046f,z,.211f,.063f,.247f,j%3==0?Nacelle:ShellAlloy);
                }
                if(distant) continue;
                m.Box(s*.656f,.125f,-1.583f,.15f,.047f,1.65f,Alloy);
                m.Box(s*.657f,.156f,-1.58f,.045f,.02f,1.36f,Blue);
                m.Rail(new Vector3(s*.19f,.21f,-.94f),new Vector3(s*.47f,.677f,-1.87f),.13f,.17f,Steel);
                m.Box(s*.437f,.658f,-1.85f,.069f,.052f,.14f,s>0?Blue:Port);
                m.Box(.35f*s,.117f,.59f,.089f,.08f,1.24f,Iron);
            }
            if(!distant)
            {
                for(int g=-1;g<=1;g+=2)
                {
                    for(int j=0;j<7;j++)
                    {
                        float z=-1.75f+.386f*j;
                        m.Box(g*.239f,.383f,z,.117f,.084f,.351f,j%3==0?Titanium:Brushed);
                        m.Box(g*.313f,.317f,z,.042f,.042f,.134f,j==1||j==5?Nav:Flux);
                    }
                    for(int j=0;j<5;j++)
                    {
                        float z=1.236f+.342f*j;
                        m.Box(g*(.415f-.060f*j),.033f,z,.078f,.102f,.324f,j==1?Brass:ShellSteel);
                    }
                    m.Rail(new Vector3(.105f*g,.611f,.503f),new Vector3(.134f*g,.742f,.413f),.026f,.024f,Titanium);
                    m.Box(g*.15f,.614f,.492f,.032f,.025f,.223f,Flux);
                }
                m.BevelBox(0,.447f,.10f,.50f,.144f,1.05f,.036f,Brushed);
                m.BevelBox(0,.552f,.47f,.34f,.128f,.55f,.041f,Titanium);
                m.BevelBox(0,.627f,.51f,.27f,.048f,.40f,.014f,Glass);
                for(int g=-1;g<=1;g+=2)
                {
                    m.BevelBox(g*.67f,-.025f,-1.36f,.25f,.187f,1.08f,.042f,Armor);
                    m.Box(g*.807f,-.025f,-1.32f,.015f,.079f,.66f,Seal);
                    m.Box(g*.826f,.022f,-1.34f,.022f,.012f,.36f,Brass);
                }
            }
            if(!distant)
            {
                for(int side=-1;side<=1;side+=2)
                {
                    m.Rail(new Vector3(side*.28f,.240f,.14f),new Vector3(side*.126f,.083f,2.83f),.14f,.045f,ShellPearl);
                    m.Rail(new Vector3(side*.272f,.263f,.32f),new Vector3(side*.182f,.160f,1.676f),.026f,.023f,Brass);
                    m.BevelBox(side*.271f,.40f,.052f,.132f,.088f,.826f,.022f,Brushed);
                    m.BevelBox(side*.326f,.332f,-.316f,.112f,.151f,.81f,.019f,ShellAlloy);
                    m.Rail(new Vector3(side*.25f,.444f,-.818f),new Vector3(side*.344f,.82f,-1.39f),.038f,.036f,Titanium);
                    m.Box(side*.363f,.778f,-1.34f,.089f,.027f,.153f,Brushed);
                    for(int k=0;k<9;k++){
                        float z=-2.47f+k*.173f;
                        m.Box(side*.821f,.194f-(z+2.41f)*.044f,z,.208f,.029f,.077f,k%3==0?Titanium:Nacelle);
                    }
                    m.Rail(new Vector3(side*.551f,.114f,-2.401f),new Vector3(side*.550f,.14f,-.63f),.051f,.055f,Brass);
                }
            }
            m.InsetNozzle(0,0,-2.680f,.164f,.80f,distant?10:18);
            for(int side=-1;side<=1;side+=2)
                m.InsetNozzle(side*.836f,-.07f,-2.882f,.173f,.83f,distant?10:18);
            return m;
        }

        internal static Shape Carrier()
        {
            var m=new Shape(6500, 9732);
            m.TubeSmooth(0,.05f,-3.30f,3.25f,.77f,.52f,.56f,ShellSteel,24);
            m.TubeSmooth(0,.03f,3.21f,4.28f,.51f,.20f,.53f,ShellAlloy,24);
            m.Box(0,.40f,-.9f,.60f,.12f,4.1f,Iron);
            m.Box(0,.50f,-1.45f,.30f,.11f,.69f,Alloy);
            m.Box(0,.57f,-1.2f,.26f,.044f,.07f,Ice);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*1.32f;
                m.Rail(new Vector3(side*.29f,.05f,2.23f),new Vector3(x,0,.92f),.42f,.26f,Steel);
                m.Rail(new Vector3(side*.39f,0,-1.8f),new Vector3(x,0,-2.25f),.31f,.21f,Iron);
                m.TubeSmooth(x,0,-3.52f,1.30f,.46f,.39f,.77f,Core,20);
                m.TubeSmooth(x,0,1.27f,2.10f,.40f,.21f,.73f,ShellAlloy,24);
                m.TubeSmooth(x,0,-3.56f,-3.51f,.26f,.25f,.75f,Nacelle,16);
                // Exposed gantries, radiators and thin amber landing bars.
                m.Box(x,.31f,-.42f,.55f,.094f,2.88f,Pearl);
                for(int j=0;j<12;j++)
                {
                    float z=-3.217f+.373f*j;
                    float f=x+side*(.443f-.00535f*j);
                    m.Box(f,.012f,z,.098f,.262f,.346f,j%4==1?Nacelle:ShellSteel);
                    m.Box(f+side*.051f,.041f,z,.021f,.036f,.204f,j%3==0?Nav:Seal);
                    m.Box(x,.259f,z,.576f,.128f,.322f,j%5==0?Brushed:ShellSteel);
                    m.Box(side*(.302f-.012f*j),.412f,z,.177f,.134f,.341f,j%3==0?Armor:Brushed);
                    if(j%3!=1)m.Box(f+side*.058f,-.064f,z,.018f,.022f,.171f,Flux);
                }
                m.Rail(new Vector3(x+side*.306f,.262f,.91f),new Vector3(x+side*.169f,.128f,1.962f),.067f,.053f,Titanium);
                m.Rail(new Vector3(side*.411f,.141f,1.404f),new Vector3(side*.091f,.069f,4.178f),.098f,.077f,Brushed);
                m.Box(side*.244f,.546f,-1.29f,.026f,.071f,.681f,Glass);
                m.Box(x+side*.268f,.27f,-.39f,.057f,.03f,1.22f,side<0?Port:Blue);
                for (int i=0;i<4;i++)
                    m.Box(x,.355f,-1.47f+i*.63f,.46f,.024f,.046f,Iron);
            }
            // Low, wide carrier has exposed landing wells rather than bridge towers.
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*1.32f;
                m.BevelBox(x,.38f,-.49f,.67f,.12f,2.38f,.047f,Armor);
                m.Box(x,.449f,-.48f,.44f,.029f,1.97f,Seal);
                for(int i=0;i<4;i++)
                {
                    float z=-1.26f+i*.51f;
                    m.Box(x,.471f,z,.36f,.015f,.028f,Brushed);
                    m.Box(x+side*.16f,.484f,z+.10f,.030f,.017f,.082f,Nav);
                }
                m.BevelBox(x,.44f,.88f,.34f,.115f,.42f,.034f,Brushed);
                m.Box(x,.509f,1.065f,.29f,.041f,.03f,Glass);
            }
            for(int side=-1;side<=1;side+=2)
                m.InsetNozzle(side*1.32f,0,-3.63f,.322f,.78f,20);
            return m;
        }

        internal static Shape Jets(bool lead)
        {
            var m=new Shape(lead ? 60 : 36, lead ? 90 : 54);
            if(lead)
            {
                m.Exhaust(0,0,-5.569f,.437f,2.43f);
                for(int i=-1;i<=1;i+=2)
                {
                    m.Exhaust(i*.902f,.389f,-5.223f,.303f,1.92f);
                    m.Exhaust(i*.902f,-.389f,-4.962f,.303f,1.71f);
                }
            }
            else
            {
                for(int i=-1;i<=1;i+=2) m.Exhaust(i*.836f,-.07f,-2.916f,.164f,1.522f);
                m.Exhaust(0,0,-2.712f,.172f,1.806f);
            }
            return m;
        }

        internal static Shape CarrierJets()
        {
            var m=new Shape(24, 36);
            for(int i=-1;i<=1;i+=2)m.Exhaust(i*1.32f,0,-3.665f,.293f,1.948f);
            return m;
        }

        internal static Shape Sky()
        {
            var m=new Shape(4, 6);
            m.Quad(new Vector3(-1,-1,0),new Vector3(1,-1,0),new Vector3(1,1,0),
                new Vector3(-1,1,0),Color.white);
            return m;
        }
    }
}
