using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;

namespace ShuitNet.ORM.MySQL.LinqToSql
{
    /// <summary>
    /// <see cref="IQueryProvider"/> implementation that translates LINQ query expression trees built
    /// on <see cref="MySqlQueryable{T}"/> (Where/Select/OrderBy/ThenBy/OrderByDescending/ThenByDescending/Take/Skip/Count)
    /// into MySQL SQL text and parameters, then executes them through the associated
    /// <see cref="MySQLConnect"/>.
    /// </summary>
    public class MySqlQueryProvider : IQueryProvider
    {
        private readonly MySQLConnect _connection;

        /// <summary>
        /// Creates a provider that executes generated SQL through <paramref name="connection"/>.
        /// </summary>
        /// <param name="connection">Connection used to execute generated queries.</param>
        public MySqlQueryProvider(MySQLConnect connection)
        {
            _connection = connection;
        }

        /// <summary>
        /// Wraps <paramref name="expression"/> in a new non-generic <see cref="MySqlQueryable{T}"/> for
        /// the expression's element type, without executing it.
        /// </summary>
        /// <param name="expression">Query expression to wrap.</param>
        /// <returns>A queryable that will execute <paramref name="expression"/> when enumerated.</returns>
        public IQueryable CreateQuery(Expression expression)
        {
            var elementType = expression.Type.GetGenericArguments()[0];
            var queryableType = typeof(MySqlQueryable<>).MakeGenericType(elementType);
            return (IQueryable)Activator.CreateInstance(queryableType, _connection, expression)!;
        }

        /// <summary>
        /// Wraps <paramref name="expression"/> in a new <see cref="MySqlQueryable{T}"/>, without executing it.
        /// </summary>
        /// <typeparam name="TElement">Element type of the resulting queryable.</typeparam>
        /// <param name="expression">Query expression to wrap.</param>
        /// <returns>A queryable that will execute <paramref name="expression"/> when enumerated.</returns>
        public IQueryable<TElement> CreateQuery<TElement>(Expression expression)
        {
            return new MySqlQueryable<TElement>(_connection, expression);
        }

        /// <summary>
        /// Executes <paramref name="expression"/> and returns its single result as <see cref="object"/>.
        /// </summary>
        /// <param name="expression">Query expression to execute.</param>
        /// <returns>The execution result.</returns>
        public object Execute(Expression expression)
        {
            return Execute<object>(expression);
        }

        /// <summary>
        /// Executes <paramref name="expression"/> and returns its single result. Gives
        /// <c>Count()</c> special handling (translated to <c>SELECT COUNT(*)</c> with any accumulated
        /// <c>Where</c> clauses applied); every other expression is translated by
        /// <see cref="BuildSql{T}"/> and only the first row of the result set is returned.
        /// </summary>
        /// <typeparam name="TResult">Expected result type.</typeparam>
        /// <param name="expression">Query expression to execute.</param>
        /// <returns>The execution result.</returns>
        public TResult Execute<TResult>(Expression expression)
        {
            // Count()メソッドの場合は特別な処理
            if (expression is MethodCallExpression methodCall && methodCall.Method.Name == "Count")
            {
                var elementType = methodCall.Method.GetGenericArguments().Length > 0
                    ? methodCall.Method.GetGenericArguments()[0]
                    : methodCall.Arguments[0].Type.GetGenericArguments()[0];

                var tableName = (string)typeof(MySQLConnect)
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
        /// Translates a full LINQ query expression tree into a single <c>SELECT</c> statement,
        /// combining a select clause (from any <c>Select</c> projection, else <c>*</c>), a where
        /// clause (from any chained <c>Where</c> calls), an order-by clause (from
        /// <c>OrderBy</c>/<c>ThenBy</c>/<c>OrderByDescending</c>/<c>ThenByDescending</c>), and a limit
        /// clause (from <c>Take</c>/<c>Skip</c>). The source table is resolved from the root
        /// <see cref="MySqlQueryable{T}"/> in the expression tree via <see cref="MySQLConnect.GetTableName{T}"/>.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="expression">Query expression tree to translate.</param>
        /// <returns>The generated SQL text and its bound parameters.</returns>
        public SqlResult BuildSql<T>(Expression expression)
        {
            // Expressionツリーから元のエンティティ型を取得
            var sourceType = ExtractSourceElementType(expression);
            var tableName = (string)typeof(MySQLConnect)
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
                // MySqlQueryable<T>の値から型を取得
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
                        columns.Add($"`{columnName}` AS `{alias}`");
                    }
                }
                return string.Join(", ", columns);
            }
            else if (selectExpression.Body is MemberExpression memberExpr)
            {
                var columnName = GetColumnName(memberExpr.Member);
                return $"`{columnName}`";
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
                        return $"LIMIT {offsetExpression.Value}, {ExtractLimitValue(innerLimit)}";
                    }
                }
                
