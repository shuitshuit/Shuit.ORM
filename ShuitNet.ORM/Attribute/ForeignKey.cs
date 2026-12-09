using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ShuitNet.ORM.Attribute
{
    /// <summary>
    /// Marks a property as a foreign key relation to another table class. The property's own type
    /// is used as the related entity type unless <see cref="Type"/> is set explicitly.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public class ForeignKeyAttribute : System.Attribute
    {
        /// <summary>The related entity type, or <see langword="null"/> to infer it from the property type.</summary>
        public Type? Type { get; set; }

        /// <summary>Marks the property as a foreign key to the given related entity <paramref name="type"/>.</summary>
        public ForeignKeyAttribute(Type type)
        {
            Type = type;
        }

        /// <summary>Marks the property as a foreign key, inferring the related entity type from the property itself.</summary>
        public ForeignKeyAttribute()
        {
            Type = null;
        }
    }
}
