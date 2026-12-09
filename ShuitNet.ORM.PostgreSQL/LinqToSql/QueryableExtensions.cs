using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Threading.Tasks;

namespace ShuitNet.ORM.PostgreSQL.LinqToSql
{
    /// <summary>
    /// Extension methods that add join, group-by, and async terminal operators (<c>ToListAsync</c>,
    /// <c>FirstAsync</c>, <c>CountAsync</c>, ...) to <see cref="IQueryable{T}"/>. All of these require the
    /// source queryable to be (or originate from) a <see cref="PostgreSqlQueryable{T}"/>; calling them on
    /// any other <see cref="IQueryable{T}"/> implementation throws <see cref="NotSupportedException"/>.
    /// </summary>
    public static class QueryableExtensions
    {
        /// <summary>
        /// Performs a SQL <c>INNER JOIN</c> between <paramref name="outer"/> and <paramref name="inner"/>.
        /// </summary>
        /// <typeparam name="TOuter">The element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">The element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">The type of the join key.</typeparam>
        /// <typeparam name="TResult">The type produced for each joined pair.</typeparam>
        /// <param name="outer">The outer (left) sequence; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <param name="inner">The inner (right) sequence.</param>
        /// <param name="outerKeySelector">Selects the join key from the outer sequence.</param>
        /// <param name="innerKeySelector">Selects the join key from the inner sequence.</param>
        /// <param name="resultSelector">Projects each matched pair into a result.</param>
        /// <returns>A queryable representing the join.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> Join<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is PostgreSqlQueryable<TOuter> outerQueryable)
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
            throw new NotSupportedException("Join is only supported for PostgreSqlQueryable");
        }

