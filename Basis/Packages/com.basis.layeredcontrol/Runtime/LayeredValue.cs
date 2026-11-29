using System;
using Unity.Scripting.LifecycleManagement;
using UnityEngine;

namespace Basis.Scripts.LayeredControl
{
    /// A value on its way through the layers: any type a ControlValue supports, held without boxing.
    /// default is the null value. A null string or a missing object reference is the null value too.
    public readonly struct LayeredValue : IEquatable<LayeredValue>
    {
        private readonly bool _isSet;
        private readonly ControlValueType _type;
        private readonly Vector4 _vector;   // Vector2/3/4, Color, Quaternion
        private readonly double _number;    // Float, Double, Int, Bool
        private readonly object _reference; // String, Object

        private LayeredValue(ControlValueType type, double number) { _isSet = true; _type = type; _vector = default; _number = number; _reference = null; }
        private LayeredValue(ControlValueType type, Vector4 vector) { _isSet = true; _type = type; _vector = vector; _number = 0; _reference = null; }
        private LayeredValue(ControlValueType type, object reference) { _isSet = true; _type = type; _vector = default; _number = 0; _reference = reference; }

        public static LayeredValue Null => default;

        internal ControlValueType Type => _isSet ? _type : ControlValueType.Null;
        internal bool IsNull => !_isSet;
        /// Float, Double or Int (not Bool).
        internal bool IsNumber => _isSet && (_type == ControlValueType.Float || _type == ControlValueType.Double || _type == ControlValueType.Int);

        // Each of these is only meaningful for the matching Type (Number also for Bool: 0 or 1).
        internal double Number => _number;
        internal bool Bool => _number != 0;
        internal Vector2 Vector2 => new Vector2(_vector.x, _vector.y);
        internal Vector3 Vector3 => new Vector3(_vector.x, _vector.y, _vector.z);
        internal Vector4 Vector4 => _vector;
        internal Color Color => new Color(_vector.x, _vector.y, _vector.z, _vector.w);
        internal Quaternion Quaternion => new Quaternion(_vector.x, _vector.y, _vector.z, _vector.w);
        internal object Reference => _reference;

        public static LayeredValue Of(float v) => new LayeredValue(ControlValueType.Float, (double)v);
        public static LayeredValue Of(double v) => new LayeredValue(ControlValueType.Double, v);
        public static LayeredValue Of(int v) => new LayeredValue(ControlValueType.Int, (double)v);
        public static LayeredValue Of(bool v) => new LayeredValue(ControlValueType.Bool, v ? 1d : 0d);
        public static LayeredValue Of(string v) => v == null ? default : new LayeredValue(ControlValueType.String, (object)v);
        public static LayeredValue Of(Vector2 v) => new LayeredValue(ControlValueType.Vector2, new Vector4(v.x, v.y, 0f, 0f));
        public static LayeredValue Of(Vector3 v) => new LayeredValue(ControlValueType.Vector3, new Vector4(v.x, v.y, v.z, 0f));
        public static LayeredValue Of(Vector4 v) => new LayeredValue(ControlValueType.Vector4, v);
        public static LayeredValue Of(Color v) => new LayeredValue(ControlValueType.Color, new Vector4(v.r, v.g, v.b, v.a));
        public static LayeredValue Of(Quaternion v) => new LayeredValue(ControlValueType.Quaternion, new Vector4(v.x, v.y, v.z, v.w));
        public static LayeredValue Of(UnityEngine.Object v) => v == null ? default : new LayeredValue(ControlValueType.Object, (object)v);

        /// From a boxed supported value (see ControlValue.From).
        public static LayeredValue From(object value)
        {
            switch (value)
            {
                case null: return default;
                case float f: return Of(f);
                case double d: return Of(d);
                case int i: return Of(i);
                case Enum e: return Of(Convert.ToInt32(e));
                case bool b: return Of(b);
                case string s: return Of(s);
                case Vector2 v2: return Of(v2);
                case Vector3 v3: return Of(v3);
                case Vector4 v4: return Of(v4);
                case Color c: return Of(c);
                case Quaternion q: return Of(q);
                case UnityEngine.Object o: return Of(o);
                default: throw new ArgumentException($"Unsupported ControlValue type {value.GetType().Name}");
            }
        }

        /// From(object) for a statically known type, without boxing the supported value types.
        public static LayeredValue From<T>(T value)
        {
            LayeredValueConverters.Ensure();
            var make = LayeredValueOf<T>.Make;
            return make != null ? make(value) : From((object)value);
        }

        /// The value as an object (boxes value types); null for the null value.
        public object Boxed()
        {
            switch (Type)
            {
                case ControlValueType.Float: return (float)_number;
                case ControlValueType.Double: return _number;
                case ControlValueType.Int: return (int)_number;
                case ControlValueType.Bool: return Bool;
                case ControlValueType.Vector2: return Vector2;
                case ControlValueType.Vector3: return Vector3;
                case ControlValueType.Vector4: return Vector4;
                case ControlValueType.Color: return Color;
                case ControlValueType.Quaternion: return Quaternion;
                case ControlValueType.String:
                case ControlValueType.Object: return _reference;
                default: return null;
            }
        }

        /// Same type and same value: a float is not equal to an int.
        public bool Equals(LayeredValue other)
        {
            if (Type != other.Type) return false;
            switch (Type)
            {
                case ControlValueType.Float:
                case ControlValueType.Double:
                case ControlValueType.Int:
                case ControlValueType.Bool: return _number.Equals(other._number);
                case ControlValueType.Vector2:
                case ControlValueType.Vector3:
                case ControlValueType.Vector4:
                case ControlValueType.Color:
                case ControlValueType.Quaternion:
                    return _vector.x.Equals(other._vector.x) && _vector.y.Equals(other._vector.y)
                        && _vector.z.Equals(other._vector.z) && _vector.w.Equals(other._vector.w);
                case ControlValueType.String:
                case ControlValueType.Object: return object.Equals(_reference, other._reference);
                default: return true;
            }
        }

        public override bool Equals(object obj) => obj is LayeredValue other && Equals(other);
        public override int GetHashCode() => ((int)Type * 397) ^ _number.GetHashCode() ^ _vector.GetHashCode() ^ (_reference?.GetHashCode() ?? 0);
        public override string ToString() => Boxed()?.ToString() ?? "null";
    }

