using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ShuitNet.ORM.Attribute
{
    /// <summary>
    /// Marks a property whose value should be masked instead of shown in error messages/logs
    /// produced by <see cref="ShuitNet.ORM.DatabaseErrorHelper"/> (e.g. passwords, tokens).
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public class MaskAttribute : System.Attribute
    {
        /// <summary>The fixed string used to replace the value. Defaults to <c>"*"</c>. Ignored when <see cref="Func"/> is set.</summary>
        public string Replacement { get; set; } = "*";
        /// <summary>An optional custom function that transforms the original value into its masked form.</summary>
        public Func<string, string>? Func { get; set; }

        /// <summary>Masks the property using the default replacement string <c>"*"</c>.</summary>
        public MaskAttribute()
        {
        }

        /// <summary>Masks the property using a fixed <paramref name="replacement"/> string.</summary>
        public MaskAttribute(string replacement) => Replacement = replacement;
        /// <summary>Masks the property using a custom masking <paramref name="func"/>.</summary>
        public MaskAttribute(Func<string, string> func) => Func = func;
        /// <summary>Masks the property using a custom masking <paramref name="func"/>, with <paramref name="replacement"/> as fallback.</summary>
        public MaskAttribute(string replacement, Func<string, string> func)
        {
            Replacement = replacement;
            Func = func;
        }
    }
}
