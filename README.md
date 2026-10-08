# 高齢者ケア事業 基幹システム (care-kikan-system)

介護保険事業の「利用者 → ケアプラン → サービス記録 → 請求 → 法令点検」を一気通貫で扱う C# WinForms (.NET 10) + SQL Server のデスクトップアプリ。

| フォルダ | 内容 |
|---|---|
| `src/CareErp.Core` | ドメイン・データアクセス |
| `src/CareErp.App` | WinForms 画面 |
| `tests/CareErp.Tests` | 単体テスト |
| `shots/` | 画面キャプチャ |

`CareErp.slnx` を Visual Studio で開いてビルドします(publish/・bin/・obj/ はリポジトリに含めません)。
