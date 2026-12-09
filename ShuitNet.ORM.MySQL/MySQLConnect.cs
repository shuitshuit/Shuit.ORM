using ShuitNet.ORM.Attribute;
using System;
using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Json;
using MySql.Data.MySqlClient;
using ShuitNet.ORM.MySQL.LinqToSql;
using ForeignKeyAttribute = ShuitNet.ORM.Attribute.ForeignKeyAttribute;
using KeyAttribute = ShuitNet.ORM.Attribute.KeyAttribute;

namespace ShuitNet.ORM.MySQL
{
    /// <summary>
    /// Provides a MySQL connection along with CRUD, bulk, soft-delete, transaction, and LINQ query
    /// operations for classes mapped with ShuitNet.ORM attributes (<see cref="KeyAttribute"/>,
    /// <see cref="NameAttribute"/>, etc.).
    /// </summary>
    public class MySQLConnect : IDisposable
    {
        /// <summary>
        /// The naming convention used to convert property names to column/table names when a
        /// <see cref="NameAttribute"/> is not present. Applies process-wide to all
        /// <see cref="MySQLConnect"/> instances. Defaults to <see cref="NamingCase.CamelCase"/>.
        /// </summary>
        public static NamingCase NamingCase { get; set; } = NamingCase.CamelCase;
        /// <summary>Database server host name or address.</summary>
        public string Host { get; set; }
        /// <summary>Database server port number.</summary>
        public int Port { get; set; }
        /// <summary>Name of the database to connect to.</summary>
        public string Database { get; set; }
        /// <summary>User name used to authenticate with the database server.</summary>
        public string Username { get; set; }
        /// <summary>Password used to authenticate with the database server.</summary>
        public string Password { get; set; }
        /// <summary>
        /// Connection string built from (or supplied to) this instance, format:
        /// Server=xxx;Port=xxx;Database=xxx;Uid=xxx;Pwd=xxx
        /// </summary>
        public string ConnectionString { get; set; }
        private readonly MySqlConnection _con;
        private MySqlTransaction? _currentTransaction;

        /// <summary>
        /// Connect to the database using individual connection parameters.
        /// </summary>
        /// <param name="host">Database server host name or address.</param>
        /// <param name="port">Database server port number.</param>
        /// <param name="database">Name of the database to connect to.</param>
        /// <param name="username">User name used to authenticate with the database server.</param>
        /// <param name="password">Password used to authenticate with the database server.</param>
        public MySQLConnect(string host, int port, string database, string username,
            string password)
        {
            Host = host;
            Port = port;
            Database = database;
            Username = username;
            Password = password;
            ConnectionString = ToString();
            _con = new MySqlConnection(ConnectionString);
        }

        /// <summary>
        /// Connect to the database using a connection string.
        /// </summary>
        /// <param name="connectionString">Connection string format: Server=xxx;Port=xxx;Database=xxx;Uid=xxx;Pwd=xxx</param>
        /// <exception cref="ArgumentException"></exception>
        public MySQLConnect(string connectionString)
        {
            MySqlConnectionStringBuilder builder = new(connectionString);
            try
            {
                Host = builder.Server!;
                Port = (int)builder.Port;
                Database = builder.Database!;
                Username = builder.UserID!;
                Password = builder.Password!;
                ConnectionString = connectionString;
                _con = new MySqlConnection(ConnectionString);
            }
            catch (NullReferenceException)
            {
                throw new ArgumentException("Invalid connection string");
            }
        }

        /// <summary>
        /// Releases the underlying <see cref="MySqlConnection"/>.
        /// </summary>
        public void Dispose()
        {
            _con.Dispose();
            GC.SuppressFinalize(this);
        }

        /// <summary>
        /// connection string format: Server=xxx;Port=xxx;Database=xxx;Uid=xxx;Pwd=xxx
        /// </summary>
        /// <returns></returns>
        public sealed override string ToString() =>
            $"Server={Host};Port={Port};Database={Database};Uid={Username};Pwd={Password}";

        /// <summary>
        /// Implicitly converts a <see cref="MySQLConnect"/> to its connection string, equivalent to
        /// calling <see cref="ToString"/>.
        /// </summary>
        /// <param name="connection">Connection instance to convert.</param>
        public static implicit operator string(MySQLConnect connection) => connection.ToString();

        /// <summary>
        /// Opens the underlying database connection asynchronously.
        /// </summary>
        public async Task OpenAsync() => await _con.OpenAsync();

        /// <summary>
        /// Opens the underlying database connection synchronously.
        /// </summary>
        public void Open() => _con.Open();

        /// <summary>
        /// Closes the underlying database connection asynchronously.
        /// </summary>
        public async Task CloseAsync() => await _con.CloseAsync();

        /// <summary>
        /// Closes the underlying database connection synchronously.
        /// </summary>
        public void Close() => _con.Close();

        /// <summary>
        /// Begins a new database transaction. While active, all operations performed through this
        /// instance (Get/Insert/Update/Delete/Query/etc.) run inside the transaction until
        /// <see cref="CommitAsync"/> or <see cref="RollbackAsync"/> is called.
        /// </summary>
        /// <returns>The started <see cref="MySqlTransaction"/>.</returns>
        public async ValueTask<MySqlTransaction> BeginTransactionAsync()
        {
            _currentTransaction = await _con.BeginTransactionAsync();
            return _currentTransaction;
        }

