using System.Collections.Generic;
using System.Linq;
using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Ship;
using Combat.Component.Stats;
using Combat.Component.Unit;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using UnityEngine;

namespace Combat.Component.Systems.Devices
{
    public sealed class StrategicFieldEffect : MonoBehaviour
    {
        public enum FieldKind { DualVectorFoil, BlackHole, DarkDomain }

        public static StrategicFieldEffect Create(IScene scene, IShip owner, Vector2 position, FieldKind kind)
        {
            var gameObject = new GameObject("StrategicField_" + kind);
            gameObject.transform.position = position;
            var effect = gameObject.AddComponent<StrategicFieldEffect>();
            effect._scene = scene;
            effect._owner = owner;
            effect._kind = kind;
            effect._position = position;
            effect._radius = kind switch
            {
                FieldKind.DarkDomain => 10f,
                FieldKind.BlackHole => 10f,
                _ => 1f
            };
            if (kind == FieldKind.DualVectorFoil)
                effect._foilRadii = Enumerable.Repeat(1f, 64).ToArray();
            effect._lifetime = kind == FieldKind.BlackHole ? 5f : float.PositiveInfinity;
            effect.CreateVisual();
            if (kind == FieldKind.DualVectorFoil)
                Combat.Component.Ship.Effects.OrbitLight.Show(168, position, position);
            ActiveFields.Add(effect);
            return effect;
        }

        private void FixedUpdate()
        {
            var elapsed = Time.fixedDeltaTime;
            _age += elapsed;
            if (_age >= _lifetime)
            {
                Destroy(gameObject);
                return;
            }

            if (_kind == FieldKind.DualVectorFoil)
            {
                for (var i = 0; i < _foilRadii.Length; ++i)
                {
                    var angle = i * Mathf.PI * 2f / _foilRadii.Length;
                    var direction = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                    var nextRadius = _foilRadii[i] + 150f * elapsed;
                    if (!IsPointBlockedByDarkDomain(_position + direction * nextRadius))
                        _foilRadii[i] = nextRadius;
                }
                _radius = _foilRadii.Max();
            }

            if (_kind == FieldKind.BlackHole)
            {
                if (_blackHoleVisual != null)
                {
                    _blackHoleVisual.Rotate(0f, 0f, 38f * elapsed, Space.Self);
                    var pulse = 1f + Mathf.Sin(_age * 7f) * 0.035f;
                    _blackHoleVisual.localScale = _blackHoleBaseScale * pulse;
                }
                foreach (var field in ActiveFields.ToArray())
                {
                    if (field == null || field == this || field._kind != FieldKind.DualVectorFoil) continue;
                    if (Vector2.Distance(_position, field._position) <= _radius + field._radius)
                        Destroy(field.gameObject);
                }
            }

            lock (_scene.Units.LockObject)
            {
                // UnitList.Items is itself a versioned, immutable snapshot.
                // Capture it once; cloning the array per field per tick does not add isolation.
                var snapshot = _scene.Units.Items;
                for (var unitIndex = 0; unitIndex < snapshot.Count; ++unitIndex)
                {
                    var unit = snapshot[unitIndex];
                    if (unit == null || !unit.IsActive()) continue;
                    var delta = _position - unit.Body.WorldPosition();
                    if (delta.sqrMagnitude > _radius * _radius) continue;

                    if (_kind == FieldKind.BlackHole)
                    {
                        if (unit.Type.Class != UnitClass.Ship && unit.Type.Class != UnitClass.Drone)
                        {
                            unit.Vanish();
                            continue;
                        }
                        var distance = Mathf.Max(0.35f, delta.magnitude);
                        var direction = delta / distance;
                        // A steep inverse-square pull with strong edge force makes
                        // the field effective against heavy ships as well as small
                        // units, while velocity damping prevents orbiting escape.
                        var normalizedDistance = Mathf.Clamp01(distance / _radius);
                        var pullStrength = Mathf.Lerp(12000f, 2200f, normalizedDistance);
                        var pull = direction * pullStrength * elapsed;
                        var damping = -unit.Body.Velocity * (2.5f * elapsed);
                        unit.Body.ApplyAcceleration(pull + damping);
                        if (unit is IShip blackHoleTarget)
                            blackHoleTarget.Affect(new Impact { TrueDamage = 500f * elapsed }, _owner);
                    }
                    else if (_kind == FieldKind.DualVectorFoil)
                    {
                        if (unit is IShip foilTarget)
                        {
                            if (_owner != null && !CombatRelations.AreEnemies(_owner.Type, foilTarget.Type)) continue;
                            if (foilTarget.Systems.All.OfType<LowDimensionalProjectionDevice>().Any()) continue;
                            var angle = Mathf.Atan2(-delta.y, -delta.x);
                            if (angle < 0f) angle += Mathf.PI * 2f;
                            var segment = Mathf.FloorToInt(angle / (Mathf.PI * 2f) * _foilRadii.Length) % _foilRadii.Length;
                            if (delta.magnitude > _foilRadii[segment]) continue;
                            // Affect queues native destruction for the following ship tick.
                            // Remember only a real, unrescued hull transition in THIS debit.
                            bool liveHull = foilTarget.Stats?.IsAlive == true;
                            foilTarget.Affect(new Impact { TrueDamage = 2100000000f * elapsed }, _owner);
                            if (liveHull && !foilTarget.Stats.IsAlive) FoilLamina.Observe(foilTarget, _position);
                        }
                    }
                    else if (_kind == FieldKind.DarkDomain)
                    {
                        if (ShipStats.IsFourDimensionalUnit(unit)) continue;
                        if (unit.Type.Class == UnitClass.Missile || unit.Type.Class == UnitClass.EnergyBolt)
                        {
                            unit.Vanish();
                            continue;
                        }
                        if (unit is IShip ship && !ship.Systems.All.OfType<WarpDrive>().Any(drive => drive.IsWarping))
                        {
                            var max = Mathf.Max(0.5f, ship.Engine.MaxVelocity * 0.1f);
                            if (unit.Body.Velocity.sqrMagnitude > max * max)
                                unit.Body.ApplyAcceleration(unit.Body.Velocity.normalized * max - unit.Body.Velocity);
                        }
                    }
                }
            }
            UpdateVisual();
        }

