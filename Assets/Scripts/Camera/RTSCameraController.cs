using InterventionWars.DebugTools;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace InterventionWars.CameraControl
{
    /// <summary>
    /// Camara tactica RTS del GDD §04 sobre Input System: desplazamiento por teclado, bordes de
    /// pantalla y stick izquierdo, zoom por rueda/stick derecho, y orbita con Q/E o arrastre del
    /// boton central. Hereda de RTSCameraFocusTarget para que MapDebugPanel delegue el encuadre
    /// del teletransporte en vez de añadir un LookAtPoint que pelearia con la rotacion manual.
    /// </summary>
    public class RTSCameraController : RTSCameraFocusTarget
    {
        [Header("Encuadre")]
        [Tooltip("Distancia minima de la camara al punto de mira.")]
        [SerializeField] private float minDistance = 18f;
        [Tooltip("Distancia maxima de la camara al punto de mira.")]
        [SerializeField] private float maxDistance = 420f;
        [Tooltip("Fraccion de distancia que se gana o pierde por muesca de rueda.")]
        [SerializeField] private float zoomStep = 0.12f;
        [Tooltip("Muescas de zoom por segundo que aplican las teclas y el stick (independiente de los FPS).")]
        [SerializeField] private float zoomStepsPerSecond = 6f;
        [SerializeField] private float minPitch = 22f;
        [SerializeField] private float maxPitch = 80f;

        [Header("Desplazamiento")]
        [Tooltip("Metros por segundo del paneo a la distancia de referencia.")]
        [SerializeField] private float panSpeed = 90f;
        [SerializeField] private float panReferenceDistance = 60f;
        [Tooltip("Ancho en pixeles de la franja de borde que desplaza la camara.")]
        [SerializeField] private float edgeScrollPixels = 12f;
        [SerializeField] private float rotationSpeed = 90f;
        [SerializeField] private float dragRotationSpeed = 4.5f;

        [Header("Suavizado")]
        [SerializeField] private float smoothTime = 0.12f;

        [Header("Seguimiento")]
        [Tooltip("Con qué objetivo se ancla la cámara al pulsar ESPACIO.")]
        [SerializeField] private Transform followTarget;
        [SerializeField] private float followSmoothTime = 0.45f;
        [Tooltip("Distancia a la que se encuadra el escuadrón al anclarse al héroe (estilo Halo Wars).")]
        [SerializeField] private float followDistance = 38f;
        [Tooltip("Inclinación táctica al anclarse: más cenital que el encuadre autoral, para ver el escuadrón.")]
        [SerializeField] private float followPitch = 57f;

        [Header("Limites del terreno")]
        [SerializeField] private Terrain terrain;
        [SerializeField] private float terrainMargin = 12f;
        [SerializeField] private float minHeightAboveGround = 6f;

        private Vector3 focus;
        private Vector3 targetFocus;
        private float distance = 120f;
        private float targetDistance = 120f;
        private float yaw;
        private float targetYaw;
        private float pitch = 55f;
        private float targetPitch = 55f;

        private Vector3 focusVelocity;
        private float distanceVelocity;
        private float yawVelocity;
        private float pitchVelocity;

        /// <summary>Punto de mira actual sobre el terreno.</summary>
        public Vector3 Focus => focus;

        /// <summary>Distancia actual entre camara y punto de mira.</summary>
        public float Distance => distance;

        /// <summary>Orientacion actual: yaw y pitch en grados.</summary>
        public Vector2 Orbit => new Vector2(yaw, pitch);

        private void Start()
        {
            if (!terrain) terrain = Terrain.activeTerrain;

            // Se adopta el encuadre autoral de la escena en lugar de imponer uno, para no dar un salto al entrar en Play Mode.
            pitch = Mathf.Clamp(NormalizeAngle(transform.eulerAngles.x), minPitch, maxPitch);
            yaw = transform.eulerAngles.y;

            Quaternion view = Quaternion.Euler(pitch, yaw, 0f);
            if (TryFocusAlongView(view, out Vector3 framed))
            {
                focus = framed;
                distance = Mathf.Clamp(Vector3.Distance(transform.position, framed), minDistance, maxDistance);
            }
            else
            {
                // La camara autoral mira fuera del terreno (p.ej. desde el borde sur): se encuadra el
                // punto bajo ella y se conserva su altura en vez de arrastrar el foco a una esquina.
                focus = GroundBelowCamera();
                float sinPitch = Mathf.Max(0.087f, Mathf.Sin(pitch * Mathf.Deg2Rad));
                distance = Mathf.Clamp((transform.position.y - focus.y) / sinPitch, minDistance, maxDistance);
            }

            focus = ClampToTerrain(focus);
            targetFocus = focus;
            targetDistance = distance;
            targetYaw = yaw;
            targetPitch = pitch;
            ApplyTransform();
        }

        private void LateUpdate()
        {
            float dt = Mathf.Max(Time.unscaledDeltaTime, 0.0001f);
            ReadInput(dt);

            // Cámara anclada al héroe: sigue su posición mientras no se mande otra cosa.
            if (followTarget)
                targetFocus = followTarget.position;

            targetFocus = ClampToTerrain(targetFocus);
            targetDistance = Mathf.Clamp(targetDistance, minDistance, maxDistance);
            targetPitch = Mathf.Clamp(targetPitch, minPitch, maxPitch);

            float follow = followTarget && (targetFocus - followTarget.position).sqrMagnitude < 0.0001f ? followSmoothTime : smoothTime;
            focus = Vector3.SmoothDamp(focus, targetFocus, ref focusVelocity, follow, Mathf.Infinity, dt);
            distance = Mathf.SmoothDamp(distance, targetDistance, ref distanceVelocity, smoothTime, Mathf.Infinity, dt);
            yaw = Mathf.SmoothDampAngle(yaw, targetYaw, ref yawVelocity, smoothTime, Mathf.Infinity, dt);
            pitch = Mathf.SmoothDampAngle(pitch, targetPitch, ref pitchVelocity, smoothTime, Mathf.Infinity, dt);

            ApplyTransform();
        }

        private void ReadInput(float dt)
        {
            Vector2 pan = Vector2.zero;
            float yawDelta = 0f, pitchDelta = 0f, zoomDelta = 0f;

            var keyboard = Keyboard.current;
            var mouse = Mouse.current;
            var pad = Gamepad.current;

            if (keyboard != null)
            {
                if (keyboard.spaceKey.wasPressedThisFrame) ToggleFollow();
                if (keyboard.wKey.isPressed || keyboard.upArrowKey.isPressed) pan.y += 1f;
                if (keyboard.sKey.isPressed || keyboard.downArrowKey.isPressed) pan.y -= 1f;
                if (keyboard.dKey.isPressed || keyboard.rightArrowKey.isPressed) pan.x += 1f;
                if (keyboard.aKey.isPressed || keyboard.leftArrowKey.isPressed) pan.x -= 1f;
                if (keyboard.eKey.isPressed) yawDelta += 1f;
                if (keyboard.qKey.isPressed) yawDelta -= 1f;
                if (keyboard.rKey.isPressed) pitchDelta += 1f;
                if (keyboard.fKey.isPressed) pitchDelta -= 1f;
                if (keyboard.zKey.isPressed || keyboard.equalsKey.isPressed) zoomDelta += 1f;
                if (keyboard.xKey.isPressed || keyboard.minusKey.isPressed) zoomDelta -= 1f;
            }

            if (pad != null)
            {
                pan += pad.leftStick.ReadValue();
                pan += pad.dpad.ReadValue();
                yawDelta += pad.rightStick.ReadValue().x * 0.8f;
                zoomDelta += pad.rightStick.ReadValue().y;
            }

            if (mouse != null)
            {
                Vector2 pointer = mouse.position.ReadValue();
                bool pointerInView = pointer.x >= 0f && pointer.y >= 0f
                                     && pointer.x < Screen.width && pointer.y < Screen.height;
                if (edgeScrollPixels > 0f && pointerInView && Application.isFocused && !PointerOverUI())
                {
                    if (pointer.x <= edgeScrollPixels) pan.x -= 1f;
                    else if (pointer.x >= Screen.width - edgeScrollPixels) pan.x += 1f;
                    if (pointer.y <= edgeScrollPixels) pan.y -= 1f;
                    else if (pointer.y >= Screen.height - edgeScrollPixels) pan.y += 1f;
                }

                if (mouse.middleButton.isPressed)
                {
                    Vector2 delta = mouse.delta.ReadValue();
                    yawDelta += delta.x * dragRotationSpeed * dt;
                    pitchDelta -= delta.y * dragRotationSpeed * dt;
                }

                // La rueda es una entrada discreta: cada muesca vale un zoomStep exacto.
                float wheel = mouse.scroll.ReadValue().y / 120f;
                if (Mathf.Abs(wheel) > 0.0001f)
                    targetDistance *= Mathf.Pow(1f - zoomStep, wheel);
            }

            pan = Vector2.ClampMagnitude(pan, 1f);
            if (pan.sqrMagnitude > 0.0001f)
            {
                // Cualquier paneo manual suelta el ancla del héroe.
                if (followTarget) followTarget = null;
                // Paneo en el plano del mundo: al alejar el zoom, el desplazamiento gana metros para sentirse igual.
                float speed = panSpeed * Mathf.Clamp(distance / panReferenceDistance, 0.4f, 6f);
                Quaternion flat = Quaternion.Euler(0f, targetYaw, 0f);
                targetFocus += (flat * new Vector3(pan.x, 0f, pan.y)).normalized * (speed * pan.magnitude * dt);
            }

            targetYaw += yawDelta * rotationSpeed * dt;
            targetPitch -= pitchDelta * rotationSpeed * dt;
            if (Mathf.Abs(zoomDelta) > 0.0001f)
                targetDistance *= Mathf.Pow(1f - zoomStep, zoomDelta * zoomStepsPerSecond * dt);
        }

        private static bool PointerOverUI() =>
            EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        /// <summary>ESPACIO: alterna entre cámara libre y cámara anclada al héroe.</summary>
        private void ToggleFollow()
        {
            if (followTarget)
            {
                StopFollowing();
                Debug.Log("[Cámara] Libre");
                return;
            }

            var leader = Units.SquadLeader.Instance;
            if (!leader)
            {
                Debug.Log("[Cámara] No hay héroe en esta escena");
                return;
            }

            Follow(leader.transform);
            Debug.Log("[Cámara] Siguiendo al héroe");
        }

        private void ApplyTransform()
        {
            Quaternion view = Quaternion.Euler(pitch, yaw, 0f);
            Vector3 back = view * Vector3.back;

            float usable = distance;
            if (TryRaycastTerrain(focus + Vector3.up * (minHeightAboveGround * 0.5f), back, out RaycastHit block))
                usable = Mathf.Min(usable, Mathf.Max(minDistance * 0.5f, block.distance - 1f));

            Vector3 position = focus + back * usable;
            if (terrain)
            {
                float ground = SampleTerrainHeight(position);
                if (position.y < ground + minHeightAboveGround) position.y = ground + minHeightAboveGround;
            }

            transform.SetPositionAndRotation(position, view);
        }

        /// <summary>Ancla la cámara a un objetivo (héroe) y lo encuadra al instante.</summary>
        public void Follow(Transform target)
        {
            followTarget = target;
            if (!target) return;
            focus = targetFocus = ClampToTerrain(target.position);
            focusVelocity = Vector3.zero;
            // Encuadre táctico: se acerca a la distancia de escuadrón para que las unidades se lean.
            targetDistance = Mathf.Clamp(followDistance, minDistance, maxDistance);
            targetPitch = Mathf.Clamp(followPitch, minPitch, maxPitch);
            ApplyTransform();
        }

        /// <summary>Suelta el ancla sin mover la cámara.</summary>
        public void StopFollowing()
        {
            followTarget = null;
        }

        public bool IsFollowing => followTarget != null;

        /// <summary>Encuadre inmediato (teletransporte del MapDebugPanel): sin suavizado para que el salto sea exacto.</summary>
        public override void FocusOn(Vector3 worldPosition)
        {
            focus = targetFocus = ClampToTerrain(worldPosition);
            focusVelocity = Vector3.zero;
            yaw = targetYaw;
            pitch = targetPitch;
            distance = targetDistance;
            yawVelocity = pitchVelocity = distanceVelocity = 0f;
            ApplyTransform();
        }

        private Vector3 ClampToTerrain(Vector3 worldPosition)
        {
            if (!terrain) return worldPosition;

            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            worldPosition.x = Mathf.Clamp(worldPosition.x, origin.x + terrainMargin, origin.x + size.x - terrainMargin);
            worldPosition.z = Mathf.Clamp(worldPosition.z, origin.z + terrainMargin, origin.z + size.z - terrainMargin);
            worldPosition.y = SampleTerrainHeight(worldPosition);
            return worldPosition;
        }

        private float SampleTerrainHeight(Vector3 worldPosition)
        {
            if (!terrain) return worldPosition.y;
            return terrain.SampleHeight(worldPosition) + terrain.transform.position.y;
        }

        /// <summary>Raycast solo contra el Terrain: los 6.616 arboles no deben frenar ni desplazar la camara.</summary>
        private bool TryRaycastTerrain(Vector3 origin, Vector3 direction, out RaycastHit hit)
        {
            hit = default;
            if (terrain && terrain.TryGetComponent(out Collider collider))
                return collider.Raycast(new Ray(origin, direction), out hit, 5000f);
            return Physics.Raycast(origin, direction, out hit, 5000f, ~0, QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Punto de mira siguiendo la linea de vista autoral. Se marcha sobre la altura del Terrain
        /// en vez de usar PhysX: el raycast contra el heightfield devuelve impactos en el borde
        /// cuando la camara arranca hundida o fuera de la huella.
        /// </summary>
        private bool TryFocusAlongView(Quaternion view, out Vector3 point)
        {
            point = default;
            if (!terrain) return false;

            const int steps = 120;
            const float stepLength = 10f;

            Vector3 origin = transform.position;
            Vector3 direction = view * Vector3.forward;
            Vector3 previous = origin;

            for (int i = 1; i <= steps; i++)
            {
                Vector3 sample = origin + direction * (i * stepLength);
                float ground = SampleTerrainHeight(sample);
                if (sample.y > ground)
                {
                    previous = sample;
                    continue;
                }

                float previousGap = previous.y - SampleTerrainHeight(previous);
                float gap = sample.y - ground;
                float t = Mathf.Approximately(previousGap - gap, 0f) ? 0f : previousGap / (previousGap - gap);
                point = Vector3.Lerp(previous, sample, Mathf.Clamp01(t));
                point.y = SampleTerrainHeight(point);
                return IsInsideFootprint(point, terrainMargin);
            }

            return false;
        }

        private Vector3 GroundBelowCamera()
        {
            Vector3 below = transform.position;
            below.y = SampleTerrainHeight(below);
            return IsInsideFootprint(below, terrainMargin) ? below : ClampToTerrain(transform.position);
        }

        private bool IsInsideFootprint(Vector3 worldPosition, float margin)
        {
            if (!terrain) return true;
            Vector3 origin = terrain.transform.position;
            Vector3 size = terrain.terrainData.size;
            return worldPosition.x >= origin.x + margin && worldPosition.x <= origin.x + size.x - margin
                && worldPosition.z >= origin.z + margin && worldPosition.z <= origin.z + size.z - margin;
        }

        private static float NormalizeAngle(float angle)
        {
            angle %= 360f;
            if (angle < 0f) angle += 360f;
            return angle > 180f ? angle - 360f : angle;
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.9f, 1f, 0.8f);
            Gizmos.DrawWireSphere(Application.isPlaying ? focus : transform.position, 4f);
        }
#endif
    }
}