        /// <summary>
        /// Performs a SQL <c>LEFT JOIN</c> between <paramref name="outer"/> and <paramref name="inner"/>,
        /// keeping every outer row even when there is no matching inner row.
        /// </summary>
        /// <typeparam name="TOuter">The element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">The element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">The type of the join key.</typeparam>
        /// <typeparam name="TResult">The type produced for each joined pair.</typeparam>
        /// <param name="outer">The outer (left) sequence; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <param name="inner">The inner (right) sequence.</param>
        /// <param name="outerKeySelector">Selects the join key from the outer sequence.</param>
        /// <param name="innerKeySelector">Selects the join key from the inner sequence.</param>
        /// <param name="resultSelector">Projects each matched pair into a result.</param>
        /// <returns>A queryable representing the join.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> LeftJoin<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is PostgreSqlQueryable<TOuter> outerQueryable)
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
            throw new NotSupportedException("LeftJoin is only supported for PostgreSqlQueryable");
        }

        /// <summary>
        /// Performs a SQL <c>RIGHT JOIN</c> between <paramref name="outer"/> and <paramref name="inner"/>,
        /// keeping every inner row even when there is no matching outer row.
        /// </summary>
        /// <typeparam name="TOuter">The element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">The element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">The type of the join key.</typeparam>
        /// <typeparam name="TResult">The type produced for each joined pair.</typeparam>
        /// <param name="outer">The outer (left) sequence; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <param name="inner">The inner (right) sequence.</param>
        /// <param name="outerKeySelector">Selects the join key from the outer sequence.</param>
        /// <param name="innerKeySelector">Selects the join key from the inner sequence.</param>
        /// <param name="resultSelector">Projects each matched pair into a result.</param>
        /// <returns>A queryable representing the join.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> RightJoin<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is PostgreSqlQueryable<TOuter> outerQueryable)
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
            throw new NotSupportedException("RightJoin is only supported for PostgreSqlQueryable");
        }

        /// <summary>
        /// Performs a SQL <c>FULL OUTER JOIN</c> between <paramref name="outer"/> and <paramref name="inner"/>,
        /// keeping every row from both sides regardless of whether it has a match.
        /// </summary>
        /// <typeparam name="TOuter">The element type of the outer (left) sequence.</typeparam>
        /// <typeparam name="TInner">The element type of the inner (right) sequence.</typeparam>
        /// <typeparam name="TKey">The type of the join key.</typeparam>
        /// <typeparam name="TResult">The type produced for each joined pair.</typeparam>
        /// <param name="outer">The outer (left) sequence; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <param name="inner">The inner (right) sequence.</param>
        /// <param name="outerKeySelector">Selects the join key from the outer sequence.</param>
        /// <param name="innerKeySelector">Selects the join key from the inner sequence.</param>
        /// <param name="resultSelector">Projects each matched pair into a result.</param>
        /// <returns>A queryable representing the join.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="outer"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static JoinQueryable<TOuter, TInner, TKey, TResult> FullJoin<TOuter, TInner, TKey, TResult>(
            this IQueryable<TOuter> outer,
            IQueryable<TInner> inner,
            Expression<Func<TOuter, TKey>> outerKeySelector,
            Expression<Func<TInner, TKey>> innerKeySelector,
            Expression<Func<TOuter, TInner, TResult>> resultSelector)
        {
            if (outer is PostgreSqlQueryable<TOuter> outerQueryable)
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
            throw new NotSupportedException("FullJoin is only supported for PostgreSqlQueryable");
        }

        /// <summary>
        /// Groups <paramref name="source"/> by <paramref name="keySelector"/>. The grouping key must be a
        /// simple member access; grouping itself happens in memory after fetching the source rows (see
        /// <see cref="GroupByQueryable{TSource, TKey}"/>). Chain <see cref="Select{TSource, TKey, TResult}"/>
        /// to compute SQL-side aggregates per group instead.
        /// </summary>
        /// <typeparam name="TSource">The element type of the source sequence.</typeparam>
        /// <typeparam name="TKey">The type of the grouping key.</typeparam>
        /// <param name="source">The sequence to group; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <param name="keySelector">Selects the grouping key.</param>
        /// <returns>A queryable over the resulting groups.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="source"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static GroupByQueryable<TSource, TKey> GroupBy<TSource, TKey>(
            this IQueryable<TSource> source,
            Expression<Func<TSource, TKey>> keySelector)
        {
            if (source is PostgreSqlQueryable<TSource> psqlQueryable)
            {
                return new GroupByQueryable<TSource, TKey>(psqlQueryable.Connection, source, keySelector);
            }
            throw new NotSupportedException("GroupBy is only supported for PostgreSqlQueryable");
        }

        /// <summary>
        /// Projects the groups produced by <see cref="GroupBy{TSource, TKey}"/> into
        /// <paramref name="resultSelector"/>, translating aggregate calls (<c>Count</c>, <c>Sum</c>,
        /// <c>Average</c>, <c>Min</c>, <c>Max</c>) into a single SQL <c>GROUP BY</c> query executed on the database.
        /// </summary>
        /// <typeparam name="TSource">The element type of the ungrouped source sequence.</typeparam>
        /// <typeparam name="TKey">The type of the grouping key.</typeparam>
        /// <typeparam name="TResult">The projected result type.</typeparam>
        /// <param name="source">The grouped sequence produced by <see cref="GroupBy{TSource, TKey}"/>.</param>
        /// <param name="resultSelector">Projects each group into a result, typically combining the key and one or more aggregates.</param>
        /// <returns>A queryable over the aggregated results.</returns>
        public static AggregateQueryable<TSource, TKey, TResult> Select<TSource, TKey, TResult>(
            this GroupByQueryable<TSource, TKey> source,
            Expression<Func<IGrouping<TKey, TSource>, TResult>> resultSelector)
        {
            // GroupByQueryableからConnectionを取得する方法を実装
            var connectionField = typeof(GroupByQueryable<TSource, TKey>)
                .GetField("_connection", BindingFlags.NonPublic | BindingFlags.Instance);
            var connection = (PostgreSqlConnect)connectionField!.GetValue(source)!;

            return new AggregateQueryable<TSource, TKey, TResult>(connection, source, resultSelector);
        }

        /// <summary>
        /// Creates a LINQ queryable interface for the specified type. Equivalent to
        /// <see cref="PostgreSqlConnect.AsQueryable{T}"/> written as an extension method.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="connection">The connection to query against.</param>
        /// <returns>IQueryable interface for LINQ operations</returns>
        public static IQueryable<T> AsQueryable<T>(this PostgreSqlConnect connection)
        {
            return new PostgreSqlQueryable<T>(connection);
        }

        /// <summary>Translates <paramref name="queryable"/> into SQL, executes it asynchronously, and returns the rows as a list.</summary>
        /// <typeparam name="T">The element type of the query.</typeparam>
        /// <param name="queryable">The query to execute; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <returns>The matching rows.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static async Task<List<T>> ToListAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is PostgreSqlQueryable<T> psqlQueryable)
            {
                return await psqlQueryable.ToListAsync();
            }
            throw new NotSupportedException("ToListAsync is only supported for PostgreSqlQueryable");
        }

        /// <summary>Executes <paramref name="queryable"/> with a SQL <c>LIMIT 1</c> appended and returns the first row.</summary>
        /// <typeparam name="T">The element type of the query.</typeparam>
        /// <param name="queryable">The query to execute; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <returns>The first matching row.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the query returns no rows.</exception>
        public static async Task<T> FirstAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is PostgreSqlQueryable<T> psqlQueryable)
            {
                return await psqlQueryable.FirstAsync();
            }
            throw new NotSupportedException("FirstAsync is only supported for PostgreSqlQueryable");
        }

        /// <summary>Executes <paramref name="queryable"/> with a SQL <c>LIMIT 1</c> appended and returns the first row, or <c>default</c> if none.</summary>
        /// <typeparam name="T">The element type of the query.</typeparam>
        /// <param name="queryable">The query to execute; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <returns>The first matching row, or <c>default</c> if there is none.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static async Task<T?> FirstOrDefaultAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is PostgreSqlQueryable<T> psqlQueryable)
            {
                return await psqlQueryable.FirstOrDefaultAsync();
            }
            throw new NotSupportedException("FirstOrDefaultAsync is only supported for PostgreSqlQueryable");
        }

        /// <summary>Counts the rows matching <paramref name="queryable"/> using a SQL <c>SELECT COUNT(*)</c> statement.</summary>
        /// <typeparam name="T">The element type of the query.</typeparam>
        /// <param name="queryable">The query to count; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <returns>The number of matching rows.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static async Task<int> CountAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is PostgreSqlQueryable<T> psqlQueryable)
            {
                return await psqlQueryable.CountAsync();
            }
            throw new NotSupportedException("CountAsync is only supported for PostgreSqlQueryable");
        }

        /// <summary>Determines whether any row matches <paramref name="queryable"/>.</summary>
        /// <typeparam name="T">The element type of the query.</typeparam>
        /// <param name="queryable">The query to check; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <returns><c>true</c> if at least one row matches; otherwise <c>false</c>.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static async Task<bool> AnyAsync<T>(this IQueryable<T> queryable)
        {
            if (queryable is PostgreSqlQueryable<T> psqlQueryable)
            {
                return await psqlQueryable.AnyAsync();
            }
            throw new NotSupportedException("AnyAsync is only supported for PostgreSqlQueryable");
        }

        /// <summary>Determines whether any row matches <paramref name="queryable"/> after also applying <paramref name="predicate"/>.</summary>
        /// <typeparam name="T">The element type of the query.</typeparam>
        /// <param name="queryable">The query to check; must be a <see cref="PostgreSqlQueryable{T}"/>.</param>
        /// <param name="predicate">An additional filter applied (as a SQL <c>WHERE</c> condition) before checking for a match.</param>
        /// <returns><c>true</c> if at least one row matches; otherwise <c>false</c>.</returns>
        /// <exception cref="NotSupportedException">Thrown when <paramref name="queryable"/> is not a <see cref="PostgreSqlQueryable{T}"/>.</exception>
        public static async Task<bool> AnyAsync<T>(this IQueryable<T> queryable, Expression<Func<T, bool>> predicate)
        {
            if (queryable is PostgreSqlQueryable<T> psqlQueryable)
            {
                return await psqlQueryable.Where(predicate).AnyAsync();
            }
            throw new NotSupportedException("AnyAsync is only supported for PostgreSqlQueryable");
        }
    }
}