using Npgsql;
using NpgsqlTypes;
using ShuitNet.ORM.Attribute;
using ShuitNet.ORM.PostgreSQL.LinqToSql;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;


namespace ShuitNet.ORM.PostgreSQL
{
    /// <summary>
    /// ORM connection to a PostgreSQL database. Wraps an <see cref="NpgsqlConnection"/> and exposes
    /// CRUD, bulk, soft-delete, transaction, raw SQL, and LINQ (<see cref="AsQueryable{T}"/>) operations
    /// based on a data class's properties and <see cref="ShuitNet.ORM.Attribute"/> annotations.
    /// </summary>
    public class PostgreSqlConnect : IDisposable
    {
        /// <summary>
        /// The naming convention used to convert C# property names to database column/table names
        /// when a property or class has no explicit <see cref="NameAttribute"/>. Defaults to
        /// <see cref="NamingCase.CamelCase"/>. This is a static, process-wide setting shared by every
        /// <see cref="PostgreSqlConnect"/> instance and by the LINQ provider.
        /// </summary>
        public static NamingCase NamingCase { get; set; } = NamingCase.CamelCase;
        /// <summary>Database server host name or address.</summary>
        public string Host { get; set; }
        /// <summary>Database server port number.</summary>
        public int Port { get; set; }
        /// <summary>Name of the database to connect to.</summary>
        public string Database { get; set; }
        /// <summary>User name used to authenticate with the database.</summary>
        public string Username { get; set; }
        /// <summary>Password used to authenticate with the database.</summary>
        public string Password { get; set; }
        /// <summary>
        /// Connection string built from <see cref="Host"/>, <see cref="Port"/>, <see cref="Database"/>,
        /// <see cref="Username"/>, and <see cref="Password"/>, or the raw string supplied to the
        /// <see cref="PostgreSqlConnect(string)"/> constructor.
        /// </summary>
        public string ConnectionString { get; set; }
        private readonly NpgsqlConnection _con;
        private NpgsqlTransaction? _currentTransaction;

        /// <summary>
        /// Create a connection using individual connection parameters.
        /// </summary>
        /// <param name="host">Database server host name or address.</param>
        /// <param name="port">Database server port number.</param>
        /// <param name="database">Name of the database to connect to.</param>
        /// <param name="username">User name used to authenticate with the database.</param>
        /// <param name="password">Password used to authenticate with the database.</param>
        public PostgreSqlConnect(string host, int port, string database, string username,
            string password)
        {
            Host = host;
            Port = port;
            Database = database;
            Username = username;
            Password = password;
            ConnectionString = ToString();
            _con = new NpgsqlConnection(ConnectionString);
        }

        /// <summary>
        /// Connect to the database using a connection string.
        /// </summary>
        /// <param name="connectionString">Connection string format: Host=xxx;Port=xxx;Database=xxx;Username=xxx;Password=xxx</param>
        /// <exception cref="ArgumentException"></exception>
        public PostgreSqlConnect(string connectionString)
        {
            NpgsqlConnectionStringBuilder builder = new(connectionString);
            try
            {
                Host = builder.Host!;
                Port = builder.Port;
                Database = builder.Database!;
                Username = builder.Username!;
                Password = builder.Password!;
                ConnectionString = connectionString;
                _con = new NpgsqlConnection(ConnectionString);
            }
            catch (NullReferenceException)
            {
                throw new ArgumentException("Invalid connection string");
            }
        }

        /// <summary>
        /// Dispose the underlying <see cref="NpgsqlConnection"/>. Does not commit or roll back a
        /// transaction that is still in progress.
        /// </summary>
        public void Dispose()
        {
            _con.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// connection string format: Host=xxx;Port=xxx;Database=xxx;Username=xxx;Password=xxx
        /// </summary>
        /// <returns></returns>
        public sealed override string ToString() =>
            $"Host={Host};Port={Port};Database={Database};Username={Username};Password={Password}";

        /// <summary>
        /// Implicitly converts a <see cref="PostgreSqlConnect"/> to its connection string representation.
        /// </summary>
        /// <param name="connection">The connection to convert.</param>
        public static implicit operator string(PostgreSqlConnect connection) => connection.ToString();

        /// <summary>Opens the underlying database connection asynchronously.</summary>
        public async Task OpenAsync() => await _con.OpenAsync();

        /// <summary>Opens the underlying database connection.</summary>
        public void Open() => _con.Open();

        /// <summary>Closes the underlying database connection asynchronously.</summary>
        public async Task CloseAsync() => await _con.CloseAsync();

        /// <summary>Closes the underlying database connection.</summary>
        public void Close() => _con.Close();

        /// <summary>
        /// Begins a new database transaction. All subsequent CRUD/query/execute calls on this
        /// instance run against this transaction until it is committed or rolled back.
        /// </summary>
        /// <returns>The started <see cref="NpgsqlTransaction"/>.</returns>
        public async ValueTask<NpgsqlTransaction> BeginTransactionAsync()
        {
            _currentTransaction = await _con.BeginTransactionAsync();
            return _currentTransaction;
        }

        /// <summary>
        /// Commits the transaction started by <see cref="BeginTransactionAsync"/> and clears it so
        /// subsequent operations run outside a transaction again.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when there is no active transaction.</exception>
        public async Task CommitAsync()
        {
            if (_currentTransaction == null)
                throw new InvalidOperationException("No active transaction.");
            await _currentTransaction.CommitAsync();
            _currentTransaction = null;
        }

        /// <summary>
        /// Rolls back the transaction started by <see cref="BeginTransactionAsync"/> and clears it so
        /// subsequent operations run outside a transaction again.
        /// </summary>
        /// <exception cref="InvalidOperationException">Thrown when there is no active transaction.</exception>
        public async Task RollbackAsync()
        {
            if (_currentTransaction == null)
                throw new InvalidOperationException("No active transaction.");
            await _currentTransaction.RollbackAsync();
            _currentTransaction = null;
        }

        /// <summary>
        /// Runs <paramref name="action"/> inside a new transaction, committing it if the action
        /// completes successfully or rolling it back and rethrowing if it throws. The transaction is
        /// cleared afterwards regardless of outcome.
        /// </summary>
        /// <param name="action">The asynchronous operation to run within the transaction.</param>
        public async Task ExecuteInTransactionAsync(Func<Task> action)
        {
            await using var tx = await _con.BeginTransactionAsync();
            _currentTransaction = tx;
            try
            {
                await action();
                await tx.CommitAsync();
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
            finally
            {
                _currentTransaction = null;
            }
        }

        /// <summary>
        /// Runs <paramref name="action"/> inside a new transaction, committing it and returning its
        /// result if the action completes successfully, or rolling it back and rethrowing if it
        /// throws. The transaction is cleared afterwards regardless of outcome.
        /// </summary>
        /// <typeparam name="T">The type of the result produced by <paramref name="action"/>.</typeparam>
        /// <param name="action">The asynchronous operation to run within the transaction.</param>
        /// <returns>The result returned by <paramref name="action"/>.</returns>
        public async Task<T> ExecuteInTransactionAsync<T>(Func<Task<T>> action)
        {
            await using var tx = await _con.BeginTransactionAsync();
            _currentTransaction = tx;
            try
            {
                var result = await action();
                await tx.CommitAsync();
                return result;
            }
            catch
            {
                await tx.RollbackAsync();
                throw;
            }
            finally
            {
                _currentTransaction = null;
            }
        }

        /// <summary>
        /// Retrieve data using the primary key value or an anonymous function.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="key">Primary key or anonymous function</param>
        /// <returns></returns>
        /// <exception cref="InvalidOperationException"></exception>
        public async Task<T> GetAsync<T>(object key)
        {
            ArgumentNullException.ThrowIfNull(key, nameof(key));

            if (key is string s)
            {
                if (string.IsNullOrEmpty(s))
                    throw new ArgumentException("Key is null or empty.");
            }

            // 匿名型の場合は、GetByAnonymousAsyncを呼び出す ex: new { Id = 1, Name = "test" }
            if (key.GetType().Name.Contains("<>f__AnonymousType"))
                return await GetByAnonymousAsync<T>(key);

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName} WHERE \"{keyColumnName}\" = @key";
            if (softDeleteFilter != null)
                sql += $" AND {softDeleteFilter}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                AddParameterWithProperType(command, "key", key);
                await using var reader = await command.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    throw new InvalidOperationException("Sequence contains no elements.");
                return MapRow<T>(reader);
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetAsync", sql, new { key }, ex);
            }
        }

