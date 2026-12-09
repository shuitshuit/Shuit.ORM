# ShuitNet.ORM

**Core:** [![NuGet version](https://badge.fury.io/nu/ShuitNet.ORM.svg)](https://badge.fury.io/nu/ShuitNet.ORM)  
**PostgreSQL:** [![NuGet version](https://badge.fury.io/nu/ShuitNet.ORM.PostgreSQL.svg)](https://badge.fury.io/nu/ShuitNet.ORM.PostgreSQL)  
**MySQL:** [![NuGet version](https://badge.fury.io/nu/ShuitNet.ORM.MySQL.svg)](https://badge.fury.io/nu/ShuitNet.ORM.MySQL)

シンプルで軽量なORMライブラリです。PostgreSQLとMySQLに対応しています。

## 目次

- [概要](#概要)
- [特徴](#特徴)
- [インストール](#インストール)
  - [PostgreSQL版](#postgresql版)
  - [MySQL版](#mysql版)
- [使用方法](#使用方法)
  - [基本的な設定](#基本的な設定)
  - [データクラスの定義](#データクラスの定義)
    - [サポートされている型](#サポートされている型)
    - [Guid型とstring型の相互変換](#guid型とstring型の相互変換)
  - [基本的なCRUD操作](#基本的なcrud操作)
  - [カスタムクエリ](#カスタムクエリ)
  - [LINQ to SQL](#linq-to-sql)
- [属性](#属性)
  - [KeyAttribute](#keyattribute)
  - [NameAttribute](#nameattribute)
  - [IgnoreAttribute](#ignoreattribute)
  - [SerialAttribute](#serialattribute)
  - [ForeignKeyAttribute](#foreignkeyattribute)
  - [MaskAttribute](#maskattribute)
  - [JsonAttribute](#jsonattribute)
  - [JsonbAttribute](#jsonbattribute)
  - [SoftDeleteAttribute](#softdeleteattribute)
- [命名規則](#命名規則)
- [エラーハンドリング](#エラーハンドリング)
  - [環境別のエラー表示](#環境別のエラー表示)
  - [設定方法](#設定方法)
  - [Maskアトリビュートとの連携](#maskアトリビュートとの連携)
  - [エラーのキャッチ](#エラーのキャッチ)
- [トランザクション](#トランザクション)
- [ライセンス](#ライセンス)
- [作者](#作者)
- [バージョン](#バージョン)

## 概要

ShuitNet.ORMは、.NET環境でPostgreSQLとMySQLデータベースを簡単に操作するためのObject-Relational Mapping (ORM) ライブラリです。属性ベースの設定により、データクラスとデータベーステーブル間のマッピングを行います。

## 特徴

- **シンプルなAPI**: 直感的で使いやすいメソッド
- **属性ベース設定**: データクラスに属性を付与してマッピング設定
- **非同期対応**: async/awaitパターンをサポート
- **LINQ to SQL**: LINQ式を使用したタイプセーフなクエリ（PostgreSQL・MySQL対応）
- **命名規則の自動変換**: CamelCase, SnakeCase, KebabCase, PascalCaseに対応
- **外部キー対応**: ForeignKey属性によるリレーション処理
- **マスキング機能**: データの自動マスキング処理
- **環境に応じたエラーハンドリング**: Development環境では詳細なエラー情報、Production環境では安全なエラーメッセージ
- **複数データベース対応**: PostgreSQLとMySQLをサポート
- **豊富な型サポート**: Guid, DateTime, DateTimeOffset, byte[], TimeSpan, bool, decimal, JSON/JSONBなどの型を明示的にサポート
- **型の自動変換**: Guid ⟷ string の相互変換、複雑な型のJSON自動変換をサポート
- **ソフトデリート**: bool フラグ方式と DateTime タイムスタンプ方式の両方をサポート
- **一括操作**: バルクインサート・Upsert・挿入後即取得をサポート

## インストール

NuGetパッケージマネージャーまたはPackage Manager Consoleを使用してインストールできます。

### PostgreSQL版
```bash
dotnet add package ShuitNet.ORM.PostgreSQL
```

### MySQL版
```bash
dotnet add package ShuitNet.ORM.MySQL
```

## 使用方法

### 基本的な設定

#### PostgreSQL
```csharp
using ShuitNet.ORM.PostgreSQL;

var connection = new PostgreSqlConnect("Host=localhost;Port=5432;Database=testdb;Username=user;Password=password");
await connection.OpenAsync();
```

#### MySQL
```csharp
using ShuitNet.ORM.MySQL;

var connection = new MySQLConnect("Server=localhost;Database=testdb;Uid=user;Pwd=password;");
await connection.OpenAsync();
```

### データクラスの定義

```csharp
using ShuitNet.ORM.Attribute;

public class User
{
    [Key]
    public int Id { get; set; }

    public string Name { get; set; }

    public string Email { get; set; }

    [Ignore]
    public string TemporaryData { get; set; }

    [Serial]
    public DateTime CreatedAt { get; set; }

    // JSON/JSONB型の使用例
    [Json]
    public List<string> Roles { get; set; }

    [Json]
    public Dictionary<string, string> Preferences { get; set; }
}
```

#### サポートされている型

ShuitNet.ORMは以下の型を明示的にサポートしています：

**PostgreSQL:**
- `Guid`, `Guid?` → UUID型
- `DateTime`, `DateTime?` → TIMESTAMP型
- `DateTimeOffset`, `DateTimeOffset?` → TIMESTAMPTZ型
- `byte[]` → BYTEA型
- `TimeSpan`, `TimeSpan?` → INTERVAL型
- `bool`, `bool?` → BOOLEAN型
- 複雑な型（`[Json]`属性）→ JSONB型
- 複雑な型（`[Jsonb]`属性）→ JSONB型
- `List<T>`、カスタムクラス等 → JSON/JSONB型（属性指定時）
- その他の基本型（int, long, string, decimal等）

**MySQL:**
- `Guid`, `Guid?` → GUID型（CHAR(36) または BINARY(16)）
- `DateTime`, `DateTime?` → DATETIME型
- `DateTimeOffset`, `DateTimeOffset?` → DATETIME型（UTC変換）
- `byte[]` → BLOB型
- `TimeSpan`, `TimeSpan?` → TIME型
- `bool`, `bool?` → BIT型
- `decimal`, `decimal?` → DECIMAL型
- 複雑な型（`[Json]`属性）→ JSON型
- `List<T>`、カスタムクラス等 → JSON型（属性指定時）
- その他の基本型（int, long, string等）

#### Guid型とstring型の相互変換

PostgreSQLのUUID型カラムは、C#では`Guid`型または`string`型のどちらでも使用できます：

```csharp
public class Product
{
    [Key]
    public Guid ProductId { get; set; }  // PostgreSQL: uuid型
    public string Name { get; set; }
}

// または

public class Product
{
    [Key]
    public string ProductId { get; set; }  // PostgreSQL: uuid型（自動変換）
    public string Name { get; set; }
}
```

### 基本的なCRUD操作

#### データの挿入
```csharp
var user = new User { Name = "John Doe", Email = "john@example.com" };
await connection.InsertAsync(user);
```

#### データの取得
```csharp
// プライマリキーで取得
var user = await connection.GetAsync<User>(1);

// 匿名型での条件指定
var user = await connection.GetAsync<User>(new { Name = "John Doe" });

// 複数レコードの取得（匿名型での条件指定）
var users = await connection.GetMultipleAsync<User>(new { Department = "IT", IsActive = true });

// 全件取得
var users = await connection.GetAllAsync<User>();

// 条件付き取得
var activeUsers = await connection.GetAllAsync<User>(u => u.IsActive);
```

#### データの更新
```csharp
user.Email = "newemail@example.com";
await connection.UpdateAsync(user);
```

#### データの削除
```csharp
// プライマリキーで削除（ソフトデリート対応: [SoftDelete]属性があれば論理削除）
await connection.DeleteAsync<User>(1);

// インスタンスで削除
await connection.DeleteAsync(user);

// 物理削除（[SoftDelete]属性があっても強制的に行を削除）
await connection.HardDeleteAsync<User>(1);
await connection.HardDeleteAsync(user);
```

#### バルク操作
```csharp
// 一括挿入
var users = new List<User> { user1, user2, user3 };
await connection.InsertBulkAsync(users);

// Upsert（存在すれば更新、なければ挿入）
await connection.UpsertAsync(user);

// 挿入してその行を返す（Serial/Auto Incrementのキー値も反映済み）
var inserted = await connection.InsertAndGetAsync(user);
Console.WriteLine(inserted.Id); // DB採番後のID
```

#### ソフトデリートされたレコードも含めて取得
```csharp
// 削除済みも含めて全件取得
var allUsers = await connection.GetAllWithDeletedAsync<User>();

// 削除済みも含めて条件付き取得
var allFiltered = await connection.GetAllWithDeletedAsync<User>(u => u.Name == "John");
```

### カスタムクエリ

```csharp
// クエリの実行
var users = await connection.QueryAsync<User>("SELECT * FROM users WHERE age > @age", new { age = 18 });

// 単一レコードの取得
var user = await connection.QueryFirstAsync<User>("SELECT * FROM users WHERE email = @email", new { email = "john@example.com" });

// 非クエリの実行
await connection.ExecuteAsync("UPDATE users SET last_login = NOW() WHERE id = @id", new { id = 1 });
```

### LINQ to SQL

LINQ式を使用してタイプセーフなクエリを記述できます：

```csharp
using ShuitNet.ORM.PostgreSQL.LinqToSql; // PostgreSQLの場合
// または
using ShuitNet.ORM.MySQL.LinqToSql; // MySQLの場合

// 基本的なクエリ
var users = await connection.AsQueryable<User>()
    .Where(u => u.Age > 18)
    .OrderBy(u => u.Name)
    .ToListAsync();

// JOIN操作
var userOrders = await connection.AsQueryable<User>()
    .Join(connection.AsQueryable<Order>(),
          u => u.Id,
          o => o.UserId,
          (u, o) => new { UserName = u.Name, OrderDate = o.Date })
    .ToListAsync();

// GROUP BY操作
var stats = await connection.AsQueryable<User>()
    .GroupBy(u => u.DepartmentId)
    .Select(g => new {
        DepartmentId = g.Key,
        UserCount = g.Count(),
        AverageAge = g.Average(u => u.Age)
    })
    .ToListAsync();

// 文字列検索
var searchResults = await connection.AsQueryable<User>()
    .Where(u => u.Name.Contains("John"))
    .Where(u => u.Email.EndsWith(".com"))
    .ToListAsync();
```

## 属性

### KeyAttribute
プライマリキーを指定します。

```csharp
[Key]
public int Id { get; set; }
```

### NameAttribute
テーブル名やカラム名をカスタマイズします。スキーマ表記（`スキーマ名.テーブル名`）にも対応しています。

```csharp
[Name("user_table")]
public class User { }

[Name("public.user_table")]
public class User { }

[Name("user_name")]
public string Name { get; set; }
```

### IgnoreAttribute
データベース操作から除外するプロパティを指定します。

```csharp
[Ignore]
public string TemporaryData { get; set; }
```

### SerialAttribute
自動増分カラム（SERIAL/AUTO_INCREMENT）を指定します。

```csharp
[Serial]
public int Id { get; set; }
```

### ForeignKeyAttribute
外部キーの関係を定義します。

```csharp
[ForeignKey(typeof(int))]
public User User { get; set; }
```

### MaskAttribute
データの自動マスキングを行います。また、エラー発生時のエラーメッセージ内でも自動的にマスキングされ、機密情報が露出しないようになっています。

```csharp
[Mask('*')]
public string Password { get; set; }

[Mask]
public string CreditCard { get; set; }
```

詳細は[エラーハンドリング](#エラーハンドリング)のセクションを参照してください。

### JsonAttribute
プロパティをJSON型としてシリアライズ/デシリアライズします。複雑なオブジェクトやリストをデータベースに保存する際に使用します。

- **PostgreSQL**: JSONB型にマッピング
- **MySQL**: JSON型にマッピング

```csharp
[Json]
public List<string> Tags { get; set; }

[Json]
public Dictionary<string, object> Metadata { get; set; }

[Json]
public UserSettings Settings { get; set; }
```

### JsonbAttribute
PostgreSQL専用の属性で、プロパティをJSONB型としてシリアライズ/デシリアライズします。

```csharp
[Jsonb]
public List<Address> Addresses { get; set; }

[Jsonb]
public CustomObject Data { get; set; }
```

`string` 型のプロパティに付けた場合は「JSONテキストそのもの」として扱われ、再シリアライズされずにそのまま保存・取得されます（1.3.5〜）。正しいJSONでない文字列（空文字列を含む）は `ArgumentException` になります。`string` 以外の型は従来どおりシリアライズされます。MySQLでは `[Jsonb]` は `[Json]` と同じ扱いです。

### SoftDeleteAttribute
ソフトデリート（論理削除）カラムを指定します。`DeleteAsync` 呼び出し時に物理削除ではなくこのカラムを更新します。`GetAsync`・`GetAllAsync` などの取得系メソッドでは自動的に削除済みレコードを除外します。

**bool / bool? 型（フラグ方式）**: `false` = 有効、`true` = 削除済み

```csharp
public class User
{
    [Key]
    public int Id { get; set; }

    public string Name { get; set; }

    [SoftDelete]
    public bool IsDeleted { get; set; }
}
```

**DateTime / DateTimeOffset 型（タイムスタンプ方式）**: `null` = 有効、非null = 削除日時

```csharp
public class User
{
    [Key]
    public int Id { get; set; }

    public string Name { get; set; }

    [SoftDelete]
    public DateTime? DeletedAt { get; set; }
}
```

物理削除が必要な場合は `HardDeleteAsync` を使用してください。

## 命名規則

デフォルトでは`CamelCase`が使用されますが、以下のように変更できます：

```csharp
// PostgreSQL
PostgreSqlConnect.NamingCase = NamingCase.SnakeCase;

// MySQL
MySQLConnect.NamingCase = NamingCase.SnakeCase;
```

利用可能な命名規則：
- `CamelCase`: firstName
- `SnakeCase`: first_name
- `KebabCase`: first-name
- `PascalCase`: FirstName

## トランザクション

```csharp
// 手動でコミット/ロールバックを制御する場合
var transaction = await connection.BeginTransactionAsync();
try
{
    await connection.InsertAsync(user1);
    await connection.InsertAsync(user2);
    await connection.CommitAsync();
}
catch
{
    await connection.RollbackAsync();
    throw;
}

// 自動コミット/ロールバック（例外時は自動でロールバック）
await connection.ExecuteInTransactionAsync(async () =>
{
    await connection.InsertAsync(user1);
    await connection.InsertAsync(user2);
});

// 戻り値ありの場合
var id = await connection.ExecuteInTransactionAsync(async () =>
{
    var inserted = await connection.InsertAndGetAsync(user1);
    return inserted.Id;
});
```

## エラーハンドリング

ShuitNet.ORMは、環境に応じた詳細なエラーハンドリングをサポートしています。Development環境では実行されたSQL文とパラメータ情報を含む詳細なエラー情報を提供し、Production環境では機密情報を含まない安全なエラーメッセージを表示します。

### 環境別のエラー表示

#### Development環境
```
Database operation 'InsertAsync' failed. See Sql and ParametersInfo for details.
SQL: INSERT INTO users (id, name, password, email) VALUES (@Id, @Name, @Password, @Email)
Parameters: { Id = 1, Name = "John", Password = ***MASKED***, Email = "john@example.com" }
InnerException: MySqlException: Duplicate entry '1' for key 'PRIMARY'
```

#### Production環境
```
Database operation 'InsertAsync' failed: Duplicate entry '1' for key 'PRIMARY'
```

### 設定方法

ASP.NET Coreアプリケーションで`IHostEnvironment`を使用して環境を設定します：

```csharp
using ShuitNet.ORM;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

// Program.cs または Startup.cs
var builder = WebApplication.CreateBuilder(args);

// エラーハンドリングの設定
DatabaseErrorHelper.Configure(
    builder.Environment,  // IHostEnvironment
    builder.Services.BuildServiceProvider().GetService<ILogger<Program>>()  // ILogger (オプション)
);

var app = builder.Build();
```

`ILogger`を設定すると、エラー発生時に自動的にログに記録されます。

### Maskアトリビュートとの連携

`Mask`属性が付与されたプロパティは、エラーメッセージ内で自動的にマスキングされます：

```csharp
public class User
{
    [Key]
    public int Id { get; set; }

    public string Name { get; set; }

    [Mask]  // エラーメッセージで自動マスク
    public string Password { get; set; }

    [Mask]
    public string CreditCard { get; set; }
}
```

エラー時の出力：
```
Parameters: { Id = 1, Name = "John", Password = ***MASKED***, CreditCard = ***MASKED*** }
```

### エラーのキャッチ

`DatabaseException`をキャッチして詳細情報にアクセスできます：

```csharp
using ShuitNet.ORM;

try
{
    await connection.InsertAsync(user);
}
catch (DatabaseException ex)
{
    // Development環境でのみ利用可能
    Console.WriteLine($"SQL: {ex.Sql}");
    Console.WriteLine($"Parameters: {ex.ParametersInfo}");

    // 元の例外
    Console.WriteLine($"Error: {ex.InnerException?.Message}");

    // ログ記録
    logger.LogError(ex, "データベース操作が失敗しました");
}
```

## ライセンス

このプロジェクトはMITライセンスの下で公開されています。詳細については、[LICENSE.txt](LICENSE.txt)ファイルを参照してください。

## 作者

shuit (shuit.net)

## バージョン

1.5.0 - ソフトデリート・一括操作・内部リファクタリング
- `[SoftDelete]` 属性追加（bool フラグ方式 / DateTime タイムスタンプ方式）
- `InsertBulkAsync` / `UpsertAsync` / `InsertAndGetAsync` 追加
- `HardDeleteAsync` / `GetAllWithDeletedAsync` 追加
- `ForeignKeyConverter`・`NamingConverter` をコア共有クラスとして抽出
- `AddPropertyParameter`・`MapRow<T>` ヘルパー導入によるコード重複解消
- `GetPropertyName` のケースインセンシティブフォールバック追加
- DBに存在しないプロパティへのマッピングをスキップ（例外から無視へ変更）
- `[Json]`/`[Jsonb]` 属性付き `string` 型プロパティのデシリアライズ修正
- LINQ `GetEnumerator()` の `InvalidCastException` 修正

1.4.0 - エラーハンドリング機能を追加
- 環境に応じたエラー表示（Development/Production）
- IHostEnvironmentとILoggerの統合
- Maskアトリビュートによる機密情報の自動マスキング
- 全メソッドへのエラーハンドリング追加

1.3.4 - JSON/JSONB型サポート追加