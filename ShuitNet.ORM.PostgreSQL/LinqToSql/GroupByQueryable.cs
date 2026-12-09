using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;

namespace ShuitNet.ORM.PostgreSQL.LinqToSql
{
    /// <summary>
    /// <see cref="IQueryable{T}"/> produced by <see cref="QueryableExtensions.GroupBy{TSource, TKey}"/>.
    /// The full source table is fetched (ordered by the grouping column) and grouping is then performed
    /// in memory by compiling and applying the key selector; chain
    /// <see cref="QueryableExtensions.Select{TSource, TKey, TResult}"/> to project aggregates instead,
    /// which pushes <c>COUNT</c>/<c>SUM</c>/etc. down into SQL via <see cref="AggregateQueryable{TSource, TKey, TResult}"/>.
    /// </summary>
    /// <typeparam name="TSource">The element type of the ungrouped source sequence.</typeparam>
    /// <typeparam name="TKey">The type of the grouping key.</typeparam>
    public class GroupByQueryable<TSource, TKey> : IQueryable<IGrouping<TKey, TSource>>
    {
        private readonly PostgreSqlConnect _connection;
        private readonly IQueryable<TSource> _source;
        private readonly Expression<Func<TSource, TKey>> _keySelector;
        private readonly PostgreSqlQueryProvider _provider;

        /// <summary>
        /// Creates a queryable that groups <paramref name="source"/> by <paramref name="keySelector"/>.
        /// </summary>
        /// <param name="connection">Connection used to execute the underlying query.</param>
        /// <param name="source">The queryable sequence to group.</param>
        /// <param name="keySelector">Selects the grouping key; must be a simple member access.</param>
        public GroupByQueryable(
            PostgreSqlConnect connection,
            IQueryable<TSource> source,
            Expression<Func<TSource, TKey>> keySelector)
        {
            _connection = connection;
            _source = source;
            _keySelector = keySelector;
            _provider = new PostgreSqlQueryProvider(connection);
        }

        /// <summary>The element type of the query results, <c>IGrouping&lt;TKey, TSource&gt;</c>.</summary>
        public Type ElementType => typeof(IGrouping<TKey, TSource>);
        /// <summary>The expression tree for this query. Always a constant wrapping this instance.</summary>
        public Expression Expression => Expression.Constant(this);
        /// <summary>The query provider associated with this queryable.</summary>
        public IQueryProvider Provider => _provider;