        /// <summary>
        /// Retrieve data using the primary key value or an anonymous function.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <param name="key">Primary key or anonymous function</param>
        /// <returns></returns>
        /// <exception cref="InvalidOperationException"></exception>
        public T Get<T>(object key) => GetAsync<T>(key).Result;

        /// <summary>
        /// Retrieves multiple records from a database based on the provided anonymous type key.
        /// </summary>
        /// <typeparam name="T">Represents the type of the records to be retrieved from the database.</typeparam>
        /// <param name="key">An anonymous type containing the criteria for selecting records from the database.</param>
        /// <returns>An enumerable collection of records matching the specified criteria.</returns>
        /// <exception cref="ArgumentException">Thrown when the provided key is not of an anonymous type.</exception>
        /// <exception cref="InvalidOperationException">Thrown when a property corresponding to a database column is not found in the specified type.</exception>
        public async Task<IEnumerable<T>> GetMultipleAsync<T>(object key)
        {
            ArgumentNullException.ThrowIfNull(key, nameof(key));
            // 匿名型の場合は、GetByAnonymousAsyncを呼び出す ex: new { Id = 1, Name = "test" }
            if (!key.GetType().Name.Contains("<>f__AnonymousType"))
                throw new ArgumentException("Key is not anonymous type.");

            var tableName = GetTableName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName} WHERE ";
            sql = key.GetType().GetProperties()
                .Aggregate(sql, (current, property) =>
                    current + $"\"{GetColumnName<T>(property)}\" = @{property.Name} AND ");
            sql = sql[..^5];
            if (softDeleteFilter != null)
                sql += $" AND {softDeleteFilter}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in key.GetType().GetProperties())
                {
                    var value = property.GetValue(key);
                    AddParameterWithProperType(command, property.Name, value);
                }

