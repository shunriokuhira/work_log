# 会社 PC でのビルド手順（GitHub からクローンする場合）

GitHub に公開した WorkLog を会社 PC で取得し、ビルドして起動するまでの手順です。
使い方や終了のしかたは [MANUAL.md](MANUAL.md) を見てください。

---

## 0. 事前に確認すること

- [ ] 自作ツールの利用と、GitHub からのソースコード取得が社内ルールで認められているか
      （不安なら情報システム部門に「通信なし・ローカルの CSV に保存するだけの作業記録ツール」と説明して相談する）
- [ ] 会社 PC から `https://github.com` を開けるか（ブラウザで開いてみる）
- [ ] 会社 PC に Git が入っているか（コマンドプロンプトで `git --version` を実行して確認する）

**必要なもの**

| もの | 必要か | 備考 |
|---|---|---|
| Windows 10 / 11 | 必須 | 付属の .NET Framework 4.x の C# コンパイラ（`csc.exe`）でビルドする |
| Git | どちらでも | ない場合は ZIP でダウンロードする（手順 2-B） |
| Visual Studio / .NET SDK | **不要** | |
| GitHub アカウント | **不要** | リポジトリが Public ならログインなしで取得できる |

---

## 1. 私用 PC：GitHub に公開する（初回だけ）

> 会社 PC での作業ではありません。すでに公開済みなら手順 2 へ進んでください。

1. GitHub で「New repository」を押し、次のように作る
   - Repository name：`work_log`
   - **Public**
   - README・.gitignore・license は追加しない（空のリポジトリにする）
2. GitHub の Settings → Emails で「Keep my email addresses private」をオンにし、
   表示される `xxxx+ユーザー名@users.noreply.github.com` を控える（コミットにメールアドレスを載せないため）
3. `work_log` フォルダで PowerShell を開いて次を実行する

   ```powershell
   git init -b main
   git config user.email "xxxx+ユーザー名@users.noreply.github.com"
   git add .
   git status        # bin/ と dist/ が含まれていないことを確認する
   git commit -m "WorkLog 初版"
   git remote add origin https://github.com/shunriokuhira/work_log.git
   git push -u origin main
   ```

> **公開前のチェック**
> - `bin\`（exe と記録データ `bin\data\`）と `dist\` は `.gitignore` で除外されているため push されません。`git status` で念のため確認してください。
> - 社名・案件名など業務の情報をソースやドキュメントに書かないでください。Public なので誰でも見られます。

---

## 2. 会社 PC：ソースコードを取得する

保存先はローカルのフォルダにします（例：`C:\Tools\`）。
**OneDrive と同期されているフォルダ（デスクトップ・ドキュメントなど）は避けてください。** 記録ファイルの書き込みが同期とぶつかることがあります。

### 2-A. Git がある場合（おすすめ）

1. エクスプローラーで保存先のフォルダ（例：`C:\Tools\`）を開く
2. アドレスバーに `cmd` と入力して Enter（コマンドプロンプトが開く）
3. 次を実行する

   ```bat
   git clone https://github.com/shunriokuhira/work_log.git
   cd work_log
   ```

`C:\Tools\work_log\` にソースコードが取得されます。

### 2-B. Git がない場合（ZIP でダウンロード）

1. ブラウザで `https://github.com/shunriokuhira/work_log` を開く
2. 緑の「**Code**」ボタン →「**Download ZIP**」を押す
3. ダウンロードした `work_log-main.zip` を右クリック →「プロパティ」
   → 下の方に「**許可する**」があればチェックして OK（ブロックの解除）
4. zip を右クリック →「すべて展開」で、保存先（例：`C:\Tools\`）に展開する

`C:\Tools\work_log-main\` にソースコードが展開されます（以降の手順の `work_log` はこのフォルダに読み替えてください）。

---

## 3. 会社 PC：ビルドする

1. `work_log` フォルダの **`build.bat` をダブルクリック**する
2. 黒い画面に次の表示が出れば成功

   ```
   Build succeeded: C:\Tools\work_log\bin\WorkLog.exe
   ```

3. `bin\WorkLog.exe` をダブルクリックして起動する
   画面右下のトレイに時計アイコンが出て、**Ctrl + Alt + L** でウィンドウが表示されれば OK です。

### build.bat が実行できない場合

コマンドプロンプトで `work_log` フォルダに移動し、次を実行します（1行です）。

```bat
mkdir bin & %WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe /nologo /target:winexe /codepage:65001 /optimize+ /out:bin\WorkLog.exe /r:System.dll /r:System.Core.dll /r:System.Data.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll src\*.cs
```

---

## 4. 毎朝自動で起動させる（任意）

1. `Win + R` →「`shell:startup`」と入力して Enter
2. 開いたフォルダに、`bin\WorkLog.exe` を **Alt キーを押しながらドラッグ**（ショートカットが作られる）

---

## 5. 更新するとき

**私用 PC**（ソースを修正したら）

```powershell
git add .
git commit -m "修正内容のメモ"
git push
```

**会社 PC**

1. WorkLog を終了する（トレイの時計アイコンを右クリック →「WorkLog を終了」）
2. 最新のソースを取得する
   - Git の場合：`work_log` フォルダで `git pull`
   - ZIP の場合：ZIP をダウンロードし直し、展開した `src\` で古い `src\` を上書きする
3. `build.bat` を実行する

記録（`bin\data\`）は Git の管理外なので、更新しても消えません。

---

## 6. 困ったとき

| 症状 | 原因と対処 |
|---|---|
| `git` が見つからない（`'git' は、内部コマンドまたは外部コマンド…`） | Git が入っていない。手順 2-B（ZIP）で取得する。Git のインストールは社内ルールに従う |
| `git clone` で `Could not resolve host` やタイムアウト | 社内プロキシ経由が必要な場合がある。情シスにプロキシの設定を確認するか、ZIP で取得する |
| `git clone` で `SSL certificate problem` | 社内のセキュリティ製品が通信を検査している場合に起きる。`git config --global http.sslBackend schannel` を実行して再試行する（Windows の証明書ストアを使う設定）。**`http.sslVerify false` で回避しないこと** |
| `git clone` でログインを求められる | リポジトリが Private になっている、または URL が間違っている。**会社 PC で私用の GitHub アカウントにはログインしない**こと。Public にするか URL を確認する |
| `csc.exe not found` | .NET Framework 4.x がない（Windows 10/11 なら通常はある）。情シスに相談 |
| `bin\WorkLog.exe` に書き込めない | WorkLog が起動中。トレイから終了してから再ビルド |
| 日本語が文字化けする | `/codepage:65001` を付けずにビルドした。`build.bat` でビルドし直す |
| ビルドはできたが exe が起動しない・すぐ消える | 会社のポリシー（AppLocker など）で自作 exe の実行が制限されている可能性あり。情シスに相談 |
| Ctrl + Alt + L が効かない | 他のソフトが同じキーを使っている。トレイアイコンから操作するか、`src\MainForm.cs` の `Keys.L` を変えて再ビルド |

---

## 注意（会社 PC で使うとき）

- **会社 PC で私用の GitHub アカウントにログインしない。** Public リポジトリなら clone もダウンロードもログイン不要です。
- 会社 PC から **push しない**。修正は私用 PC で行います（業務の情報が公開リポジトリに混ざるのを防ぐため）。
- WorkLog は通信を一切しません。データは `bin\data\` 以外には書き込みません。