        /// <summary>
        /// Commits the transaction previously started with <see cref="BeginTransactionAsync"/> and
        /// clears the active transaction so subsequent operations run outside a transaction.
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
        /// Rolls back the transaction previously started with <see cref="BeginTransactionAsync"/> and
        /// clears the active transaction so subsequent operations run outside a transaction.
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
        /// Runs <paramref name="action"/> inside a new transaction, automatically committing on
        /// success or rolling back and rethrowing if <paramref name="action"/> throws. The active
        /// transaction is cleared once the transaction ends.
        /// </summary>
        /// <param name="action">Asynchronous work to execute within the transaction.</param>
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
        /// Runs <paramref name="action"/> inside a new transaction, automatically committing and
        /// returning its result on success, or rolling back and rethrowing if <paramref name="action"/>
        /// throws. The active transaction is cleared once the transaction ends.
        /// </summary>
        /// <typeparam name="T">Type of the value produced by <paramref name="action"/>.</typeparam>
        /// <param name="action">Asynchronous work to execute within the transaction.</param>
        /// <returns>The value returned by <paramref name="action"/>.</returns>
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
            var sql = $"SELECT * FROM {tableName} WHERE `{keyColumnName}` = @key";
            if (softDeleteFilter != null)
                sql += $" AND {softDeleteFilter}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                command.Parameters.AddWithValue("key", key);
                await using var reader = await command.ExecuteReaderAsync();
                if (!await reader.ReadAsync())
                    throw new InvalidOperationException("Sequence contains no elements.");
                return MapRow<T>(reader);
            }
            catch (Exception ex) when (ex is not InvalidOperationException && ex is not ArgumentException)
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
                    current + $"`{GetColumnName<T>(property)}` = @{property.Name} AND ");
            sql = sql[..^5];
            if (softDeleteFilter != null)
                sql += $" AND {softDeleteFilter}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in key.GetType().GetProperties())
                {
                    command.Parameters.AddWithValue(property.Name, property.GetValue(key) ?? DBNull.Value);
                }

                await using var reader = await command.ExecuteReaderAsync();
                T[] values = [];
                while (await reader.ReadAsync())
                    values = values.Append(MapRow<T>(reader)).ToArray();
                return values;
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("GetMultipleAsync", sql, key, ex);
            }
        }

        /// <summary>
        /// Resolves an anonymous-type key (each property becomes an <c>AND</c>-ed equality condition)
        /// to a single record. Called by <see cref="GetAsync{T}"/> when its key argument is an
        /// anonymous type. Applies the soft-delete filter when applicable.
        /// </summary>
        private async Task<T> GetByAnonymousAsync<T>(object parameter)
        {
            ArgumentNullException.ThrowIfNull(parameter, nameof(parameter));

            var tableName = GetTableName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName} WHERE ";
            sql = parameter.GetType().GetProperties()
                .Aggregate(sql, (current, property) =>
                current + $"`{GetColumnName<T>(property)}` = @{property.Name} AND ");
            sql = sql[..^5];
            if (softDeleteFilter != null)
                sql += $" AND {softDeleteFilter}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in parameter.GetType().GetProperties())
                {
                    command.Parameters.AddWithValue(property.Name, property.GetValue(parameter) ?? DBNull.Value);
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
            var tableName = GetTableName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName}";
            if (softDeleteFilter != null)
                sql += $" WHERE {softDeleteFilter}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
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
        /// Retrieves all non-deleted records of a specified type from a database, filtering them based
        /// on a provided condition.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <param name="func">A function that determines whether a retrieved object should be included in the result set.</param>
        /// <returns>An enumerable collection of objects that meet the specified condition.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no elements match the condition.</exception>
        public IEnumerable<T> GetAll<T>(Func<T, bool> func) => GetAllAsync(func).Result;

        /// <summary>
        /// Retrieves all records of the specified type. If <typeparamref name="T"/> declares a
        /// <see cref="SoftDeleteAttribute"/> property, soft-deleted rows are excluded.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns>All matching records, or an empty collection if none exist.</returns>
        public async Task<IEnumerable<T>> GetAllAsync<T>()
        {
            var tableName = GetTableName<T>();
            var softDeleteFilter = BuildSoftDeleteFilter<T>();
            var sql = $"SELECT * FROM {tableName}";
            if (softDeleteFilter != null)
                sql += $" WHERE {softDeleteFilter}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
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
        /// Retrieves all records of the specified type. If <typeparamref name="T"/> declares a
        /// <see cref="SoftDeleteAttribute"/> property, soft-deleted rows are excluded.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns>All matching records, or an empty collection if none exist.</returns>
        public IEnumerable<T> GetAll<T>() => GetAllAsync<T>().Result;

        /// <summary>
        /// Retrieves all records of the specified type, including any that are soft-deleted (the
        /// soft-delete filter is not applied, unlike <see cref="GetAllAsync{T}()"/>).
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns>All records, including soft-deleted ones, or an empty collection if none exist.</returns>
        public async Task<IEnumerable<T>> GetAllWithDeletedAsync<T>()
        {
            var tableName = GetTableName<T>();
            var sql = $"SELECT * FROM {tableName}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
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
        /// Retrieves all records of the specified type, including any that are soft-deleted.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <returns>All records, including soft-deleted ones, or an empty collection if none exist.</returns>
        public IEnumerable<T> GetAllWithDeleted<T>() => GetAllWithDeletedAsync<T>().Result;

        /// <summary>
        /// Retrieves all records of the specified type, including soft-deleted ones, filtering them
        /// based on a provided condition.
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
                await using MySqlCommand command = new(sql, _con);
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
        /// Retrieves all records of the specified type, including soft-deleted ones, filtering them
        /// based on a provided condition.
        /// </summary>
        /// <typeparam name="T">Represents the type of objects being retrieved from the database.</typeparam>
        /// <param name="func">A function that determines whether a retrieved object should be included in the result set.</param>
        /// <returns>An enumerable collection of objects that meet the specified condition.</returns>
        /// <exception cref="InvalidOperationException">Thrown when no elements match the condition.</exception>
        public IEnumerable<T> GetAllWithDeleted<T>(Func<T, bool> func) => GetAllWithDeletedAsync(func).Result;

        /// <summary>
        /// Deletes the record identified by <paramref name="key"/>. If <typeparamref name="T"/>
        /// declares a <see cref="SoftDeleteAttribute"/> property, this performs a soft delete (setting
        /// the flag to <c>TRUE</c> for a boolean property, or the timestamp column to the current time
        /// for any other type) instead of removing the row.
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
                    ? $"UPDATE {tableName} SET `{softDeleteCol}` = TRUE WHERE `{keyColumnName}` = @key"
                    : $"UPDATE {tableName} SET `{softDeleteCol}` = @deletedAt WHERE `{keyColumnName}` = @key";
            }
            else
            {
                sql = $"DELETE FROM {tableName} WHERE `{keyColumnName}` = @key";
            }

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                command.Parameters.AddWithValue("key", key);
                if (softDeleteProp != null && softDeleteProp.PropertyType != typeof(bool) && softDeleteProp.PropertyType != typeof(bool?))
                    command.Parameters.AddWithValue("deletedAt", DateTime.Now);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("DeleteAsync", sql, new { key }, ex);
            }
        }

        /// <summary>
        /// Deletes the record identified by <paramref name="key"/>. Performs a soft delete instead of
        /// a hard delete when <typeparamref name="T"/> declares a <see cref="SoftDeleteAttribute"/> property.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="key">Primary key value of the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is an empty string.</exception>
        public int Delete<T>(object key) => DeleteAsync<T>(key).Result;

        /// <summary>
        /// Deletes the record corresponding to <paramref name="instance"/>, using its key property
        /// value. Performs a soft delete instead of a hard delete when <typeparamref name="T"/>
        /// declares a <see cref="SoftDeleteAttribute"/> property.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the key value on <paramref name="instance"/> is null.</exception>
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
                    ? $"UPDATE {tableName} SET `{softDeleteCol}` = TRUE WHERE `{keyColumnName}` = @key"
                    : $"UPDATE {tableName} SET `{softDeleteCol}` = @deletedAt WHERE `{keyColumnName}` = @key";
            }
            else
            {
                sql = $"DELETE FROM {tableName} WHERE `{keyColumnName}` = @key";
            }

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                var key = typeof(T).GetProperty(GetPropertyName<T>(keyColumnName)!)?.GetValue(instance)
                    ?? throw new ArgumentException("Key is null.");
                command.Parameters.AddWithValue("key", key);
                if (softDeleteProp != null && softDeleteProp.PropertyType != typeof(bool) && softDeleteProp.PropertyType != typeof(bool?))
                    command.Parameters.AddWithValue("deletedAt", DateTime.Now);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("DeleteAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Deletes the record corresponding to <paramref name="instance"/>. Performs a soft delete
        /// instead of a hard delete when <typeparamref name="T"/> declares a
        /// <see cref="SoftDeleteAttribute"/> property.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the key value on <paramref name="instance"/> is null.</exception>
        public int Delete<T>(T instance) => DeleteAsync(instance).Result;

        /// <summary>
        /// Permanently deletes the record identified by <paramref name="key"/> with a SQL
        /// <c>DELETE</c>, bypassing soft delete even if <typeparamref name="T"/> declares a
        /// <see cref="SoftDeleteAttribute"/> property.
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
            var sql = $"DELETE FROM {tableName} WHERE `{keyColumnName}` = @key";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                command.Parameters.AddWithValue("key", key);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("HardDeleteAsync", sql, new { key }, ex);
            }
        }

        /// <summary>
        /// Permanently deletes the record identified by <paramref name="key"/>, bypassing soft delete.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="key">Primary key value of the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="key"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when <paramref name="key"/> is an empty string.</exception>
        public int HardDelete<T>(object key) => HardDeleteAsync<T>(key).Result;

        /// <summary>
        /// Permanently deletes the record corresponding to <paramref name="instance"/> with a SQL
        /// <c>DELETE</c>, bypassing soft delete even if <typeparamref name="T"/> declares a
        /// <see cref="SoftDeleteAttribute"/> property.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the key value on <paramref name="instance"/> is null.</exception>
        public async Task<int> HardDeleteAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var sql = $"DELETE FROM {tableName} WHERE `{keyColumnName}` = @key";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                var key = typeof(T).GetProperty(GetPropertyName<T>(keyColumnName)!)?.GetValue(instance)
                    ?? throw new ArgumentException("Key is null.");
                command.Parameters.AddWithValue("key", key);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("HardDeleteAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Permanently deletes the record corresponding to <paramref name="instance"/>, bypassing soft delete.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance whose key value identifies the record to delete.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="ArgumentException">Thrown when the key value on <paramref name="instance"/> is null.</exception>
        public int HardDelete<T>(T instance) => HardDeleteAsync(instance).Result;

        /// <summary>
        /// Updates the record identified by the key property of <paramref name="instance"/>, setting
        /// every property that does not carry an <see cref="IgnoreAttribute"/> or
        /// <see cref="SerialAttribute"/> to its current value on <paramref name="instance"/>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance containing the key value and the new column values.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public async Task<int> UpdateAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var updateProperties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null && p.GetCustomAttribute<SerialAttribute>() == null)
                .ToList();

            var setClause = string.Join(",", updateProperties.Select(p => $"`{GetColumnName<T>(p)}` = @{p.Name}"));
            var sql = $"UPDATE {tableName} SET {setClause} WHERE `{keyColumnName}` = @{keyColumnName}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in updateProperties)
                    AddPropertyParameter(command, property.Name, property, property.GetValue(instance));
                var keyValue = typeof(T).GetProperty(GetPropertyName<T>(keyColumnName)!)?.GetValue(instance)!;
                command.Parameters.AddWithValue(keyColumnName, keyValue);
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("UpdateAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Executes an arbitrary non-query SQL statement (e.g. INSERT/UPDATE/DELETE/DDL).
        /// </summary>
        /// <param name="sql">SQL statement to execute, with <c>@name</c> placeholders for parameters.</param>
        /// <param name="parameter">
        /// Either an <see cref="IDictionary{TKey, TValue}"/> of parameter name/value pairs, or a plain
        /// object whose public properties are bound as parameters by name. May be null if the
        /// statement takes no parameters.
        /// </param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="parameter"/> cannot be read.</exception>
        public async Task<int> ExecuteAsync(string sql, object? parameter = null)
        {
            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter == null)
                    return await command.ExecuteNonQueryAsync();

                // Dictionary<string, object>の場合
                if (parameter is IDictionary<string, object> dict)
                {
                    foreach (var kvp in dict)
                    {
                        command.Parameters.AddWithValue(kvp.Key, kvp.Value ?? DBNull.Value);
                    }
                }
                else
                {
                    // 通常のオブジェクトの場合
                    foreach (var property in parameter.GetType().GetProperties())
                    {
                        command.Parameters.AddWithValue(property.Name, property.GetValue(parameter) ?? DBNull.Value);
                    }
                }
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
        /// Executes an arbitrary non-query SQL statement (e.g. INSERT/UPDATE/DELETE/DDL).
        /// </summary>
        /// <param name="sql">SQL statement to execute, with <c>@name</c> placeholders for parameters.</param>
        /// <param name="parameter">
        /// Either an <see cref="IDictionary{TKey, TValue}"/> of parameter name/value pairs, or a plain
        /// object whose public properties are bound as parameters by name. May be null if the
        /// statement takes no parameters.
        /// </param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="parameter"/> cannot be read.</exception>
        public int Execute(string sql, object? parameter = null) => ExecuteAsync(sql, parameter).Result;

        /// <summary>
        /// Inserts a new record for <paramref name="instance"/>. Only properties without an
        /// <see cref="IgnoreAttribute"/> or <see cref="SerialAttribute"/> and whose value is not null
        /// are included in the generated <c>INSERT</c> statement.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance to insert.</param>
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

            var columns = string.Join(",", properties.Select(p => $"`{GetColumnName<T>(p)}`"));
            var values = string.Join(",", properties.Select(p => $"@{p.Name}"));
            var sql = $"INSERT INTO {tableName} ({columns}) VALUES ({values})";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in properties)
                    AddPropertyParameter(command, property.Name, property, property.GetValue(instance));
                return await command.ExecuteNonQueryAsync();
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException("InsertAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Inserts a new record for <paramref name="instance"/>. Only properties without an
        /// <see cref="IgnoreAttribute"/> or <see cref="SerialAttribute"/> and whose value is not null
        /// are included in the generated <c>INSERT</c> statement.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance to insert.</param>
        /// <returns>The number of affected rows.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public int Insert<T>(T instance) => InsertAsync(instance).Result;

        /// <summary>
        /// Inserts multiple records in a single multi-row <c>INSERT</c> statement. Columns are those
        /// properties of <typeparamref name="T"/> without an <see cref="IgnoreAttribute"/> or
        /// <see cref="SerialAttribute"/>, regardless of whether their value is null.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instances">Instances to insert. If empty, no statement is executed.</param>
        /// <returns>The number of affected rows, or 0 if <paramref name="instances"/> is empty.</returns>
        public async Task<int> InsertBulkAsync<T>(IEnumerable<T> instances)
        {
            var list = instances.ToList();
            if (list.Count == 0) return 0;

            var tableName = GetTableName<T>();
            var eligibleProperties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null && p.GetCustomAttribute<SerialAttribute>() == null)
                .ToList();

            var columns = string.Join(",", eligibleProperties.Select(p => $"`{GetColumnName<T>(p)}`"));
            var valueRows = list.Select((_, i) =>
                "(" + string.Join(",", eligibleProperties.Select(p => $"@p{i}_{p.Name}")) + ")"
            );
            var sql = $"INSERT INTO {tableName} ({columns}) VALUES {string.Join(",", valueRows)}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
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
        /// Inserts multiple records in a single multi-row <c>INSERT</c> statement.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instances">Instances to insert. If empty, no statement is executed.</param>
        /// <returns>The number of affected rows, or 0 if <paramref name="instances"/> is empty.</returns>
        public int InsertBulk<T>(IEnumerable<T> instances) => InsertBulkAsync(instances).Result;

        /// <summary>
        /// Inserts a new record for <paramref name="instance"/>, or updates the existing row when a
        /// unique/primary key conflict occurs, using MySQL's
        /// <c>INSERT ... ON DUPLICATE KEY UPDATE</c>. Only non-key properties without an
        /// <see cref="IgnoreAttribute"/> or <see cref="SerialAttribute"/> and whose value is not null
        /// are included.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance to insert or update.</param>
        /// <returns>The number of affected rows (MySQL reports 1 for an insert and 2 for an update).</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public async Task<int> UpsertAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var keyColumnName = GetKeyColumnName<T>();
            var eligibleProperties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null && p.GetCustomAttribute<SerialAttribute>() == null && p.GetValue(instance) != null)
                .ToList();

            var columns = string.Join(",", eligibleProperties.Select(p => $"`{GetColumnName<T>(p)}`"));
            var values = string.Join(",", eligibleProperties.Select(p => $"@{p.Name}"));
            var updateSet = string.Join(",", eligibleProperties
                .Where(p => GetColumnName<T>(p) != keyColumnName)
                .Select(p => $"`{GetColumnName<T>(p)}` = VALUES(`{GetColumnName<T>(p)}`)"));

            var sql = $"INSERT INTO {tableName} ({columns}) VALUES ({values}) ON DUPLICATE KEY UPDATE {updateSet}";

            try
            {
                await using MySqlCommand command = new(sql, _con);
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
        /// Inserts a new record for <paramref name="instance"/>, or updates the existing row on a
        /// unique/primary key conflict, using MySQL's <c>INSERT ... ON DUPLICATE KEY UPDATE</c>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance to insert or update.</param>
        /// <returns>The number of affected rows (MySQL reports 1 for an insert and 2 for an update).</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        public int Upsert<T>(T instance) => UpsertAsync(instance).Result;

        /// <summary>
        /// Inserts a new record for <paramref name="instance"/> and returns the freshly inserted row
        /// re-read from the database. If <typeparamref name="T"/> has a <see cref="SerialAttribute"/>
        /// property, the row is looked up by <c>LAST_INSERT_ID()</c>; otherwise it is looked up by the
        /// <see cref="KeyAttribute"/> property value from <paramref name="instance"/>.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance to insert.</param>
        /// <returns>The inserted record as read back from the database.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when no key value can be determined for a non-serial key.</exception>
        public async Task<T> InsertAndGetAsync<T>(T instance)
        {
            ArgumentNullException.ThrowIfNull(instance, nameof(instance));

            var tableName = GetTableName<T>();
            var properties = typeof(T).GetProperties()
                .Where(p => p.GetCustomAttribute<IgnoreAttribute>() == null &&
                            p.GetCustomAttribute<SerialAttribute>() == null &&
                            p.GetValue(instance) != null)
                .ToList();

            var columns = string.Join(",", properties.Select(p => $"`{GetColumnName<T>(p)}`"));
            var values = string.Join(",", properties.Select(p => $"@{p.Name}"));
            var sql = $"INSERT INTO {tableName} ({columns}) VALUES ({values})";

            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                foreach (var property in properties)
                    AddPropertyParameter(command, property.Name, property, property.GetValue(instance));

                await command.ExecuteNonQueryAsync();

                var serialProperty = typeof(T).GetProperties()
                    .FirstOrDefault(p => p.GetCustomAttribute<SerialAttribute>() != null);

                if (serialProperty != null)
                {
                    await using MySqlCommand idCmd = new("SELECT LAST_INSERT_ID()", _con);
                    idCmd.Transaction = _currentTransaction;
                    var lastId = await idCmd.ExecuteScalarAsync();
                    return await GetAsync<T>(Convert.ToInt64(lastId));
                }
                else
                {
                    var keyValue = typeof(T).GetProperties()
                        .Where(p => p.GetCustomAttribute<KeyAttribute>() != null)
                        .Select(p => p.GetValue(instance))
                        .FirstOrDefault() ?? throw new InvalidOperationException("Could not determine key value.");
                    return await GetAsync<T>(keyValue);
                }
            }
            catch (Exception ex) when (ex is not ArgumentException && ex is not InvalidOperationException && ex is not ArgumentNullException)
            {
                throw DatabaseErrorHelper.CreateException<T>("InsertAndGetAsync", sql, instance, ex);
            }
        }

        /// <summary>
        /// Inserts a new record for <paramref name="instance"/> and returns the freshly inserted row
        /// re-read from the database.
        /// </summary>
        /// <typeparam name="T">Data class</typeparam>
        /// <param name="instance">Instance to insert.</param>
        /// <returns>The inserted record as read back from the database.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="instance"/> is null.</exception>
        /// <exception cref="InvalidOperationException">Thrown when no key value can be determined for a non-serial key.</exception>
        public T InsertAndGet<T>(T instance) => InsertAndGetAsync(instance).Result;

        /// <summary>
        /// Executes an arbitrary SQL query and maps each row to <typeparamref name="T"/>. If
        /// <typeparamref name="T"/> is a scalar type (string, primitive, decimal, DateTime,
        /// DateTimeOffset, Guid, or TimeSpan), the first column of each row is converted directly
        /// instead of property mapping.
        /// </summary>
        /// <typeparam name="T">Row type to map to, or a scalar type for single-column results.</typeparam>
        /// <param name="sql">SQL query to execute.</param>
        /// <param name="parameter">
        /// Either an <see cref="IDictionary{TKey, TValue}"/> of parameter name/value pairs, or a plain
        /// object whose public properties are bound as parameters by name. May be null if the query
        /// takes no parameters.
        /// </param>
        /// <returns>The mapped result rows, or an empty collection if none match.</returns>
        public async Task<IEnumerable<T>> QueryAsync<T>(string sql, object? parameter = null)
        {
            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter != null)
                {
                    // Dictionary<string, object>の場合
                    if (parameter is IDictionary<string, object> dict)
                    {
                        foreach (var kvp in dict)
                        {
                            command.Parameters.AddWithValue(kvp.Key, kvp.Value ?? DBNull.Value);
                        }
                    }
                    else
                    {
                        // 通常のオブジェクトの場合
                        foreach (var property in parameter.GetType().GetProperties())
                        {
                            command.Parameters.AddWithValue(property.Name, property.GetValue(parameter) ?? DBNull.Value);
                        }
                    }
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
        /// Executes an arbitrary SQL query and maps each row to <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T">Row type to map to, or a scalar type for single-column results.</typeparam>
        /// <param name="sql">SQL query to execute.</param>
        /// <param name="parameter">
        /// Either an <see cref="IDictionary{TKey, TValue}"/> of parameter name/value pairs, or a plain
        /// object whose public properties are bound as parameters by name. May be null if the query
        /// takes no parameters.
        /// </param>
        /// <returns>The mapped result rows, or an empty collection if none match.</returns>
        public IEnumerable<T> Query<T>(string sql, object? parameter = null) => QueryAsync<T>(sql, parameter).Result;

        /// <summary>
        /// Executes an arbitrary SQL query and maps the first row to <typeparamref name="T"/>. If
        /// <typeparamref name="T"/> is a scalar type, the first column of the first row is converted
        /// directly instead of property mapping.
        /// </summary>
        /// <typeparam name="T">Row type to map to, or a scalar type for single-column results.</typeparam>
        /// <param name="sql">SQL query to execute.</param>
        /// <param name="parameter">
        /// Either an <see cref="IDictionary{TKey, TValue}"/> of parameter name/value pairs, or a plain
        /// object whose public properties are bound as parameters by name. May be null if the query
        /// takes no parameters.
        /// </param>
        /// <returns>The first result row, mapped to <typeparamref name="T"/>.</returns>
        /// <exception cref="InvalidOperationException">Thrown when the query returns no rows.</exception>
        public async Task<T> QueryFirstAsync<T>(string sql, object? parameter = null)
        {
            try
            {
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter != null)
                {
                    // Dictionary<string, object>の場合
                    if (parameter is IDictionary<string, object> dict)
                    {
                        foreach (var kvp in dict)
                        {
                            command.Parameters.AddWithValue(kvp.Key, kvp.Value ?? DBNull.Value);
                        }
                    }
                    else
                    {
                        // 通常のオブジェクトの場合
                        foreach (var property in parameter.GetType().GetProperties())
                        {
                            command.Parameters.AddWithValue(property.Name, property.GetValue(parameter) ?? DBNull.Value);
                        }
                    }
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
        /// Executes an arbitrary SQL query and maps the first row to <typeparamref name="T"/>.
        /// </summary>
        /// <typeparam name="T">Row type to map to, or a scalar type for single-column results.</typeparam>
        /// <param name="sql">SQL query to execute.</param>
        /// <param name="parameter">
        /// Either an <see cref="IDictionary{TKey, TValue}"/> of parameter name/value pairs, or a plain
        /// object whose public properties are bound as parameters by name. May be null if the query
        /// takes no parameters.
        /// </param>
        /// <returns>The first result row, mapped to <typeparamref name="T"/>.</returns>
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
                await using MySqlCommand command = new(sql, _con);
                command.Transaction = _currentTransaction;
                if (parameter != null)
                {
                    // Dictionary<string, object>の場合
                    if (parameter is IDictionary<string, object> dict)
                    {
                        foreach (var kvp in dict)
                        {
                            command.Parameters.AddWithValue(kvp.Key, kvp.Value ?? DBNull.Value);
                        }
                    }
                    else
                    {
                        // 通常のオブジェクトの場合
                        foreach (var property in parameter.GetType().GetProperties())
                        {
                            command.Parameters.AddWithValue(property.Name, property.GetValue(parameter) ?? DBNull.Value);
                        }
                    }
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
        /// Execute a SQL query and return a single scalar value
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
        public MySqlQueryable<T> AsQueryable<T>()
        {
            return new MySqlQueryable<T>(this);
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
                return index != -1 ? $"`{name[..index]}`.`{name[(index + 1)..]}`" : $"`{name}`";
            }
            index = name.LastIndexOf('.');
            if (!name.Contains('.') || index == 0) return $"`{name}`";
            var tableName = name[(index + 1)..];
            name = $"`{name[..index]}`";
            // 頭文字を小文字にする
            var head = tableName[..1].ToLower();
            var body = tableName[1..];
            // 大文字はアンダースコアと小文字にする ex: userId -> user_id
            body = alphabet.Where(c => tableName.Contains(c))
                .Aggregate(body, (current, c) => current.Replace(c.ToString(), $"_{char.ToLower(c)}"));
            tableName = $"{head}{body}";
            return $"{name}.`{tableName}`";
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
        /// Adds a command parameter for <paramref name="property"/>, applying attribute-driven
        /// conversions first: <see cref="ForeignKeyAttribute"/> conversion, <see cref="JsonAttribute"/>/<see cref="JsonbAttribute"/>
        /// JSON conversion (see <see cref="ToJsonText(PropertyInfo, object)"/>), enum-to-string conversion, and <see cref="string"/>-list JSON serialization,
        /// falling back to <see cref="AddParameterWithProperType"/> otherwise.
        /// </summary>
        private static void AddPropertyParameter(MySqlCommand command, string paramName, PropertyInfo property, object? value)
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
            if (IsJsonProperty(property))
            {
                command.Parameters.AddWithValue(paramName, ToJsonText(property, value));
                return;
            }
            if (property.PropertyType.IsEnum)
            {
                command.Parameters.AddWithValue(paramName, value.ToString()!);
                return;
            }
            if (value is IEnumerable && property.PropertyType.IsGenericType)
            {
                var elementType = property.PropertyType.GetGenericArguments()[0];
                command.Parameters.AddWithValue(paramName, elementType == typeof(string)
                    ? JsonSerializer.Serialize((IEnumerable<string>)value)
                    : (object)value);
                return;
            }
            AddParameterWithProperType(command, paramName, value);
        }

        /// <summary>
        /// True if the property is mapped to a JSON column. MySQL has no <c>jsonb</c> type, so
        /// <see cref="JsonbAttribute"/> is treated the same as <see cref="JsonAttribute"/>.
        /// </summary>
        private static bool IsJsonProperty(PropertyInfo property) =>
            property.GetCustomAttribute<JsonAttribute>() != null || property.GetCustomAttribute<JsonbAttribute>() != null;

        /// <summary>
        /// Converts a <see cref="JsonAttribute"/>/<see cref="JsonbAttribute"/> property value to the JSON text
        /// sent to MySQL; the write-side counterpart of the read path in <see cref="SetValue{T}"/>, which returns
        /// the column text as-is for <see cref="string"/> properties.
        /// <list type="bullet">
        /// <item>Property declared as <see cref="string"/>: the value is JSON text and is passed through unchanged
        /// (not serialized again). It must be valid JSON, otherwise an <see cref="ArgumentException"/> naming the
        /// property is thrown before the query is sent.</item>
        /// <item>Any other declared type (including <see cref="object"/>, even when the runtime value is a string):
        /// serialized with <see cref="JsonSerializer"/>. For <see cref="object"/> a string value is stored as a JSON
        /// string and reads back as a <see cref="JsonElement"/>.</item>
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
        /// Creates a new <typeparamref name="T"/> instance and populates it from the current row of
        /// <paramref name="reader"/>, matching each column name to a property via
        /// <see cref="GetPropertyName{T}"/> and applying attribute-driven value conversion via
        /// <see cref="SetValue{T}"/>.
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
        /// Add a single parameter to MySqlCommand with proper type handling
        /// </summary>
        /// <param name="command">MySqlCommand instance</param>
        /// <param name="parameterName">Parameter name</param>
        /// <param name="value">Parameter value</param>
        private static void AddParameterWithProperType(MySqlCommand command, string parameterName, object? value)
        {
            if (value == null || value is DBNull)
            {
                command.Parameters.AddWithValue(parameterName, DBNull.Value);
                return;
            }

            // Guid型は明示的にGuid型を指定
            if (value is Guid guidValue)
            {
                command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Guid) { Value = guidValue });
            }
            else if (value.GetType() == typeof(Guid?))
            {
                var nullableGuid = (Guid?)value;
                if (nullableGuid.HasValue)
                {
                    command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Guid) { Value = nullableGuid.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // DateTime型は明示的にDateTime型を指定
            else if (value is DateTime dateTimeValue)
            {
                command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.DateTime) { Value = dateTimeValue });
            }
            else if (value.GetType() == typeof(DateTime?))
            {
                var nullableDateTime = (DateTime?)value;
                if (nullableDateTime.HasValue)
                {
                    command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.DateTime) { Value = nullableDateTime.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // DateTimeOffset型は明示的にDateTime型を指定（MySQLはタイムゾーンを文字列として扱う）
            else if (value is DateTimeOffset dateTimeOffsetValue)
            {
                command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.DateTime) { Value = dateTimeOffsetValue.DateTime });
            }
            else if (value.GetType() == typeof(DateTimeOffset?))
            {
                var nullableDateTimeOffset = (DateTimeOffset?)value;
                if (nullableDateTimeOffset.HasValue)
                {
                    command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.DateTime) { Value = nullableDateTimeOffset.Value.DateTime });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // byte[]型は明示的にBlob型を指定
            else if (value is byte[] byteArrayValue)
            {
                command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Blob) { Value = byteArrayValue });
            }
            // TimeSpan型は明示的にTime型を指定
            else if (value is TimeSpan timeSpanValue)
            {
                command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Time) { Value = timeSpanValue });
            }
            else if (value.GetType() == typeof(TimeSpan?))
            {
                var nullableTimeSpan = (TimeSpan?)value;
                if (nullableTimeSpan.HasValue)
                {
                    command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Time) { Value = nullableTimeSpan.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // bool型は明示的にBit型を指定
            else if (value is bool boolValue)
            {
                command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Bit) { Value = boolValue });
            }
            else if (value.GetType() == typeof(bool?))
            {
                var nullableBool = (bool?)value;
                if (nullableBool.HasValue)
                {
                    command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Bit) { Value = nullableBool.Value });
                }
                else
                {
                    command.Parameters.AddWithValue(parameterName, DBNull.Value);
                }
            }
            // decimal型は明示的にDecimal型を指定
            else if (value is decimal decimalValue)
            {
                command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Decimal) { Value = decimalValue });
            }
            else if (value.GetType() == typeof(decimal?))
            {
                var nullableDecimal = (decimal?)value;
                if (nullableDecimal.HasValue)
                {
                    command.Parameters.Add(new MySqlParameter(parameterName, MySqlDbType.Decimal) { Value = nullableDecimal.Value });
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
        /// Add parameters to MySqlCommand with proper type handling
        /// </summary>
        private static void AddParameters(MySqlCommand command, object parameter)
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

        /// <summary>
        /// Determines whether <paramref name="type"/> should be read from the first column of a row
        /// directly (via <see cref="Convert.ChangeType(object, Type)"/>) rather than mapped property by property.
        /// </summary>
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

        /// <summary>
        /// Returns the property of <typeparamref name="T"/> marked with
        /// <see cref="SoftDeleteAttribute"/>, or null if <typeparamref name="T"/> does not support soft delete.
        /// </summary>
        private static PropertyInfo? GetSoftDeleteProperty<T>()
        {
            return typeof(T).GetProperties()
                .FirstOrDefault(p => p.GetCustomAttribute<SoftDeleteAttribute>() != null);
        }

        /// <summary>
        /// Builds the <c>WHERE</c> fragment (without the leading <c>WHERE</c>/<c>AND</c> keyword) that
        /// excludes soft-deleted rows for <typeparamref name="T"/>: <c>`col` = FALSE</c> for a boolean
        /// soft-delete property, or <c>`col` IS NULL</c> for a nullable timestamp property. Returns
        /// null when <typeparamref name="T"/> has no <see cref="SoftDeleteAttribute"/> property.
        /// </summary>
        private static string? BuildSoftDeleteFilter<T>()
        {
            var prop = GetSoftDeleteProperty<T>();
            if (prop == null) return null;
            var col = GetColumnName<T>(prop);
            return (prop.PropertyType == typeof(bool) || prop.PropertyType == typeof(bool?))
                ? $"`{col}` = FALSE"
                : $"`{col}` IS NULL";
        }

        private static string ConvertToCamelCase(string pascalCaseStr) => NamingConverter.ToCamelCase(pascalCaseStr);
        private static string ConvertToSnakeCase(string pascalCaseStr) => NamingConverter.ToSnakeCase(pascalCaseStr);
        private static string ConvertToKebabCase(string pascalCaseStr) => NamingConverter.ToKebabCase(pascalCaseStr);

        /// <summary>
        /// Sets <paramref name="property"/> on <paramref name="instance"/> from a raw database
        /// <paramref name="value"/>, applying attribute-driven conversions: properties with
        /// <see cref="IgnoreAttribute"/> are skipped, <see cref="ForeignKeyAttribute"/> triggers
        /// <see cref="ForeignKeyConverter"/> conversion, <see cref="MaskAttribute"/> masks the value,
        /// <see cref="JsonAttribute"/> deserializes JSON, enums are parsed from string/int, and
        /// <c>List&lt;string&gt;</c> is deserialized from a JSON array string.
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
                    property.SetValue(instance, value);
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
                // JSON型の場合はJSONデシリアライズ (MySQLではJSON型から読み取り)
                else if (IsJsonProperty(property))
                {
                    var jsonString = value.ToString()!;
                    property.SetValue(instance, property.PropertyType == typeof(string)
                        ? jsonString
                        : JsonSerializer.Deserialize(jsonString, property.PropertyType));
                }
                // Enumの場合は文字列からEnumに変換（MySQL ENUM型対応）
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
                // List<string>の場合はJSON文字列からListに変換
                else if (property.PropertyType.IsGenericType && property.PropertyType.GetGenericTypeDefinition() == typeof(List<>))
                {
                    var elementType = property.PropertyType.GetGenericArguments()[0];
                    if (elementType == typeof(string) && value is string jsonString)
                    {
                        try
                        {
                            var list = System.Text.Json.JsonSerializer.Deserialize<List<string>>(jsonString);
                            property.SetValue(instance, list ?? new List<string>());
                        }
                        catch
                        {
                            property.SetValue(instance, new List<string>());
                        }
                    }
                    else
                    {
                        property.SetValue(instance, value);
                    }
                }
                else
                {
                    property.SetValue(instance, value);
                }
            }
        }
    }
}