using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace ShuitNet.ORM.PostgreSQL.LinqToSql
{
    /// <summary>
    /// Root <see cref="IQueryable{T}"/> implementation returned by <see cref="PostgreSqlConnect.AsQueryable{T}"/>.
    /// Each LINQ operator applied to it (<c>Where</c>, <c>Select</c>, <c>OrderBy</c>, <c>Take</c>, <c>Skip</c>, ...)
    /// builds a new <see cref="Expression"/> tree; the tree is only translated to SQL and executed when the
    /// query is enumerated (via <see cref="GetEnumerator"/>) or one of the <c>*Async</c> methods is called.
    /// </summary>
    /// <typeparam name="T">Data class mapped to the queried table.</typeparam>
    public class PostgreSqlQueryable<T> : IOrderedQueryable<T>
    {
        private readonly PostgreSqlConnect _connection;
        private readonly Expression _expression;
        private readonly PostgreSqlQueryProvider _provider;

        /// <summary>
        /// Creates a root queryable over the full table for <typeparamref name="T"/>, with no operators applied.
        /// </summary>
        /// <param name="connection">Connection used to execute the underlying query.</param>
        public PostgreSqlQueryable(PostgreSqlConnect connection)
        {
            _connection = connection;
            _provider = new PostgreSqlQueryProvider(connection);
            _expression = Expression.Constant(this);
        }

        /// <summary>
        /// Creates a queryable wrapping an existing expression tree, as produced by
        /// <see cref="PostgreSqlQueryProvider.CreateQuery{TElement}(Expression)"/> when a LINQ operator is
        /// applied to a query.
        /// </summary>
        /// <param name="connection">Connection used to execute the underlying query.</param>
        /// <param name="expression">The expression tree representing the query built so far.</param>
        public PostgreSqlQueryable(PostgreSqlConnect connection, Expression expression)
        {
            _connection = connection;
            _provider = new PostgreSqlQueryProvider(connection);
            _expression = expression;
        }

        /// <summary>The connection this queryable executes against.</summary>
        public PostgreSqlConnect Connection => _connection;
        /// <summary>The element type of the query results.</summary>
        public Type ElementType => typeof(T);
        /// <summary>The expression tree representing the query built so far.</summary>
        public Expression Expression => _expression;
        /// <summary>The query provider that translates <see cref="Expression"/> into SQL and executes it.</summary>
        public IQueryProvider Provider => _provider;

        /// <summary>
        /// Translates the accumulated expression tree into SQL, executes it, and returns an enumerator
        /// over the resulting rows. Blocks on the underlying asynchronous query.
        /// </summary>
        public IEnumerator<T> GetEnumerator()
        {
            var sql = _provider.BuildSql<T>(_expression);
            return _connection.Query<T>(sql.Query, sql.Parameters).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>Translates the accumulated expression tree into SQL, executes it asynchronously, and returns the rows as a list.</summary>
        public async Task<List<T>> ToListAsync()
        {
            var sql = _provider.BuildSql<T>(_expression);
            var results = await _connection.QueryAsync<T>(sql.Query, sql.Parameters);
            return results.ToList();
        }

        /// <summary>
        /// Executes the query with a SQL <c>LIMIT 1</c> appended and returns the first row.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when the query returns no rows.</exception>
        public async Task<T> FirstAsync()
        {
            var sql = _provider.BuildSql<T>(_expression);
            sql.Query += " LIMIT 1";
            return await _connection.QueryFirstAsync<T>(sql.Query, sql.Parameters);
        }

        /// <summary>
        /// Executes the query with a SQL <c>LIMIT 1</c> appended and returns the first row, or
        /// <c>default</c> if the query returns no rows.
        /// </summary>
        public async Task<T?> FirstOrDefaultAsync()
        {
            var sql = _provider.BuildSql<T>(_expression);
            sql.Query += " LIMIT 1";
            var results = await _connection.QueryAsync<T>(sql.Query, sql.Parameters);
            return results.FirstOrDefault();
        }

        /// <summary>
        /// Counts the matching rows using a <c>SELECT COUNT(*)</c> statement built from the accumulated
        /// <c>WHERE</c> conditions, rather than fetching and counting rows in memory.
        /// </summary>
        public async Task<int> CountAsync()
        {
            var tableName = PostgreSqlConnect.GetTableName<T>();
            var whereClause = _provider.BuildWhereClause<T>(_expression);

            var countQuery = $"SELECT COUNT(*) FROM {tableName}";
            if (!string.IsNullOrEmpty(whereClause.WhereClause))
            {
                countQuery += $" WHERE {whereClause.WhereClause}";
            }

            var count = await _connection.ExecuteScalarAsync<long>(countQuery, whereClause.Parameters);
            return (int)count;
        }

        /// <summary>Determines whether any row matches the accumulated query, based on <see cref="CountAsync"/>.</summary>
        public async Task<bool> AnyAsync()
        {
            var count = await CountAsync();
            return count > 0;
        }
    }
}