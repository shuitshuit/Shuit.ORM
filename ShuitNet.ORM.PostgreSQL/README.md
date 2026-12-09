# ShuitNet.ORM.PostgreSQL

[![NuGet version](https://badge.fury.io/nu/ShuitNet.ORM.PostgreSQL.svg)](https://badge.fury.io/nu/ShuitNet.ORM.PostgreSQL)

PostgreSQL用のShuitNet.ORMライブラリです。

## 概要

ShuitNet.ORM.PostgreSQLは、PostgreSQLデータベースに対応したObject-Relational Mapping (ORM) ライブラリです。シンプルなAPIでPostgreSQLデータベースの操作を簡単に行えます。

## 特徴

- **シンプルなAPI**: 直感的で使いやすいメソッド
- **非同期対応**: async/awaitパターンをサポート
- **属性ベース設定**: データクラスに属性を付与してマッピング設定
- **LINQ to SQL**: LINQ式を使用したタイプセーフなクエリ
- **命名規則の自動変換**: CamelCase, SnakeCase, KebabCase, PascalCaseに対応
- **外部キー対応**: ForeignKey属性によるリレーション処理
- **スキーマ対応**: PostgreSQLのスキーマ機能をサポート
- **トランザクション対応**: 安全なデータ操作
- **JSON/JSONB対応**: `[Json]`/`[Jsonb]`属性で複雑な型をJSONBカラムにマッピング
- **ソフトデリート**: `[SoftDelete]`属性でbool/DateTime方式の論理削除に対応
- **一括操作**: バルクインサート・Upsert・挿入後即取得をサポート
- **環境に応じたエラーハンドリング**: Development環境では詳細なSQL/パラメータ情報、Production環境では安全なエラーメッセージ

## インストール

```bash
dotnet add package ShuitNet.ORM.PostgreSQL
```

## 使用方法

### 基本的な設定

```csharp
using ShuitNet.ORM.PostgreSQL;

var connection = new PostgreSqlConnect("Host=localhost;Port=5432;Database=testdb;Username=user;Password=password");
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

    // JSONB型として保存（複雑な型やリストをJSONBカラムにマッピング）
    [Jsonb]
    public List<string> Roles { get; set; }

    // string型の[Jsonb]/[Json]は「JSONテキストそのもの」を保持します（再シリアライズされません）。
    // 不正なJSONはクエリ送信前にArgumentExceptionになります。空文字列も不正です（nullはDBNull）。
    [Jsonb]
    public string Settings { get; set; } = "{}";

    // ソフトデリート（bool方式: false=有効, true=削除済み。DateTime方式も可）
    [SoftDelete]
    public bool IsDeleted { get; set; }
}
```

### スキーマ対応

PostgreSQLのスキーマ機能を使用する場合は、Name属性でスキーマを指定できます：

```csharp
[Name("public.users")]
public class User
{
    // プロパティ定義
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

// 条件指定で取得
var user = await connection.GetAsync<User>(new { Name = "John Doe" });

// 複数レコードの取得
var users = await connection.GetMultipleAsync<User>(new { Department = "IT" });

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
// [SoftDelete]属性があれば論理削除、なければ物理削除
await connection.DeleteAsync<User>(1);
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
using ShuitNet.ORM.PostgreSQL.LinqToSql;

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

### 命名規則

デフォルトでは`CamelCase`が使用されますが、以下のように変更できます：

```csharp
PostgreSqlConnect.NamingCase = NamingCase.SnakeCase;
```

利用可能な命名規則：
- `CamelCase`: firstName
- `SnakeCase`: first_name
- `KebabCase`: first-name
- `PascalCase`: FirstName

### トランザクション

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
```

## 変更履歴

### 1.3.5
- **挙動変更**: `string`型プロパティに付けた`[Jsonb]`/`[Json]`は、書き込み時に値をJSONテキストとしてそのまま渡すようになりました（従来は`JsonSerializer.Serialize`を通して二重エンコードされ、読み出しと食い違っていました）。
  - 契約: `string`の`[Jsonb]`/`[Json]`には正しいJSONテキストを入れる。不正なJSON（空文字列を含む）は`ArgumentException`。
  - `string`以外の型（`List<T>`・クラスなど）や、宣言型が`object`の場合は従来どおりシリアライズされます。
  - 1.3.4以前で保存済みの二重エンコード行は自動では直りません。移行例: `UPDATE t SET col = (col #>> '{}')::jsonb WHERE jsonb_typeof(col) = 'string';`（実行前にバックアップとSELECTでの確認を）

## エラーハンドリング

`DatabaseException`は失敗したSQL文とパラメータ情報（`[Mask]`属性のプロパティは自動マスク）を保持します。Development環境では詳細情報、Production環境では安全なメッセージのみを返します。

```csharp
using ShuitNet.ORM;
using Microsoft.Extensions.Hosting;

// Program.cs
DatabaseErrorHelper.Configure(builder.Environment, logger);

try
{
    await connection.InsertAsync(user);
}
catch (DatabaseException ex)
{
    Console.WriteLine($"SQL: {ex.Sql}");
    Console.WriteLine($"Parameters: {ex.ParametersInfo}");
}
```

## 必要なパッケージ

このパッケージは以下のパッケージに依存しています：

- ShuitNet.ORM (コアライブラリ)
- Npgsql (PostgreSQLデータベース接続)

## ライセンス

このプロジェクトはMITライセンスの下で公開されています。詳細については、[LICENSE.txt](LICENSE.txt)ファイルを参照してください。

## 作者

shuit (shuit.net)