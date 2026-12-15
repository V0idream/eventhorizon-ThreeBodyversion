using UnityEngine;
using UnityEngine.UI;

namespace ReUI
{
    /// <summary>
    /// Optical 24-unit grid, top left origin. Paths are authored once and shared by all canvases.
    /// A transparent rim follows each continuous stroke: no additional sprite, font or GPU material.
    /// </summary>
    public static class ModernGlyph
    {
        private enum Style { Line, Outline, Solid }

        private readonly struct Shape
        {
            internal readonly Style Style;
            internal readonly Vector2[] Points;
            internal readonly Vector2[] Normals;
            internal readonly Vector2 Center;

            internal Shape(Style style, Vector2[] points, Vector2 center = default)
            {
                Style = style;
                Points = points;
                Center = center;
                int n = points.Length;
                Normals = new Vector2[n];
                for (int i=0; i<n; i++)
                {
                    var before = points[i] - points[(i+n-1)%n];
                    var after = points[(i+1)%n] - points[i];
                    if (style == ModernGlyph.Style.Line && i==0) before = after;
                    if (style == ModernGlyph.Style.Line && i==n-1) after = before;
                    before.Normalize();
                    after.Normalize();
                    // Limited miters keep tight corners inside each icon's view box.
                    var join = (before+after) / Mathf.Max(.40f,1f+Vector2.Dot(before,after));
                    Normals[i] = new Vector2(-join.y,join.x);
                }
            }
        }

        private static Vector2 Point(float x, float y) => new(x-12,12-y);
        private static Vector2[] Points(float[] values)
        {
            var points = new Vector2[values.Length/2];
            for (int i=0; i<points.Length; i++) points[i] = Point(values[i*2],values[i*2+1]);
            return points;
        }
        private static Shape Line(params float[] p) => new(Style.Line,Points(p));
        private static Shape Outline(params float[] p) => new(Style.Outline,Points(p));
        // For filled silhouettes the chosen center sees every outside edge.
        private static Shape Solid(float x,float y,params float[] p) => new(Style.Solid,Points(p),Point(x,y));
        private static Shape Circle(float x,float y,float r) => Arc(x,y,r,r,0,360);
        private static Shape Dot(float x,float y,float r) => Arc(x,y,r,r,0,360,true);
        private static Shape Arc(float x,float y,float rx,float ry,float start,float end,bool fill=false)
        {
            bool loop = Mathf.Abs(end-start) >= 359.99f;
            int count = Mathf.Max(4,Mathf.CeilToInt(Mathf.Abs(end-start)/
                (Mathf.Max(rx,ry) < 2 ? 30f : 12f)));
            var p = new Vector2[loop ? count : count+1];
            for (int i=0;i<p.Length;i++)
            {
                float rad = Mathf.Lerp(start,end,i/(float)count)*Mathf.Deg2Rad;
                p[i] = Point(x+rx*Mathf.Cos(rad),y+ry*Mathf.Sin(rad));
            }
            return new Shape(fill ? Style.Solid : loop ? Style.Outline : Style.Line,p,Point(x,y));
        }

        private static readonly Shape[][] Symbols = DefineSymbols();

