using System;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class ScrapMenuBackgroundController : MonoBehaviour
{
    [Serializable]
    private sealed class Patrol
    {
        public Transform actor;
        public Transform entry;
        public Transform exit;
        public Transform slime;
        public Transform groundEntry;
        public Transform groundExit;
        [Min(0f)] public float delay = 2f;
        [Min(0.1f)] public float travelTime = 9f;
        [Min(0f)] public float restTime = 15f;
        [Min(0f)] public float hoverHeight = 1.7f;
        [Min(0f)] public float bob = 0.18f;
        [NonSerialized] public Transform currentActor;
        [NonSerialized] public int lastCycle = -1;
    }

    [SerializeField] private Terrain _terrain;
    [SerializeField, Range(0f, 1f)] private float _slimeChance = 0.75f;
    [SerializeField] private Patrol[] _patrols = Array.Empty<Patrol>();

    private float _elapsed;
    private bool _reducedMotion;

    private void OnEnable()
    {
        _elapsed = 0f;
        HideActors();
    }

    private void OnDisable() => HideActors();

    public void ApplyReducedMotion(bool reducedMotion)
    {
        if (reducedMotion == _reducedMotion)
            return;

        _reducedMotion = reducedMotion;
        _elapsed = 0f;
        HideActors();
    }

    private void Update()
    {
        if (_reducedMotion)
            return;

        _elapsed += Time.unscaledDeltaTime;
        foreach (Patrol patrol in _patrols)
        {
            if (!patrol.actor || !patrol.entry || !patrol.exit)
                continue;

            float travelTime = Mathf.Max(0.1f, patrol.travelTime);
            float elapsed = _elapsed - patrol.delay;
            float period = travelTime + Mathf.Max(0f, patrol.restTime);
            float phase = elapsed % period;
            if (elapsed < 0f || phase >= travelTime)
            {
                SetVisible(patrol.currentActor, false);
                continue;
            }

            int cycle = Mathf.FloorToInt(elapsed / period);
            if (cycle != patrol.lastCycle)
            {
                SetVisible(patrol.currentActor, false);
                bool canUseSlime = patrol.slime && patrol.groundEntry && patrol.groundExit && _terrain;
                bool chooseSlime = canUseSlime && (_slimeChance >= 1f || UnityEngine.Random.value < _slimeChance);
                patrol.currentActor = chooseSlime ? patrol.slime : patrol.actor;
                patrol.lastCycle = cycle;
            }

            bool grounded = patrol.currentActor == patrol.slime;
            Vector3 start = (grounded ? patrol.groundEntry : patrol.entry).position;
            Vector3 end = (grounded ? patrol.groundExit : patrol.exit).position;
            Vector3 position = Vector3.Lerp(start, end, phase / travelTime);
            if (_terrain)
            {
                float height = _terrain.SampleHeight(position) + _terrain.transform.position.y;
                position.y = grounded ? height + position.y : Mathf.Max(position.y, height);
            }
            if (!grounded)
                position.y += patrol.hoverHeight + Mathf.Sin(phase * 4f) * patrol.bob;

            Vector3 forward = end - start;
            forward.y = 0f;
            patrol.currentActor.position = position;
            if (forward.sqrMagnitude > 0.001f)
                patrol.currentActor.rotation = Quaternion.LookRotation(forward);
            SetVisible(patrol.currentActor, true);
        }
    }

    private void HideActors()
    {
        foreach (Patrol patrol in _patrols)
        {
            SetVisible(patrol.actor, false);
            SetVisible(patrol.slime, false);
            patrol.currentActor = null;
            patrol.lastCycle = -1;
        }
    }

    private static void SetVisible(Transform actor, bool visible)
    {
        if (actor && actor.gameObject.activeSelf != visible)
            actor.gameObject.SetActive(visible);
    }
}
