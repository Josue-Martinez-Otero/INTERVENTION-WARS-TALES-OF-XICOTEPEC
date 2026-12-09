using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Units
{
    /// <summary>
    /// Postura de reposo procedural e independiente del rig.
    ///
    /// Motivo: los AnimatorController de héroe y enemigo comparten los clips Mixamo de Mateo, que no
    /// enlazan con los esqueletos de los demás modelos; el Animator se queda en la pose de bind (T) y
    /// las unidades parecen maniquíes. En vez de autorar un juego de clips por cada esqueleto, esta
    /// pieza recoloca los huesos en LateUpdate con rotaciones en espacio de mundo (FromToRotation),
    /// de modo que funciona igual en el rig "mixamorig:*" y en el genérico "L_Upperarm/L_Forearm".
    ///
    /// Cada frame se parte de la pose de bind cacheada, así que el resultado es determinista y no
    /// acumula giros aunque el Animator no escriba nada.
    /// </summary>
    [DisallowMultipleComponent]
    public class UnitIdlePose : MonoBehaviour
    {
        [Header("Referencias")]
        [Tooltip("Raíz visual del personaje. Si se deja vacía se busca un hijo llamado 'Visual'.")]
        [SerializeField] private Transform visualRoot;
        [Tooltip("Desactiva el Animator heredado: sus clips no enlazan con estos esqueletos.")]
        [SerializeField] private bool muteLegacyAnimator = true;

        [Header("Reposo")]
        [Tooltip("Cuánto se bajan los brazos desde la pose de bind (0 = bind, 1 = pegado al cuerpo).")]
        [SerializeField, Range(0f, 1f)] private float armDrop = 1f;
        [Tooltip("Apertura lateral del brazo respecto al cuerpo, en fracción del vector abajo.")]
        [SerializeField, Range(0f, 0.6f)] private float armSpread = 0.26f;
        [Tooltip("Cuánto apunta el antebrazo al frente (postura de arma preparada).")]
        [SerializeField, Range(0f, 1f)] private float foreArmForward = 0.85f;
        [Tooltip("Balanceo de reposo del torso y la cabeza, en grados.")]
        [SerializeField] private float idleSway = 1f;
        [SerializeField] private float breathAmplitude = 2.2f;
        [SerializeField] private float breathSpeed = 0.22f;

        [Header("Caminar")]
        [Tooltip("Apertura máxima de la zancada, en grados.")]
        [SerializeField] private float strideAngle = 26f;
        [SerializeField] private float calfBendAngle = 24f;
        [SerializeField] private float armSwingAngle = 16f;
        [Tooltip("Zancadas por segundo a la velocidad nominal de la unidad.")]
        [SerializeField] private float stepsPerSecond = 1.7f;
        [SerializeField] private float moveBlendTime = 0.18f;

        private sealed class Bone
        {
            public Transform t;
            public Quaternion bindRotation;
            public Transform tip;
            public float xSign;
        }

        private readonly List<Bone> tracked = new List<Bone>();
        private Bone leftUpper, leftFore, rightUpper, rightFore;
        private Bone leftThigh, leftCalf, rightThigh, rightCalf;
        private Bone chest, head;

        private NavMeshAgent agent;
        private UnitStats stats;

        private float phase;
        private float moveWeight;
        private float seed;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            stats = GetComponent<UnitStats>();

            if (!visualRoot)
            {
                var animator = GetComponentInChildren<Animator>(true);
                if (animator) visualRoot = animator.transform;
                else
                {
                    var found = FindDeep(transform, "Visual");
                    if (found) visualRoot = found;
                }
            }

            if (!visualRoot) { enabled = false; return; }

            if (muteLegacyAnimator)
            {
                foreach (var animator in GetComponentsInChildren<Animator>(true))
                    animator.enabled = false;
            }

            CollectBones();
            seed = Random.value * 100f;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            for (int i = 0; i < root.childCount; i++)
            {
                var found = FindDeep(root.GetChild(i), name);
                if (found) return found;
            }
            return null;
        }

        private void CollectBones()
        {
            tracked.Clear();
            leftUpper = leftFore = rightUpper = rightFore = null;
            leftThigh = leftCalf = rightThigh = rightCalf = null;
            chest = head = null;

            var all = visualRoot.GetComponentsInChildren<Transform>(true);
            Transform chestFallback = null, chestLow = null;

            foreach (var t in all)
            {
                string n = t.name.ToLowerInvariant().Replace("mixamorig:", string.Empty).Replace(":", string.Empty);
                if (n.Contains("twist")) continue;

                if (n.Contains("end") && n.Contains("hand")) continue;
                if (n.Contains("thumb") || n.Contains("index") || n.Contains("middle") || n.Contains("ring") || n.Contains("pinky")) continue;

                if ((n.Contains("leftarm") || n.Contains("l_upperarm")) && !n.Contains("forearm") && leftUpper == null) { leftUpper = Track(t, -1f); continue; }
                if ((n.Contains("rightarm") || n.Contains("r_upperarm")) && !n.Contains("forearm") && rightUpper == null) { rightUpper = Track(t, 1f); continue; }
                if ((n.Contains("leftforearm") || n.Contains("l_forearm")) && leftFore == null) { leftFore = Track(t, -1f); continue; }
                if ((n.Contains("rightforearm") || n.Contains("r_forearm")) && rightFore == null) { rightFore = Track(t, 1f); continue; }

                if ((n == "leftupleg" || n == "l_thigh") && leftThigh == null) { leftThigh = Track(t, -1f); continue; }
                if ((n == "rightupleg" || n == "r_thigh") && rightThigh == null) { rightThigh = Track(t, 1f); continue; }
                if ((n == "leftleg" || n == "l_calf") && leftCalf == null) { leftCalf = Track(t, -1f); continue; }
                if ((n == "rightleg" || n == "r_calf") && rightCalf == null) { rightCalf = Track(t, 1f); continue; }

                if (n == "head" && head == null) { head = Track(t, 0f); continue; }
                if (n == "spine2" || n == "spine02" || n == "spine1") { chestFallback = t; continue; }
                if (n == "waist" || n == "spine") { chestLow = t; continue; }
            }

            if (chestFallback) chest = Track(chestFallback, 0f);
            else if (chestLow) chest = Track(chestLow, 0f);

            // El extremo de cada hueso de brazo es el siguiente eslabón de la cadena.
            if (leftUpper != null) leftUpper.tip = leftFore != null ? leftFore.t : FirstChild(leftUpper.t);
            if (rightUpper != null) rightUpper.tip = rightFore != null ? rightFore.t : FirstChild(rightUpper.t);
            if (leftFore != null) leftFore.tip = FirstChild(leftFore.t);
            if (rightFore != null) rightFore.tip = FirstChild(rightFore.t);
        }

        private static Transform FirstChild(Transform t) => t.childCount > 0 ? t.GetChild(0) : null;

        private Bone Track(Transform t, float xSign)
        {
            var bone = new Bone { t = t, bindRotation = t.localRotation, tip = FirstChild(t), xSign = xSign };
            tracked.Add(bone);
            return bone;
        }

        private void LateUpdate()
        {
            if (stats && stats.IsDead) return;

            // 1) Vuelta a la pose de bind: el Animator puede no estar escribiendo nada y los giros
            //    de abajo se acumularían frame a frame.
            for (int i = 0; i < tracked.Count; i++)
                tracked[i].t.localRotation = tracked[i].bindRotation;

            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            float nominal = stats && stats.Definition ? Mathf.Max(0.5f, stats.Definition.moveSpeed) : 4f;
            float target = Mathf.Clamp01(speed / (nominal * 0.6f));
            moveWeight = Mathf.MoveTowards(moveWeight, target, Time.deltaTime / Mathf.Max(0.01f, moveBlendTime));

            phase += Time.deltaTime * stepsPerSecond * Mathf.PI * 2f * Mathf.Clamp(speed / nominal, 0.15f, 2.2f);
            float cycle = Mathf.Sin(phase);

            PoseArms(cycle);
            PoseLegs(cycle);
            PoseTorso();
        }

        /// <summary>Brazos caídos y antebrazos al frente: la postura de "arma preparada" del reposo.</summary>
        private void PoseArms(float cycle)
        {
            if (leftUpper == null && rightUpper == null) return;

            float weight = Mathf.Lerp(1f, 0.72f, moveWeight);
            float swing = armSwingAngle * moveWeight;

            AimArm(leftUpper, -1f, cycle * swing, weight);
            AimArm(rightUpper, 1f, -cycle * swing, weight);
        }

        private void AimArm(Bone upper, float side, float swingDegrees, float weight)
        {
            if (upper == null || !upper.t) return;

            Vector3 down = Vector3.down;
            Vector3 outward = transform.right * side * armSpread;
            Vector3 forward = transform.forward * 0.08f;
            Vector3 armDir = (down + outward + forward).normalized;

            AimAt(upper, Vector3.Lerp(Vector3.down, armDir, armDrop), weight);

            if (swingDegrees != 0f)
                upper.t.rotation = Quaternion.AngleAxis(swingDegrees, transform.right) * upper.t.rotation;

            Bone fore = side < 0f ? leftFore : rightFore;
            if (fore == null || !fore.t) return;

            Vector3 foreDir = Vector3.Lerp(Vector3.down, transform.forward + transform.right * side * 0.1f + Vector3.down * 0.22f,
                                           foreArmForward).normalized;
            AimAt(fore, foreDir, weight);
        }

        private void PoseLegs(float cycle)
        {
            if (moveWeight <= 0.01f) return;

            float swing = strideAngle * moveWeight;
            float bend = calfBendAngle * moveWeight;

            if (leftThigh != null && leftThigh.t)
                leftThigh.t.rotation = Quaternion.AngleAxis(-cycle * swing, transform.right) * leftThigh.t.rotation;
            if (rightThigh != null && rightThigh.t)
                rightThigh.t.rotation = Quaternion.AngleAxis(cycle * swing, transform.right) * rightThigh.t.rotation;

            if (leftCalf != null && leftCalf.t)
                leftCalf.t.rotation = Quaternion.AngleAxis(Mathf.Max(0f, cycle) * bend, transform.right) * leftCalf.t.rotation;
            if (rightCalf != null && rightCalf.t)
                rightCalf.t.rotation = Quaternion.AngleAxis(Mathf.Max(0f, -cycle) * bend, transform.right) * rightCalf.t.rotation;
        }

        /// <summary>Respiración y micro-balanceo: lo que quita la sensación de maniquí congelado.</summary>
        private void PoseTorso()
        {
            float t = Time.time * breathSpeed * Mathf.PI * 2f + seed;
            float breath = Mathf.Sin(t) * breathAmplitude * 0.35f * idleSway;

            if (chest != null && chest.t)
            {
                chest.t.rotation = Quaternion.AngleAxis(breath, transform.right) * chest.t.rotation;
                chest.t.rotation = Quaternion.AngleAxis(Mathf.Sin(t * 0.37f) * 1.4f * idleSway, transform.up) * chest.t.rotation;
            }

            if (head != null && head.t)
            {
                float look = (Mathf.PerlinNoise(Time.time * 0.11f + seed, seed) - 0.5f) * 22f * idleSway;
                head.t.rotation = Quaternion.AngleAxis(look, transform.up) * head.t.rotation;
                head.t.rotation = Quaternion.AngleAxis(Mathf.Sin(t * 0.7f) * 1.2f * idleSway, transform.right) * head.t.rotation;
            }
        }

        /// <summary>Orienta un hueso para que apunte a 'worldDirection' sin depender de sus ejes locales.</summary>
        private void AimAt(Bone bone, Vector3 worldDirection, float weight)
        {
            if (bone == null || !bone.t) return;
            Transform tip = bone.tip ? bone.tip : (bone.t.childCount > 0 ? bone.t.GetChild(0) : null);
            if (!tip) return;

            Vector3 current = tip.position - bone.t.position;
            if (current.sqrMagnitude < 1e-6f) return;

            Quaternion delta = Quaternion.FromToRotation(current.normalized, worldDirection.normalized);
            bone.t.rotation = Quaternion.Slerp(bone.t.rotation, delta * bone.t.rotation, Mathf.Clamp01(weight));
        }
    }
}
