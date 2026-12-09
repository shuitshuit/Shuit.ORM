using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace ShuitNet.ORM.PostgreSQL.LinqToSql
{
    /// <summary>
    /// <see cref="IQueryProvider"/> that translates the expression trees built by
    /// <see cref="PostgreSqlQueryable{T}"/> (and the other queryables in this namespace) into SQL and
    /// executes them against a <see cref="PostgreSqlConnect"/>. Supports <c>Where</c>, <c>Select</c>,
    /// <c>OrderBy</c>/<c>OrderByDescending</c>/<c>ThenBy</c>/<c>ThenByDescending</c>, <c>Take</c>, <c>Skip</c>,
    /// and <c>Count</c>.
    /// </summary>
    public class PostgreSqlQueryProvider : IQueryProvider
    {
        private readonly PostgreSqlConnect _connection;

        /// <summary>Creates a provider that executes queries against <paramref name="connection"/>.</summary>
        /// <param name="connection">Connection used to execute translated queries.</param>
        public PostgreSqlQueryProvider(PostgreSqlConnect connection)
        {
            _connection = connection;
        }

        /// <summary>
        /// Creates a new queryable of the element type inferred from <paramref name="expression"/>,
        /// wrapping it in a <see cref="PostgreSqlQueryable{T}"/> via reflection.
        /// </summary>
        /// <param name="expression">The expression tree representing the new query.</param>
        /// <returns>A non-generic queryable wrapping the expression.</returns>
        public IQueryable CreateQuery(Expression expression)
        {
            var elementType = expression.Type.GetGenericArguments()[0];
            var queryableType = typeof(PostgreSqlQueryable<>).MakeGenericType(elementType);
            return (IQueryable)Activator.CreateInstance(queryableType, _connection, expression)!;
        }

        /// <summary>Creates a new strongly-typed queryable wrapping <paramref name="expression"/>.</summary>
        /// <typeparam name="TElement">The element type of the query.</typeparam>
        /// <param name="expression">The expression tree representing the new query.</param>
        /// <returns>A <see cref="PostgreSqlQueryable{T}"/> wrapping the expression.</returns>
        public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
        {
            return new PostgreSqlQueryable<TElement>(_connection, expression);
        }

        /// <summary>Executes <paramref name="expression"/> and returns its result as <see cref="object"/>.</summary>
        /// <param name="expression">The expression tree to execute.</param>
        /// <returns>The query result.</returns>
        public object Execute(Expression expression)
        {
            return Execute<object>(expression);
        }

        /// <summary>
        /// Executes <paramref name="expression"/> and returns its result. A <c>Count()</c> call is
        /// translated directly into <c>SELECT COUNT(*) FROM ... WHERE ...</c>; any other expression is
        /// translated via <see cref="BuildSql{T}(Expression)"/> and its first row returned.
        /// </summary>
        /// <typeparam name="TResult">The expected result type.</typeparam>
        /// <param name="expression">The expression tree to execute.</param>
        /// <returns>The query result.</returns>
        public TResult Execute<TResult>(Expression expression)
        {
            // Count()メソッドの場合は特別な処理
            if (expression is MethodCallExpression methodCall && methodCall.Method.Name == "Count")
            {
                var elementType = methodCall.Method.GetGenericArguments().Length > 0
                    ? methodCall.Method.GetGenericArguments()[0]
                    : methodCall.Arguments[0].Type.GetGenericArguments()[0];

                var tableName = (string)typeof(PostgreSqlConnect)
                    .GetMethod("GetTableName")!
                    .MakeGenericMethod(elementType)
                    .Invoke(null, null)!;

                var whereClause = (SqlResult)GetType()
                    .GetMethod("BuildWhereClause")!
                    .MakeGenericMethod(elementType)
                    .Invoke(this, new object[] { methodCall.Arguments[0] })!;

                var countQuery = $"SELECT COUNT(*) FROM {tableName}";
                if (!string.IsNullOrEmpty(whereClause.WhereClause))
                {
                    countQuery += $" WHERE {whereClause.WhereClause}";
                }

                var count = _connection.ExecuteScalar<long>(countQuery, whereClause.Parameters);
                return (TResult)(object)(int)count;
            }

            var sql = BuildSql<TResult>(expression);
            var results2 = _connection.Query<TResult>(sql.Query, sql.Parameters);
            return results2.First();
        }

        /// <summary>
        /// Translates a full query expression tree into a SQL <c>SELECT</c> statement, combining the
        /// select column list, <c>WHERE</c> clause, <c>ORDER BY</c> clause, and <c>LIMIT</c>/<c>OFFSET</c>
        /// clause extracted from the tree.
        /// </summary>
        /// <typeparam name="T">The element type the query projects to.</typeparam>
        /// <param name="expression">The expression tree representing the query.</param>
        /// <returns>The generated SQL and its parameters.</returns>
        public SqlResult BuildSql<T>(Expression expression)
        {
            // Expressionツリーから元のエンティティ型を取得
            var sourceType = ExtractSourceElementType(expression);
            var tableName = (string)typeof(PostgreSqlConnect)
                .GetMethod("GetTableName")!
                .MakeGenericMethod(sourceType)
                .Invoke(null, null)!;

            var selectClause = BuildSelectClause<T>(expression);
            var query = $"SELECT {selectClause} FROM {tableName}";
            var parameters = new Dictionary<string, object>();

            var whereClause = BuildWhereClause<T>(expression);
            if (!string.IsNullOrEmpty(whereClause.WhereClause))
            {
                query += $" WHERE {whereClause.WhereClause}";
                parameters = whereClause.Parameters;
            }

            var orderByClause = BuildOrderByClause<T>(expression);
            if (!string.IsNullOrEmpty(orderByClause))
            {
                query += $" ORDER BY {orderByClause}";
            }

            var limitClause = BuildLimitClause<T>(expression);
            if (!string.IsNullOrEmpty(limitClause))
            {
                query += $" {limitClause}";
            }

            return new SqlResult { Query = query, Parameters = parameters };
        }

        private Type ExtractSourceElementType(Expression expression)
        {
            // MethodCallExpressionの場合
            if (expression is MethodCallExpression methodCall && methodCall.Arguments.Count > 0)
            {
                // 再帰的に最初のソースまで遡る
                return ExtractSourceElementType(methodCall.Arguments[0]);
            }

            // ConstantExpressionに到達（クエリのルート）
            if (expression is ConstantExpression constantExpression)
            {
                // PostgreSqlQueryable<T>の値から型を取得
                if (constantExpression.Value != null)
                {
                    var valueType = constantExpression.Value.GetType();

                    // IQueryable<T>インターフェースを探す
                    var queryableInterface = valueType.GetInterfaces()
                        .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IQueryable<>));

                    if (queryableInterface != null)
                    {
                        return queryableInterface.GetGenericArguments()[0];
                    }

                    // 直接型引数を取得
                    if (valueType.IsGenericType)
                    {
                        var args = valueType.GetGenericArguments();
                        if (args.Length > 0)
                        {
                            return args[0];
                        }
                    }
                }
            }

            // フォールバック
            return typeof(object);
        }

        private string BuildSelectClause<T>(Expression expression)
        {
            var selectExpression = ExtractSelectExpression(expression);
            if (selectExpression != null)
            {
                return BuildSelectColumns(selectExpression);
            }
            return "*";
        }

        private LambdaExpression? ExtractSelectExpression(Expression expression)
        {
            if (expression is MethodCallExpression methodCall)
            {
                if (methodCall.Method.Name == "Select")
                {
                    return (LambdaExpression)((UnaryExpression)methodCall.Arguments[1]).Operand;
                }
                
                // 再帰的に内側の式をチェック
                return ExtractSelectExpression(methodCall.Arguments[0]);
            }
            
            return null;
        }

        private string BuildSelectColumns(LambdaExpression selectExpression)
        {
            if (selectExpression.Body is NewExpression newExpression)
            {
                var columns = new List<string>();
                for (int i = 0; i < newExpression.Arguments.Count; i++)
                {
                    if (newExpression.Arguments[i] is MemberExpression memberExpression)
                    {
                        var columnName = GetColumnName(memberExpression.Member);
                        var alias = newExpression.Members?[i]?.Name ?? columnName;
                        columns.Add($"\"{columnName}\" AS \"{alias}\"");
                    }
                }
                return string.Join(", ", columns);
            }
            else if (selectExpression.Body is MemberExpression memberExpr)
            {
                var columnName = GetColumnName(memberExpr.Member);
                return $"\"{columnName}\"";
            }
            
            return "*";
        }

        private string BuildLimitClause<T>(Expression expression)
        {
            if (expression is MethodCallExpression methodCall)
            {
                if (methodCall.Method.Name == "Take")
                {
                    if (methodCall.Arguments[1] is ConstantExpression countExpression)
                    {
                        return $"LIMIT {countExpression.Value}";
                    }
                }
                else if (methodCall.Method.Name == "Skip")
                {
                    if (methodCall.Arguments[1] is ConstantExpression offsetExpression)
                    {
                        var innerLimit = BuildLimitClause<T>(methodCall.Arguments[0]);
                        return $"OFFSET {offsetExpression.Value} {innerLimit}".Trim();
                    }
                }
                
                // 再帰的に内側の式をチェック
                return BuildLimitClause<T>(methodCall.Arguments[0]);
            }
            
            return "";
        }

        /// <summary>
        /// Extracts every <c>Where</c> call in the expression tree, translates each predicate with a new
        /// <see cref="ExpressionVisitor"/>, and combines them with <c>AND</c> into a single SQL condition
        /// (as if consecutive <c>Where</c> calls had been merged with <c>&amp;&amp;</c>).
        /// </summary>
        /// <typeparam name="T">The element type of the sequence being filtered.</typeparam>
        /// <param name="expression">The expression tree to extract <c>Where</c> conditions from.</param>
        /// <returns>
        /// A <see cref="SqlResult"/> whose <see cref="SqlResult.WhereClause"/> holds the combined condition
        /// (empty if there is no <c>Where</c> call) and whose <see cref="SqlResult.Parameters"/> holds its values.
        /// </returns>
        public SqlResult BuildWhereClause<T>(Expression expression)
        {
            var visitor = new ExpressionVisitor();
            var whereClause = "";
            var parameters = new Dictionary<string, object>();

            var whereExpressions = ExtractWhereExpressions(expression);
            
            foreach (var whereExpr in whereExpressions)
            {
                var tempVisitor = new ExpressionVisitor();
                tempVisitor.Visit(whereExpr);
                
                if (!string.IsNullOrEmpty(whereClause))
                    whereClause += " AND ";
                    
                whereClause += tempVisitor.Sql;
                foreach (var param in tempVisitor.Parameters)
                {
                    parameters[param.Key] = param.Value;
                }
            }

            return new SqlResult { WhereClause = whereClause, Parameters = parameters };
        }

        private List<LambdaExpression> ExtractWhereExpressions(Expression expression)
        {
            var whereExpressions = new List<LambdaExpression>();
            
            if (expression is MethodCallExpression methodCall)
            {
                // 再帰的に内側の式をチェック
                whereExpressions.AddRange(ExtractWhereExpressions(methodCall.Arguments[0]));
                
                if (methodCall.Method.Name == "Where")
                {
                    var predicate = (LambdaExpression)((UnaryExpression)methodCall.Arguments[1]).Operand;
                    whereExpressions.Add(predicate);
                }
            }
            
            return whereExpressions;
        }

        /// <summary>
        /// Finds the nearest <c>OrderBy</c>/<c>OrderByDescending</c>/<c>ThenBy</c>/<c>ThenByDescending</c>
        /// call in the expression tree and translates its key selector into a SQL <c>ORDER BY</c> column
        /// with direction. Only a single ordering key is supported; only the first one found (searching
        /// from the outermost call inward) is used.
        /// </summary>
        /// <typeparam name="T">The element type of the sequence being ordered.</typeparam>
        /// <param name="expression">The expression tree to extract the ordering from.</param>
        /// <returns>The <c>"&quot;column&quot; ASC"</c>/<c>"DESC"</c> fragment, or an empty string if there is no ordering call.</returns>
        public string BuildOrderByClause<T>(Expression expression)
        {
            if (expression is MethodCallExpression methodCall)
            {
                if (methodCall.Method.Name == "OrderBy" || methodCall.Method.Name == "ThenBy")
                {
                    var keySelector = (LambdaExpression)((UnaryExpression)methodCall.Arguments[1]).Operand;
                    if (keySelector.Body is MemberExpression memberExpression)
                    {
                        var columnName = GetColumnName(memberExpression.Member);
                        return $"\"{columnName}\" ASC";
                    }
                }
                else if (methodCall.Method.Name == "OrderByDescending" || methodCall.Method.Name == "ThenByDescending")
                {
                    var keySelector = (LambdaExpression)((UnaryExpression)methodCall.Arguments[1]).Operand;
                    if (keySelector.Body is MemberExpression memberExpression)
                    {
                        var columnName = GetColumnName(memberExpression.Member);
                        return $"\"{columnName}\" DESC";
                    }
                }

                // 再帰的に前の式をチェック
                var innerOrderBy = BuildOrderByClause<T>(methodCall.Arguments[0]);
                if (!string.IsNullOrEmpty(innerOrderBy))
                    return innerOrderBy;
            }

            return "";
        }

        private static string GetColumnName(MemberInfo member)
        {
            var nameAttribute = member.GetCustomAttribute<ShuitNet.ORM.Attribute.NameAttribute>();
            if (nameAttribute != null)
                return nameAttribute.Name;

            return PostgreSqlConnect.NamingCase switch
            {
                NamingCase.CamelCase => ConvertToCamelCase(member.Name),
                NamingCase.SnakeCase => ConvertToSnakeCase(member.Name),
                NamingCase.KebabCase => ConvertToKebabCase(member.Name),
                NamingCase.PascalCase => member.Name,
                _ => throw new ArgumentException("Invalid naming case."),
            };
        }

        private static string ConvertToCamelCase(string pascalCaseStr) => NamingConverter.ToCamelCase(pascalCaseStr);
        private static string ConvertToSnakeCase(string pascalCaseStr) => NamingConverter.ToSnakeCase(pascalCaseStr);
        private static string ConvertToKebabCase(string pascalCaseStr) => NamingConverter.ToKebabCase(pascalCaseStr);
    }

    /// <summary>Holds a generated SQL fragment along with the parameter values it references.</summary>
    public class SqlResult
    {
        /// <summary>The full SQL statement, when this result represents a complete query.</summary>
        public string Query { get; set; } = "";
        /// <summary>The SQL <c>WHERE</c> condition text (without the <c>WHERE</c> keyword), when this result represents a filter.</summary>
        public string WhereClause { get; set; } = "";
        /// <summary>Parameter values (keyed by parameter name) referenced by <see cref="Query"/> or <see cref="WhereClause"/>.</summary>
        public Dictionary<string, object> Parameters { get; set; } = new();
    }
}