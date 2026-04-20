namespace ShuitNet.ORM
{
    internal static class NamingConverter
    {
        private const string Uppercase = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";

        internal static string ToCamelCase(string pascalCase) =>
            pascalCase[..1].ToLower() + pascalCase[1..];

        internal static string ToSnakeCase(string pascalCase) =>
            ToDelimitedCase(pascalCase, '_');

        internal static string ToKebabCase(string pascalCase) =>
            ToDelimitedCase(pascalCase, '-');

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
