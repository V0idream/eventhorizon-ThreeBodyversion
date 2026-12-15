using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Combat.Collision;
using Combat.Component.Body;
using Combat.Component.Ship;
using Combat.Component.Ship.Effects;
using Combat.Component.Unit.Classification;
using Combat.Scene;
using Combat.Unit;
using UnityEngine;

namespace Combat.Component.Systems.Devices
{
    /// <summary>
    /// A procedural field whose quad is exactly the size of the complete
    /// toroidal battle area. Rendering is one draw call and collision uses the
    /// same world-space equations, so Colossal maps do not require thousands
    /// of LineRenderer objects.
    /// </summary>
    public sealed class TimeRiftField : MonoBehaviour
    {
        public static void Spawn(IScene scene, IShip owner, int count, float lifetime)
        {
            var root = new GameObject("TimeRiftField.WorldCoverage");
            var field = root.AddComponent<TimeRiftField>();
            field.Initialize(scene, owner, count, Mathf.Max(3f, lifetime));
            ActiveFields.Add(field);
        }

        public static void ClearAll()
        {
            for (var i = ActiveFields.Count - 1; i >= 0; --i)
                if (ActiveFields[i]) Destroy(ActiveFields[i].gameObject);
            ActiveFields.Clear();
        }

        private void Initialize(IScene scene, IShip owner, int count, float lifetime)
        {
            _scene = scene;
            _owner = owner;
            _remaining = lifetime;
            _fieldOrigin = scene.ViewPoint;
            _visualCenter = scene.ViewPoint;
            _spacing = Mathf.Clamp(30f - Mathf.Max(1, count) * 0.75f, 18f, 26f);
            CreateWorldCoveringVisual();
        }

        private void CreateWorldCoveringVisual()
        {
            var shader = Shader.Find("ThreeBody/TimeRiftField");
            if (!shader)
            {
                Debug.LogError("ThreeBody/TimeRiftField shader is missing");
                return;
            }

            _material = new Material(shader);
            _material.SetFloat(SpacingId, _spacing);
            // Keep the procedural equations anchored to the activation point.
            // The mesh may follow the active toroidal map cell, but the rifts
            // themselves must never move with the player or camera.
            _material.SetVector(FieldCenterId, _fieldOrigin);

            _mesh = new Mesh { name = "TimeRiftFullBattlefieldQuad" };
            var halfWidth = _scene.Settings.AreaWidth * 0.5f;
            var halfHeight = _scene.Settings.AreaHeight * 0.5f;
            _mesh.vertices = new[]
            {
                new Vector3(-halfWidth, -halfHeight), new Vector3(-halfWidth, halfHeight),
                new Vector3(halfWidth, halfHeight), new Vector3(halfWidth, -halfHeight),
            };
            _mesh.uv = new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right };
            _mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            _mesh.RecalculateBounds();

            transform.position = _visualCenter;
            var filter = gameObject.AddComponent<MeshFilter>();
            filter.sharedMesh = _mesh;
            var renderer = gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = _material;
            renderer.sortingOrder = 38;
        }

