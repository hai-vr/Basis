using System;
using System.Globalization;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    /// Interpolation between values, per ControlledInterpolation mode.
    internal static class LayeredControlInterpolation
    {
        /// Interpolates from below (t = 0) to above (t = 1).
        /// Values that cannot be interpolated switch from below to above at t = 0.5.
        internal static object Interpolate(object below, object above, float t, ControlledInterpolation mode)
        {
            if (below == null || above == null) return t >= 0.5f ? above : below;

            if (TryNumber(below, out var lower) && TryNumber(above, out var upper))
            {
                var mixed = lower + (upper - lower) * t;
                switch (above)
                {
                    case float _: return (float)mixed;
                    case double _: return mixed;
                    default:
                        return Convert.ChangeType(Math.Round(mixed, MidpointRounding.AwayFromZero), above.GetType(), CultureInfo.InvariantCulture);
                }
            }

            if (TryLerp(below, above, t, mode, out var result)) return result;
            return t >= 0.5f ? above : below;
        }

        /// Interpolates the Unity value types (same type on both sides) using mode; numbers are handled by the callers.
        /// A mode that does not apply to a type behaves as Recommended for that type.
        internal static bool TryLerp(object a, object b, float t, ControlledInterpolation mode, out object result)
        {
            switch (b)
            {
                case Color cb when a is Color ca:
                    result = LerpColor(ca, cb, t, mode);
                    return true;
                case Vector4 vb when a is Vector4 va:
                    result = LerpVector4(va, vb, t, mode);
                    return true;
                case Vector3 vb when a is Vector3 va:
                    result = LerpVector3(va, vb, t, mode);
                    return true;
                case Vector2 vb when a is Vector2 va:
                    result = mode == ControlledInterpolation.Spherical
                        ? (Vector2)Vector3.SlerpUnclamped(va, vb, t)
                        : Vector2.LerpUnclamped(va, vb, t);
                    return true;
                case Quaternion qb when a is Quaternion qa:
                    result = LerpQuaternion(qa, qb, t, mode);
                    return true;
                default:
                    result = null;
                    return false;
            }
        }

        private static Color LerpColor(Color a, Color b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.OkLab:
                    return LayeredControlOkLab.Lerp(a, b, t);
                case ControlledInterpolation.Unity:
                    return Color.LerpUnclamped(a, b, t);
                default: // Recommended (Spherical and Euler do not apply to colors)
                    // OkLab is not meant for HDR: fall back to Unity's interpolation when either side is HDR.
                    return LayeredControlOkLab.IsBelowHDR(a) && LayeredControlOkLab.IsBelowHDR(b)
                        ? LayeredControlOkLab.Lerp(a, b, t)
                        : Color.LerpUnclamped(a, b, t);
            }
        }

        private static Vector4 LerpVector4(Vector4 a, Vector4 b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.OkLab:
                    return LayeredControlOkLab.Lerp(a, b, t);
                case ControlledInterpolation.Unity:
                    return Vector4.LerpUnclamped(a, b, t);
                case ControlledInterpolation.Spherical:
                {
                    // Like Vixxy's VectorXYZSpherical: slerp for XYZ, lerp for W.
                    var xyz = Vector3.SlerpUnclamped(a, b, t);
                    return new Vector4(xyz.x, xyz.y, xyz.z, a.w + (b.w - a.w) * t);
                }
                default: // Recommended (Euler does not apply)
                    // A vector is treated as a color (XYZ = RGB, W = alpha) only when it is not HDR.
                    return LayeredControlOkLab.IsColorLike(a) && LayeredControlOkLab.IsColorLike(b)
                        ? LayeredControlOkLab.Lerp(a, b, t)
                        : Vector4.LerpUnclamped(a, b, t);
            }
        }

        private static Vector3 LerpVector3(Vector3 a, Vector3 b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.OkLab:
                    return LayeredControlOkLab.Lerp(a, b, t);
                case ControlledInterpolation.Unity:
                case ControlledInterpolation.Euler: // Euler angles: each axis interpolated on its own, like Vixxy
                    return Vector3.LerpUnclamped(a, b, t);
                case ControlledInterpolation.Spherical:
                    return Vector3.SlerpUnclamped(a, b, t);
                default: // Recommended
                    return LayeredControlOkLab.IsColorLike(a) && LayeredControlOkLab.IsColorLike(b)
                        ? LayeredControlOkLab.Lerp(a, b, t)
                        : Vector3.LerpUnclamped(a, b, t);
            }
        }

        private static Quaternion LerpQuaternion(Quaternion a, Quaternion b, float t, ControlledInterpolation mode)
        {
            switch (mode)
            {
                case ControlledInterpolation.Unity:
                    return Quaternion.LerpUnclamped(a, b, t);
                case ControlledInterpolation.Euler:
                {
                    // Each Euler angle takes the shortest way on its own axis.
                    var ea = a.eulerAngles;
                    var eb = b.eulerAngles;
                    return Quaternion.Euler(
                        Mathf.LerpAngle(ea.x, eb.x, t),
                        Mathf.LerpAngle(ea.y, eb.y, t),
                        Mathf.LerpAngle(ea.z, eb.z, t));
                }
                default: // Recommended, Spherical (OkLab does not apply)
                    return Quaternion.SlerpUnclamped(a, b, t);
            }
        }

        internal static bool TryNumber(object value, out double number)
        {
            switch (value)
            {
                case float f: number = f; return true;
                case double d: number = d; return true;
                case int i: number = i; return true;
                case long l: number = l; return true;
                case short s: number = s; return true;
                case byte b: number = b; return true;
                case uint ui: number = ui; return true;
                case ulong ul: number = ul; return true;
                case ushort us: number = us; return true;
                case sbyte sb: number = sb; return true;
                default: number = 0; return false;
            }
        }
    }
}
