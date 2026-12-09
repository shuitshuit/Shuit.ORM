using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;


namespace ShuitNet.ORM.Attribute
{
    /// <summary>
    /// Indicates the name on the table
    /// </summary>
    [AttributeUsage(AttributeTargets.Property | AttributeTargets.Class)]
    public sealed class NameAttribute : System.Attribute
    {
        /// <summary>The table, column, or (for a class, optionally schema-qualified as <c>schema.table</c>) name to use.</summary>
        public string Name { get; }

        /// <summary>Maps the annotated class or property to <paramref name="name"/> instead of its CLR name.</summary>
        public NameAttribute(string name)
        {
            Name = name;
        }
    }
}
