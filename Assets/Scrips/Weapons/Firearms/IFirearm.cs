using UnityEngine;

// 角色与武器之间的唯一契约：角色决定什么时候开火，武器决定从哪打、打什么。
public interface IFirearm
{
    void Fire(Vector3 aimPoint);
}
