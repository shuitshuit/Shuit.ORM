namespace ShuitNet.ORM
{
    /// <summary>
    /// Converts PascalCase .NET identifiers into the other <see cref="NamingCase"/> conventions.
    /// </summary>
    internal static class NamingConverter
    {
        private const string Uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        /// <summary>Converts a PascalCase identifier to camelCase.</summary>
        internal static string ToCamelCase(string pascalCase) =>
            pascalCase[..1].ToLower() + pascalCase[1..];

        /// <summary>Converts a PascalCase identifier to snake_case.</summary>
        internal static string ToSnakeCase(string pascalCase) =>
            ToDelimitedCase(pascalCase, '_');

        /// <summary>Converts a PascalCase identifier to kebab-case.</summary>
        internal static string ToKebabCase(string pascalCase) =>
            ToDelimitedCase(pascalCase, '-');

        /// <summary>
        /// Lower-cases <paramref name="pascalCase"/> and inserts <paramref name="delimiter"/>
        /// before every original uppercase letter (except the first).
        /// </summary>
        private static string ToDelimitedCase(string pascalCase, char delimiter)
        {
            var head = pascalCase[..1].ToLower();
            var body = pascalCase[1..];
            foreach (var c in Uppercase)
            {
                if (pascalCase.Contains(c))
                    body = body.Replace(c.ToString(), $"{delimiter}{char.ToLower(c)}");
            }
            return $"{head}{body}";
        }
    }
}
