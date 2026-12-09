using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Units
{
    /// <summary>
    /// Alimenta el Animator (Speed / Attack / Die) desde el NavMeshAgent y añade respaldos procedurales:
    /// retroceso del arma al atacar, caída al morir y flotación para unidades voladoras.
    /// </summary>
    public class UnitAnimationDriver : MonoBehaviour
    {
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int AttackHash = Animator.StringToHash("Attack");
        private static readonly int DieHash = Animator.StringToHash("Die");

        [SerializeField] private Animator animator;
        [SerializeField] private Transform visualRoot;
        [SerializeField] private Transform weapon;
        [SerializeField] private float speedDamping = 0.1f;
        [SerializeField] private float recoilDistance = 0.08f;
        [SerializeField] private float recoilRecover = 12f;
        [SerializeField] private float hoverAmplitude = 0.15f;
        [SerializeField] private float hoverFrequency = 1.6f;

        private NavMeshAgent agent;
        private UnitStats stats;
        private Vector3 weaponRestPos;
        private Vector3 visualRestPos;
        private float recoil;
        private bool dead;
        private float deathT;
        private Quaternion deathStartRot;

        private void Awake()
        {
            agent = GetComponent<NavMeshAgent>();
            stats = GetComponent<UnitStats>();
            if (!animator) animator = GetComponentInChildren<Animator>();
            if (animator) animator.applyRootMotion = false;
            if (weapon) weaponRestPos = weapon.localPosition;
            if (visualRoot) visualRestPos = visualRoot.localPosition;
        }

        private bool HasParam(int hash)
        {
            if (!animator || !animator.runtimeAnimatorController) return false;
            foreach (var p in animator.parameters) if (p.nameHash == hash) return true;
            return false;
        }

        private void Update()
        {
            if (dead)
            {
                if (visualRoot && deathT < 1f && !HasParam(DieHash))
                {
                    deathT = Mathf.Min(1f, deathT + Time.deltaTime * 2.5f);
                    visualRoot.localRotation = Quaternion.Slerp(deathStartRot, deathStartRot * Quaternion.Euler(-90f, 0f, 0f), deathT);
                }
                return;
            }

            float speed = agent && agent.enabled ? agent.velocity.magnitude : 0f;
            if (HasParam(SpeedHash)) animator.SetFloat(SpeedHash, speed, speedDamping, Time.deltaTime);

            if (weapon)
            {
                recoil = Mathf.MoveTowards(recoil, 0f, recoilRecover * Time.deltaTime * recoilDistance);
                weapon.localPosition = weaponRestPos - weapon.parent.InverseTransformDirection(transform.forward) * recoil;
            }

            if (visualRoot && stats && stats.Definition && stats.Definition.canFly)
                visualRoot.localPosition = visualRestPos + Vector3.up * Mathf.Sin(Time.time * hoverFrequency * Mathf.PI * 2f) * hoverAmplitude;
        }

        public void PlayAttack()
        {
            recoil = recoilDistance;
            if (HasParam(AttackHash)) animator.SetTrigger(AttackHash);
        }

        public void PlayDeath()
        {
            if (dead) return;
            dead = true;
            if (HasParam(DieHash)) animator.SetTrigger(DieHash);
            if (visualRoot) deathStartRot = visualRoot.localRotation;
        }
    }
}
