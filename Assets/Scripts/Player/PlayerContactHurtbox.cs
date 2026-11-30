using UnityEngine;

public class PlayerContactHurtbox : MonoBehaviour
{
    [SerializeField] private PlayerHealth _playerHealth;

    [SerializeField, Tooltip("Logs cuando el trigger del hurtbox detecta un collider.")]
    private bool _logTriggerDebug;

    private CapsuleCollider _capsule;
    private int _enemyMask;
    private readonly Collider[] _contacts = new Collider[96];

    private void Awake()
    {
        if (_playerHealth == null)
            _playerHealth = GetComponentInParent<PlayerHealth>();
        _capsule = GetComponent<CapsuleCollider>();
        _enemyMask = LayerMask.GetMask("Enemy");
    }

    private void FixedUpdate()
    {
        // PhysX may not dispatch events between two triggers. Explicitly query the settings
        // of the player's capsule for authored (non-blocking) enemy contact hitboxes.
        if (_capsule == null || !_capsule.enabled || _playerHealth == null ||
            !_playerHealth.IsAlive || _playerHealth.IsInvulnerable || GameplayPause.IsUiPaused)
            return;

        Vector3 scale = transform.lossyScale;
        scale = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
        int along = _capsule.direction;
        int acrossA = (along + 1) % 3, acrossB = (along + 2) % 3;
        float radius = _capsule.radius * Mathf.Max(scale[acrossA], scale[acrossB]);
        float offset = Mathf.Max(0f, _capsule.height * scale[along] * .5f - radius);
        Vector3 axis = (along == 0 ? transform.right : along == 1 ? transform.up : transform.forward) * offset;
        Vector3 center = transform.TransformPoint(_capsule.center);
        int count = Physics.OverlapCapsuleNonAlloc(center - axis, center + axis, radius,
            _contacts, _enemyMask, QueryTriggerInteraction.Collide);
        if (count == _contacts.Length)
        {
            Collider[] saturated = Physics.OverlapCapsule(center - axis, center + axis, radius,
                _enemyMask, QueryTriggerInteraction.Collide);
            ProcessAuthoredContacts(saturated, saturated.Length);
        }
        else
            ProcessAuthoredContacts(_contacts, count);
    }

    private void ProcessAuthoredContacts(Collider[] hits, int count)
    {
        for (int i = 0; i < count; i++)
        {
            Collider collider = hits[i];
            if (collider == null || !collider.isTrigger) continue;
            EnemyContactDamage source = EnemyCombatVolumes.ResolveContact(collider, authoredOnly: true);
            if (source == null) continue;
            source.TryApplyContactDamage(_playerHealth);
            if (_playerHealth.IsInvulnerable || !_playerHealth.IsAlive) break;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        TryApplyFromCollider(other, "Enter");
    }

    private void OnTriggerStay(Collider other)
    {
        TryApplyFromCollider(other, "Stay");
    }

    private void TryApplyFromCollider(Collider other, string phase)
    {
        if (_logTriggerDebug)
            Debug.Log($"[PlayerContactHurtbox] {phase}: {other.name}", other);

        if (_playerHealth == null || !_playerHealth.IsAlive)
            return;

        EnemyContactDamage contact = EnemyCombatVolumes.ResolveContact(other);
        if (contact != null && !contact.TryGetComponent<EnemyCombatVolumes>(out _))
            contact.TryApplyContactDamage(_playerHealth);
    }
}
