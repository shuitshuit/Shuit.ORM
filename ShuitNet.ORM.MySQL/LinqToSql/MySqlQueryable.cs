using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading.Tasks;

namespace ShuitNet.ORM.MySQL.LinqToSql
{
    /// <summary>
    /// Root <see cref="IOrderedQueryable{T}"/> implementation for LINQ-to-MySQL queries, created by
    /// <see cref="MySQLConnect.AsQueryable{T}"/>. Standard LINQ operators (Where, Select, OrderBy,
    /// Take, Skip, etc.) build a new expression tree that is only translated to SQL and executed when
    /// the queryable is enumerated or one of the <c>*Async</c> methods is called; see
    /// <see cref="MySqlQueryProvider"/> for the translation logic.
    /// </summary>
    /// <typeparam name="T">Data class representing the queried table's rows.</typeparam>
    public class MySqlQueryable<T> : IOrderedQueryable<T>
    {
        private readonly MySQLConnect _connection;
        private readonly Expression _expression;
        private readonly MySqlQueryProvider _provider;

        /// <summary>
        /// Creates a root queryable over the whole table for <typeparamref name="T"/>.
        /// </summary>
        /// <param name="connection">Connection used to execute the generated queries.</param>
        public MySqlQueryable(MySQLConnect connection)
        {
            _connection = connection;
            _provider = new MySqlQueryProvider(connection);
            _expression = Expression.Constant(this);
        }

        /// <summary>
        /// Creates a queryable wrapping an existing LINQ expression tree, as used internally by
        /// <see cref="MySqlQueryProvider.CreateQuery(Expression)"/> when composing query operators.
        /// </summary>
        /// <param name="connection">Connection used to execute the generated queries.</param>
        /// <param name="expression">Expression tree representing the query built so far.</param>
        public MySqlQueryable(MySQLConnect connection, Expression expression)
        {
            _connection = connection;
            _provider = new MySqlQueryProvider(connection);
            _expression = expression;
        }

        /// <summary>The connection this queryable executes against.</summary>
        public MySQLConnect Connection => _connection;
        /// <inheritdoc/>
        public Type ElementType => typeof(T);
        /// <inheritdoc/>
        public Expression Expression => _expression;
        /// <inheritdoc/>
        public IQueryProvider Provider => _provider;

        /// <summary>
        /// Translates the accumulated expression tree to SQL and executes it, returning an enumerator
        /// over the results. This is the entry point used by <c>foreach</c> and synchronous LINQ enumeration.
        /// </summary>
        public IEnumerator<T> GetEnumerator()
        {
            return ((IEnumerable<T>)_provider.Execute(_expression)).GetEnumerator();
        }

        IEnumerator IEnumerable.GetEnumerator()
        {
            return GetEnumerator();
        }

        /// <summary>
        /// Translates the accumulated expression tree to SQL and asynchronously executes it.
        /// </summary>
        /// <returns>All matching rows, mapped to <typeparamref name="T"/>.</returns>
        public async Task<List<T>> ToListAsync()
        {
            var sql = _provider.BuildSql<T>(_expression);
            var results = await _connection.QueryAsync<T>(sql.Query, sql.Parameters);
            return results.ToList();
        }

        /// <summary>
        /// Translates the accumulated expression tree to SQL, appends <c>LIMIT 1</c>, and asynchronously executes it.
        /// </summary>
        /// <returns>The first matching row, mapped to <typeparamref name="T"/>.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no row matches the query.</exception>
        public async Task<T> FirstAsync()
        {
            var sql = _provider.BuildSql<T>(_expression);
            sql.Query += " LIMIT 1";
            return await _connection.QueryFirstAsync<T>(sql.Query, sql.Parameters);
        }

        /// <summary>
        /// Translates the accumulated expression tree to SQL, appends <c>LIMIT 1</c>, and asynchronously executes it.
        /// </summary>
        /// <returns>The first matching row, or the default value of <typeparamref name="T"/> if none match.</returns>
        public async Task<T?> FirstOrDefaultAsync()
        {
            var sql = _provider.BuildSql<T>(_expression);
            sql.Query += " LIMIT 1";
            var results = await _connection.QueryAsync<T>(sql.Query, sql.Parameters);
            return results.FirstOrDefault();
        }

        /// <summary>
        /// Executes a <c>SELECT COUNT(*)</c> against the table for <typeparamref name="T"/>, applying
        /// any <c>Where</c> conditions accumulated in the expression tree.
        /// </summary>
        /// <returns>The number of matching rows.</returns>
        public async Task<int> CountAsync()
        {
            var tableName = MySQLConnect.GetTableName<T>();
            var whereClause = _provider.BuildWhereClause<T>(_expression);

            var countQuery = $"SELECT COUNT(*) FROM {tableName}";
            if (!string.IsNullOrEmpty(whereClause.WhereClause))
            {
                countQuery += $" WHERE {whereClause.WhereClause}";
            }

            var count = await _connection.ExecuteScalarAsync<long>(countQuery, whereClause.Parameters);
            return (int)count;
        }

        /// <summary>
        /// Determines whether any row matches the query, by checking whether <see cref="CountAsync"/> is greater than zero.
        /// </summary>
        /// <returns>true if at least one row matches; otherwise, false.</returns>
        public async Task<bool> AnyAsync()
        {
            var count = await CountAsync();
            return count > 0;
        }
    }
}