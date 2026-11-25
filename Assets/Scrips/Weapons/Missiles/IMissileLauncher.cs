using UnityEngine;

// 角色能向任意导弹发射器发出的全部指令；具体炮管、模型与装填节奏都由实现自己管。
public interface IMissileLauncher
{
    void Initialize(Transform fireOwner, Rigidbody ownerBody);

    void FireSalvo(Targetable target);
}
