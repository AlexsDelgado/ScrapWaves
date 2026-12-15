using UnityEngine;

/// <summary>Pickup de Scrap.</summary>
[RequireComponent(typeof(WorldPickup))]
public class ScrapPickup : MonoBehaviour, IPickable
{
    private ScrapPickupPool _pool;
    private bool _consumed;

    public void Activate(ScrapPickupPool pool)
    {
        _pool = pool;
        _consumed = false;
    }

    public void OnPickedUp()
    {
        if (_consumed)
            return;
        _consumed = true;

        var save = SaveManager.Instance;
        if (save != null && save.ScrapBalance.PickupValue > 0)
        {
            save.AwardScrap(save.ScrapBalance.PickupValue);
            save.SaveNow();
        }

        if (_pool != null)
            _pool.Release(gameObject);
        else
            Destroy(gameObject);
    }
}
