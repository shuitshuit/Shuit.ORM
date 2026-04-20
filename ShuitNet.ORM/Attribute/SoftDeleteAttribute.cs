namespace ShuitNet.ORM.Attribute
{
    /// <summary>
    /// Marks a property as the soft delete column.
    /// bool/bool? properties use flag mode (false = active, true = deleted).
    /// DateTime/DateTimeOffset properties use timestamp mode (null = active, non-null = deleted).
    /// </summary>
    [AttributeUsage(AttributeTargets.Property)]
    public class SoftDeleteAttribute : System.Attribute
    {
    }
}
