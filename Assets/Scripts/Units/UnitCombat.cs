using InterventionWars.Environment;
using UnityEngine;
using UnityEngine.AI;

namespace InterventionWars.Units
{
    /// <summary>
    /// Combate básico: adquiere el enemigo visible más cercano, se acerca vía NavMeshAgent y dispara (hitscan)
    /// aplicando HighGroundModifier (+rango, +crítico). Una orden de movimiento del jugador suspende la adquisición
    /// hasta llegar al destino.
    /// </summary>
    [RequireComponent(typeof(UnitStats))]
    public class UnitCombat : MonoBehaviour
    {
        [SerializeField] private Transform muzzle;
        [SerializeField] private Color tracerColor = new Color(1f, 0.85f, 0.3f, 1f);
        [SerializeField] private float tracerDuration = 0.06f;
        [SerializeField] private float retargetInterval = 0.4f;
        [SerializeField] private float turnSpeed = 540f;
        [SerializeField] private bool autoAcquire = true;
        [SerializeField] private float chaseLeash = 35f;

        public UnitStats Target { get; private set; }
        public bool HasMoveCommand { get; private set; }

        private UnitStats stats;
        private NavMeshAgent agent;
        private UnitAnimationDriver anim;
        private HighGroundModifier highGround;
        private LineRenderer tracer;
        private float nextAttack, nextRetarget, tracerOff;
        private Vector3 leashOrigin;

        private void Awake()
        {
            stats = GetComponent<UnitStats>();
            agent = GetComponent<NavMeshAgent>();
            anim = GetComponent<UnitAnimationDriver>();
            leashOrigin = transform.position;
            tracer = gameObject.AddComponent<LineRenderer>();
            tracer.positionCount = 2;
            tracer.widthMultiplier = 0.06f;
            tracer.material = DebugTools.DebugVisuals.CreateTransparentMaterial(tracerColor);
            tracer.startColor = tracer.endColor = tracerColor;
            tracer.enabled = false;
        }

        private void Start()
        {
            highGround = FindAnyObjectByType<HighGroundModifier>();
            if (!highGround)
            {
                highGround = new GameObject("HighGroundModifier (auto)").AddComponent<HighGroundModifier>();
                Debug.Log("[Combat] No había HighGroundModifier en la escena; se creó uno con valores del GDD.");
            }
        }

        public void IssueMove(Vector3 destination)
        {
            HasMoveCommand = true;
            Target = null;
            leashOrigin = destination;
            if (agent && agent.isOnNavMesh) { agent.isStopped = false; agent.SetDestination(destination); }
        }

        public void SetTarget(UnitStats target)
        {
            if (!target || !stats.IsEnemyOf(target)) return;
            if (Target != target) Debug.Log($"[Combat] {stats.DisplayName} fija objetivo: {target.DisplayName}", this);
            Target = target;
            HasMoveCommand = false;
        }

        public void ClearTarget() => Target = null;
        public void SetLeashOrigin(Vector3 p) => leashOrigin = p;

        public float EffectiveRangeAgainst(UnitStats target)
        {
            float range = stats.Definition ? stats.Definition.attackRange : 10f;
            return range * highGround.GetRangeMultiplier(transform.position.y, target.transform.position.y);
        }

        private void Update()
        {
            if (stats.IsDead || stats.IsStunned || !stats.Definition) return;
            if (tracer.enabled && Time.time > tracerOff) tracer.enabled = false;

            if (HasMoveCommand)
            {
                if (agent && agent.isOnNavMesh && !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.3f)
                    HasMoveCommand = false;
                else return;
            }

            if (Target && (Target.IsDead || (Target.IsEffectivelyHidden && Vector3.Distance(transform.position, Target.transform.position) > EffectiveRangeAgainst(Target))))
                Target = null;

            if (autoAcquire && Time.time >= nextRetarget)
            {
                nextRetarget = Time.time + retargetInterval;
                if (!Target) Target = FindClosestVisibleEnemy();
            }

            if (!Target)
            {
                ReturnToLeash();
                return;
            }

            float dist = Vector3.Distance(transform.position, Target.transform.position);
            float range = EffectiveRangeAgainst(Target);

            if (dist > range)
            {
                bool alerted = TryGetComponent(out EnemyPatrol patrol) && patrol.IsAlerted;
                if (Vector3.Distance(leashOrigin, Target.transform.position) > chaseLeash && !alerted)
                {
                    Target = null;
                    return;
                }
                if (agent && agent.isOnNavMesh) { agent.isStopped = false; agent.SetDestination(Target.transform.position); }
                return;
            }

            if (agent && agent.isOnNavMesh) { agent.isStopped = true; agent.ResetPath(); }
            FaceTarget();
            if (Time.time >= nextAttack) Attack();
        }

        private void ReturnToLeash()
        {
            if (TryGetComponent(out EnemyPatrol _)) return; // la patrulla gestiona su propio movimiento
            if (agent && agent.isOnNavMesh && agent.isStopped) agent.isStopped = false;
        }

        private UnitStats FindClosestVisibleEnemy()
        {
            float vision = stats.Definition.visionRange * stats.GetMultiplier(ModifierType.Vision);
            UnitStats best = null;
            float bestDist = float.MaxValue;
            foreach (var u in UnitStats.All)
            {
                if (!stats.IsEnemyOf(u) || u.IsDead) continue;
                float d = Vector3.Distance(transform.position, u.transform.position);
                float detect = Mathf.Max(vision * u.DetectionMultiplier, 0f);
                if (d <= detect && d < bestDist) { best = u; bestDist = d; }
            }
            return best;
        }

        private void FaceTarget()
        {
            Vector3 dir = Target.transform.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.01f) return;
            transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(dir), turnSpeed * Time.deltaTime);
        }

        private void Attack()
        {
            var def = stats.Definition;
            float aps = Mathf.Max(0.05f, def.attacksPerSecond * stats.GetMultiplier(ModifierType.AttackSpeed));
            nextAttack = Time.time + 1f / aps;

            float ay = transform.position.y, ty = Target.transform.position.y;
            float critChance = def.critChance + highGround.GetCritChanceBonus(ay, ty);
            bool crit = Random.value < critChance;
            float dmg = def.damage * stats.GetMultiplier(ModifierType.Damage);
            if (crit) dmg *= def.critMultiplier * highGround.GetCritDamageMultiplier(ay, ty);
            if (highGround.HasHighGround(ay, ty)) highGround.ReportBonus(stats.DisplayName, Target.DisplayName, ay - ty);

            stats.BreakStealth();
            if (anim) anim.PlayAttack();

            Vector3 from = muzzle ? muzzle.position : transform.position + Vector3.up * 1.2f;
            tracer.SetPosition(0, from);
            tracer.SetPosition(1, Target.transform.position + Vector3.up * 1f);
            tracer.enabled = true;
            tracerOff = Time.time + tracerDuration;

            Target.TakeDamage(dmg, stats, crit);
            if (Target && !Target.IsDead && Target.TryGetComponent(out UnitCombat targetCombat)) targetCombat.OnAttackedBy(stats);
        }

        public void OnAttackedBy(UnitStats attacker)
        {
            if (!Target && !HasMoveCommand && attacker && !attacker.IsDead) SetTarget(attacker);
            if (TryGetComponent(out EnemyPatrol patrol)) patrol.RaiseAlert(attacker);
        }
    }
}