        /// <summary>
        /// Executes the query and returns an enumerator over the resulting groups. Blocks on the
        /// underlying asynchronous query.
        /// </summary>
        public IEnumerator<IGrouping<TKey, TSource>> GetEnumerator()
        {
            var results = ExecuteGroupBy().Result;
            return results.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>Executes the query asynchronously and returns the resulting groups as a list.</summary>
        public async Task<List<IGrouping<TKey, TSource>>> ToListAsync()
        {
            return await ExecuteGroupBy();
        }

        // ソース全体を取得し、キーセレクタをコンパイルしてメモリ内でグループ化する
        private async Task<List<IGrouping<TKey, TSource>>> ExecuteGroupBy()
        {
            var sql = BuildGroupBySql();
            var results = await _connection.QueryAsync<TSource>(sql.Query, sql.Parameters);

            // メモリ内でグループ化
            var grouped = results.GroupBy(GetKeyValue).ToList();
            return grouped.Cast<IGrouping<TKey, TSource>>().ToList();
        }

        private Func<TSource, TKey> GetKeyValue
        {
            get
            {
                return _keySelector.Compile();
            }
        }

        private SqlResult BuildGroupBySql()
        {
            var tableName = PostgreSqlConnect.GetTableName<TSource>();
            var groupByColumn = GetGroupByColumn();
            
            var query = $"SELECT * FROM {tableName} ORDER BY \"{groupByColumn}\"";
            
            return new SqlResult 
            { 
                Query = query, 
                Parameters = new Dictionary<string, object>() 
            };
        }

        private string GetGroupByColumn()
        {
            if (_keySelector.Body is MemberExpression memberExpression)
            {
                return GetColumnName(memberExpression.Member);
            }
            throw new ArgumentException("GroupBy key selector must be a member access");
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
    /// <see cref="IQueryable{T}"/> produced by projecting a <see cref="GroupByQueryable{TSource, TKey}"/>
    /// with <see cref="QueryableExtensions.Select{TSource, TKey, TResult}"/>. Unlike
    /// <see cref="GroupByQueryable{TSource, TKey}"/>, grouping and aggregation (<c>Count</c>, <c>Sum</c>,
    /// <c>Average</c>, <c>Min</c>, <c>Max</c>) are translated into a single <c>SELECT ... GROUP BY</c>
    /// SQL statement and executed on the database.
    /// </summary>
    /// <typeparam name="TSource">The element type of the ungrouped source sequence.</typeparam>
    /// <typeparam name="TKey">The type of the grouping key.</typeparam>
    /// <typeparam name="TResult">The projected result type, typically an anonymous type with a key member and aggregate members.</typeparam>
    public class AggregateQueryable<TSource, TKey, TResult> : IQueryable<TResult>
    {
        private readonly PostgreSqlConnect _connection;
        private readonly GroupByQueryable<TSource, TKey> _groupBy;
        private readonly Expression<Func<IGrouping<TKey, TSource>, TResult>> _resultSelector;
        private readonly PostgreSqlQueryProvider _provider;

        /// <summary>
        /// Creates a queryable that projects the groups of <paramref name="groupBy"/> using
        /// <paramref name="resultSelector"/> as a SQL <c>GROUP BY</c> query.
        /// </summary>
        /// <param name="connection">Connection used to execute the underlying query.</param>
        /// <param name="groupBy">The grouping this aggregate projects.</param>
        /// <param name="resultSelector">
        /// Projects each group to a result; the key member reads the grouping key and other members may
        /// call <c>Count</c>, <c>Sum</c>, <c>Average</c>, <c>Min</c>, or <c>Max</c>.
        /// </param>
        public AggregateQueryable(
            PostgreSqlConnect connection,
            GroupByQueryable<TSource, TKey> groupBy,
            Expression<Func<IGrouping<TKey, TSource>, TResult>> resultSelector)
        {
            _connection = connection;
            _groupBy = groupBy;
            _resultSelector = resultSelector;
            _provider = new PostgreSqlQueryProvider(connection);
        }

        /// <summary>The element type of the query results.</summary>
        public Type ElementType => typeof(TResult);
        /// <summary>The expression tree for this query. Always a constant wrapping this instance.</summary>
        public Expression Expression => Expression.Constant(this);
        /// <summary>The query provider associated with this queryable.</summary>
        public IQueryProvider Provider => _provider;

        /// <summary>
        /// Executes the query and returns an enumerator over the resulting rows. Blocks on the
        /// underlying asynchronous query.
        /// </summary>
        public IEnumerator<TResult> GetEnumerator()
        {
            var results = ExecuteAggregate().Result;
            return results.GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>Executes the query asynchronously and returns the resulting rows as a list.</summary>
        public async Task<List<TResult>> ToListAsync()
        {
            return await ExecuteAggregate();
        }

        private async Task<List<TResult>> ExecuteAggregate()
        {
            var sql = BuildAggregateSql();
            var results = await _connection.QueryAsync<TResult>(sql.Query, sql.Parameters);
            return results.ToList();
        }

        private SqlResult BuildAggregateSql()
        {
            var tableName = PostgreSqlConnect.GetTableName<TSource>();
            var groupByColumn = GetGroupByColumn();
            var selectClause = BuildAggregateSelectClause();
            
            var query = $"SELECT {selectClause} FROM {tableName} GROUP BY \"{groupByColumn}\"";
            
            return new SqlResult 
            { 
                Query = query, 
                Parameters = new Dictionary<string, object>() 
            };
        }

        private string GetGroupByColumn()
        {
            // GroupByQueryableから取得
            var keySelector = GetKeySelector();
            if (keySelector.Body is MemberExpression memberExpression)
            {
                return GetColumnName(memberExpression.Member);
            }
            throw new ArgumentException("GroupBy key selector must be a member access");
        }

        private Expression<Func<TSource, TKey>> GetKeySelector()
        {
            // リフレクションを使ってGroupByQueryableのkeySelectorを取得
            var field = typeof(GroupByQueryable<TSource, TKey>).GetField("_keySelector", 
                BindingFlags.NonPublic | BindingFlags.Instance);
            return (Expression<Func<TSource, TKey>>)field!.GetValue(_groupBy)!;
        }

        private string BuildAggregateSelectClause()
        {
            if (_resultSelector.Body is NewExpression newExpression)
            {
                var columns = new List<string>();
                var keySelector = GetKeySelector();
                var keyColumn = GetGroupByColumn();
                
                for (int i = 0; i < newExpression.Arguments.Count; i++)
                {
                    var argument = newExpression.Arguments[i];
                    var memberName = newExpression.Members?[i]?.Name ?? $"Column{i}";

                    if (argument is MemberExpression memberExpr && memberExpr.Expression is ParameterExpression)
                    {
                        // Key プロパティの場合
                        columns.Add($"\"{keyColumn}\" AS \"{memberName}\"");
                    }
                    else if (argument is MethodCallExpression methodCall)
                    {
                        var aggregateFunction = GetAggregateFunction(methodCall);
                        columns.Add($"{aggregateFunction} AS \"{memberName}\"");
                    }
                }
                
                return string.Join(", ", columns);
            }

            return "*";
        }

        private string GetAggregateFunction(MethodCallExpression methodCall)
        {
            var method = methodCall.Method;
            
            if (method.Name == "Count")
            {
                return "COUNT(*)";
            }
            else if (method.Name == "Sum" || method.Name == "Average" || method.Name == "Min" || method.Name == "Max")
            {
                if (methodCall.Arguments.Count > 1 && methodCall.Arguments[1] is LambdaExpression lambda)
                {
                    if (lambda.Body is MemberExpression memberExpr)
                    {
                        var columnName = GetColumnName(memberExpr.Member);
                        var sqlFunction = method.Name.ToUpper();
                        if (method.Name == "Average") sqlFunction = "AVG";
                        
                        return $"{sqlFunction}(\"{columnName}\")";
                    }
                }
                else
                {
                    // 引数なしの場合（例：Sum()）
                    var sqlFunction = method.Name.ToUpper();
                    if (method.Name == "Average") sqlFunction = "AVG";
                    return $"{sqlFunction}(*)";
                }
            }
            
            throw new NotSupportedException($"Aggregate function {method.Name} is not supported");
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
}