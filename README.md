# Dynamics 365 調査結果ビューアー（WinForms）

`dynamics365-spec-sheets` の調査成果物（技術仕様書・パラメータシート・出典一覧表の 6 冊）を
読み込んで、1 つの画面で確認するための Windows フォームアプリケーションです。

成果物 HTML をそのまま読み込むため、HTML を更新すれば F5（再読み込み）で内容が入れ替わります。
アプリ側に調査結果のコピーは持っていません。

## 起動

```
start-viewer.cmd
```

または

```
dotnet run --project src\D365SpecViewer.App
```

デスクトップのショートカット「Dynamics 365 調査結果ビューアー」からも起動できます
（Release ビルドの EXE を直接指しています）。アイコンは `src/D365SpecViewer.App/app.ico` を
`ApplicationIcon` として EXE に埋め込み、同じものを埋め込みリソースとしてフォームにも設定しています。

成果物フォルダーは次の順で自動的に探します。見つからない場合は
［ファイル］＞［成果物フォルダーを開く］で指定してください。

1. 起動引数（第 1 引数）
2. 前回読み込んだフォルダー（`%APPDATA%\D365SpecViewer\settings.json`）
3. 実行ファイルの隣の `spec-data`
4. 上位 8 階層までを遡って見つかる `dynamics365-spec-sheets`
5. `%USERPROFILE%\Desktop\Calude\dynamics365-spec-sheets`

## 画面

| タブ | 内容 |
| --- | --- |
| ホーム | 章数・パラメータ件数・出典件数・要確認件数の集計、成果物ファイル一覧（ダブルクリックで Word／Excel／HTML を開く）、各技術仕様書の冒頭方針 |
| 技術仕様書 | 左の章ツリー（節まで展開）＋本文。表・箇条書き・注意喚起ボックスを HTML と同じ体裁で描画 |
| パラメータ | 728 項目を文書・区分・キーワード・未確認で絞り込み。行を選ぶと値／備考の全文と、根拠になった出典を表示 |
| 出典 | 69 件の出典。ダブルクリックで既定のブラウザーを開く。［URL 疎通確認］で到達可否をまとめて確認 |
| 要確認事項 | 未確認 4 項目と、本文中の注意喚起（重要 19・注意 17・補足）。該当箇所へジャンプ可能 |
| 横断検索 | 本文・表・注意喚起・パラメータ・出典を空白区切りの AND 検索。行のダブルクリックで該当タブへ移動 |

キーボード: `Ctrl+O` フォルダー選択 ／ `F5` 再読み込み ／ `Ctrl+1`〜`Ctrl+6` タブ切り替え。
各一覧は CSV 出力（Excel で開けるよう BOM 付き UTF-8）に対応しています。

## 構成

| プロジェクト | 対象 | 役割 |
| --- | --- | --- |
| `src/D365SpecViewer.Core` | net10.0 | HTML トークナイザー・パーサー、モデル、ワークスペース読み込み、検索 |
| `src/D365SpecViewer.App` | net10.0-windows | WinForms 画面と RTF 描画 |
| `tests/D365SpecViewer.Tests` | net10.0 | 実際の成果物 HTML に対する検証（29 件） |

外部パッケージは使っていません（HTML 解析・RTF 生成とも自作）。

## テスト

```
dotnet test D365SpecViewer.slnx
```

テストは実物の成果物 HTML を読み、章数（24／18）・表の数（54／36）・パラメータ件数
（438／290＝728）・区分ごとの宣言件数・出典件数（41／28）・出典番号の連番・
パラメータの出典番号がすべて出典一覧に存在すること・未確認 4 件・注意喚起 19／17 件などを確認します。
成果物フォルダーは環境変数 `D365_SPEC_FOLDER` でも指定できます。

## 画面キャプチャ

`docs/screenshots/` に全 6 タブのキャプチャを置いています。

## 実装上の注意点

- `SplitContainer.SplitterDistance` は生成直後の既定サイズ（150×150）のままだと代入自体が
  例外になるため、`UiHelper.ApplySplitRatio` で最初の `SizeChanged` に割合で適用しています。
- `LibraryImport` は `AllowUnsafeBlocks` を要求するので、`SendMessage` は `DllImport` にしています。
- 本文の描画幅は `Dock=Top` の実測値（`host.ClientSize.Width - Padding`）を使います。
  呼び出し側の見積もりより狭いと、表の右側に地の色が帯状に残ります。
