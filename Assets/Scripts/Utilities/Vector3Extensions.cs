using UnityEngine;

public static class Vector3Extensions
{
    /// <summary>
    /// Sets any x y z values of a Vector3
    /// </summary>
    public static Vector3 With(this Vector3 vector, float? x = null, float? y = null, float? z = null)
    {
        return new Vector3(x ?? vector.x, y ?? vector.y, z ?? vector.z);
    }

    /// <summary>
    /// Checks whether this position is within range of another position.
    /// </summary>
    public static bool IsWithinRangeOf(this Vector3 position, Vector3 other, float range)
    {
        return Vector3.Distance(position, other) < range;
    }
}

