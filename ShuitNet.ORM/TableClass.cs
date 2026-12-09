using ShuitNet.ORM.Attribute;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Text.Json;

namespace ShuitNet.ORM
{
    /// <summary>
    /// Optional base class providing JSON (de)serialization helpers that respect
    /// <see cref="NameAttribute"/> mapping when converting between a table model and JSON.
    /// </summary>
    public class TableClass
    {
        /// <summary>
        /// Deserializes a JSON object into an instance of <typeparamref name="T"/>, mapping each JSON
        /// key to the property whose <see cref="NameAttribute"/> matches it (or, failing that, to the
        /// property with the same name).
        /// </summary>
        /// <typeparam name="T">The target type. Must have a parameterless constructor.</typeparam>
        /// <param name="json">The JSON text to deserialize.</param>
        /// <returns>A populated instance of <typeparamref name="T"/>.</returns>
        /// <exception cref="ArgumentException">
        /// A property could not be matched to any key in <paramref name="json"/> and is not nullable
        /// (via <see cref="System.Diagnostics.CodeAnalysis.AllowNullAttribute"/>).
        /// </exception>
        /// <exception cref="InvalidOperationException"><typeparamref name="T"/> has no parameterless constructor.</exception>
        public static T FromJson<T>(string json)
        {
            Type type = typeof(T);
            var obj = Activator.CreateInstance(type);
            var props = type.GetProperties();
            var dic = JsonSerializer.Deserialize<Dictionary<string, object>>(json) ?? throw new Exception("json deserialize error");
            foreach (var prop in props)
            {
                var name = prop.GetCustomAttribute<NameAttribute>()?.Name;
                var nullable = prop.GetCustomAttribute<AllowNullAttribute>();
                if (name != null && dic.TryGetValue(name, out object? value)) // NameAttributeがある場合はそちらを優先
                    prop.SetValue(obj, value);
                else if (dic.TryGetValue(prop.Name, out value)) // NameAttributeがない場合はプロパティ名をキーにする
                {
                    prop.SetValue(obj, value);
                }
                else if (nullable != null) // null許容の場合は nullを設定
                {
                    prop.SetValue(obj, null);
                }
                else // null許容でない場合は例外を投げる
                {
                    throw new ArgumentException($"property {prop.Name} not found");
                }
            }
            if (obj != null)
                return (T)obj;
            else
                throw new InvalidOperationException($"{type.Name} does not possess a constructor with no arguments.");
        }

        /// <summary>
        /// Serializes this instance to indented JSON, using <see cref="NameAttribute"/> as the key
        /// where present and, for properties whose type declares a <see cref="Attribute.KeyAttribute"/>,
        /// serializing only that key's value instead of the whole nested object.
        /// </summary>
        /// <returns>An indented JSON representation of this instance.</returns>
        [Obsolete]
        public string ToJson()
        {
            Type type = GetType();
            var props = type.GetProperties();
            var dic = new Dictionary<dynamic, dynamic?>();
            foreach (var prop in props)
            {
                var name = prop.GetCustomAttribute<NameAttribute>()?.Name;
                var value = prop.GetValue(this)?.ToString();
                var key = name ?? prop.Name;
                var propertyType = prop.PropertyType;
                foreach (var property in propertyType.GetProperties())
                {
                    if (property.GetCustomAttribute<KeyAttribute>() != null)
                    {
                        dic.Add(key, property.GetValue(prop.GetValue(this)));
                        break;
                    }
                }
                dic.TryAdd(key, value);
            }
            return JsonSerializer.Serialize(dic, new JsonSerializerOptions
            {
                WriteIndented = true
            });
        }
    }
}