                // 再帰的に内側の式をチェック
                return BuildLimitClause<T>(methodCall.Arguments[0]);
            }
            
            return "";
        }

        private string ExtractLimitValue(string limitClause)
        {
            if (string.IsNullOrEmpty(limitClause))
                return "18446744073709551615"; // MySQL's max value for LIMIT
            
            var parts = limitClause.Split(' ');
            if (parts.Length >= 2 && parts[0] == "LIMIT")
            {
                var values = parts[1].Split(',');
                return values.Length > 1 ? values[1].Trim() : parts[1];
            }
            
            return "18446744073709551615";
        }

        /// <summary>
        /// Collects every <c>Where</c> predicate chained in <paramref name="expression"/>, translates
        /// each with a fresh <see cref="ExpressionVisitor"/>, and combines them with <c>AND</c> into a
        /// single where-clause fragment (without the leading <c>WHERE</c> keyword) and a merged
        /// parameter set.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="expression">Query expression tree to inspect for <c>Where</c> calls.</param>
        /// <returns>
        /// A <see cref="SqlResult"/> whose <see cref="SqlResult.WhereClause"/> holds the combined
        /// condition (empty if there is no <c>Where</c>) and whose <see cref="SqlResult.Parameters"/>
        /// holds the bound values.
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
        /// Finds the first <c>OrderBy</c>/<c>ThenBy</c>/<c>OrderByDescending</c>/<c>ThenByDescending</c>
        /// call in <paramref name="expression"/> and translates its member-access key selector into an
        /// <c>ORDER BY</c> column clause. Only a single ordering key is supported; earlier calls in the
        /// chain take precedence when multiple ordering calls are present.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="expression">Query expression tree to inspect for ordering calls.</param>
        /// <returns>The <c>`column` ASC</c>/<c>`column` DESC</c> clause, or an empty string if there is no ordering.</returns>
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
                        return $"`{columnName}` ASC";
                    }
                }
                else if (methodCall.Method.Name == "OrderByDescending" || methodCall.Method.Name == "ThenByDescending")
                {
                    var keySelector = (LambdaExpression)((UnaryExpression)methodCall.Arguments[1]).Operand;
                    if (keySelector.Body is MemberExpression memberExpression)
                    {
                        var columnName = GetColumnName(memberExpression.Member);
                        return $"`{columnName}` DESC";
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

            return MySQLConnect.NamingCase switch
            {
                NamingCase.CamelCase => ConvertToCamelCase(member.Name),
                NamingCase.SnakeCase => ConvertToSnakeCase(member.Name),
                NamingCase.KebabCase => ConvertToKebabCase(member.Name),
                NamingCase.PascalCase => member.Name,
                _ => throw new ArgumentException("Invalid naming case."),
            };
        }

        private static string ConvertToCamelCase(string pascalCaseStr)
        {
            return pascalCaseStr[..1].ToLower() + pascalCaseStr[1..];
        }

        private static string ConvertToSnakeCase(string pascalCaseStr)
        {
            var head = pascalCaseStr[..1].ToLower();
            var body = pascalCaseStr[1..];
            const string alphabet = "ABCDEFGHIZKLMNOPQRSTUVWXYZ";
            foreach (var c in alphabet.Where(c => pascalCaseStr.Contains(c)))
            {
                body = body.Replace(c.ToString(), $"_{char.ToLower(c)}");
            }
            return $"{head}{body}";
        }

        private static string ConvertToKebabCase(string pascalCaseStr)
        {
            var head = pascalCaseStr[..1].ToLower();
            var body = pascalCaseStr[1..];
            const string alphabet = "ABCDEFGHIZKLMNOPQRSTUVWXYZ";
            foreach (var c in alphabet.Where(c => pascalCaseStr.Contains(c)))
            {
                body = body.Replace(c.ToString(), $"-{char.ToLower(c)}");
            }
            return $"{head}{body}";
        }
    }

    /// <summary>
    /// Holds a generated SQL statement (or fragment) together with its bound parameter values.
    /// </summary>
    public class SqlResult
    {
        /// <summary>The generated SQL statement text. Empty when only a fragment (e.g. a where clause) is being built.</summary>
        public string Query { get; set; } = "";
        /// <summary>The generated <c>WHERE</c> condition text, without the leading <c>WHERE</c> keyword. Empty when there is no condition.</summary>
        public string WhereClause { get; set; } = "";
        /// <summary>Parameter values keyed by their placeholder name (e.g. <c>@p0</c>), to be bound onto the executing command.</summary>
        public Dictionary<string, object> Parameters { get; set; } = new();
    }
}