using UnityEngine;

internal enum DroneShotClearance { Clear, OutOfRange, Blocked, BlockedFromBelow }

/// <summary>Shared 3D shot gate for drone windups and bullets; independent of pursuit distance.</summary>
internal static class DroneShotSight
{
    private static readonly RaycastHit[] Hits = new RaycastHit[16];
    private static readonly Collider[] Overlaps = new Collider[16];
    private static readonly int DefaultMask = LayerMask.GetMask("Default", "Terrain");

    public static DroneShotClearance Check(Transform owner, Vector3 muzzle, Transform target,
        float range, LayerMask obstacleMask)
    {
        if (target == null || !target.gameObject.activeInHierarchy)
            return DroneShotClearance.OutOfRange;

        Vector3 delta = target.position - muzzle;
        float square = delta.sqrMagnitude;
        if (square > range * range || square < .0001f)
            return DroneShotClearance.OutOfRange;

        int mask = obstacleMask.value != 0 ? obstacleMask.value : DefaultMask;
        int count = Physics.OverlapSphereNonAlloc(muzzle, .1f, Overlaps, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < count; i++)
            if (IsObstacle(Overlaps[i], owner, target))
                return DroneShotClearance.BlockedFromBelow;
        if (count == Overlaps.Length)
            return DroneShotClearance.Blocked;

        float distance = Mathf.Sqrt(square);
        // The target point can be on a floor surface. Only occlusion before that point blocks a shot.
        count = Physics.RaycastNonAlloc(muzzle, delta / distance, Hits, Mathf.Max(0f, distance - .02f),
            mask, QueryTriggerInteraction.Ignore);
        if (count == Hits.Length)
            return DroneShotClearance.Blocked; // A saturated query cannot reliably identify the nearest surface.

        float nearest = float.PositiveInfinity;
        DroneShotClearance result = DroneShotClearance.Clear;
        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = Hits[i];
            if (hit.distance >= nearest || !IsObstacle(hit.collider, owner, target))
                continue;
            nearest = hit.distance;
            result = hit.normal.y < -.3f ? DroneShotClearance.BlockedFromBelow : DroneShotClearance.Blocked;
        }
        return result;
    }

    private static bool IsObstacle(Collider collider, Transform owner, Transform target) =>
        collider != null && !collider.transform.IsChildOf(owner) && !collider.transform.IsChildOf(target);
}
