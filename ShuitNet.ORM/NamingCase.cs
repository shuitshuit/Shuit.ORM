namespace ShuitNet.ORM
{
    /// <summary>
    /// Naming convention used when converting a .NET (PascalCase) member name to a database
    /// table or column name.
    /// </summary>
    public enum NamingCase
    {
        /// <summary>Keep the original PascalCase name (e.g. <c>UserName</c>).</summary>
        PascalCase,
        /// <summary>Convert to camelCase (e.g. <c>userName</c>).</summary>
        CamelCase,
        /// <summary>Convert to snake_case (e.g. <c>user_name</c>).</summary>
        SnakeCase,
        /// <summary>Convert to kebab-case (e.g. <c>user-name</c>).</summary>
        KebabCase,
    }
}
