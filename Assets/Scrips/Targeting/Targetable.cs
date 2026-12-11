using UnityEngine;

public enum HitFaction
{
    None = 0,
    Player = 1,
    Hostile = 2,
}

public class Targetable : MonoBehaviour
{
    [SerializeField] private HitFaction faction = HitFaction.Hostile;

    [SerializeField] private Transform lockPoint;

    private bool isAvailable = true;

    public HitFaction Faction => faction;

    public Transform LockPoint => lockPoint != null ? lockPoint : transform;

    public bool HasLockPoint => lockPoint != null;

    public void SetLockPoint(Transform point)
    {
        lockPoint = point;
    }

    public bool IsAvailable => isAvailable && isActiveAndEnabled;

    public void SetAvailable(bool available)
    {
        isAvailable = available;
    }
}
