# Changelog

形式は [Keep a Changelog](https://keepachangelog.com/ja/) に準拠します。
バージョン番号は CI が最新タグから自動採番するため、未発行の変更は Unreleased に記載します。

## [Unreleased]

### Changed
- **挙動変更**: `string` 型プロパティに付けた `[Json]` は、書き込み時に値を JSON テキストとしてそのまま渡すようになりました。従来は `JsonSerializer.Serialize` を通して二重エンコードされ、読み出しと食い違っていました。
  - 契約: `string` の `[Json]` には正しい JSON テキストを入れる。不正な JSON（空文字列を含む）は送信前に `ArgumentException`。
  - `string` 以外の型、および宣言型が `object` の場合は従来どおりシリアライズされます。
  - null は従来どおり DBNull です。

### Added
- `[Jsonb]` を `[Json]` と同じ扱いにしました（従来は無視されていました）。

### Migration
過去に二重エンコードで保存された行は自動では直りません。実行前にバックアップと SELECT での確認を行ってください。

```sql
UPDATE t SET col = CAST(JSON_UNQUOTE(col) AS JSON) WHERE JSON_TYPE(col) = 'STRING';
```
