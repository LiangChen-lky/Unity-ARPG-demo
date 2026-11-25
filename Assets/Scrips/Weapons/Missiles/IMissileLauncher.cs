using UnityEngine;

public interface IMissileLauncher
{
    void Initialize(Transform fireOwner, Rigidbody ownerBody);

    void FireSalvo(Targetable target);
}
