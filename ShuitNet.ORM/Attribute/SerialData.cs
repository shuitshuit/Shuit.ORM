using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ShuitNet.ORM.Attribute
{
    /// <summary>
    /// Marks a property as a database-generated auto-increment/serial column. Properties marked
    /// with this attribute are excluded from INSERT/UPDATE value lists.
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public class SerialAttribute : System.Attribute
    {
    }
}
