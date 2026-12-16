using UnityEngine;

public enum MechaOctant
{
    F = 0,
    FR = 1,
    R = 2,
    BR = 3,
    B = 4,
    BL = 5,
    L = 6,
    FL = 7,
}

public enum MechaQuadrant
{
    F = 0,
    R = 1,
    B = 2,
    L = 3,
}

public static class MechaDirectionalResolver
{
    private const float PlanarEpsilonSqr = 1e-6f;

    public static MechaOctant ResolveOctant(Vector3 facing, Vector3 moveDir)
    {
        if (!TryProjectPlanar(facing, out Vector3 flatFacing)
            || !TryProjectPlanar(moveDir, out Vector3 flatMove))
        {
            return MechaOctant.F;
        }

        // 将水平夹角映射到八个 45 度扇区。
        float angle = Vector3.SignedAngle(flatFacing, flatMove, Vector3.up);
        float shifted = Mathf.Repeat(angle + 22.5f + 1e-4f, 360f);
        int sector = Mathf.FloorToInt(shifted / 45f) % 8;
        return (MechaOctant)sector;
    }

    public static MechaQuadrant ResolveQuadrant(Vector3 facing, Vector3 moveDir)
    {
        if (!TryProjectPlanar(facing, out Vector3 flatFacing)
            || !TryProjectPlanar(moveDir, out Vector3 flatMove))
        {
            return MechaQuadrant.F;
        }

        // 将水平夹角映射到四个 90 度扇区。
        float angle = Vector3.SignedAngle(flatFacing, flatMove, Vector3.up);
        float shifted = Mathf.Repeat(angle + 45f + 1e-4f, 360f);
        int sector = Mathf.FloorToInt(shifted / 90f) % 4;
        return (MechaQuadrant)sector;
    }

    public static Vector2 ResolveLocalPlanarDirection(Vector3 facing, Vector3 moveDir)
    {
        if (!TryProjectPlanar(facing, out Vector3 flatFacing)
            || !TryProjectPlanar(moveDir, out Vector3 flatMove))
        {
            return Vector2.up;
        }

        // 投影到机头右侧与前向构成的局部水平基。
        Vector3 flatRight = Vector3.Cross(Vector3.up, flatFacing);
        return new Vector2(Vector3.Dot(flatRight, flatMove), Vector3.Dot(flatFacing, flatMove));
    }

    private static bool TryProjectPlanar(Vector3 vector, out Vector3 normalized)
    {
        vector.y = 0f;
        float sqrMagnitude = vector.sqrMagnitude;
        if (sqrMagnitude <= PlanarEpsilonSqr)
        {
            normalized = Vector3.zero;
            return false;
        }

        normalized = vector / Mathf.Sqrt(sqrMagnitude);
        return true;
    }
}
