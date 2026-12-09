using InterventionWars.DebugTools;
using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.Building
{
    /// <summary>
    /// GDD §03: Torreta Balística Automática. Se habilita cuando su
    /// <see cref="BuildableStructure"/> queda operativa, adquiere el enemigo más cercano
    /// y dispara con trazadora y cadencia fija.
    /// </summary>
    public class TurretController : MonoBehaviour
    {
        [Header("Objetivo")]
        [SerializeField] private Faction hostileFaction = Faction.Ascended;
        [SerializeField] private float range = 30f;
        [SerializeField] private float acquireInterval = 0.25f;

        [Header("Disparo")]
        [SerializeField] private float damage = 24f;
        [SerializeField] private float fireInterval = 1.1f;
        [SerializeField] private Transform head;
        [SerializeField] private float rotationSpeed = 7f;
        [SerializeField] private float tracerDuration = 0.08f;
        [SerializeField] private Color tracerColor = new Color(1f, 0.55f, 0.2f, 0.9f);
        [SerializeField] private bool logEvents;

        public UnitStats Target { get; private set; }
        public float Range => range;

        private float nextAcquire, nextShot;
        private LineRenderer tracer;
        private Vector3 muzzleLocal = new Vector3(0f, 1.6f, 1.2f);

        private void Awake()
        {
            if (!head) head = transform;
            tracer = GetComponent<LineRenderer>();
            if (!tracer)
            {
                tracer = gameObject.AddComponent<LineRenderer>();
                tracer.useWorldSpace = true;
                tracer.widthMultiplier = 0.12f;
                tracer.material = DebugVisuals.CreateTransparentMaterial(tracerColor);
                tracer.positionCount = 2;
                tracer.enabled = false;
            }
        }

        private void OnDisable()
        {
            Target = null;
            if (tracer) tracer.enabled = false;
        }

        private void Update()
        {
            if (Time.time >= nextAcquire)
            {
                nextAcquire = Time.time + Mathf.Max(0.05f, acquireInterval);
                Target = Acquire();
            }
            if (!Target) return;

            Vector3 toTarget = Target.transform.position - transform.position;
            if (toTarget.sqrMagnitude > range * range) { Target = null; return; }

            Vector3 flat = new Vector3(toTarget.x, 0f, toTarget.z);
            if (flat.sqrMagnitude > 0.01f)
            {
                var want = Quaternion.LookRotation(flat);
                head.rotation = Quaternion.Slerp(head.rotation, want, rotationSpeed * Time.deltaTime);
            }

            if (Time.time >= nextShot)
            {
                nextShot = Time.time + Mathf.Max(0.1f, fireInterval);
                Fire();
            }
        }

        private UnitStats Acquire()
        {
            UnitStats best = null;
            float bestSqr = range * range;
            foreach (var u in UnitStats.All)
            {
                if (!u || u.IsDead || u.Faction != hostileFaction) continue;
                float d = (u.transform.position - transform.position).sqrMagnitude;
                if (d <= bestSqr) { bestSqr = d; best = u; }
            }
            return best;
        }

        private void Fire()
        {
            if (!Target) return;
            Target.TakeDamage(damage, null, false);
            StartCoroutine(Tracer(transform.TransformPoint(muzzleLocal), Target.transform.position + Vector3.up));
            if (logEvents)
                Debug.Log($"[Turret] {name} dispara a {Target.DisplayName} ({damage:F0})", this);
            if (Target.IsDead) Target = null;
        }

        private System.Collections.IEnumerator Tracer(Vector3 from, Vector3 to)
        {
            if (!tracer) yield break;
            tracer.SetPosition(0, from);
            tracer.SetPosition(1, to);
            tracer.enabled = true;
            yield return new WaitForSeconds(tracerDuration);
            if (tracer) tracer.enabled = false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.5f, 0.2f, 0.6f);
            Gizmos.DrawWireSphere(transform.position, range);
        }
    }
}
