using UnityEngine;

/// <summary>Authored combat-only colliders; locomotion geometry remains independent.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(EnemyHealth))]
public sealed class EnemyCombatVolumes : MonoBehaviour
{
    [SerializeField] private Collider[] _hurtboxes = System.Array.Empty<Collider>();
    [SerializeField] private Collider[] _contactHitboxes = System.Array.Empty<Collider>();

    public void Configure(Collider[] hurtboxes, Collider[] contactHitboxes)
    {
        _hurtboxes = hurtboxes;
        _contactHitboxes = contactHitboxes;
    }

    public static bool HasSplitVolumes(Transform actor) =>
        actor != null && actor.TryGetComponent<EnemyCombatVolumes>(out _);

    // Unmigrated test actors/dummies and other damageables retain their existing behavior.
    public static bool IsHurtbox(Collider collider) =>
        collider != null && (collider.GetComponentInParent<EnemyCombatVolumes>(true) is not EnemyCombatVolumes owner ||
            System.Array.IndexOf(owner._hurtboxes, collider) >= 0);

    public static bool IsExplicitHurtbox(Collider collider) =>
        collider != null && collider.GetComponentInParent<EnemyCombatVolumes>(true) is EnemyCombatVolumes owner &&
            System.Array.IndexOf(owner._hurtboxes, collider) >= 0;

    public static IDamageable ResolveWeaponReceiver(Collider collider) =>
        IsHurtbox(collider) ? collider.GetComponentInParent<IDamageable>(true) : null;

    public static EnemyContactDamage ResolveContact(Collider collider, bool authoredOnly = false)
    {
        if (collider == null) return null;
        EnemyContactDamage contact = collider.GetComponentInParent<EnemyContactDamage>(true);
        if (contact == null) return null;
        if (!contact.TryGetComponent(out EnemyCombatVolumes owner))
            return authoredOnly ? null : contact;
        return System.Array.IndexOf(owner._contactHitboxes, collider) >= 0 ? contact : null;
    }

    private void OnDrawGizmosSelected()
    {
        Draw(_hurtboxes, Color.cyan);
        Draw(_contactHitboxes, new Color(1f, .38f, .12f));
    }

    private static void Draw(Collider[] volumes, Color color)
    {
        Matrix4x4 previousMatrix = Gizmos.matrix;
        Color previousColor = Gizmos.color;
        Gizmos.color = color;
        foreach (Collider collider in volumes)
        {
            if (collider == null) continue;
            Gizmos.matrix = collider.transform.localToWorldMatrix;
            if (collider is BoxCollider box) Gizmos.DrawWireCube(box.center, box.size);
            if (collider is SphereCollider sphere) Gizmos.DrawWireSphere(sphere.center, sphere.radius);
            if (collider is CapsuleCollider capsule)
            {
                float offset = Mathf.Max(0f, capsule.height * .5f - capsule.radius);
                Vector3 end = Vector3.up * offset;
                Gizmos.DrawWireSphere(capsule.center + end, capsule.radius);
                Gizmos.DrawWireSphere(capsule.center - end, capsule.radius);
                for (int i = 0; i < 4; i++)
                {
                    Vector3 edge = Quaternion.Euler(0f, 90f * i, 0f) * Vector3.right * capsule.radius;
                    Gizmos.DrawLine(capsule.center - end + edge, capsule.center + end + edge);
                }
            }
        }
        Gizmos.matrix = previousMatrix;
        Gizmos.color = previousColor;
    }
}
