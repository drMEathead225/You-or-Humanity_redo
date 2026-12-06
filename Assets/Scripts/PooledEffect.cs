// Core Unity types.
using UnityEngine;

/// <summary>
/// Added automatically by EffectPool. Returns the effect to its pool after a set time.
/// </summary>
// A small helper that returns an object to its pool after a set time. EffectPool adds it automatically.
public class PooledEffect : MonoBehaviour
{
    // The pool this object belongs to.
    private GameObjectPool pool;

    // Called when the object is taken from the pool: remembers the pool and starts the return countdown.
    public void Begin(GameObjectPool owner, float lifetime)
    {
        // Remember which pool to return to.
        pool = owner;
        // Cancel any countdown left over from the last use.
        CancelInvoke();

        // A lifetime of 0 or less means the object manages its own despawn (pickups do this).
        // A lifetime of 0 means the object returns itself (pickups do this).
        if (lifetime > 0f)
            // Call ReturnToPool after `lifetime` seconds.
            Invoke(nameof(ReturnToPool), lifetime);
    }

    /// <summary>Returns this object to its pool right now (or destroys it if it isn't pooled).</summary>
    // Lets other scripts send the object back immediately (a pickup does this when it is collected).
    public void ReturnNow()
    {
        ReturnToPool();
    }

    // Puts the object back in its pool, or destroys it if it was never pooled.
    private void ReturnToPool()
    {
        // Return to the pool for reuse.
        if (pool != null) pool.Release(gameObject);
        else Destroy(gameObject);
    }

    // Runs when the object is switched off.
    private void OnDisable()
    {
        // Stop any pending countdown so it cannot fire on a reused object.
        CancelInvoke();
    }
}