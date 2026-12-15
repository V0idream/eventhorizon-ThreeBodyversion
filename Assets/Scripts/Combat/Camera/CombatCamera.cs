using UnityEngine;
using Combat.Scene;
using GameServices.Settings;
using Zenject;

namespace Combat
{
	namespace Camera
	{
		[RequireComponent(typeof(UnityEngine.Camera))]
		public class CombatCamera : MonoBehaviour 
		{
			[SerializeField] GameObject Background;
			[SerializeField] float MinSize = 5;
            [SerializeField] float MaxSize = 25;
            //[SerializeField] float Border = 5;
			[SerializeField] float ZoomSpeed = 5;
			[SerializeField] float LinearSpeed = 5;
            [SerializeField] private float ZoomOverride = -1;

		    [Inject]
		    private void Initialize(IScene scene, GameSettings gameSettings)
		    {
		        _scene = scene;
		        _gameSettings = gameSettings;
		    }

            private void Start()
			{
                _lens = GetComponent<UnityEngine.Camera>();
                (_scene as global::Combat.Scene.Scene)?.PublishSight(_lens);
                _zoom = ZoomOverride >= 0 ? ZoomOverride : _gameSettings.CameraZoom;
			}
			
            private UnityEngine.Camera _lens;
            private void OnDisable() => (_scene as global::Combat.Scene.Scene)?.PublishSight(null);

			private void LateUpdate()
			{
				if (_scene.Settings.RtsMode)
                {
                    (_scene as global::Combat.Scene.Scene)?.PublishSight(_lens);
                    if (Background != null) Background.Move(transform.position);
                    return;
                }
				var camera = _lens;
				var viewRect = _scene.ViewRect;
                // Observe arrival from its landing point instead of chasing the fast-moving hull.
                if (_scene.PlayerShip is Combat.Component.Ship.Ship arriving && arriving.IsArriving)
                    viewRect.center = arriving.ArrivalDestination;
				var requestedZoom = CalculateExtendedZoom(_zoom);
				var orthographicSize = Mathf.Clamp(
					0.5f * Mathf.Max(viewRect.width / camera.aspect, viewRect.height),
					requestedZoom,
					MaxSize * 10f);
				var delta = Mathf.Min(ZoomSpeed*Time.unscaledDeltaTime, 1);
				camera.orthographicSize += (orthographicSize - camera.orthographicSize)*delta;
				var position = Vector2.Lerp(transform.position, viewRect.center, LinearSpeed*Time.unscaledDeltaTime);
				gameObject.Move(position);
                (_scene as global::Combat.Scene.Scene)?.PublishSight(camera);

				if (Background != null)
					Background.Move(position);
			}

			private float CalculateExtendedZoom(float value)
			{
				// Keep the original midpoint exactly unchanged while extending
				// both ends of the setting to ten times the original limits.
				const float midpoint = 0.5f;
				var originalMidZoom = Mathf.Lerp(MinSize, MaxSize, midpoint);
				if (value <= midpoint)
					return Mathf.Lerp(MinSize * 0.1f, originalMidZoom, Mathf.Clamp01(value / midpoint));

				return Mathf.Lerp(originalMidZoom, MaxSize * 10f,
					Mathf.Clamp01((value - midpoint) / midpoint));
			}

			private float _zoom;
            private IScene _scene;
		    private GameSettings _gameSettings;
		}
    }
}