                await using var reader = await command.ExecuteReaderAsync();
                T[] values = [];
                while (reader.Read())
                    values = values.Append(MapRow<T>(reader)).ToArray();
                return values;
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetMultipleAsync", sql, key, ex);
            }
        }

        /// <summary>
        /// Retrieves a single record matching every property of an anonymous type as an AND-ed equality
        /// filter (e.g. <c>new { Id = 1, Name = "test" }</c>), honoring any soft-delete filter for <typeparamref name="T"/>.
        /// </summary>
        private async Task<T> GetByAnonymousAsync<T>(object parameter)
        {
            ArgumentNullException.ThrowIfNull(parameter, nameof(parameter));

            var tableName = GetTableName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName} WHERE ";
            sql = parameter.GetType().GetProperties()
                .Aggregate(sql, (current, property) =>
                current + $"\"{GetColumnName<T>(property)}\" = @{property.Name} AND ");
            sql = sql[..^5];
            if (softDeleteFilter != null)
                sql += $" AND {softDeleteFilter}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in parameter.GetType().GetProperties())
                {
                    var value = property.GetValue(parameter);
                    AddParameterWithProperType(command, property.Name, value);
                }

                await using var reader = await command.ExecuteReaderAsync();
                if (!await reader.ReadAsync()) throw new InvalidOperationException("Sequence contains no elements.");
                return MapRow<T>(reader);
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetByAnonymousAsync", sql, parameter, ex);
            }
        }

        /// <summary>
        /// Retrieves all records of a specified type from a database asynchronously, filtering them based on a provided
        /// condition.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <param name="func">A function that determines whether a retrieved object should be included in the result set.</param>
        /// <returns>An enumerable collection of objects that meet the specified condition.</returns>
        /// <exception cref="InvalidOperationException">Thrown when a property cannot be found for mapping or when no elements match the condition.</exception>
        public async Task<IEnumerable<T>> GetAllAsync<T>(Func<T, bool> func)
        {
            var type = typeof(T);
            var tableName = GetTableName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName}";
            if (softDeleteFilter != null)
                sql += $" WHERE {softDeleteFilter}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                await using var reader = await command.ExecuteReaderAsync();
                List<T> list = [];
                while (await reader.ReadAsync())
                {
                    var instance = MapRow<T>(reader);
                    if (func(instance)) list.Add(instance);
                }
                return list.Any() ? list : throw new InvalidOperationException("Sequence contains no elements.");
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetAllAsync", sql, null, ex);
            }
        }

        /// <summary>
        /// Retrieves all non-deleted records of the specified type, filtering them based on a provided
        /// condition. Blocks on the asynchronous call.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <param name="func">A function that determines whether a retrieved object should be included in the result set.</param>
        /// <returns>An enumerable collection of objects that meet the specified condition.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no elements match the condition.</exception>
        public IEnumerable<T> GetAll<T>(Func<T, bool> func) => GetAllAsync(func).Result;

        /// <summary>
        /// Retrieves all records of the specified type. If <typeparamref name="T"/> has a property
        /// marked with <see cref="SoftDeleteAttribute"/>, records flagged as deleted are excluded.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <returns>An enumerable collection of all matching records.</returns>
        public async Task<IEnumerable<T>> GetAllAsync<T>()
        {
            var tableName = GetTableName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName}";
            if (softDeleteFilter != null)
                sql += $" WHERE {softDeleteFilter}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                await using var reader = await command.ExecuteReaderAsync();
                List<T> list = [];
                while (await reader.ReadAsync())
                    list.Add(MapRow<T>(reader));
                return list;
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetAllAsync", sql, null, ex);
            }
        }

        /// <summary>
        /// Retrieves all records of the specified type. Blocks on the asynchronous call.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <returns>An enumerable collection of all matching records.</returns>
        public IEnumerable<T> GetAll<T>() => GetAllAsync<T>().Result;

        /// <summary>
        /// Retrieves all records of the specified type, including those flagged as soft-deleted.
        /// Unlike <see cref="GetAllAsync{T}()"/>, no soft-delete filter is applied.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <returns>An enumerable collection of all records, deleted or not.</returns>
        public async Task<IEnumerable<T>> GetAllWithDeletedAsync<T>()
        {
            var tableName = GetTableName<T>();
            var sql = $"SELECT * FROM {tableName}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                await using var reader = await command.ExecuteReaderAsync();
                List<T> list = [];
                while (await reader.ReadAsync())
                    list.Add(MapRow<T>(reader));
                return list;
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetAllWithDeletedAsync", sql, null, ex);
            }
        }

        /// <summary>
        /// Retrieves all records of the specified type, including those flagged as soft-deleted.
        /// Blocks on the asynchronous call.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <returns>An enumerable collection of all records, deleted or not.</returns>
        public IEnumerable<T> GetAllWithDeleted<T>() => GetAllWithDeletedAsync<T>().Result;

        /// <summary>
        /// Retrieves all records of the specified type, including those flagged as soft-deleted,
        /// filtering them based on a provided condition.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <param name="func">A function that determines whether a retrieved object should be included in the result set.</param>
        /// <returns>An enumerable collection of objects that meet the specified condition.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no elements match the condition.</exception>
        public async Task<IEnumerable<T>> GetAllWithDeletedAsync<T>(Func<T, bool> func)
        {
            var tableName = GetTableName<T>();
            var sql = $"SELECT * FROM {tableName}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                await using var reader = await command.ExecuteReaderAsync();
                List<T> list = [];
                while (await reader.ReadAsync())
                {
                    var instance = MapRow<T>(reader);
                    if (func(instance)) list.Add(instance);
                }
                return list.Any() ? list : throw new InvalidOperationException("Sequence contains no elements.");
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetAllWithDeletedAsync", sql, null, ex);
            }
        }

        /// <summary>
        /// Retrieves all records of the specified type, including those flagged as soft-deleted,
        /// filtering them based on a provided condition. Blocks on the asynchronous call.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <param name="func">A function that determines whether a retrieved object should be included in the result set.</param>
        /// <returns>An enumerable collection of objects that meet the specified condition.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no elements match the condition.</exception>
        public IEnumerable<T> GetAllWithDeleted<T>(Func<T, bool> func) => GetAllWithDeletedAsync(func).Result;

        /// <summary>
        /// Deletes the record identified by <paramref name="key"/>. If <typeparamref name="T"/> has a
        /// property marked with <see cref="SoftDeleteAttribute"/>, this performs a soft delete: a
        /// <c>bool</c>-typed property is set to <c>true</c>, otherwise a <c>DateTime</c>/<c>DateTimeOffset</c>-typed
        /// property is set to the current timestamp. Without a soft-delete property, the row is
        /// physically removed (equivalent to <see cref="HardDeleteAsync{T}(object)"/>).
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="key">Primary key value of the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is an empty string.</exception>
        public async Task<int> DeleteAsync<T>(object key)
        {
            ArgumentNullException.ThrowIfNull(key, nameof(key));

            if (key is string s)
            {
                if (string.IsNullOrEmpty(s))
                    throw new ArgumentException("Key is null or empty.");
            }

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var softDeleteProp = GetSoftDeleteProperty<T>();
            string sql;

            if (softDeleteProp != null)
            {
                var softDeleteCol = GetColumnName<T>(softDeleteProp);
                sql = (softDeleteProp.PropertyType == typeof(bool) || softDeleteProp.PropertyType == typeof(bool?))
                    ? $"UPDATE {tableName} SET \"{softDeleteCol}\" = true WHERE \"{keyColumnName}\" = @key"
                    : $"UPDATE {tableName} SET \"{softDeleteCol}\" = @deletedAt WHERE \"{keyColumnName}\" = @key";
            }
            else
            {
                sql = $"DELETE FROM {tableName} WHERE \"{keyColumnName}\" = @key";
            }

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                AddParameterWithProperType(command, "key", key);
                if (softDeleteProp != null && softDeleteProp.PropertyType != typeof(bool) && softDeleteProp.PropertyType != typeof(bool?))
                {
                    if (softDeleteProp.PropertyType == typeof(DateTimeOffset) || softDeleteProp.PropertyType == typeof(DateTimeOffset?))
                        command.Parameters.Add(new NpgsqlParameter("deletedAt", NpgsqlDbType.TimestampTz) { Value = DateTimeOffset.UtcNow });
                    else
                        command.Parameters.Add(new NpgsqlParameter("deletedAt", NpgsqlDbType.Timestamp) { Value = DateTime.Now });
                }
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("DeleteAsync", sql, new { key }, ex);
            }
        }

        /// <summary>
        /// Deletes the record identified by <paramref name="key"/>. Blocks on the asynchronous call.
        /// See <see cref="DeleteAsync{T}(object)"/> for soft-delete behavior.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="key">Primary key value of the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is an empty string.</exception>
        public int Delete<T>(object key) => DeleteAsync<T>(key).Result;

        /// <summary>
        /// Deletes the record whose primary key matches the corresponding property of
        /// <paramref name="instance"/>. See <see cref="DeleteAsync{T}(object)"/> for soft-delete behavior.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose primary key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the primary key value on <paramref name="instance"/> is null.</exception>
        public async Task<int> DeleteAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var softDeleteProp = GetSoftDeleteProperty<T>();
            string sql;

            if (softDeleteProp != null)
            {
                var softDeleteCol = GetColumnName<T>(softDeleteProp);
                sql = (softDeleteProp.PropertyType == typeof(bool) || softDeleteProp.PropertyType == typeof(bool?))
                    ? $"UPDATE {tableName} SET \"{softDeleteCol}\" = true WHERE \"{keyColumnName}\" = @key"
                    : $"UPDATE {tableName} SET \"{softDeleteCol}\" = @deletedAt WHERE \"{keyColumnName}\" = @key";
            }
            else
            {
                sql = $"DELETE FROM {tableName} WHERE \"{keyColumnName}\" = @key";
            }

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                var key = typeof(T).GetProperty(GetPropertyName<T>(keyColumnName)!)?.GetValue(instance)
                    ?? throw new ArgumentException("Key is null.");
                AddParameterWithProperType(command, "key", key);
                if (softDeleteProp != null && softDeleteProp.PropertyType != typeof(bool) && softDeleteProp.PropertyType != typeof(bool?))
                {
                    if (softDeleteProp.PropertyType == typeof(DateTimeOffset) || softDeleteProp.PropertyType == typeof(DateTimeOffset?))
                        command.Parameters.Add(new NpgsqlParameter("deletedAt", NpgsqlDbType.TimestampTz) { Value = DateTimeOffset.UtcNow });
                    else
                        command.Parameters.Add(new NpgsqlParameter("deletedAt", NpgsqlDbType.Timestamp) { Value = DateTime.Now });
                }
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("DeleteAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Deletes the record whose primary key matches the corresponding property of
        /// <paramref name="instance"/>. Blocks on the asynchronous call. See
        /// <see cref="DeleteAsync{T}(object)"/> for soft-delete behavior.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose primary key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the primary key value on <paramref name="instance"/> is null.</exception>
        public int Delete<T>(T instance) => DeleteAsync(instance).Result;

        /// <summary>
        /// Permanently deletes the record identified by <paramref name="key"/> with a <c>DELETE</c>
        /// statement, ignoring any <see cref="SoftDeleteAttribute"/> on <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="key">Primary key value of the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is an empty string.</exception>
        public async Task<int> HardDeleteAsync<T>(object key)
        {
            ArgumentNullException.ThrowIfNull(key, nameof(key));
            if (key is string s && string.IsNullOrEmpty(s))
                throw new ArgumentException("Key is null or empty.");

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var sql = $"DELETE FROM {tableName} WHERE \"{keyColumnName}\" = @key";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                AddParameterWithProperType(command, "key", key);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("HardDeleteAsync", sql, new { key }, ex);
            }
        }

        /// <summary>
        /// Permanently deletes the record identified by <paramref name="key"/>. Blocks on the
        /// asynchronous call. Ignores any <see cref="SoftDeleteAttribute"/> on <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="key">Primary key value of the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is an empty string.</exception>
        public int HardDelete<T>(object key) => HardDeleteAsync<T>(key).Result;

        /// <summary>
        /// Permanently deletes the record whose primary key matches the corresponding property of
        /// <paramref name="instance"/> with a <c>DELETE</c> statement, ignoring any
        /// <see cref="SoftDeleteAttribute"/> on <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose primary key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the primary key value on <paramref name="instance"/> is null.</exception>
        public async Task<int> HardDeleteAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var sql = $"DELETE FROM {tableName} WHERE \"{keyColumnName}\" = @key";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                var key = typeof(T).GetProperty(GetPropertyName<T>(keyColumnName)!)?.GetValue(instance)
                    ?? throw new ArgumentException("Key is null.");
                AddParameterWithProperType(command, "key", key);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("HardDeleteAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Permanently deletes the record whose primary key matches the corresponding property of
        /// <paramref name="instance"/>. Blocks on the asynchronous call. Ignores any
        /// <see cref="SoftDeleteAttribute"/> on <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose primary key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the primary key value on <paramref name="instance"/> is null.</exception>
        public int HardDelete<T>(T instance) => HardDeleteAsync(instance).Result;

        /// <summary>
        /// Updates the record whose primary key matches the corresponding property of
        /// <paramref name="instance"/>, setting every column for a property that has no
        /// <see cref="IgnoreAttribute"/> or <see cref="SerialAttribute"/> to that property's current value.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance containing the primary key and the new column values.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public async Task<int> UpdateAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var updateProperties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null &&
                            p.GetCustomAttribute<SerialAttribute>() == null)
                .ToList();

            var setClause = string.Join(",", updateProperties.Select(p => $"\"{GetColumnName<T>(p)}\" = @{p.Name}"));
            var sql = $"UPDATE {tableName} SET {setClause} WHERE \"{keyColumnName}\" = @{keyColumnName}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in updateProperties)
                    AddPropertyParameter(command, property.Name, property, property.GetValue(instance));
                var keyValue = typeof(T).GetProperty(GetPropertyName<T>(keyColumnName)!)?.GetValue(instance)!;
                AddParameterWithProperType(command, keyColumnName, keyValue);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("UpdateAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Executes an arbitrary SQL statement (INSERT/UPDATE/DELETE/DDL) that does not return rows.
        /// </summary>
        /// <param name="sql">SQL statement to execute. Reference parameters as <c>@PropertyName</c>.</param>
        /// <param name="parameter">
        /// An object (or <see cref="IDictionary{TKey, TValue}"/> of <see cref="string"/> to <see cref="object"/>)
        /// whose public properties (or entries) supply the values for the SQL parameters. Pass <c>null</c> if
        /// the statement has no parameters.
        /// </param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="parameter"/> is invalid.</exception>
        public async Task<int> ExecuteAsync(string sql, object? parameter = null)
        {
            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter == null)
                    return await command.ExecuteNonQueryAsync();

                AddParameters(command, parameter);
                return await command.ExecuteNonQueryAsync();
            }
            catch (NullReferenceException)
            {
                throw new ArgumentException("Invalid parameter.");
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("ExecuteAsync", sql, parameter, ex);
            }
        }

        /// <summary>
        /// Executes an arbitrary SQL statement that does not return rows. Blocks on the asynchronous call.
        /// </summary>
        /// <param name="sql">SQL statement to execute. Reference parameters as <c>@PropertyName</c>.</param>
        /// <param name="parameter">
        /// An object (or <see cref="IDictionary{TKey, TValue}"/> of <see cref="string"/> to <see cref="object"/>)
        /// whose public properties (or entries) supply the values for the SQL parameters. Pass <c>null</c> if
        /// the statement has no parameters.
        /// </param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="parameter"/> is invalid.</exception>
        public int Execute(string sql, object? parameter = null) => ExecuteAsync(sql, parameter).Result;

        /// <summary>
        /// Inserts a new record. Properties marked with <see cref="IgnoreAttribute"/> or
        /// <see cref="SerialAttribute"/>, and properties whose value is <c>null</c>, are omitted from the
        /// generated <c>INSERT</c> statement (letting the database apply its own default, e.g. an
        /// auto-generated serial/identity value).
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose property values are inserted.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public async Task<int> InsertAsync<T>(T instance)
        {
            if (instance == null) throw new ArgumentNullException(nameof(instance));

            var tableName = GetTableName<T>();
            var properties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null &&
                            p.GetCustomAttribute<SerialAttribute>() == null &&
                            p.GetValue(instance) != null)
                .ToList();

            var columns = string.Join(",", properties.Select(p => $"\"{GetColumnName<T>(p)}\""));
            var values = string.Join(",", properties.Select(p => $"@{p.Name}"));
            var sql = $"INSERT INTO {tableName} ({columns}) VALUES ({values})";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in properties)
                    AddPropertyParameter(command, property.Name, property, property.GetValue(instance));
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("InsertAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Inserts a new record. Blocks on the asynchronous call. See
        /// <see cref="InsertAsync{T}(T)"/> for which properties are included.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose property values are inserted.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public int Insert<T>(T instance) => InsertAsync(instance).Result;

        /// <summary>
        /// Inserts multiple records in a single multi-row <c>INSERT</c> statement. Every row uses the
        /// same set of columns, determined by the properties of <typeparamref name="T"/> excluding those
        /// marked with <see cref="IgnoreAttribute"/> or <see cref="SerialAttribute"/> (unlike
        /// <see cref="InsertAsync{T}(T)"/>, per-row null values do not remove a column). Does nothing
        /// and returns 0 when <paramref name="instances"/> is empty.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instances">The records to insert.</param>
        /// <returns>The number of affected rows.</returns>
        public async Task<int> InsertBulkAsync<T>(IEnumerable<T> instances)
        {
            var list = instances.ToList();
            if (list.Count == 0) return 0;

            var tableName = GetTableName<T>();
            var eligibleProperties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null && p.GetCustomAttribute<SerialAttribute>() == null)
                .ToList();

            var columns = string.Join(",", eligibleProperties.Select(p => $"\"{GetColumnName<T>(p)}\""));
            var valueRows = list.Select((_, i) =>
                "(" + string.Join(",", eligibleProperties.Select(p => $"@p{i}_{p.Name}")) + ")"
            );
            var sql = $"INSERT INTO {tableName} ({columns}) VALUES {string.Join(",", valueRows)}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;

                for (int i = 0; i < list.Count; i++)
                {
                    var item = list[i];
                    foreach (var property in eligibleProperties)
                        AddPropertyParameter(command, $"p{i}_{property.Name}", property, property.GetValue(item));
                }

                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("InsertBulkAsync", sql, null, ex);
            }
        }

        /// <summary>
        /// Inserts multiple records in a single multi-row <c>INSERT</c> statement. Blocks on the
        /// asynchronous call. See <see cref="InsertBulkAsync{T}(IEnumerable{T})"/> for details.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instances">The records to insert.</param>
        /// <returns>The number of affected rows.</returns>
        public int InsertBulk<T>(IEnumerable<T> instances) => InsertBulkAsync(instances).Result;

        /// <summary>
        /// Inserts a new record, or updates the existing one when the primary key already exists, using
        /// PostgreSQL's <c>INSERT ... ON CONFLICT ("key") DO UPDATE SET</c> syntax. Only properties with a
        /// non-null value (and without <see cref="IgnoreAttribute"/> or <see cref="SerialAttribute"/>) are
        /// included in the insert list and in the conflict update clause; the primary key column itself is
        /// excluded from the update clause.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose property values are inserted or used to update the conflicting row.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public async Task<int> UpsertAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var eligibleProperties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null && p.GetCustomAttribute<SerialAttribute>() == null && p.GetValue(instance) != null)
                .ToList();

            var columns = string.Join(",", eligibleProperties.Select(p => $"\"{GetColumnName<T>(p)}\""));
            var values = string.Join(",", eligibleProperties.Select(p => $"@{p.Name}"));
            var updateSet = string.Join(",", eligibleProperties
                .Where(p => GetColumnName<T>(p) != keyColumnName)
                .Select(p => $"\"{GetColumnName<T>(p)}\" = EXCLUDED.\"{GetColumnName<T>(p)}\""));

            var sql = $"INSERT INTO {tableName} ({columns}) VALUES ({values}) ON CONFLICT (\"{keyColumnName}\") DO UPDATE SET {updateSet}";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;

                foreach (var property in eligibleProperties)
                    AddPropertyParameter(command, property.Name, property, property.GetValue(instance));

                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("UpsertAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Inserts a new record, or updates the existing one on primary key conflict. Blocks on the
        /// asynchronous call. See <see cref="UpsertAsync{T}(T)"/> for details.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose property values are inserted or used to update the conflicting row.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public int Upsert<T>(T instance) => UpsertAsync(instance).Result;

        /// <summary>
        /// Inserts a new record using an <c>INSERT ... RETURNING *</c> statement and maps the returned
        /// row back to <typeparamref name="T"/>, which reflects any database-computed values (e.g. a
        /// serial primary key or default column values) that were not supplied on <paramref name="instance"/>.
        /// Properties marked with <see cref="IgnoreAttribute"/> or <see cref="SerialAttribute"/>, and
        /// properties whose value is <c>null</c>, are omitted from the insert list.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose property values are inserted.</param>
        /// <returns>The inserted record as returned by the database.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the insert does not return any row.</exception>
        public async Task<T> InsertAndGetAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var sql = $"INSERT INTO {tableName} (";
            var values = "VALUES (";
            foreach (var property in typeof(T).GetProperties())
            {
                if (property.GetCustomAttribute<IgnoreAttribute>() != null || property.GetCustomAttribute<SerialAttribute>() != null)
                    continue;
                if (property.GetValue(instance) == null)
                    continue;
                sql += $"\"{GetColumnName<T>(property)}\",";
                values += $"@{property.Name},";
            }
            sql = sql[..^1] + ") ";
            values = values[..^1] + ")";
            sql += values + " RETURNING *";

            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;

                foreach (var property in typeof(T).GetProperties()
                    .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null &&
                                p.GetCustomAttribute<SerialAttribute>() == null &&
                                p.GetValue(instance) != null))
                    AddPropertyParameter(command, property.Name, property, property.GetValue(instance));

                await using var reader = await command.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    throw new InvalidOperationException("Insert did not return any rows.");
                return MapRow<T>(reader);
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("InsertAndGetAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Inserts a new record and returns the row as stored by the database. Blocks on the
        /// asynchronous call. See <see cref="InsertAndGetAsync{T}(T)"/> for details.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose property values are inserted.</param>
        /// <returns>The inserted record as returned by the database.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when the insert does not return any row.</exception>
        public T InsertAndGet<T>(T instance) => InsertAndGetAsync(instance).Result;

        /// <summary>
        /// Executes an arbitrary SQL query and maps each returned row to <typeparamref name="T"/>. If
        /// <typeparamref name="T"/> is a scalar type (see <see cref="IsScalarType"/>), the first column of
        /// each row is converted to <typeparamref name="T"/> instead of being mapped as an object.
        /// </summary>
        /// <typeparam name="T">The type each row (or scalar column) is converted/mapped to.</typeparam>
        /// <param name="sql">SQL query to execute. Reference parameters as <c>@PropertyName</c>.</param>
        /// <param name="parameter">
        /// An object (or <see cref="IDictionary{TKey, TValue}"/> of <see cref="string"/> to <see cref="object"/>)
        /// whose public properties (or entries) supply the values for the SQL parameters. Pass <c>null</c> if
        /// the query has no parameters.
        /// </param>
        /// <returns>The rows returned by the query, mapped to <typeparamref name="T"/>.</returns>
        public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? parameter = null)
        {
            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter != null)
                {
                    AddParameters(command, parameter);
                }

                await using var reader = await command.ExecuteReaderAsync();
                List<T> list = [];
                while (await reader.ReadAsync())
                {
                    if (IsScalarType(typeof(T)))
                    {
                        var raw = reader.GetValue(0);
                        list.Add(raw is DBNull ? default(T)! : (T)Convert.ChangeType(raw, typeof(T)));
                        continue;
                    }
                    list.Add(MapRow<T>(reader));
                }
                return list;
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("QueryAsync", sql, parameter, ex);
            }
        }

        /// <summary>
        /// Executes an arbitrary SQL query and maps each returned row to <typeparamref name="T"/>.
        /// Blocks on the asynchronous call. See <see cref="QueryAsync{T}(string, object?)"/> for details.
        /// </summary>
        /// <typeparam name="T">The type each row (or scalar column) is converted/mapped to.</typeparam>
        /// <param name="sql">SQL query to execute. Reference parameters as <c>@PropertyName</c>.</param>
        /// <param name="parameter">
        /// An object (or <see cref="IDictionary{TKey, TValue}"/> of <see cref="string"/> to <see cref="object"/>)
        /// whose public properties (or entries) supply the values for the SQL parameters. Pass <c>null</c> if
        /// the query has no parameters.
        /// </param>
        /// <returns>The rows returned by the query, mapped to <typeparamref name="T"/>.</returns>
        public IEnumerable<T> Query<T>(string sql, object? parameter = null) => QueryAsync<T>(sql, parameter).Result;

        /// <summary>
        /// Executes an arbitrary SQL query and maps the first returned row to <typeparamref name="T"/>
        /// (or converts its first column if <typeparamref name="T"/> is a scalar type).
        /// </summary>
        /// <typeparam name="T">The type the first row (or scalar column) is converted/mapped to.</typeparam>
        /// <param name="sql">SQL query to execute. Reference parameters as <c>@PropertyName</c>.</param>
        /// <param name="parameter">
        /// An object (or <see cref="IDictionary{TKey, TValue}"/> of <see cref="string"/> to <see cref="object"/>)
        /// whose public properties (or entries) supply the values for the SQL parameters. Pass <c>null</c> if
        /// the query has no parameters.
        /// </param>
        /// <returns>The first row returned by the query, mapped to <typeparamref name="T"/>.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the query returns no rows.</exception>
        public async Task<T> QueryFirstAsync<T>(string sql, object? parameter = null)
        {
            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter != null)
                {
                    AddParameters(command, parameter);
                }

                await using var reader = await command.ExecuteReaderAsync();
                if (!await reader.ReadAsync()) throw new InvalidOperationException("Sequence contains no elements.");
                if (IsScalarType(typeof(T)))
                {
                    var raw = reader.GetValue(0);
                    return raw is DBNull ? default(T)! : (T)Convert.ChangeType(raw, typeof(T));
                }
                return MapRow<T>(reader);
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("QueryFirstAsync", sql, parameter, ex);
            }
        }

        /// <summary>
        /// Executes an arbitrary SQL query and maps the first returned row to <typeparamref name="T"/>.
        /// Blocks on the asynchronous call. See <see cref="QueryFirstAsync{T}(string, object?)"/> for details.
        /// </summary>
        /// <typeparam name="T">The type the first row (or scalar column) is converted/mapped to.</typeparam>
        /// <param name="sql">SQL query to execute. Reference parameters as <c>@PropertyName</c>.</param>
        /// <param name="parameter">
        /// An object (or <see cref="IDictionary{TKey, TValue}"/> of <see cref="string"/> to <see cref="object"/>)
        /// whose public properties (or entries) supply the values for the SQL parameters. Pass <c>null</c> if
        /// the query has no parameters.
        /// </param>
        /// <returns>The first row returned by the query, mapped to <typeparamref name="T"/>.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the query returns no rows.</exception>
        public T QueryFirst<T>(string sql, object? parameter = null) => QueryFirstAsync<T>(sql, parameter).Result;

        /// <summary>
        /// Execute a SQL query and return a single scalar value
        /// </summary>
        /// <typeparam name="T">The type of the scalar value</typeparam>
        /// <param name="sql">SQL query</param>
        /// <param name="parameter">Parameters</param>
        /// <returns>Scalar value</returns>
        public async Task<T> ExecuteScalarAsync<T>(string sql, object? parameter = null)
        {
            try
            {
                await using NpgsqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter != null)
                {
                    AddParameters(command, parameter);
                }

                var result = await command.ExecuteScalarAsync();
                if (result == null || result is DBNull)
                    return default(T)!;

                return (T)Convert.ChangeType(result, typeof(T));
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("ExecuteScalarAsync", sql, parameter, ex);
            }
        }

        /// <summary>
        /// Execute a SQL query and return a single scalar value. Blocks on the asynchronous call.
        /// </summary>
        /// <typeparam name="T">The type of the scalar value</typeparam>
        /// <param name="sql">SQL query</param>
        /// <param name="parameter">Parameters</param>
        /// <returns>Scalar value</returns>
        public T ExecuteScalar<T>(string sql, object? parameter = null) => ExecuteScalarAsync<T>(sql, parameter).Result;

        /// <summary>
        /// Create a LINQ queryable interface for the specified type
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns>IQueryable interface for LINQ operations</returns>
        public PostgreSqlQueryable<T> AsQueryable<T>()
        {
            return new PostgreSqlQueryable<T>(this);
        }

        /// <summary>
        /// Refer to <see cref="NameAttribute"/>. If not assigned, the class name is converted to a snake case.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns></returns>
        public static string GetTableName<T>()
        {
            const string alphabet = "ABCDEFGHIZKLMNOPQRSTUVWXYZ";
            var type = typeof(T);
            var name = type.GetCustomAttribute<NameAttribute>()?.Name;
            int index;
            if (string.IsNullOrEmpty(name))
                name = type.Name;
            else
            {
                index = name.LastIndexOf('.');
                return index != -1 ? $"\"{name[..index]}\".\"{name[(index + 1)..]}\"" : $"\"{name}\"";
            }
            index = name.LastIndexOf('.');
            if (!name.Contains('.') || index == 0) return $"\"{name}\"";
            var tableName = name[(index + 1)..];
            name = $"\"{name[..index]}\"";
            // 頭文字を小文字にする
            var head = tableName[..1].ToLower();
            var body = tableName[1..];
            // 大文字はアンダースコアと小文字にする ex: userId -> user_id
            body = alphabet.Where(c => tableName.Contains(c))
                .Aggregate(body, (current, c) => current.Replace(c.ToString(), $"_{char.ToLower(c)}"));
            tableName = $"{head}{body}";
            return $"{name}.\"{tableName}\"";
        }

        /// <summary>
        /// Get the column name of the property to which the <see cref="KeyAttribute"/> is assigned.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns>column name</returns>
        /// <exception cref="ArgumentException">If <see cref="KeyAttribute"/> does not exist in T</exception>
        private static string GetKeyColumnName<T>()
        {
            var type = typeof(T);
            foreach (var property in type.GetProperties())
            {
                if (property.GetCustomAttribute<KeyAttribute>() != null)
                    return GetColumnName<T>(property);
            }
            throw new ArgumentException("KeyAttribute not found.", type.Name);
        }

        /// <summary>
        /// Gets the column name of the property.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns>column name</returns>
        private static string GetColumnName<T>(PropertyInfo info)
        {
            var name = info.GetCustomAttribute<NameAttribute>()?.Name;
            return name switch
            {
                null => NamingCase switch
                {
                    NamingCase.CamelCase => ConvertToCamelCase(info.Name),
                    NamingCase.SnakeCase => ConvertToSnakeCase(info.Name),
                    NamingCase.KebabCase => ConvertToKebabCase(info.Name),
                    NamingCase.PascalCase => info.Name,
                    _ => throw new ArgumentException("Invalid naming case."),
                },
                _ => name
            };
        }

        /// <summary>
        /// Refer to <see cref="NameAttribute"/>. If not given, returns a match except for the first letter of the property name.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="columnName"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        private static string? GetPropertyName<T>(string columnName)
        {
            var type = typeof(T);
            foreach (var property in type.GetProperties())
            {
                var name = property.GetCustomAttribute<NameAttribute>()?.Name;
                if (name == null)
                {
                    if (property.Name == columnName)
                        return property.Name;
                    else
                    {
                        switch (NamingCase)
                        {
                            case NamingCase.CamelCase:
                                if (ConvertToCamelCase(property.Name) == columnName)
                                    return property.Name;
                                break;
                            case NamingCase.SnakeCase:
                                if (ConvertToSnakeCase(property.Name) == columnName)
                                    return property.Name;
                                break;
                            case NamingCase.KebabCase:
                                if (ConvertToKebabCase(property.Name) == columnName)
                                    return property.Name;
                                break;
                            case NamingCase.PascalCase:
                                if (property.Name == columnName)
                                    return property.Name;
                                break;
                            default:
                                throw new ArgumentException("Invalid naming case.");
                        }
                    }
                }
                else
                {
                    if (name == columnName)
                        return property.Name;
                }
            }
            // Case-insensitive fallback
            var fallback = type.GetProperties().FirstOrDefault(p =>
                p.GetCustomAttribute<IgnoreAttribute>() == null &&
                string.Equals(p.GetCustomAttribute<NameAttribute>()?.Name ?? p.Name, columnName, StringComparison.OrdinalIgnoreCase));
            return fallback?.Name;
        }

        /// <summary>
        /// Adds a command parameter for a mapped property, applying attribute-driven conversions:
        /// <see cref="ForeignKeyAttribute"/> converts the value via <see cref="ForeignKeyConverter"/>,
        /// <see cref="JsonbAttribute"/>/<see cref="JsonAttribute"/> write the value as <c>jsonb</c>/<c>json</c>
        /// (serialized to JSON, except <see cref="string"/> properties which are treated as JSON text; see
        /// <see cref="ToJsonText(PropertyInfo, object)"/>), enum properties are stored as their string name, and
        /// generic collections of strings are passed as string arrays. Falls back to
        /// <see cref="AddParameterWithProperType(NpgsqlCommand, string, object?)"/> otherwise.
        /// </summary>
        private static void AddPropertyParameter(NpgsqlCommand command, string paramName, PropertyInfo property, object? value)
        {
            if (value == null)
            {
                command.Parameters.AddWithValue(paramName, DBNull.Value);
                return;
            }
            var foreignKey = property.GetCustomAttribute<ForeignKeyAttribute>();
            if (foreignKey is { Type: not null } && foreignKey.Type != property.PropertyType)
            {
                command.Parameters.AddWithValue(paramName, ForeignKeyConverter.GetData(value, foreignKey.Type));
                return;
            }
            if (property.GetCustomAttribute<JsonbAttribute>() != null)
            {
                command.Parameters.Add(new NpgsqlParameter(paramName, NpgsqlDbType.Jsonb) { Value = ToJsonText(property, value) });
                return;
            }
            if (property.GetCustomAttribute<JsonAttribute>() != null)
            {
                command.Parameters.Add(new NpgsqlParameter(paramName, NpgsqlDbType.Json) { Value = ToJsonText(property, value) });
                return;
            }
            if (property.PropertyType.IsEnum)
            {
                command.Parameters.Add(new NpgsqlParameter(paramName, NpgsqlDbType.Unknown) { Value = value.ToString()! });
                return;
            }
            if (value is IEnumerable && property.PropertyType.IsGenericType)
            {
                var elementType = property.PropertyType.GetGenericArguments()[0];
                command.Parameters.AddWithValue(paramName, elementType == typeof(string)
                    ? (object)((IEnumerable<string>)value).ToArray()
                    : value);
                return;
            }
            AddParameterWithProperType(command, paramName, value);
        }

        /// <summary>
        /// Converts a <see cref="JsonbAttribute"/>/<see cref="JsonAttribute"/> property value to the JSON text
        /// sent to PostgreSQL. This is the write-side counterpart of the read path in
        /// <see cref="SetValue{T}(PropertyInfo, ref T, object)"/>, which returns the column text as-is for
        /// <see cref="string"/> properties.
        /// <list type="bullet">
        /// <item>Property declared as <see cref="string"/>: the value is already JSON text and is passed through
        /// unchanged (not serialized again). It must be valid JSON, otherwise an <see cref="ArgumentException"/>
        /// naming the property is thrown before the query is sent.</item>
        /// <item>Any other declared type (including <see cref="object"/>, even when the runtime value is a
        /// string): the value is serialized with <see cref="JsonSerializer"/>. For <see cref="object"/> this means
        /// a string value is stored as a JSON string and reads back as a <see cref="JsonElement"/>.</item>
        /// </list>
        /// </summary>
        private static string ToJsonText(PropertyInfo property, object value)
        {
            if (property.PropertyType != typeof(string))
            {
                return JsonSerializer.Serialize(value);
            }
            var text = (string)value;
            try
            {
                using var _ = JsonDocument.Parse(text);
            }
            catch (JsonException ex)
            {
                throw new ArgumentException(
                    $"Property '{property.DeclaringType?.Name}.{property.Name}' is a string with [Json]/[Jsonb] and must contain valid JSON text: {ex.Message}",
                    property.Name, ex);
            }
            return text;
        }

        /// <summary>
        /// Maps the current row of <paramref name="reader"/> to a new instance of <typeparamref name="T"/>
        /// by matching each column name to a property via <see cref="GetPropertyName{T}(string)"/> and
        /// applying <see cref="SetValue{T}(PropertyInfo, ref T, object)"/> conversions.
        /// </summary>
        private static T MapRow<T>(System.Data.Common.DbDataReader reader)
        {
            var instance = Activator.CreateInstance<T>();
            for (var i = 0; i < reader.FieldCount; i++)
            {
                var fieldName = reader.GetName(i);
                var propertyName = GetPropertyName<T>(fieldName);
                if (propertyName == null) continue;
                var property = typeof(T).GetProperty(propertyName);
                if (property == null) continue;
                SetValue(property, ref instance, reader.GetValue(i));
            }
            return instance;
        }

        /// <summary>
        /// Add a single parameter to NpgsqlCommand with proper type handling
        /// </summary>
        /// <param name="command">NpgsqlCommand instance</param>
        /// <param name="parameterName">Parameter name</param>
        /// <param name="value">Parameter value</param>
        private static void AddParameterWithProperType(NpgsqlCommand command, string parameterName, object? value)
        {
            if (value == null || value is DBNull)
            {
                command.Parameters.AddWithValue(parameterName, DBNull.Value);
                return;
            }

            // Guid型は明示的にUuid型を指定
            if (value is Guid guidValue)
            {
                command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Uuid) { Value = guidValue });
            }
            else if (value.GetType() == typeof(Guid?))
            {
                var nullableGuid = (Guid?)value;
                if (nullableGuid.HasValue)
                {
                    command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Uuid) { Value = nullableGuid.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // DateTime型は明示的にTimestamp型を指定
            else if (value is DateTime dateTimeValue)
            {
                command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Timestamp) { Value = dateTimeValue });
            }
            else if (value.GetType() == typeof(DateTime?))
            {
                var nullableDateTime = (DateTime?)value;
                if (nullableDateTime.HasValue)
                {
                    command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Timestamp) { Value = nullableDateTime.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // DateTimeOffset型は明示的にTimestampTz型を指定
            else if (value is DateTimeOffset dateTimeOffsetValue)
            {
                command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.TimestampTz) { Value = dateTimeOffsetValue });
            }
            else if (value.GetType() == typeof(DateTimeOffset?))
            {
                var nullableDateTimeOffset = (DateTimeOffset?)value;
                if (nullableDateTimeOffset.HasValue)
                {
                    command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.TimestampTz) { Value = nullableDateTimeOffset.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // byte[]型は明示的にBytea型を指定
            else if (value is byte[] byteArrayValue)
            {
                command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Bytea) { Value = byteArrayValue });
            }
            // TimeSpan型は明示的にInterval型を指定
            else if (value is TimeSpan timeSpanValue)
            {
                command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Interval) { Value = timeSpanValue });
            }
            else if (value.GetType() == typeof(TimeSpan?))
            {
                var nullableTimeSpan = (TimeSpan?)value;
                if (nullableTimeSpan.HasValue)
                {
                    command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Interval) { Value = nullableTimeSpan.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // bool型は明示的にBoolean型を指定
            else if (value is bool boolValue)
            {
                command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Boolean) { Value = boolValue });
            }
            else if (value.GetType() == typeof(bool?))
            {
                var nullableBool = (bool?)value;
                if (nullableBool.HasValue)
                {
                    command.Parameters.Add(new NpgsqlParameter(parameterName, NpgsqlDbType.Boolean) { Value = nullableBool.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            else
            {
                command.Parameters.AddWithValue(parameterName, value);
            }
        }

        /// <summary>
        /// Add parameters to NpgsqlCommand with proper type handling
        /// </summary>
        private static void AddParameters(NpgsqlCommand command, object parameter)
        {
            // Dictionary<string, object>の場合
            if (parameter is IDictionary<string, object> dict)
            {
                foreach (var kvp in dict)
                {
                    AddParameterWithProperType(command, kvp.Key, kvp.Value);
                }
            }
            else
            {
                // 通常のオブジェクトの場合
                foreach (var property in parameter.GetType().GetProperties())
                {
                    var value = property.GetValue(parameter);
                    AddParameterWithProperType(command, property.Name, value);
                }
            }
        }

        /// <summary>Determines whether a type should be read as a single scalar column rather than mapped as an object.</summary>
        private static bool IsScalarType(Type type)
        {
            return type == typeof(string)
                || type.IsPrimitive
                || type == typeof(decimal)
                || type == typeof(DateTime)
                || type == typeof(DateTimeOffset)
                || type == typeof(Guid)
                || type == typeof(TimeSpan);
        }

        /// <summary>Returns the property of <typeparamref name="T"/> marked with <see cref="SoftDeleteAttribute"/>, or <c>null</c> if none.</summary>
        private static PropertyInfo? GetSoftDeleteProperty<T>()
        {
            return typeof(T).GetProperties()
                .FirstOrDefault(p => p.GetCustomAttribute<SoftDeleteAttribute>() != null);
        }

        /// <summary>
        /// Builds the SQL predicate that excludes soft-deleted rows for <typeparamref name="T"/>: a
        /// <c>bool</c>-typed soft-delete column is compared to <c>false</c>, otherwise (a
        /// <c>DateTime</c>/<c>DateTimeOffset</c> "deleted at" column) it must be <c>NULL</c>.
        /// Returns <c>null</c> when <typeparamref name="T"/> has no <see cref="SoftDeleteAttribute"/> property.
        /// </summary>
        private static string? BuildSoftDeleteFilter<T>()
        {
            var prop = GetSoftDeleteProperty<T>();
            if (prop == null) return null;
            var col = GetColumnName<T>(prop);
            return (prop.PropertyType == typeof(bool) || prop.PropertyType == typeof(bool?))
                ? $"\"{col}\" = false"
                : $"\"{col}\" IS NULL";
        }

        private static string ConvertToCamelCase(string pascalCaseStr) => NamingConverter.ToCamelCase(pascalCaseStr);
        private static string ConvertToSnakeCase(string pascalCaseStr) => NamingConverter.ToSnakeCase(pascalCaseStr);
        private static string ConvertToKebabCase(string pascalCaseStr) => NamingConverter.ToKebabCase(pascalCaseStr);

        /// <summary>
        /// Assigns a database value read from a reader to <paramref name="property"/> on
        /// <paramref name="instance"/>, applying attribute/type-driven conversions: properties marked
        /// <see cref="IgnoreAttribute"/> are skipped, <see cref="ForeignKeyAttribute"/> values are converted
        /// via <see cref="ForeignKeyConverter"/>, <see cref="MaskAttribute"/> values are masked (via the
        /// attribute's function or replacement character), <see cref="JsonbAttribute"/>/<see cref="JsonAttribute"/>
        /// values are JSON-deserialized, enum properties are parsed from a string or converted from an int,
        /// <c>List&lt;T&gt;</c> properties are built from a returned array, and <see cref="Guid"/> values are
        /// converted to/from <see cref="string"/> as needed.
        /// </summary>
        private static void SetValue<T>(PropertyInfo property, ref T instance, object value)
        {
            if (property.GetCustomAttribute<IgnoreAttribute>() != null)
                return;
            else if (property.GetCustomAttribute<ForeignKeyAttribute>() != null)
            {
                var foreignKey = property.GetCustomAttribute<ForeignKeyAttribute>()!;
                if (foreignKey.Type != null && foreignKey.Type != property.PropertyType)
                    property.SetValue(instance, ForeignKeyConverter.SetData(property, value));
                else
                {
                    property.SetValue(instance, value);
                }
            }
            else if (property.GetCustomAttribute<MaskAttribute>() != null)
            {
                var mask = property.GetCustomAttribute<MaskAttribute>()!;
                if (mask.Func != null)
                    property.SetValue(instance, mask.Func(value.ToString()!));
                else
                {
                    StringBuilder stringBuilder = new();
                    for (int i = 0; i < value.ToString()!.Length; i++)
                    {
                        stringBuilder.Append(mask.Replacement);
                    }
                    property.SetValue(instance, stringBuilder.ToString());
                }
            }
            else
            {
                if (value is DBNull)
                {
                    property.SetValue(instance, null);
                }
                // JSONB型の場合はJSONデシリアライズ
                else if (property.GetCustomAttribute<JsonbAttribute>() != null)
                {
                    var jsonString = value.ToString()!;
                    property.SetValue(instance, property.PropertyType == typeof(string)
                        ? jsonString
                        : JsonSerializer.Deserialize(jsonString, property.PropertyType));
                }
                // JSON型の場合はJSONデシリアライズ
                else if (property.GetCustomAttribute<JsonAttribute>() != null)
                {
                    var jsonString = value.ToString()!;
                    property.SetValue(instance, property.PropertyType == typeof(string)
                        ? jsonString
                        : JsonSerializer.Deserialize(jsonString, property.PropertyType));
                }
                // Enumの場合は文字列からEnumに変換（PostgreSQL ENUM型対応）
                else if (property.PropertyType.IsEnum)
                {
                    if (value is string stringValue)
                    {
                        property.SetValue(instance, Enum.Parse(property.PropertyType, stringValue, ignoreCase: true));
                    }
                    else if (value is int intValue)
                    {
                        property.SetValue(instance, Enum.ToObject(property.PropertyType, intValue));
                    }
                    else
                    {
                        property.SetValue(instance, Enum.Parse(property.PropertyType, value.ToString()!, ignoreCase: true));
                    }
                }
                // List<string>の場合は配列からListに変換
                else if (property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(List<>))
                {
                    var elementType = property.PropertyType.GetGenericArguments()[0];
                    if (elementType == typeof(string) && value is string[] stringArray)
                    {
                        property.SetValue(instance, new List<string>(stringArray));
                    }
                    else if (value is Array array)
                    {
                        var listType = typeof(List<>).MakeGenericType(elementType);
                        var list = Activator.CreateInstance(listType);
                        var addMethod = listType.GetMethod("Add");
                        foreach (var item in array)
                        {
                            addMethod?.Invoke(list, new[] { item });
                        }
                        property.SetValue(instance, list);
                    }
                    else
                    {
                        property.SetValue(instance, value);
                    }
                }
                // Guid型とstring型の相互変換
                else if (property.PropertyType == typeof(string) && value is Guid guidValue)
                {
                    property.SetValue(instance, guidValue.ToString());
                }
                else if (property.PropertyType == typeof(Guid) && value is string stringGuid)
                {
                    property.SetValue(instance, Guid.Parse(stringGuid));
                }
                // Guid?型とstring型の相互変換
                else if (property.PropertyType == typeof(string) && value is Guid?)
                {
                    property.SetValue(instance, value?.ToString());
                }
                else if (property.PropertyType == typeof(Guid?) && value is string stringNullableGuid)
                {
                    property.SetValue(instance, Guid.Parse(stringNullableGuid));
                }
                else
                {
                    property.SetValue(instance, value);
                }
            }
        }
    }
}