        private static Shape[][] DefineSymbols()
        {
            var table = new Shape[System.Enum.GetValues(typeof(ReUIIconKind)).Length][];
            void Use(ReUIIconKind id, params Shape[] shapes) => table[(int)id] = shapes;

            // Main menu and settings: keep each silhouette legible without its caption.
            Use(ReUIIconKind.Resume,
                Solid(11,12, 5,3.4f, 6.4f,3, 20.7f,11.3f, 20.7f,12.7f, 6.4f,21, 5,20.6f));
            Use(ReUIIconKind.Begin,
                Solid(9,12, 3.5f,4, 16,12, 3.5f,20),
                Line(16,17.5f,22,17.5f),Line(19,14.5f,19,20.5f));
            Use(ReUIIconKind.QuickBattle,
                Solid(12,12, 13.8f,1.8f, 3,13.8f, 10.9f,13.8f, 9.6f,22.2f,
                    21,10.2f, 13,10.2f));
            Use(ReUIIconKind.Adventure,
                Circle(12,12,9.5f),
                Solid(12,12, 17.5f,6.5f,14,14,6.5f,17.5f,10,10));
            Use(ReUIIconKind.Settings,
                Outline(10,2,14,2,14.7f,4.7f,17,6,19.8f,5.4f,21.8f,8.9f,19.7f,11,
                    19.7f,13,21.8f,15.1f,19.8f,18.6f,17,18,14.7f,19.3f,14,22,10,22,
                    9.3f,19.3f,7,18,4.2f,18.6f,2.2f,15.1f,4.3f,13,4.3f,11,2.2f,8.9f,
                    4.2f,5.4f,7,6,9.3f,4.7f),
                Circle(12,12,3.3f));
            Use(ReUIIconKind.ShipEditor,
                Outline(14,3,16.5f,2.6f,13.1f,6.1f,13.8f,9.8f,17.6f,10.6f,
                    21.3f,7,21,10,19.8f,12.1f,17.4f,13.6f,14.1f,13.8f,
                    6.6f,21.1f,4.6f,21.3f,2.7f,19.4f,3,17.3f,10.3f,10,
                    10.5f,6.5f,11.8f,4.4f));
            Use(ReUIIconKind.ExitDoor,
                Line(13,5.5f,13,3,3.5f,3,3.5f,21,13,21,13,18.5f),
                Line(9,12,21.5f,12),Line(17,7.5f,21.5f,12,17,16.5f));
            Use(ReUIIconKind.Reload,
                Arc(12,12,8.2f,8.2f,-164,-30),Line(19.2f,2.5f,19.2f,8,13.7f,8),
                Arc(12,12,8.2f,8.2f,16,150),Line(4.8f,21.5f,4.8f,16,10.3f,16));
            Use(ReUIIconKind.Battle,
                Solid(9,9, 2.3f,2.3f,6.5f,3,17.7f,14.2f,14.2f,17.7f,3,6.5f),
                Solid(18,5, 21.7f,2.3f,21,6.5f,16.5f,11,13,7.5f,17.5f,3),
                Solid(8,15, 7.5f,13,11,16.5f,8.8f,18.6f,5.4f,15.2f),
                Line(13.2f,18.8f,18.8f,13.2f),Line(16,16,21,21),
                Line(5.2f,13.2f,10.8f,18.8f),Line(8,16,3,21));
            Use(ReUIIconKind.Controls,
                Outline(8,5.5f,16,5.5f,18.8f,6.5f,20.4f,9.8f,22,17,21,19,19,19.4f,
                    15.1f,15.8f,8.9f,15.8f,5,19.4f,3,19,2,17,3.6f,9.8f,5.2f,6.5f),
                Line(6,10.8f,10,10.8f),Line(8,8.8f,8,12.8f),
                Dot(15,11.9f,1.2f),Dot(17.6f,9.4f,1.2f));
            Use(ReUIIconKind.Database,
                Arc(12,5.6f,8,3,0,360),
                Line(4,5.6f,4,18.4f),Line(20,5.6f,20,18.4f),
                Arc(12,12,8,3,0,180),Arc(12,18.4f,8,3,0,180));
            Use(ReUIIconKind.Ship,
                Outline(12,2,15.6f,8,16.1f,12,21,16.2f,21,20.3f,14.8f,18.2f,
                    13.9f,21.3f,10.1f,21.3f,9.2f,18.2f,3,20.3f,3,16.2f,7.9f,12,8.4f,8),
                Line(12,9,12,13.8f));
            Use(ReUIIconKind.Faction,
                Line(4.2f,21.5f,4.2f,3.5f,9,2.5f,12.5f,3.5f,16,4.5f,20.5f,3.4f,
                    20.5f,14,16,15.1f,12.5f,14.1f,9,13.1f,4.2f,14.1f));
            Use(ReUIIconKind.Delete,
                Line(3,6.3f,21,6.3f),Line(8,6.3f,9.2f,2.8f,14.8f,2.8f,16,6.3f),
                Line(5.2f,6.3f,6.4f,21,17.6f,21,18.8f,6.3f),
                Line(10,10.3f,10.4f,17.2f),Line(14,10.3f,13.6f,17.2f));
            Use(ReUIIconKind.Sound,
                Outline(2.5f,9,6.5f,9,12.1f,4.4f,12.1f,19.6f,6.5f,15,2.5f,15),
                Arc(12.7f,12,4.6f,4.6f,-43,43),Arc(12.7f,12,8.8f,8.8f,-46,46));
            Use(ReUIIconKind.Music,
                Line(8.1f,18,8.1f,6,20,3.4f,20,15.4f),
                Line(8.1f,9.2f,20,6.6f),
                Arc(5.5f,18,3.6f,2.95f,0,360,true),Arc(17.4f,15.4f,3.6f,2.95f,0,360,true));
            Use(ReUIIconKind.Log,
                Outline(3,4,21,4,21,20,3,20),Line(7,9,10,12,7,15),Line(13.5f,15,17,15));
            Use(ReUIIconKind.Save,
                Outline(3,3,17,3,21,7,21,21,3,21),Line(7,3,7,9,15,9,15,3),
                Line(7,21,7,14,17,14,17,21));
            Use(ReUIIconKind.Load,
                Line(12,2.5f,12,15.2f),Line(7,10.3f,12,15.3f,17,10.3f),
                Line(3,14,3,20.5f,21,20.5f,21,14));
            Use(ReUIIconKind.Info,
                Circle(12,12,9.5f),Dot(12,7.5f,1.25f),
                Line(10.5f,11.5f,12,11.5f,12,16.8f),Line(10.3f,16.8f,13.7f,16.8f));
            Use(ReUIIconKind.Back,Line(21,12,3.5f,12),Line(10.3f,5.2f,3.5f,12,10.3f,18.8f));
            Use(ReUIIconKind.Forward,Line(8.5f,5.2f,15.3f,12,8.5f,18.8f));
            Use(ReUIIconKind.Collapse,Line(15.3f,5.2f,8.5f,12,15.3f,18.8f));
            Use(ReUIIconKind.Close,Line(5,5,19,19),Line(5,19,19,5));
            Use(ReUIIconKind.Undo,
                Line(8,4,2.8f,9.2f,8,14.4f),Line(3,9.2f,15.8f,9.2f),
                Arc(15.8f,14.7f,5.5f,5.5f,-90,90),Line(15.8f,20.2f,9.3f,20.2f));

            // Navigation, inventory and filters use different visual families. A crate
            // is stored cargo; a wheeled cart is a purchase; only research is a flask.
            Use(ReUIIconKind.Fleet,
                Solid(12,8, 12,2,17,12.5f,12,10.5f,7,12.5f),
                Solid(6,17, 6,11,10.7f,21,6,19.3f,1.3f,21),
                Solid(18,17, 18,11,22.7f,21,18,19.3f,13.3f,21));
            Use(ReUIIconKind.NextEnemy,
                Circle(9.2f,12,5.4f),Dot(9.2f,12,1.8f),
                Line(9.2f,3.5f,9.2f,7.1f),Line(9.2f,16.9f,9.2f,20.5f),
                Line(2,12,4.5f,12),Line(17.3f,7.5f,21.8f,12,17.3f,16.5f));
            Use(ReUIIconKind.Visibility,
                Outline(2,12,5.4f,7.7f,9.3f,5.6f,12,5.2f,14.7f,5.6f,
                    18.6f,7.7f,22,12,18.6f,16.3f,14.7f,18.4f,12,18.8f,
                    9.3f,18.4f,5.4f,16.3f),Circle(12,12,3.1f));
            Use(ReUIIconKind.Missions,
                Line(8,4.5f,4.5f,4.5f,4.5f,21.5f,19.5f,21.5f,19.5f,4.5f,16,4.5f),
                Outline(8.5f,2.5f,15.5f,2.5f,15.5f,6.5f,8.5f,6.5f),
                Line(8.2f,13.5f,11,16.3f,16,10.8f));
            Use(ReUIIconKind.Equipment,
                Outline(3,7,12,2.4f,21,7,21,17,12,21.6f,3,17),
                Line(3,7,12,11.5f,21,7),Line(12,11.5f,12,21.6f),
                Line(7.5f,4.8f,16.5f,9.3f,16.5f,12.2f));
            Use(ReUIIconKind.Store,
                Line(2,3.8f,5.3f,3.8f,8.2f,15.7f,18.5f,15.7f,21.5f,7.3f,6.3f,7.3f),
                Dot(9.1f,20,1.65f),Dot(17.9f,20,1.65f));
            Use(ReUIIconKind.Captain,
                Circle(12,7.1f,4.7f),Line(3.5f,21,4.2f,17.7f,6.5f,15.7f,9.6f,14.8f,
                    14.4f,14.8f,17.5f,15.7f,19.8f,17.7f,20.5f,21,3.5f,21));
            Use(ReUIIconKind.Multiplayer,
                Circle(9,8.5f,3.8f),Arc(9,20,6.8f,5.2f,180,360),
                Arc(16.5f,8.5f,3.7f,3.7f,-90,90),Arc(16.5f,20,5.2f,5.2f,-82,0));
            Use(ReUIIconKind.Technology,
                Line(8,2.7f,16,2.7f),
                Line(9.5f,3,9.5f,9.4f,3.5f,18.4f,3.7f,20.2f,5,21.1f,19,21.1f,
                    20.3f,20.2f,20.5f,18.4f,14.5f,9.4f,14.5f,3),
                Line(6.6f,14,17.4f,14),Dot(12.2f,17.7f,1.1f));
            Use(ReUIIconKind.Skills,
                Circle(12,5.2f,2.9f),Line(12,8.1f,12,11.5f),
                Line(5.3f,15.4f,5.3f,11.5f,18.7f,11.5f,18.7f,15.4f),
                Outline(2.5f,15.4f,8.1f,15.4f,8.1f,21,2.5f,21),
                Outline(15.9f,15.4f,21.5f,15.4f,21.5f,21,15.9f,21));
            // A reel and a reference book should not both read as the same book at
            // 18 physical pixels. Use silhouettes before paint, never a tint code.
            Use(ReUIIconKind.Story,
                Outline(3,4,21,4,21,20,3,20),
                Line(3,8.6f,21,8.6f),Line(7.2f,4,10.2f,8.6f),Line(13.4f,4,16.4f,8.6f),
                Solid(11.9f,14.3f, 10,10.9f,16.2f,14.3f,10,17.7f));
            Use(ReUIIconKind.Encyclopedia,
                Outline(2.5f,4.7f,7.5f,4.7f,12,6.7f,16.5f,4.7f,21.5f,4.7f,
                    21.5f,18.5f,16.5f,18.5f,12,20.5f,7.5f,18.5f,2.5f,18.5f),
                Line(12,6.7f,12,20.5f),Line(16.5f,5.1f,16.5f,11.5f));
            Use(ReUIIconKind.StarMap,
                Outline(2.5f,5.8f,8.8f,3,15.2f,5.8f,21.5f,3,21.5f,18.2f,15.2f,21,
                    8.8f,18.2f,2.5f,21),Line(8.8f,3,8.8f,18.2f),Line(15.2f,5.8f,15.2f,21));
            Use(ReUIIconKind.SystemView,
                Circle(12,12,3.5f),Arc(12,12,9.1f,9.1f,-12,281),Dot(18.6f,5.5f,2.1f));
            Use(ReUIIconKind.GalaxyView,
                Dot(12,12,2.1f),Arc(12,10.7f,8.8f,6.8f,108,264),
                Arc(12,13.3f,8.8f,6.8f,-72,84));

            Use(ReUIIconKind.BerthBlueprint,
                Line(2,9,2,4,7,4),Line(17,4,22,4,22,9),Line(2,15,2,20,7,20),Line(17,20,22,20,22,15),
                Line(8,13.5f,12,8,16,13.5f,12,12,8,13.5f),Line(12,14,12,17));
            Use(ReUIIconKind.TitanBerth,
                Outline(12,2,20,6.8f,20,16.6f,12,22,4,16.6f,4,6.8f),
                Line(6,14.5f,12,8.5f,18,14.5f),Line(8.8f,16.2f,12,13,15.2f,16.2f));
            Use(ReUIIconKind.TitanPBerth,
                Outline(12,2,20,6.8f,20,16.6f,12,22,4,16.6f,4,6.8f),
                Line(6,14.5f,12,8.5f,18,14.5f),Line(8.8f,16.2f,12,13,15.2f,16.2f),
                Dot(12,5.9f,1f),Line(2,7,2,16),Line(22,7,22,16));

            // Equipment categories. Do not replace drawings of actual installed items.
            Use(ReUIIconKind.Shield,
                Outline(12,2.5f,20.6f,5.8f,20.2f,12.6f,18.4f,16.4f,15.4f,19.7f,
                    12,21.6f,8.6f,19.7f,5.6f,16.4f,3.8f,12.6f,3.4f,5.8f),
                Line(12,6.9f,12,16.6f));
            Use(ReUIIconKind.Energy,
                Outline(5.6f,5.4f,18.4f,5.4f,18.4f,21.5f,5.6f,21.5f),
                Line(10,2.2f,14,2.2f),
                Line(13,9.3f,9.6f,13.6f,14.4f,13.6f,11,17.9f));
            Use(ReUIIconKind.Engine,
                Outline(12,2.3f,15.3f,5.7f,16.2f,9.2f,15.3f,15.7f,8.7f,15.7f,7.8f,9.2f,8.7f,5.7f),
                Line(8,10.8f,4.7f,14.5f,4.7f,17.7f,8.7f,15.7f),
                Line(16,10.8f,19.3f,14.5f,19.3f,17.7f,15.3f,15.7f),
                Dot(12,8.6f,1.55f),Line(10.4f,19,12,21.8f,13.6f,19));
            Use(ReUIIconKind.Drone,
                Circle(5.5f,5.5f,3.1f),Circle(18.5f,5.5f,3.1f),
                Circle(5.5f,18.5f,3.1f),Circle(18.5f,18.5f,3.1f),
                Line(7.7f,7.7f,16.3f,16.3f),Line(16.3f,7.7f,7.7f,16.3f),Dot(12,12,2.9f));
            Use(ReUIIconKind.Special,
                Outline(12,2,15,8.6f,22,9.4f,16.6f,14.2f,18.2f,21.1f,
                    12,17.5f,5.8f,21.1f,7.4f,14.2f,2,9.4f,9,8.6f));
            Use(ReUIIconKind.OriginalContent,
                Outline(3,7.2f,12,2.4f,21,7.2f,12,12),
                Line(3,12,12,16.8f,21,12),Line(3,16.8f,12,21.6f,21,16.8f));
            Use(ReUIIconKind.ThreeBodyContent,
                Circle(12,5.8f,3.3f),Circle(5.7f,17.2f,3.3f),Circle(18.3f,17.2f,3.3f),
                Line(6.1f,10.8f,7.6f,8.1f),Line(16.4f,8.1f,17.9f,10.8f),Line(10.9f,17.7f,13.1f,17.7f));
            Use(ReUIIconKind.OtherContent,
                Outline(3,4.9f,9,4.9f,11.4f,7.6f,21,7.6f,21,20,3,20),
                Line(9.3f,13.7f,14.7f,13.7f),Line(12,11,12,16.4f));
            foreach (var kind in new[] { ReUIIconKind.LeftSatellite, ReUIIconKind.RightSatellite })
            {
                float sign = kind == ReUIIconKind.LeftSatellite ? -1 : 1;
                float x = 12 + sign*7.5f;
                float y = 12 - sign*3;
                Use(kind,Outline(y,3,y-5,18.5f,y,16,y+5,18.5f),
                    Solid(x,15, x,10.2f,x-3,20,x,18.5f,x+3,20));
            }

            return table;
        }