        private void Update()
        {
            var elapsedTime = Time.deltaTime;
            _remaining -= elapsedTime;
            KeepVisualOverBattlefield();
            if (_remaining <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            // Collision geometry is a large persistent field, but it does not
            // need render-frame frequency. A fixed 20 Hz sample bounds latency
            // to 50 ms while removing repeated all-ship scans on high-refresh
            // displays and during camera-only frames.
            _collisionAccumulator += elapsedTime;
            if (_collisionAccumulator < CollisionInterval)
                return;

            _collisionAccumulator = 0f;
            ProcessCollisions();
        }

        private void ProcessCollisions()
        {
            lock (_scene.Ships.LockObject)
            {
                foreach (var ship in _scene.Ships.Items)
                {
                    if (ship == null || !ship.IsActive() || ship == _owner ||
                        ship.Stats == null || !ship.Stats.IsAlive || ship.Systems == null ||
                        !CombatRelations.AreEnemies(_owner.Type, ship.Type) ||
                        SmallUniverseTransitEffect.IsInTransit(ship))
                        continue;

                    var position = ship.Body.WorldPosition();
                    var collisionWidth = Mathf.Max(1.5f, ship.Body.WorldScale() * 0.45f);
                    if (RiftDistance(position) > collisionWidth) continue;

                    if (!TryShear(ship, Time.timeAsDouble, out var shear)) continue;
                    var destination = FindRiftFreePosition();
                    if (!FourSpaceAegisDevice.CaptureHullLoss(ship, _owner, shear))
                        ship.Stats.Armor.Get(shear);
                    ship.Affect(new Impact { EnergyDamage = 500f }, _owner);
                    MoveWorld(ship.Body, destination);
                    Stop(ship.Body);
                    foreach (var system in ship.Systems.All)
                        if (system is IDevice && system is SystemBase systemBase)
                            systemBase.ResetCooldown();
                    ThreeBodySpatialVisuals.PlayRiftTeleport(position, destination);
                }
            }
        }

        private float RiftDistance(Vector2 worldPosition)
        {
            var p = worldPosition - _fieldOrigin;
            var horizontal = PeriodicDistance(p.y + Mathf.Sin(p.x * 0.19f) * 1.35f, _spacing);
            var vertical = PeriodicDistance(p.x + Mathf.Sin(p.y * 0.17f + 1.7f) * 1.35f, _spacing);
            var diagonalA = PeriodicDistance((p.x + p.y) * 0.7071068f +
                                             Mathf.Sin((p.x - p.y) * 0.11f) * 1.65f,
                _spacing * 1.37f);
            var diagonalB = PeriodicDistance((p.x - p.y) * 0.7071068f +
                                             Mathf.Sin((p.x + p.y) * 0.13f + 2.4f) * 1.65f,
                _spacing * 1.61f);
            return Mathf.Min(horizontal, vertical, diagonalA, diagonalB);
        }

        private static float PeriodicDistance(float value, float spacing)
        {
            var wrapped = Mathf.Repeat(value + spacing * 0.5f, spacing) - spacing * 0.5f;
            return Mathf.Abs(wrapped);
        }

        private Vector2 FindRiftFreePosition()
        {
            var currentCenter = _scene.ViewPoint;
            var halfWidth = _scene.Settings.AreaWidth * 0.5f;
            var halfHeight = _scene.Settings.AreaHeight * 0.5f;
            var bestCandidate = currentCenter;
            var bestDistance = -1f;
            for (var attempt = 0; attempt < 120; attempt++)
            {
                var candidate = new Vector2(Random.Range(currentCenter.x - halfWidth, currentCenter.x + halfWidth),
                    Random.Range(currentCenter.y - halfHeight, currentCenter.y + halfHeight));
                var distance = RiftDistance(candidate);
                if (distance > bestDistance)
                {
                    bestDistance = distance;
                    bestCandidate = candidate;
                }
                if (distance >= 4.5f) return candidate;
            }
            return bestCandidate;
        }

        private void KeepVisualOverBattlefield()
        {
            // Scene units are wrapped into the battlefield-sized toroidal cell
            // around ViewPoint. Move only the covering quad into that cell;
            // FieldCenter remains immutable, so neither visual nor collision
            // equations shift when the player crosses an edge.
            _visualCenter = _scene.ViewPoint;
            transform.position = _visualCenter;
        }

        // All fields share a short invulnerability window per live hull, not
        // a per-caster timer. Weak keys do not retain departed units. Scaled game
        // time stops in pause, and this field only checks on its main-thread pass.
        private static readonly ConditionalWeakTable<IShip, Contact> LastContact = new();
        private sealed class Contact { public double Next; }
        private readonly Dictionary<IShip, int> _crossings = new();
        private bool TryShear(IShip ship, double now, out float shear)
        {
            shear = 0f;
            int tier = Constructor.CivilizationTier.NativeFactionTier(ship.Specification?.Stats?.ShipModel?.Faction?.Id.Value);
            bool superior = tier > Constructor.CivilizationTier.DeviceTier(966);
            _crossings.TryGetValue(ship, out int count);
            if (count >= (superior ? 1 : 3)) return false;
            if (!LastContact.TryGetValue(ship, out var state))
            {
                state = new Contact();
                LastContact.Add(ship, state);
            }
            if (now < state.Next) return false;
            shear = Mathf.Min(superior ? 24000f : 90000f, ship.Stats.Armor.Value * (superior ? .05f : .20f));
            if (!(shear > 0f)) return false;
            _crossings[ship] = count + 1;
            state.Next = now + RetriggerDelay;
            return true;
        }

        private static void Stop(IBody body)
        {
            if (body is RigidBodyAdapter rigidBody)
            {
                rigidBody.Velocity = Vector2.zero;
                rigidBody.AngularVelocity = 0f;
            }
            else
            {
                body.ApplyAcceleration(-body.Velocity);
                body.ApplyAngularAcceleration(-body.AngularVelocity);
            }
        }

        private static void MoveWorld(IBody body, Vector2 worldPosition) =>
            body.Move(body.Parent == null ? worldPosition : body.WorldPositionToLocal(worldPosition));

        private void OnDestroy()
        {
            ActiveFields.Remove(this);
            _crossings.Clear();
            if (_material) Destroy(_material);
            if (_mesh) Destroy(_mesh);
        }

        private static readonly int SpacingId = Shader.PropertyToID("_Spacing");
        private static readonly int FieldCenterId = Shader.PropertyToID("_FieldCenter");
        private static readonly List<TimeRiftField> ActiveFields = new();
        private IScene _scene;
        private IShip _owner;
        private Material _material;
        private Mesh _mesh;
        private Vector2 _fieldOrigin;
        private Vector2 _visualCenter;
        private float _spacing;
        private float _remaining;
        private float _collisionAccumulator;
        private const float RetriggerDelay = 5f;
        private const float CollisionInterval = 0.05f;
    }
}
