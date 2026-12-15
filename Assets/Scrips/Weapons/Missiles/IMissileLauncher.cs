using UnityEngine;

public interface IMissileLauncher
{
    MissileLauncherState State { get; }

    void Initialize(Transform fireOwner, Rigidbody ownerBody);

    void FireSalvo(Targetable target);
}