        private void CreateVisual()
        {
            _line = gameObject.AddComponent<LineRenderer>();
            _line.useWorldSpace = true;
            _line.loop = true;
            _line.positionCount = 64;
            _line.widthMultiplier = _kind switch
            {
                FieldKind.DualVectorFoil => .09f,
                FieldKind.DarkDomain => .45f,
                _ => .25f
            };
            _line.sharedMaterial = Combat.Component.Ship.Effects.CombatVisualMaterials.Line;
            _line.sortingOrder = 25;
            _line.startColor = _line.endColor = _kind switch
            {
                FieldKind.DualVectorFoil => new Color(.80f, .95f, 1f, .84f),
                FieldKind.BlackHole => new Color(0.35f, 0.1f, 0.8f, 0.9f),
                _ => new Color(.16f, .21f, .38f, .8f)
            };
            _edgeGlow=CreateGlowLine("Strategic field luminous edge",24,64);
            _edgeGlow.loop=true;
            if(_kind==FieldKind.BlackHole)
                for(int i=0;i<_accretion.Length;i++)_accretion[i]=CreateGlowLine("Accretion stream "+i,32+i,65);
            if (_kind == FieldKind.DualVectorFoil)
                _fold = new FoilFront(transform);
            else if (_kind == FieldKind.BlackHole)
                CreateBlackHoleVisual();
            UpdateVisual();
        }

        private void UpdateVisual()
        {
            if (_line == null) return;
            for (var i = 0; i < _line.positionCount; ++i)
            {
                var angle = i * Mathf.PI * 2f / _line.positionCount;
                var radius = _kind == FieldKind.DualVectorFoil && _foilRadii != null ? _foilRadii[i] : _radius;
                _outlinePoints[i] = _position + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
            }
            _line.SetPositions(_outlinePoints);
            _edgeGlow.SetPositions(_outlinePoints);
            _edgeGlow.startWidth=_edgeGlow.endWidth=_line.widthMultiplier*5;
            var edgeColor=_kind==FieldKind.DarkDomain?new Color(.23f,.32f,.8f,.45f):_line.startColor;
            edgeColor.a*=.7f;_edgeGlow.startColor=_edgeGlow.endColor=edgeColor;
            if(_kind==FieldKind.BlackHole)
                for(int ring=0;ring<_accretion.Length;ring++)
                {
                    for(int i=0;i<_accretionPoints.Length;i++)
                    {
                        var a=i*Mathf.PI*1.72f/64+_age*(.65f+ring*.19f)+ring*2.1f;
                        var r=_radius*(.48f+ring*.16f);
                        _accretionPoints[i]=_position+new Vector2(Mathf.Cos(a)*r,Mathf.Sin(a)*r*.35f);
                    }
                    var stream=_accretion[ring];stream.SetPositions(_accretionPoints);
                    stream.startWidth=.65f;stream.endWidth=.06f;
                    stream.startColor=new Color(1,.64f+ring*.08f,.28f,.8f);
                    stream.endColor=new Color(.48f,.24f,1,0);
                }
            _fold?.Draw(_foilRadii);
        }

        private LineRenderer CreateGlowLine(string label,int sortingOrder,int count)
        {
            var child=new GameObject(label);child.transform.SetParent(transform,false);
            var line=child.AddComponent<LineRenderer>();line.useWorldSpace=true;line.positionCount=count;
            line.sortingOrder=sortingOrder;line.sharedMaterial=Combat.Component.Ship.Effects.CombatVisualMaterials.Glow;
            return line;
        }

