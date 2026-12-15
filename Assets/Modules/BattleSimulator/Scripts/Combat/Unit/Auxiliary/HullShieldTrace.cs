using System;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using UnityEngine;

namespace Combat.Component.Unit
{
    // The outline's art never feeds back into the physics collider.
    internal sealed class HullShieldTrace
    {
        private const int RipplePoints=21;
        private const float Lifetime=.44f;
        private readonly LineRenderer _edge;
        private LineRenderer _ripples;
        private Color _color;
        private readonly object _gate=new();
        private readonly Vector3[] _arc=new Vector3[RipplePoints];
        private Vector3[] _path;
        private float[] _distance;
        private float _length,_width,_hitLocation,_remaining,_hitStrength;
        private Vector2 _contact;
        private float _pendingStrength;
        private readonly bool _quiet;

        internal HullShieldTrace(LineRenderer edge,Color color)
        {
            _edge=edge; _color=color;
            _quiet = PlayerPrefs.GetInt("ReUI.HoloReduceMotion",0)!=0 ||
                PlayerPrefs.GetInt("graphicQuality",1)<0;
            Mode(edge);edge.loop=true;
        }

        private static void Mode(LineRenderer r)
        {
            r.useWorldSpace=false;
            r.alignment=LineAlignment.TransformZ;
            r.textureMode=LineTextureMode.Stretch;
            r.numCornerVertices=2;
            r.numCapVertices=2;
            r.sharedMaterial=CombatVisualMaterials.Line;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows=false;
        }

        internal static Vector3[] ResolveHull(IShip ship,Transform space,float scale)
        {
            if (ship==null || ship.View is not UnityEngine.Component view) return null;
            var polygon=view.GetComponent<PolygonCollider2D>();
            if (polygon==null) polygon=view.GetComponentInChildren<PolygonCollider2D>(true);
            if (polygon!=null && polygon.pathCount>0)
            {
                Vector2[] best=null; float area=0;
                for (int path=0;path<polygon.pathCount;++path)
                {
                    var points=polygon.GetPath(path);
                    float a=0;
                    for(int i=0;i<points.Length;i++)
                    {
                        var p=points[i];var q=points[(i+1)%points.Length];
                        a+=p.x*q.y-q.x*p.y;
                    }
                    if (Mathf.Abs(a)<=area || points.Length<3) continue;
                    area=Mathf.Abs(a);best=points;
                }
                if (best!=null)
                {
                    var result=new Vector3[best.Length];
                    for(var i=0;i<result.Length;i++)
                    {
                        var p=space.InverseTransformPoint(polygon.transform.TransformPoint(best[i]));
                        result[i]=new Vector3(p.x*scale,p.y*scale,0);
                    }
                    return result;
                }
            }
            var sprite=view.GetComponent<SpriteRenderer>();
            if (sprite==null) sprite=view.GetComponentInChildren<SpriteRenderer>(true);
            if (sprite==null || sprite.sprite==null) return null;
            var bounds=sprite.sprite.bounds;
            // Feather the four corners on collider-less driven props.
            var corners=new Vector3[8];
            for (int i=0;i<corners.Length;i++)
            {
                float a=(i+.5f)*Mathf.PI/4f;
                var p=space.InverseTransformPoint(sprite.transform.TransformPoint(
                    new Vector2(bounds.center.x+bounds.extents.x*Mathf.Cos(a),bounds.center.y+bounds.extents.y*Mathf.Sin(a))));
                corners[i]=new Vector3(p.x*scale,p.y*scale,0f);
            }
            return corners;
        }

        internal void Build(Vector3[] raw)
        {
            if (_edge==null || raw==null || raw.Length<3) return;
            // Round the visible sharp corners only. Exact collider stays in the
            // caller. No shift in the actual contact geometry.
            _path=new Vector3[raw.Length*2];
            _distance=new float[_path.Length+1];
            float diameter=0;
            for (int i=0;i<raw.Length;i++)
            {
                var p=raw[i]; var next=raw[(i+1)%raw.Length]; var prev=raw[(i+raw.Length-1)%raw.Length];
                _path[2*i]=Vector3.Lerp(p,prev,.13f);_path[2*i+1]=Vector3.Lerp(p,next,.13f);
                diameter=Mathf.Max(diameter,p.magnitude*2);
            }
            for(int i=0;i<_path.Length;i++)
                _distance[i+1]=_distance[i]+Vector3.Distance(_path[i],_path[(i+1)%_path.Length]);
            _length=_distance[_path.Length];
            _width=Mathf.Clamp(diameter*.009f,.007f,.027f);
            _edge.positionCount=_path.Length;
            _edge.SetPositions(_path);
            _edge.widthMultiplier=_width;
        }

