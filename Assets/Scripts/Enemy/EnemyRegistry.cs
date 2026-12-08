using System.Collections.Generic;
using UnityEngine;

public static class EnemyRegistry
{
    private static readonly List<Transform> _activeEnemies = new List<Transform>(256);
    private static readonly List<Collider> _candidateColliders = new List<Collider>(8);
    private static readonly HashSet<Collider> _collectedColliders = new();
    private static readonly HashSet<Transform> _excludeScratch = new HashSet<Transform>();
    private static readonly List<float> _coneHitDistances = new List<float>(64);

    public static int ActiveCount => _activeEnemies.Count;

    /// <summary>Raised after an explicit removal, including pooled despawns and temporary burrowing.</summary>
    public static event System.Action<Transform> Unregistered;

    public static void Register(Transform enemyTransform)
    {
        if (enemyTransform == null)
            return;

        for (int i = 0; i < _activeEnemies.Count; i++)
        {
            if (_activeEnemies[i] == enemyTransform)
                return;
        }

        _activeEnemies.Add(enemyTransform);
    }

    public static void Unregister(Transform enemyTransform)
    {
        if (enemyTransform == null)
            return;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            if (_activeEnemies[i] == enemyTransform)
            {
                _activeEnemies.RemoveAt(i);
                Unregistered?.Invoke(enemyTransform);
                return;
            }
        }
    }

    /// <summary>Copia todos los transforms de enemigos activos, sin filtrar por distancia (Destroyer: succión del swarm).</summary>
    public static int CollectActive(List<Transform> results)
    {
        results.Clear();

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (t == null)
            {
                _activeEnemies.RemoveAt(i);
                continue;
            }

            // Los dormidos por altura siguen registrados (cuentan para el techo) pero no deben
            // participar de succión ni de separación: uno justo debajo empujaría para siempre
            // a los vivos de arriba, porque la separación anula la componente Y.
            if (EnemyVerticalEngagement.IsDisengaged(t) || EnemyEmergence.BlocksGameplay(t))
                continue;

            results.Add(t);
        }

        return results.Count;
    }

    public static int CollectActiveEnemyColliders(List<Collider> results, bool includeTriggers = false)
    {
        results.Clear();
        _collectedColliders.Clear();

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform enemy = _activeEnemies[i];
            if (enemy == null)
            {
                _activeEnemies.RemoveAt(i);
                continue;
            }

            if (EnemyEmergence.BlocksGameplay(enemy))
                continue;

            _candidateColliders.Clear();
            enemy.GetComponentsInChildren(false, _candidateColliders);
            for (int c = 0; c < _candidateColliders.Count; c++)
            {
                Collider collider = _candidateColliders[c];
                if (collider == null || !collider.enabled)
                    continue;

                if (!includeTriggers && collider.isTrigger)
                    continue;

                if (_collectedColliders.Add(collider))
                    results.Add(collider);
            }
        }

        _candidateColliders.Clear();
        _collectedColliders.Clear();
        return results.Count;
    }

    public static bool TryGetClosestOnPlane(Vector3 from, float range, out Transform closest)
    {
        closest = null;
        if (range <= 0f)
            return false;

        float rangeSqr = range * range;
        float bestSqr = float.MaxValue;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            float sqr = delta.sqrMagnitude;
            if (sqr > rangeSqr || sqr >= bestSqr)
                continue;

            bestSqr = sqr;
            closest = t;
        }

        return closest != null;
    }

    // Picks one active enemy in range without allocating a temporary candidate list.
    public static bool TryGetRandomOnPlane(Vector3 from, float range, out Transform random)
    {
        random = null;
        if (range <= 0f)
            return false;

        float rangeSqr = range * range;
        int candidatesSeen = 0;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            if (delta.sqrMagnitude > rangeSqr)
                continue;

            candidatesSeen++;
            if (Random.Range(0, candidatesSeen) == 0)
                random = t;
        }

        return random != null;
    }

    public static Vector3 GetAimPoint(Transform target)
    {
        if (target == null)
            return Vector3.zero;

        _candidateColliders.Clear();
        target.GetComponentsInChildren(false, _candidateColliders);

        bool split = EnemyCombatVolumes.HasSplitVolumes(target);
        Bounds bodyBounds = default;
        Bounds fallbackBounds = default;
        bool hasBodyBounds = false;
        bool hasFallbackBounds = false;

        for (int i = 0; i < _candidateColliders.Count; i++)
        {
            Collider collider = _candidateColliders[i];
            if (collider == null || !collider.enabled)
                continue;

            if (split && !EnemyCombatVolumes.IsHurtbox(collider))
                continue;

            if (!hasFallbackBounds)
            {
                fallbackBounds = collider.bounds;
                hasFallbackBounds = true;
            }
            else
            {
                fallbackBounds.Encapsulate(collider.bounds);
            }

            if (collider.isTrigger && !split)
                continue;

            if (!hasBodyBounds)
            {
                bodyBounds = collider.bounds;
                hasBodyBounds = true;
            }
            else
            {
                bodyBounds.Encapsulate(collider.bounds);
            }
        }

        _candidateColliders.Clear();

        if (hasBodyBounds)
            return bodyBounds.center;

        if (hasFallbackBounds)
            return fallbackBounds.center;

        // Prefabs con solo CharacterController no exponen Collider: apuntar al torso, no a los pies.
        CharacterController cc = target.GetComponent<CharacterController>();
        if (cc != null)
            return target.TransformPoint(cc.center);

        return target.position + Vector3.up * 0.9f;
    }

    // Finds the closest active enemy inside a horizontal cone.
    public static bool TryGetClosestOnPlaneInCone(Vector3 from, Vector3 forward, float range, float coneAngle, out Transform closest)
    {
        closest = null;
        if (range <= 0f)
            return false;

        float rangeSqr = range * range;
        float bestSqr = float.MaxValue;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            float sqr = delta.sqrMagnitude;
            if (sqr > rangeSqr || sqr >= bestSqr)
                continue;

            if (!IsInsideHorizontalCone(delta, forward, coneAngle))
                continue;

            bestSqr = sqr;
            closest = t;
        }

        return closest != null;
    }

    // Picks one active enemy inside a horizontal cone without allocating a candidate list.
    public static bool TryGetRandomOnPlaneInCone(Vector3 from, Vector3 forward, float range, float coneAngle, out Transform random)
    {
        random = null;
        if (range <= 0f)
            return false;

        float rangeSqr = range * range;
        int candidatesSeen = 0;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            if (delta.sqrMagnitude > rangeSqr)
                continue;

            if (!IsInsideHorizontalCone(delta, forward, coneAngle))
                continue;

            candidatesSeen++;
            if (Random.Range(0, candidatesSeen) == 0)
                random = t;
        }

        return random != null;
    }

    /// <summary>
    /// Como <see cref="TryGetClosestOnPlane"/>, pero ignora candidatos cuya diferencia vertical supere <paramref name="maxAbsDeltaY"/>.
    /// Útil para evitar que el autoataque apunte a pisos muy arriba/abajo.
    /// </summary>
    public static bool TryGetClosestOnPlaneWithinVerticalDelta(Vector3 from, float range, float maxAbsDeltaY, out Transform closest)
    {
        closest = null;
        if (range <= 0f || maxAbsDeltaY < 0f)
            return false;

        float rangeSqr = range * range;
        float bestSqr = float.MaxValue;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            float dy = Mathf.Abs(t.position.y - from.y);
            if (dy > maxAbsDeltaY)
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            float sqr = delta.sqrMagnitude;
            if (sqr > rangeSqr || sqr >= bestSqr)
                continue;

            bestSqr = sqr;
            closest = t;
        }

        return closest != null;
    }

    public static bool TryGetRandomOnPlaneWithinVerticalDelta(Vector3 from, float range, float maxAbsDeltaY, out Transform random)
    {
        random = null;
        if (range <= 0f || maxAbsDeltaY < 0f)
            return false;

        float rangeSqr = range * range;
        int candidatesSeen = 0;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            if (Mathf.Abs(t.position.y - from.y) > maxAbsDeltaY)
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            if (delta.sqrMagnitude > rangeSqr)
                continue;

            candidatesSeen++;
            if (Random.Range(0, candidatesSeen) == 0)
                random = t;
        }

        return random != null;
    }

    public static bool TryGetClosestOnPlaneInConeWithinVerticalDelta(
        Vector3 from,
        Vector3 forward,
        float range,
        float coneAngle,
        float maxAbsDeltaY,
        out Transform closest)
    {
        closest = null;
        if (range <= 0f || maxAbsDeltaY < 0f)
            return false;

        float rangeSqr = range * range;
        float bestSqr = float.MaxValue;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            if (Mathf.Abs(t.position.y - from.y) > maxAbsDeltaY)
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            float sqr = delta.sqrMagnitude;
            if (sqr > rangeSqr || sqr >= bestSqr)
                continue;

            if (!IsInsideHorizontalCone(delta, forward, coneAngle))
                continue;

            bestSqr = sqr;
            closest = t;
        }

        return closest != null;
    }

    public static bool TryGetRandomOnPlaneInConeWithinVerticalDelta(
        Vector3 from,
        Vector3 forward,
        float range,
        float coneAngle,
        float maxAbsDeltaY,
        out Transform random)
    {
        random = null;
        if (range <= 0f || maxAbsDeltaY < 0f)
            return false;

        float rangeSqr = range * range;
        int candidatesSeen = 0;

        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform t = _activeEnemies[i];
            if (!IsValidTargetable(t, i))
                continue;

            if (Mathf.Abs(t.position.y - from.y) > maxAbsDeltaY)
                continue;

            Vector3 delta = t.position - from;
            delta.y = 0f;
            if (delta.sqrMagnitude > rangeSqr)
                continue;

            if (!IsInsideHorizontalCone(delta, forward, coneAngle))
                continue;

            candidatesSeen++;
            if (Random.Range(0, candidatesSeen) == 0)
                random = t;
        }

        return random != null;
    }

    private static bool IsValidTargetable(Transform t, int listIndex)
    {
        if (t == null)
        {
            if (listIndex >= 0 && listIndex < _activeEnemies.Count)
                _activeEnemies.RemoveAt(listIndex);
            return false;
        }

        return !EnemyVerticalEngagement.IsDisengaged(t) && !EnemyEmergence.BlocksGameplay(t);
    }

    // Fills results with the closest active enemies inside a horizontal aim cone.
    public static int CollectClosestOnPlaneInCone(Vector3 from, Vector3 forward, float range, float coneAngle, int maxCount, List<Transform> results)
    {
        results.Clear();
        if (range <= 0f || maxCount <= 0)
            return 0;

        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();

        float rangeSqr = range * range;
        float cosHalfAngle = Mathf.Cos(Mathf.Clamp(coneAngle, 0f, 360f) * 0.5f * Mathf.Deg2Rad);
        bool useCone = coneAngle < 359.9f;

        while (results.Count < maxCount)
        {
            _excludeScratch.Clear();
            for (int r = 0; r < results.Count; r++)
                _excludeScratch.Add(results[r]);

            Transform best = null;
            float bestSqr = float.MaxValue;

            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                Transform candidate = _activeEnemies[i];
                if (candidate == null)
                {
                    _activeEnemies.RemoveAt(i);
                    continue;
                }

                if (EnemyVerticalEngagement.IsDisengaged(candidate) || EnemyEmergence.BlocksGameplay(candidate))
                    continue;

                if (_excludeScratch.Contains(candidate))
                    continue;

                Vector3 delta = candidate.position - from;
                delta.y = 0f;
                float sqr = delta.sqrMagnitude;
                if (sqr <= 0.0001f || sqr > rangeSqr || sqr >= bestSqr)
                    continue;

                if (useCone && Vector3.Dot(forward, delta.normalized) < cosHalfAngle)
                    continue;

                best = candidate;
                bestSqr = sqr;
            }

            if (best == null)
                break;

            results.Add(best);
        }

        return results.Count;
    }

    // Fills results with the closest active enemies inside a horizontal radius.
    public static int CollectClosestOnPlane(Vector3 from, float range, int maxCount, List<Transform> results)
    {
        results.Clear();
        if (range <= 0f || maxCount <= 0)
            return 0;

        float rangeSqr = range * range;

        while (results.Count < maxCount)
        {
            _excludeScratch.Clear();
            for (int r = 0; r < results.Count; r++)
                _excludeScratch.Add(results[r]);

            Transform best = null;
            float bestSqr = float.MaxValue;

            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                Transform candidate = _activeEnemies[i];
                if (candidate == null)
                {
                    _activeEnemies.RemoveAt(i);
                    continue;
                }

                if (EnemyVerticalEngagement.IsDisengaged(candidate) || EnemyEmergence.BlocksGameplay(candidate))
                    continue;

                if (_excludeScratch.Contains(candidate))
                    continue;

                Vector3 delta = candidate.position - from;
                delta.y = 0f;
                float sqr = delta.sqrMagnitude;
                if (sqr > rangeSqr || sqr >= bestSqr)
                    continue;

                best = candidate;
                bestSqr = sqr;
            }

            if (best == null)
                break;

            results.Add(best);
        }

        return results.Count;
    }

    // Fills results with enemies whose hurtboxes overlap a finite 3D slash cone.
    public static int CollectClosestInCone(Vector3 from, Vector3 forward, float range, float coneAngle, int maxCount, List<Transform> results)
    {
        results.Clear();
        if (range <= 0f || maxCount <= 0)
            return 0;

        if (forward.sqrMagnitude <= 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();

        float halfAngle = Mathf.Clamp(coneAngle, 1f, 180f) * .5f * Mathf.Deg2Rad;
        float cosHalfAngle = Mathf.Max(0f, Mathf.Cos(halfAngle));
        float sinHalfAngle = Mathf.Sin(halfAngle);
        _coneHitDistances.Clear();
        for (int i = _activeEnemies.Count - 1; i >= 0; i--)
        {
            Transform candidate = _activeEnemies[i];
            if (candidate == null)
            {
                _activeEnemies.RemoveAt(i);
                continue;
            }
            if (!candidate.gameObject.activeInHierarchy || EnemyVerticalEngagement.IsDisengaged(candidate)
                || EnemyEmergence.BlocksGameplay(candidate))
                continue;

            float score = ConeHitDistance(candidate, from, forward, range, cosHalfAngle, sinHalfAngle);
            if (float.IsPositiveInfinity(score) || (results.Count == maxCount && score >= _coneHitDistances[maxCount - 1]))
                continue;
            int slot = _coneHitDistances.Count;
            while (slot > 0 && score < _coneHitDistances[slot - 1]) slot--;
            if (results.Count == maxCount)
            {
                results.RemoveAt(maxCount - 1);
                _coneHitDistances.RemoveAt(maxCount - 1);
            }
            results.Insert(slot, candidate);
            _coneHitDistances.Insert(slot, score);
        }
        _coneHitDistances.Clear();
        return results.Count;
    }

    private static float ConeHitDistance(Transform candidate, Vector3 origin, Vector3 axis, float range, float cos, float sin)
    {
        bool split = EnemyCombatVolumes.HasSplitVolumes(candidate);
        _candidateColliders.Clear();
        candidate.GetComponentsInChildren(true, _candidateColliders);
        // Keep point-based fixtures and legacy actors with no physical shape working.
        if (!split && _candidateColliders.Count == 0)
        {
            Vector3 delta = candidate.position - origin;
            float sqr = delta.sqrMagnitude;
            return sqr > .0001f && sqr <= range * range && Vector3.Dot(delta, axis) >= Mathf.Sqrt(sqr) * cos
                ? sqr : float.PositiveInfinity;
        }

        const float overlapTolerance = 0.002f;
        float best = float.PositiveInfinity;
        foreach (Collider collider in _candidateColliders)
        {
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy
                || !EnemyCombatVolumes.IsHurtbox(collider) || (!split && collider.isTrigger)
                || !(collider is BoxCollider || collider is SphereCollider || collider is CapsuleCollider
                    || collider is MeshCollider { convex: true }))
                continue;
            Bounds bounds = collider.bounds;
            if (bounds.SqrDistance(origin) > range * range)
                continue;

            Vector3 center = bounds.center - origin;
            Vector3 projected = ProjectToSlashCone(center, axis, range, cos, sin);
            // An enclosing sphere lets us reject whole hurtboxes before collider queries.
            if ((projected - center).sqrMagnitude > bounds.extents.sqrMagnitude)
                continue;

            // Alternating nearest points finds the overlap of the convex hurtbox and
            // slash volume without replacing either with an oversized sphere or AABB.
            Vector3 conePoint = ProjectToSlashCone(collider.ClosestPoint(origin) - origin, axis, range, cos, sin);
            for (int step = 0; step < 32; step++)
            {
                Vector3 hurtPoint = collider.ClosestPoint(origin + conePoint) - origin;
                if ((hurtPoint - conePoint).sqrMagnitude <= overlapTolerance * overlapTolerance)
                {
                    best = Mathf.Min(best, hurtPoint.sqrMagnitude);
                    break;
                }
                Vector3 next = ProjectToSlashCone(hurtPoint, axis, range, cos, sin);
                if ((next - conePoint).sqrMagnitude < 1e-10f)
                    break;
                conePoint = next;
            }
        }
        _candidateColliders.Clear();
        return best;
    }

    private static Vector3 ProjectToSlashCone(Vector3 offset, Vector3 axis, float range, float cos, float sin)
    {
        float length = offset.magnitude;
        float axial = Vector3.Dot(offset, axis);
        if (axial >= length * cos)
            return length > range ? offset * (range / length) : offset;

        Vector3 radial = offset - axis * axial;
        float radialLength = radial.magnitude;
        float edgeDepth = Mathf.Clamp(axial * cos + radialLength * sin, 0f, range);
        Vector3 edge = axis * cos;
        if (radialLength > 0f)
            edge += radial * (sin / radialLength);
        return edge * edgeDepth;
    }

    // Fills results with active enemies within a radius of a world-space polyline.
    public static int CollectClosestNearPolyline(Vector3[] points, int pointCount, float radius, int maxCount, List<Transform> results, List<Vector3> closestPoints)
    {
        results.Clear();
        closestPoints?.Clear();

        if (points == null || pointCount <= 0 || radius <= 0f || maxCount <= 0)
            return 0;

        pointCount = Mathf.Min(pointCount, points.Length);
        if (pointCount <= 0)
            return 0;

        float radiusSqr = radius * radius;

        while (results.Count < maxCount)
        {
            _excludeScratch.Clear();
            for (int r = 0; r < results.Count; r++)
                _excludeScratch.Add(results[r]);

            Transform best = null;
            Vector3 bestClosestPoint = Vector3.zero;
            float bestDistanceSqr = float.MaxValue;

            for (int i = _activeEnemies.Count - 1; i >= 0; i--)
            {
                Transform candidate = _activeEnemies[i];
                if (candidate == null)
                {
                    _activeEnemies.RemoveAt(i);
                    continue;
                }

                if (_excludeScratch.Contains(candidate))
                    continue;

                // Sin esto las armas de polilínea (cañón, lanzallamas, cuchillas) le pegarían a
                // enemigos dormidos un piso más abajo: con los colliders apagados el cálculo cae
                // en candidate.position y siguen contando como blanco.
                if (EnemyVerticalEngagement.IsDisengaged(candidate) || EnemyEmergence.BlocksGameplay(candidate))
                    continue;

                float distanceSqr = DistanceSqrToCandidate(candidate, points, pointCount, out Vector3 closestPoint);
                if (distanceSqr > radiusSqr || distanceSqr >= bestDistanceSqr)
                    continue;

                best = candidate;
                bestClosestPoint = closestPoint;
                bestDistanceSqr = distanceSqr;
            }

            if (best == null)
                break;

            results.Add(best);
            closestPoints?.Add(bestClosestPoint);
        }

        return results.Count;
    }

    private static float DistanceSqrToCandidate(Transform candidate, Vector3[] points, int pointCount, out Vector3 closestPoint)
    {
        float bestSqr = DistanceSqrToPolyline(candidate.position, points, pointCount, out closestPoint);
        bool split = EnemyCombatVolumes.HasSplitVolumes(candidate);
        if (split) bestSqr = float.PositiveInfinity;

        _candidateColliders.Clear();
        candidate.GetComponentsInChildren(false, _candidateColliders);
        for (int i = 0; i < _candidateColliders.Count; i++)
        {
            Collider collider = _candidateColliders[i];
            if (collider == null || !collider.enabled)
                continue;

            if (split && !EnemyCombatVolumes.IsHurtbox(collider)) continue;
            Vector3 colliderAnchor = collider.bounds.center;
            DistanceSqrToPolyline(colliderAnchor, points, pointCount, out Vector3 linePoint);
            Vector3 colliderPoint = collider.ClosestPoint(linePoint);
            float sqr = (linePoint - colliderPoint).sqrMagnitude;
            if (sqr >= bestSqr)
                continue;

            bestSqr = sqr;
            closestPoint = linePoint;
        }

        _candidateColliders.Clear();
        return bestSqr;
    }

    private static bool IsInsideHorizontalCone(Vector3 delta, Vector3 forward, float coneAngle)
    {
        if (coneAngle >= 359.9f)
            return true;

        forward.y = 0f;
        if (forward.sqrMagnitude <= 0.0001f)
            forward = Vector3.forward;
        forward.Normalize();

        if (delta.sqrMagnitude <= 0.0001f)
            return false;

        float cosHalfAngle = Mathf.Cos(Mathf.Clamp(coneAngle, 0f, 360f) * 0.5f * Mathf.Deg2Rad);
        return Vector3.Dot(forward, delta.normalized) >= cosHalfAngle;
    }

    private static float DistanceSqrToPolyline(Vector3 point, Vector3[] points, int pointCount, out Vector3 closestPoint)
    {
        closestPoint = points[0];
        float bestSqr = (point - closestPoint).sqrMagnitude;

        for (int i = 1; i < pointCount; i++)
        {
            Vector3 segmentClosest = ClosestPointOnSegment(point, points[i - 1], points[i]);
            float sqr = (point - segmentClosest).sqrMagnitude;
            if (sqr >= bestSqr)
                continue;

            bestSqr = sqr;
            closestPoint = segmentClosest;
        }

        return bestSqr;
    }

    private static Vector3 ClosestPointOnSegment(Vector3 point, Vector3 a, Vector3 b)
    {
        Vector3 ab = b - a;
        float denominator = ab.sqrMagnitude;
        if (denominator <= 0.0001f)
            return a;

        float t = Mathf.Clamp01(Vector3.Dot(point - a, ab) / denominator);
        return a + ab * t;
    }
}