        public static void Draw(VertexHelper mesh, Rect rect, ReUIIconKind kind, Color color, float pixelsPerUnit=1f)
        {
            mesh.Clear();
            int id = (int)kind;
            if (id <= 0 || id >= Symbols.Length || Symbols[id] == null) return;
            float unit = Mathf.Min(rect.width,rect.height)/25f;
            if (unit <= .001f || color.a <= 0) return;
            var ink = new Pen(mesh,rect.center,unit,Mathf.Max(pixelsPerUnit,.01f),color);
            foreach (var path in Symbols[id]) ink.Paint(path);
        }

        private readonly struct Pen
        {
            private readonly VertexHelper mesh;
            private readonly Vector2 center;
            private readonly float unit, halfWidth, feather;
            private readonly Color32 ink, clear;

            internal Pen(VertexHelper target,Vector2 origin,float scale,float density,Color tint)
            {
                mesh = target;
                center = origin;
                unit = scale;
                halfWidth = Mathf.Clamp(.82f/density,unit,unit*1.20f);
                feather = Mathf.Min(.52f/density,.77f*halfWidth);
                ink = tint;
                clear = new Color32(ink.r,ink.g,ink.b,0);
            }

            private void V(Vector2 p, bool transparent=false) =>
                mesh.AddVert(p,transparent ? clear : ink,Vector2.zero);

            private void Quad(int a,int b,int c,int d)
            {
                mesh.AddTriangle(a,b,c);
                mesh.AddTriangle(a,c,d);
            }

            internal void Paint(Shape path)
            {
                int n=path.Points.Length;
                int first=mesh.currentVertCount;
                if (path.Style == Style.Solid)
                {
                    V(center+path.Center*unit);
                    // Find the exterior independently of screen handedness.
                    float side = Mathf.Sign(Vector2.Dot(path.Points[0]-path.Center,path.Normals[0]));
                    for (int i=0;i<n;i++)
                    {
                        var p = center+path.Points[i]*unit;
                        var outside = path.Normals[i]*(feather*side);
                        V(p-outside); V(p+outside,true);
                    }
                    for (int i=0;i<n;i++)
                    {
                        int a=first+1+i*2,b=first+1+((i+1)%n)*2;
                        mesh.AddTriangle(first,a,b);
                        Quad(a,b,b+1,a+1);
                    }
                    return;
                }
                float inner=halfWidth-feather,outer=halfWidth+feather;
                for (int i=0;i<n;i++)
                {
                    var p = center+path.Points[i]*unit;
                    var normal = path.Normals[i];
                    V(p-normal*outer,true); V(p-normal*inner);
                    V(p+normal*inner); V(p+normal*outer,true);
                }
                bool open=path.Style==Style.Line;
                for (int i=0;i<(open ? n-1 : n);i++)
                {
                    int a=first+i*4,b=first+((i+1)%n)*4;
                    for (int k=0;k<3;k++) Quad(a+k,b+k,b+k+1,a+k+1);
                }
                if (!open) return;
                Cap(center+path.Points[0]*unit,path.Normals[0]);
                Cap(center+path.Points[n-1]*unit,-path.Normals[n-1]);
            }

            private void Cap(Vector2 p, Vector2 normal)
            {
                var tangent=new Vector2(-normal.y,normal.x);
                int start=mesh.currentVertCount;
                V(p);
                const int segments=5;
                for(int k=0;k<=segments;k++)
                {
                    float angle=k*(Mathf.PI/segments);
                    var direction=normal*Mathf.Cos(angle)+tangent*Mathf.Sin(angle);
                    V(p+direction*(halfWidth-feather)); V(p+direction*(halfWidth+feather),true);
                    if(k==0)continue;
                    int a=start+k*2-1;
                    mesh.AddTriangle(start,a,a+2);
                    Quad(a,a+2,a+3,a+1);
                }
            }
        }
    }
}