    /// Reads a LayeredValue as T without boxing; false when it needs a conversion (the caller then coerces the boxed value).
    internal delegate bool LayeredValueReader<T>(in LayeredValue value, out T result);

    // The delegates are stateless and depend only on the type: nothing to reset between play sessions.
    [NoAutoStaticsCleanup]
    internal static class LayeredValueAs<T>
    {
        internal static LayeredValueReader<T> Read = typeof(T).IsValueType ? null : (LayeredValueReader<T>)ReadReference;

        private static bool ReadReference(in LayeredValue value, out T result)
        {
            if (value.IsNull) { result = default; return true; }
            if (value.Reference is T typed) { result = typed; return true; }
            result = default;
            return false;
        }
    }

    [NoAutoStaticsCleanup]
    internal static class LayeredValueOf<T>
    {
        internal static Func<T, LayeredValue> Make;
    }

    /// Registers the readers and makers of the value types a ControlValue supports.
    [NoAutoStaticsCleanup]
    internal static class LayeredValueConverters
    {
        static LayeredValueConverters()
        {
            LayeredValueOf<float>.Make = LayeredValue.Of;
            LayeredValueOf<double>.Make = LayeredValue.Of;
            LayeredValueOf<int>.Make = LayeredValue.Of;
            LayeredValueOf<bool>.Make = LayeredValue.Of;
            LayeredValueOf<Vector2>.Make = LayeredValue.Of;
            LayeredValueOf<Vector3>.Make = LayeredValue.Of;
            LayeredValueOf<Vector4>.Make = LayeredValue.Of;
            LayeredValueOf<Color>.Make = LayeredValue.Of;
            LayeredValueOf<Quaternion>.Make = LayeredValue.Of;

            LayeredValueAs<float>.Read = (in LayeredValue v, out float r) => { r = (float)v.Number; return v.IsNumber; };
            LayeredValueAs<double>.Read = (in LayeredValue v, out double r) => { r = v.Number; return v.IsNumber; };
            LayeredValueAs<int>.Read = (in LayeredValue v, out int r) => { r = (int)v.Number; return v.Type == ControlValueType.Int; };
            LayeredValueAs<bool>.Read = (in LayeredValue v, out bool r) => { r = v.Bool; return v.Type == ControlValueType.Bool; };
            LayeredValueAs<Vector2>.Read = (in LayeredValue v, out Vector2 r) => { r = v.Vector2; return v.Type == ControlValueType.Vector2; };
            LayeredValueAs<Vector3>.Read = (in LayeredValue v, out Vector3 r) => { r = v.Vector3; return v.Type == ControlValueType.Vector3; };
            LayeredValueAs<Vector4>.Read = (in LayeredValue v, out Vector4 r) => { r = v.Vector4; return v.Type == ControlValueType.Vector4; };
            LayeredValueAs<Color>.Read = (in LayeredValue v, out Color r) => { r = v.Color; return v.Type == ControlValueType.Color; };
            LayeredValueAs<Quaternion>.Read = (in LayeredValue v, out Quaternion r) => { r = v.Quaternion; return v.Type == ControlValueType.Quaternion; };
        }

        /// Makes sure the static constructor ran.
        internal static void Ensure() { }
    }
}