        public void Hit(Vector2 contact,float strength=1f)
        {
            if (!float.IsFinite(contact.x) || !float.IsFinite(contact.y) || !(strength>0f)) return;
            lock (_gate)
            {
                if (_pendingStrength>strength) return;
                _contact=contact;_pendingStrength=strength;
            }
        }

        internal void Show(bool show,float alpha,float dt)
        {
            if (_edge==null) return;
            var visible=show && _length>.005f && alpha>.002f;
            _edge.enabled=visible;
            if (!show || _length<=.005f)
            {
                if (_ripples!=null) _ripples.enabled=false;
                _remaining=0;
                lock (_gate) _pendingStrength=0;
                return;
            }
            var line=_color;
            line.a=Mathf.Clamp01(alpha)*.33f;
            _edge.startColor=_edge.endColor=line;
            _remaining=Mathf.Max(0,_remaining-Mathf.Max(0,dt));
            lock (_gate)
            {
                if (_pendingStrength>0f && _remaining<Lifetime*.72f)
                {
                    _hitLocation=Nearest(_edge.transform.InverseTransformPoint(_contact));
                    _hitStrength=_pendingStrength;_remaining=Lifetime;
                }
                _pendingStrength=0;                     // Never replays a stale hit.
            }
            if (_remaining<=0f)
            {
                if (_ripples!=null) _ripples.enabled=false;
                return;
            }
            if (_ripples==null) CreateRipple();
            var progress=1f-_remaining/Lifetime;
            var spread=_length*(_quiet ? .065f : Mathf.Lerp(.032f,.17f,progress));
            for(var i=0;i<_arc.Length;++i)
                _arc[i]=Sample(_hitLocation+spread*(2f*i/(_arc.Length-1)-1));
            _ripples.SetPositions(_arc);
            _ripples.widthMultiplier=_width*Mathf.Lerp(2.35f,1.15f,progress);
            var color=Color.Lerp(_color,new Color(.91f,.97f,1f),.47f);
            var centerAlpha=Mathf.Min(.85f,Mathf.Lerp(.42f,.88f,Mathf.Clamp01(_hitStrength))) *
                _remaining/Lifetime * (_quiet ? .62f : 1f);
            // Change the two-color envelope through vertex colors without new
            // Gradients per hit/frame. Edge vertices are tapered structurally.
            color.a=centerAlpha;
            _ripples.startColor=_ripples.endColor=color;
            _ripples.enabled=true;
        }

        private float Nearest(Vector3 contact)
        {
            float best=float.PositiveInfinity, distance=0f;
            for (int i=0;i<_path.Length;++i)
            {
                var delta=_path[(i+1)%_path.Length]-_path[i];
                var u=Mathf.Clamp01(Vector3.Dot(contact-_path[i],delta)/Mathf.Max(.000001f,delta.sqrMagnitude));
                var error=(_path[i]+delta*u-contact).sqrMagnitude;
                if (error>=best) continue;
                best=error;distance=Mathf.Lerp(_distance[i],_distance[i+1],u);
            }
            return distance;
        }

        private Vector3 Sample(float distance)
        {
            distance=Mathf.Repeat(distance,_length);
            var i=Array.BinarySearch(_distance,distance);
            i=Mathf.Clamp(i<0 ? ~i-1 : i,0,_path.Length-1);
            var a=Mathf.InverseLerp(_distance[i],_distance[i+1],distance);
            return Vector3.Lerp(_path[i],_path[(i+1)%_path.Length],a);
        }

        private void CreateRipple()
        {
            var obj=new GameObject("Hull shield impact ripple");
            obj.transform.SetParent(_edge.transform,false);
            _ripples=obj.AddComponent<LineRenderer>();Mode(_ripples);
            _ripples.positionCount=RipplePoints;
            _ripples.sortingLayerID=_edge.sortingLayerID;
            _ripples.sortingOrder=_edge.sortingOrder+1;
            _ripples.widthCurve=new AnimationCurve(new Keyframe(0,0),new Keyframe(.31f,.87f),
                new Keyframe(.5f,1),new Keyframe(.69f,.87f),new Keyframe(1,0));
        }

        internal void Dispose()
        {
            if (_ripples!=null) UnityEngine.Object.Destroy(_ripples.gameObject);
        }
    }
}