        private void CreateBlackHoleVisual()
        {
            var visual = new GameObject("BlackHoleAccretionDisk");
            visual.transform.SetParent(transform, false);
            _blackHoleVisual = visual.transform;
            _blackHoleBaseScale = new Vector3(_radius, _radius, 1f);
            _blackHoleVisual.localScale = _blackHoleBaseScale;
            visual.AddComponent<MeshFilter>().sharedMesh=Combat.Component.View.ModProjectileVisual.Quad;
            var renderer = visual.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=Combat.Component.Ship.Effects.CombatVisualMaterials.Energy;
            var properties=new MaterialPropertyBlock();properties.SetFloat("_Kind",2);
            properties.SetColor("_Color",new Color(.55f,.25f,1));renderer.SetPropertyBlock(properties);
            renderer.sortingOrder = 31;
        }

        private static Sprite BlackHoleSprite
        {
            get
            {
                if (_blackHoleSprite != null) return _blackHoleSprite;
                const int size = 192;
                var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
                {
                    name = "BlackHoleAccretionDisk",
                    filterMode = FilterMode.Bilinear,
                    wrapMode = TextureWrapMode.Clamp
                };
                var pixels = new Color32[size * size];
                var center = (size - 1) * 0.5f;
                for (var y = 0; y < size; ++y)
                for (var x = 0; x < size; ++x)
                {
                    var dx = (x - center) / center;
                    var dy = (y - center) / center;
                    var distance = Mathf.Sqrt(dx * dx + dy * dy);
                    var angle = Mathf.Atan2(dy, dx);
                    Color color;
                    if (distance < 0.30f)
                        color = new Color(0f, 0f, 0.008f, 1f);
                    else if (distance < 0.52f)
                    {
                        var ring = Mathf.Clamp01(1f - Mathf.Abs(distance - 0.405f) / 0.115f);
                        var streak = 0.72f + 0.28f * Mathf.Sin(angle * 9f + distance * 38f);
                        color = Color.Lerp(new Color(0.38f, 0.04f, 0.85f, ring),
                            new Color(1f, 0.46f, 0.06f, ring), streak);
                    }
                    else
                    {
                        var glow = Mathf.Clamp01((0.92f - distance) / 0.40f);
                        color = new Color(0.18f, 0.03f, 0.48f, glow * 0.42f);
                    }
                    pixels[y * size + x] = color;
                }
                texture.SetPixels32(pixels);
                texture.Apply(false, true);
                _blackHoleSprite = Sprite.Create(texture, new Rect(0, 0, size, size),
                    new Vector2(0.5f, 0.5f), size);
                return _blackHoleSprite;
            }
        }

        public static bool TryBlockRay(Vector2 origin, Vector2 direction, float maxRange, out float distance)
        {
            distance = maxRange;
            var blocked = false;
            var normalized = direction.normalized;
            foreach (var field in ActiveFields)
            {
                if (field == null || (field._kind != FieldKind.BlackHole && field._kind != FieldKind.DarkDomain)) continue;
                var toCenter = field._position - origin;
                var along = Mathf.Clamp(Vector2.Dot(toCenter, normalized), 0f, maxRange);
                var closest = origin + normalized * along;
                if (Vector2.Distance(closest, field._position) > field._radius) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, along - field._radius));
                blocked = true;
            }
            return blocked;
        }

        public static bool IsBlockedByDarkDomain(Vector2 position, float radius)
        {
            if (WarpTrailEffect.IsInsideAnyTrail(position, radius)) return true;
            foreach (var item in ActiveFields)
                if (item != null && item._kind == FieldKind.DarkDomain &&
                    Vector2.Distance(item._position, position) <= item._radius + radius) return true;
            return false;
        }

        private static bool IsPointBlockedByDarkDomain(Vector2 position)
        {
            if (WarpTrailEffect.IsInsideAnyTrail(position, 0f)) return true;
            foreach (var item in ActiveFields)
                if (item != null && item._kind == FieldKind.DarkDomain &&
                    Vector2.Distance(item._position, position) <= item._radius) return true;
            return false;
        }

        public static void ClearAll()
        {
            foreach (var field in ActiveFields.ToArray())
                if (field != null) Destroy(field.gameObject);
            ActiveFields.Clear();
            FoilLamina.ClearScene();
        }

        private void OnDestroy()
        {
            ActiveFields.Remove(this);
            _fold?.Dispose();
        }

        private static readonly List<StrategicFieldEffect> ActiveFields = new();
        private IScene _scene;
        private IShip _owner;
        private FieldKind _kind;
        private Vector2 _position;
        private float _radius;
        private float _lifetime;
        private float _age;
        private LineRenderer _line;
        private LineRenderer _edgeGlow;
        private readonly LineRenderer[] _accretion=new LineRenderer[3];
        private readonly Vector3[] _accretionPoints=new Vector3[65];
        private FoilFront _fold;
        private readonly Vector3[] _outlinePoints = new Vector3[64];
        private float[] _foilRadii;
        private Transform _blackHoleVisual;
        private Vector3 _blackHoleBaseScale;
        private static Sprite _blackHoleSprite;
    }
}
