using InterventionWars.Units;
using UnityEngine;

namespace InterventionWars.Economy
{
    /// <summary>
    /// GDD §01: alijo / contenedor de plasma del mapa. Mientras haya unidades de la facción
    /// recolectora dentro del radio, se extrae a razón de <see cref="ratePerSecond"/> y entra
    /// directo en el <see cref="ResourceManager"/>. Al vaciarse se apaga y avisa.
    /// </summary>
    public class ResourceNode : MonoBehaviour
    {
        [SerializeField] private string nodeName = "Alijo de plasma";
        [SerializeField] private ResourceType type = ResourceType.Supplies;
        [SerializeField] private float amount = 150f;
        [SerializeField] private float harvestRadius = 12f;
        [SerializeField] private float ratePerSecond = 25f;
        [SerializeField] private Faction harvesterFaction = Faction.Coalition;
        [SerializeField] private Transform visual;
        [SerializeField] private bool logEvents = true;

        public string NodeName => nodeName;
        public ResourceType Type => type;
        public float Remaining => amount;
        public bool IsEmpty => amount <= 0.01f;
        public float HarvestRadius => harvestRadius;

        public event System.Action<ResourceNode> Depleted;

        private float nextLog;

        private void Start()
        {
            if (!visual) visual = transform.childCount > 0 ? transform.GetChild(0) : null;
            if (logEvents)
                Debug.Log($"[ResourceNode] '{nodeName}' {type} x{amount:F0} en {transform.position} (r={harvestRadius:F0} m)");
        }

        private void Update()
        {
            if (IsEmpty) return;

            bool harvesting = false;
            float sqr = harvestRadius * harvestRadius;
            foreach (var u in UnitStats.All)
            {
                if (!u || u.IsDead || u.Faction != harvesterFaction) continue;
                if ((u.transform.position - transform.position).sqrMagnitude > sqr) continue;
                harvesting = true;
                break;
            }
            if (!harvesting) return;

            float tick = Mathf.Min(amount, ratePerSecond * Time.deltaTime);
            amount -= tick;
            if (ResourceManager.Instance) ResourceManager.Instance.Add(type, tick);

            if (logEvents && Time.time >= nextLog)
            {
                nextLog = Time.time + 5f;
                Debug.Log($"[ResourceNode] '{nodeName}' restante={amount:F0} (+{ratePerSecond:F0}/s)");
            }

            if (IsEmpty) Deplete();
        }

        public void Deposit(float extra)
        {
            amount += Mathf.Max(0f, extra);
        }

        /// <summary>Recolección instantánea usada por el panel de debug y por las lanchas.</summary>
        public float HarvestInstantly(float max)
        {
            float taken = Mathf.Min(amount, Mathf.Max(0f, max));
            amount -= taken;
            if (ResourceManager.Instance) ResourceManager.Instance.Add(type, taken);
            if (IsEmpty) Deplete();
            return taken;
        }

        private void Deplete()
        {
            amount = 0f;
            if (visual) visual.gameObject.SetActive(false);
            if (logEvents) Debug.Log($"[ResourceNode] '{nodeName}' agotado");
            Depleted?.Invoke(this);
        }
    }
}
