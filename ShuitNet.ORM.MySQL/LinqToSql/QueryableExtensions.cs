using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;

namespace ShuitNet.ORM.MySQL.LinqToSql
{
    /// <summary>
    /// LINQ extension methods that add join, group-by, and async terminal operations
    /// (ToListAsync/FirstAsync/CountAsync/etc.) on top of <see cref="MySqlQueryable{T}"/>. Each method
    /// requires the source queryable to actually be a <see cref="MySqlQueryable{T}"/> (or, for the
    /// join operations, its outer sequence to be one) since the SQL translation relies on the
    /// connection and expression tree it carries.
    /// </summary>
    public static class QueryableExtensions
    {
        /// <summary>
        /// Builds an inner join between <paramref name="outer"/> and <paramref name="inner"/> on
        /// matching keys, projected by <paramref name="resultSelector"/>. Equivalent to a SQL
        /// <c>INNER JOIN</c>.
        /// </summary>
        /// <typeparam name="TOuter">Element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">Element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">Type of the join key shared by both sequences.</typeparam>
        /// <typeparam name="TResult">Type of the projected join result.</typeparam>
        /// <param name="outer">Outer (left) sequence; must be a <see cref="MySqlQueryable{TOuter}"/>.</param>
        /// <param name="inner">Inner (right) sequence.</param>
        /// <param name="outerKeySelector">Member-access expression selecting the join key on <typeparamref name="TOuter"/>.</param>
        /// <param name="innerKeySelector">Member-access expression selecting the join key on <typeparamref name="TInner"/>.</param>
        /// <param name="resultSelector">Projection combining a matched outer/inner pair into the result shape.</param>
        /// <returns>A queryable representing the joined query.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="MySqlQueryable{TOuter}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> Join<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is MySqlQueryable<TOuter> outerQueryable)
            {
                return new JoinQueryable<TOuter, TInner, TKey, TResult>(
                    outerQueryable.Connection,
                    outer,
                    inner,
                    outerKeySelector,
                    innerKeySelector,
                    resultSelector,
                    JoinType.Inner);
            }
            throw new NotSupportedException("Join is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Builds a left outer join between <paramref name="outer"/> and <paramref name="inner"/> on
        /// matching keys, projected by <paramref name="resultSelector"/>. Equivalent to a SQL
        /// <c>LEFT JOIN</c>: every outer row is included even without a matching inner row.
        /// </summary>
        /// <typeparam name="TOuter">Element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">Element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">Type of the join key shared by both sequences.</typeparam>
        /// <typeparam name="TResult">Type of the projected join result.</typeparam>
        /// <param name="outer">Outer (left) sequence; must be a <see cref="MySqlQueryable{TOuter}"/>.</param>
        /// <param name="inner">Inner (right) sequence.</param>
        /// <param name="outerKeySelector">Member-access expression selecting the join key on <typeparamref name="TOuter"/>.</param>
        /// <param name="innerKeySelector">Member-access expression selecting the join key on <typeparamref name="TInner"/>.</param>
        /// <param name="resultSelector">Projection combining an outer row and its matched (or absent) inner row into the result shape.</param>
        /// <returns>A queryable representing the joined query.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="MySqlQueryable{TOuter}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> LeftJoin<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is MySqlQueryable<TOuter> outerQueryable)
            {
                return new JoinQueryable<TOuter, TInner, TKey, TResult>(
                    outerQueryable.Connection,
                    outer,
                    inner,
                    outerKeySelector,
                    innerKeySelector,
                    resultSelector,
                    JoinType.Left);
            }
            throw new NotSupportedException("LeftJoin is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Builds a right outer join between <paramref name="outer"/> and <paramref name="inner"/> on
        /// matching keys, projected by <paramref name="resultSelector"/>. Equivalent to a SQL
        /// <c>RIGHT JOIN</c>: every inner row is included even without a matching outer row.
        /// </summary>
        /// <typeparam name="TOuter">Element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">Element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">Type of the join key shared by both sequences.</typeparam>
        /// <typeparam name="TResult">Type of the projected join result.</typeparam>
        /// <param name="outer">Outer (left) sequence; must be a <see cref="MySqlQueryable{TOuter}"/>.</param>
        /// <param name="inner">Inner (right) sequence.</param>
        /// <param name="outerKeySelector">Member-access expression selecting the join key on <typeparamref name="TOuter"/>.</param>
        /// <param name="innerKeySelector">Member-access expression selecting the join key on <typeparamref name="TInner"/>.</param>
        /// <param name="resultSelector">Projection combining an inner row and its matched (or absent) outer row into the result shape.</param>
        /// <returns>A queryable representing the joined query.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="MySqlQueryable{TOuter}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> RightJoin<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is MySqlQueryable<TOuter> outerQueryable)
            {
                return new JoinQueryable<TOuter, TInner, TKey, TResult>(
                    outerQueryable.Connection,
                    outer,
                    inner,
                    outerKeySelector,
                    innerKeySelector,
                    resultSelector,
                    JoinType.Right);
            }
            throw new NotSupportedException("RightJoin is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Builds a full outer join between <paramref name="outer"/> and <paramref name="inner"/> on
        /// matching keys, projected by <paramref name="resultSelector"/>. Since MySQL lacks a native
        /// <c>FULL OUTER JOIN</c>, this is emulated as a <c>LEFT JOIN</c> unioned with a
        /// <c>RIGHT JOIN</c> on the same keys.
        /// </summary>
        /// <typeparam name="TOuter">Element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">Element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">Type of the join key shared by both sequences.</typeparam>
        /// <typeparam name="TResult">Type of the projected join result.</typeparam>
        /// <param name="outer">Outer (left) sequence; must be a <see cref="MySqlQueryable{TOuter}"/>.</param>
        /// <param name="inner">Inner (right) sequence.</param>
        /// <param name="outerKeySelector">Member-access expression selecting the join key on <typeparamref name="TOuter"/>.</param>
        /// <param name="innerKeySelector">Member-access expression selecting the join key on <typeparamref name="TInner"/>.</param>
        /// <param name="resultSelector">Projection combining a matched, or one-sided, outer/inner pair into the result shape.</param>
        /// <returns>A queryable representing the joined query.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="MySqlQueryable{TOuter}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> FullJoin<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is MySqlQueryable<TOuter> outerQueryable)
            {
                return new JoinQueryable<TOuter, TInner, TKey, TResult>(
                    outerQueryable.Connection,
                    outer,
                    inner,
                    outerKeySelector,
                    innerKeySelector,
                    resultSelector,
                    JoinType.Full);
            }
            throw new NotSupportedException("FullJoin is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Groups <paramref name="source"/> by <paramref name="keySelector"/>. The grouping key must
        /// be a simple member access; grouping itself happens in memory after fetching all matching
        /// rows (see <see cref="GroupByQueryable{TSource, TKey}"/>).
        /// </summary>
        /// <typeparam name="TSource">Element type of the source sequence.</typeparam>
        /// <typeparam name="TKey">Type of the grouping key.</typeparam>
        /// <param name="source">Source sequence; must be a <see cref="MySqlQueryable{TSource}"/>.</param>
        /// <param name="keySelector">Member-access expression selecting the grouping key.</param>
        /// <returns>A queryable of groupings.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="source"/> is not a <see cref="MySqlQueryable{TSource}"/>.</exception>
        public static GroupByQueryable<TSource, TKey> GroupBy<TSource, TKey>(
            this IQueryable<TSource> source,
            Expression<Func<TSource, TKey>> keySelector)
        {
            if (source is MySqlQueryable<TSource> mysqlQueryable)
            {
                return new GroupByQueryable<TSource, TKey>(mysqlQueryable.Connection, source, keySelector);
            }
            throw new NotSupportedException("GroupBy is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Projects a <see cref="GroupByQueryable{TSource, TKey}"/> into an aggregate result shape
        /// (e.g. group key plus <c>Count()</c>/<c>Sum()</c>/<c>Average()</c>/<c>Min()</c>/<c>Max()</c>),
        /// producing a query where the aggregation is pushed down to a SQL <c>GROUP BY</c>. See
        /// <see cref="AggregateQueryable{TSource, TKey, TResult}"/>.
        /// </summary>
        /// <typeparam name="TSource">Element type of the grouped source sequence.</typeparam>
        /// <typeparam name="TKey">Type of the grouping key.</typeparam>
        /// <typeparam name="TResult">Type of the projected aggregate result.</typeparam>
        /// <param name="source">Grouping produced by <see cref="GroupBy{TSource, TKey}"/>.</param>
        /// <param name="resultSelector">Projection from a group to the aggregate result shape.</param>
        /// <returns>A queryable of aggregate results, one per group.</returns>
        public static AggregateQueryable<TSource, TKey, TResult> Select<TSource, TKey, TResult>(
            this GroupByQueryable<TSource, TKey> source,
            Expression<Func<IGrouping<TKey, TSource>, TResult>> resultSelector)
        {
            // GroupByQueryableからConnectionを取得する方法を実装
            var connectionField = typeof(GroupByQueryable<TSource, TKey>)
                .GetField("_connection", BindingFlags.NonPublic | BindingFlags.Instance);
            var connection = (MySQLConnect)connectionField!.GetValue(source)!;

            return new AggregateQueryable<TSource, TKey, TResult>(connection, source, resultSelector);
        }

        /// <summary>
        /// Creates a LINQ queryable interface for the specified type over <paramref name="connection"/>.
        /// Equivalent to <see cref="MySQLConnect.AsQueryable{T}"/>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="connection">Connection to query against.</param>
        /// <returns>A new <see cref="MySqlQueryable{T}"/> over the whole table.</returns>
        public static IQueryable<T> AsQueryable<T>(this MySQLConnect connection)
        {
            return new MySqlQueryable<T>(connection);
        }

        /// <summary>
        /// Translates <paramref name="queryable"/> to SQL and asynchronously executes it.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="queryable">Query to execute; must be a <see cref="MySqlQueryable{T}"/>.</param>
        /// <returns>All matching rows, mapped to <typeparamref name="T"/>.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="MySqlQueryable{T}"/>.</exception>
        public static async Task<List<T>> ToListAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is MySqlQueryable<T> mysqlQueryable)
            {
                return await mysqlQueryable.ToListAsync();
            }
            throw new NotSupportedException("ToListAsync is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Translates <paramref name="queryable"/> to SQL, appends <c>LIMIT 1</c>, and asynchronously executes it.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="queryable">Query to execute; must be a <see cref="MySqlQueryable{T}"/>.</param>
        /// <returns>The first matching row, mapped to <typeparamref name="T"/>.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="MySqlQueryable{T}"/>.</exception>
        /// <exception cref="InvalidOperationException">Thrown when no row matches the query.</exception>
        public static async Task<T> FirstAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is MySqlQueryable<T> mysqlQueryable)
            {
                return await mysqlQueryable.FirstAsync();
            }
            throw new NotSupportedException("FirstAsync is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Translates <paramref name="queryable"/> to SQL, appends <c>LIMIT 1</c>, and asynchronously executes it.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="queryable">Query to execute; must be a <see cref="MySqlQueryable{T}"/>.</param>
        /// <returns>The first matching row, or the default value of <typeparamref name="T"/> if none match.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="MySqlQueryable{T}"/>.</exception>
        public static async Task<T?> FirstOrDefaultAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is MySqlQueryable<T> mysqlQueryable)
            {
                return await mysqlQueryable.FirstOrDefaultAsync();
            }
            throw new NotSupportedException("FirstOrDefaultAsync is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Executes a <c>SELECT COUNT(*)</c> for <paramref name="queryable"/>, applying any
        /// accumulated <c>Where</c> conditions.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="queryable">Query to count; must be a <see cref="MySqlQueryable{T}"/>.</param>
        /// <returns>The number of matching rows.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="MySqlQueryable{T}"/>.</exception>
        public static async Task<int> CountAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is MySqlQueryable<T> mysqlQueryable)
            {
                return await mysqlQueryable.CountAsync();
            }
            throw new NotSupportedException("CountAsync is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Determines whether any row matches <paramref name="queryable"/>.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="queryable">Query to check; must be a <see cref="MySqlQueryable{T}"/>.</param>
        /// <returns>true if at least one row matches; otherwise, false.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="MySqlQueryable{T}"/>.</exception>
        public static async Task<bool> AnyAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is MySqlQueryable<T> mysqlQueryable)
            {
                return await mysqlQueryable.AnyAsync();
            }
            throw new NotSupportedException("AnyAsync is only supported for MySqlQueryable");
        }

        /// <summary>
        /// Determines whether any row matching <paramref name="predicate"/> exists, equivalent to
        /// applying a <c>Where</c> with <paramref name="predicate"/> before calling
        /// <see cref="AnyAsync{T}(IQueryable{T})"/>.
        /// </summary>
        /// <typeparam name="T">Result element type of the query.</typeparam>
        /// <param name="queryable">Query to check; must be a <see cref="MySqlQueryable{T}"/>.</param>
        /// <param name="predicate">Additional filter condition to apply before checking for a match.</param>
        /// <returns>true if at least one matching row exists; otherwise, false.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="MySqlQueryable{T}"/>.</exception>
        public static async Task<bool> AnyAsync<T>(this IQueryable<T> queryable, Expression<Func<T, bool>> predicate)
        {
            if (queryable is MySqlQueryable<T> mysqlQueryable)
            {
                return await mysqlQueryable.Where(predicate).AnyAsync();
            }
            throw new NotSupportedException("AnyAsync is only supported for MySqlQueryable");
        }
    }
}