using ShuitNet.ORM.Attribute;
using System.Collections;
using System.Reflection;

namespace ShuitNet.ORM
{
    /// <summary>
    /// Converts raw database values to/from the CLR types used on foreign-key and scalar properties,
    /// including converting a raw key value into a populated related-entity instance.
    /// </summary>
    internal static class ForeignKeyConverter
    {
        /// <summary>
        /// Converts <paramref name="value"/> (as read from the database) to the type of the target
        /// property. If <paramref name="info"/>'s type is a related entity type (not a primitive),
        /// a new instance is created with its <see cref="KeyAttribute"/> property set to <paramref name="value"/>.
        /// </summary>
        internal static object SetData(PropertyInfo info, object value)
        {
            var type = info.PropertyType;
            if (type.IsEnum)
                return value is string s ? Enum.Parse(type, s) : Enum.ToObject(type, value);
            if (type == typeof(string)) return value.ToString()!;
            if (type == typeof(int)) return Convert.ToInt32(value);
            if (type == typeof(long)) return Convert.ToInt64(value);
            if (type == typeof(short)) return Convert.ToInt16(value);
            if (type == typeof(byte)) return Convert.ToByte(value);
            if (type == typeof(bool)) return Convert.ToBoolean(value);
            if (type == typeof(DateTime)) return Convert.ToDateTime(value);
            if (type == typeof(DateTimeOffset)) return DateTimeOffset.Parse(value.ToString()!);
            if (type == typeof(decimal)) return Convert.ToDecimal(value);
            if (type == typeof(double)) return Convert.ToDouble(value);
            if (type == typeof(float)) return Convert.ToSingle(value);
            if (type == typeof(Guid)) return Guid.Parse(value.ToString()!);
            if (type == typeof(char)) return Convert.ToChar(value);
            if (type == typeof(byte[])) return (byte[])value;
            if (type == typeof(char[])) return (char[])value;
            if (type == typeof(TimeSpan)) return TimeSpan.Parse(value.ToString()!);
            if (type == typeof(uint)) return Convert.ToUInt32(value);
            if (type == typeof(ulong)) return Convert.ToUInt64(value);
            if (type == typeof(ushort)) return Convert.ToUInt16(value);
            if (type == typeof(sbyte)) return Convert.ToSByte(value);
            if (type == typeof(object) || type == typeof(IEnumerable)) return value;

            var instance = Activator.CreateInstance(type);
            foreach (var property in type.GetProperties())
            {
                if (property.GetCustomAttribute<KeyAttribute>() != null)
                    property.SetValue(instance, value);
            }
            return instance!;
        }

        /// <summary>
        /// Extracts the value of <paramref name="instance"/>'s <see cref="KeyAttribute"/> property
        /// (or, if <paramref name="instance"/> is an enum, its own value) and converts it to
        /// <paramref name="convertTo"/> so it can be sent to the database as a foreign key value.
        /// </summary>
        /// <exception cref="ArgumentException"><paramref name="instance"/> has no <see cref="KeyAttribute"/> property.</exception>
        internal static object GetData(object instance, Type convertTo)
        {
            var type = instance.GetType();
            if (type.IsEnum)
            {
                if (convertTo == typeof(string)) return instance.ToString()!;
                if (convertTo == typeof(int)) return (int)instance;
                if (convertTo == typeof(long)) return (long)instance;
                if (convertTo == typeof(short)) return (short)instance;
                if (convertTo == typeof(byte)) return (byte)instance;
                if (convertTo == typeof(sbyte)) return (sbyte)instance;
                if (convertTo == typeof(uint)) return (uint)instance;
                if (convertTo == typeof(ulong)) return (ulong)instance;
                if (convertTo == typeof(ushort)) return (ushort)instance;
            }

            foreach (var property in type.GetProperties())
            {
                if (property.GetCustomAttribute<KeyAttribute>() == null) continue;
                var value = property.GetValue(instance);
                if (convertTo == typeof(string)) return value?.ToString()!;
                if (convertTo == typeof(int)) return Convert.ToInt32(value);
                if (convertTo == typeof(long)) return Convert.ToInt64(value);
                if (convertTo == typeof(short)) return Convert.ToInt16(value);
                if (convertTo == typeof(byte)) return Convert.ToByte(value);
                if (convertTo == typeof(bool)) return Convert.ToBoolean(value);
                if (convertTo == typeof(DateTime)) return Convert.ToDateTime(value);
                if (convertTo == typeof(DateTimeOffset)) return DateTimeOffset.Parse(property.GetValue(instance)!.ToString()!).ToString()!;
                if (convertTo == typeof(decimal)) return Convert.ToDecimal(value);
                if (convertTo == typeof(double)) return Convert.ToDouble(value);
                if (convertTo == typeof(float)) return Convert.ToSingle(value);
                if (convertTo == typeof(Guid)) return Guid.Parse(value?.ToString()!);
                if (convertTo == typeof(char)) return Convert.ToChar(value);
                if (convertTo == typeof(byte[])) return Convert.ToBase64String((byte[])value!)!;
                if (convertTo == typeof(char[])) return new string((char[])value!)!;
                if (convertTo == typeof(TimeSpan)) return TimeSpan.Parse(value?.ToString()!).ToString()!;
                if (convertTo == typeof(uint)) return Convert.ToUInt32(value);
                if (convertTo == typeof(ulong)) return Convert.ToUInt64(value);
                if (convertTo == typeof(ushort)) return Convert.ToUInt16(value);
                return value!.ToString()!;
            }
            throw new ArgumentException("KeyAttribute not found.");
        }
    }
}
