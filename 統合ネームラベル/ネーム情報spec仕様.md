# ネーム情報（ソース）JSON と spec の仕様

指示書デスクの API（`GET /api/name-source/v1/rows`）および「ネーム情報（ソース）」の JSON 取り込みで扱う JSON の形です。
統合ネームラベルは起動時（または「再読み込み」時）にこの JSON と spec を読み込み、ラベル形式一覧と印字レイアウトを組み立てます。

- このページの例はすべて架空です（サンプル商事・山田 太郎など）。
- 書き出したファイルには本物の顧客名が入ります。リポジトリには入れません（`.gitignore` の `*ネーム情報書き出し*.json`）。
- 文字コードは UTF-8（BOM なし）、改行は CRLF、見やすいように字下げしています。

## 1. ファイル全体

```json
{
  "schemaVersion": 1,
  "exportedAt": "2026-11-30T10:00:00+09:00",
  "app": "togo-name-label",
  "appVersion": "v2026.1130.1000",
  "rows": [ { "kind": "row", "...": "..." }, { "kind": "note", "...": "..." } ]
}
```

| キー | 内容 |
|---|---|
| schemaVersion | ファイル形式の版。今は 1 |
| exportedAt | 書き出した日時（ISO 8601、日本時間 +09:00） |
| app | 常に `togo-name-label` |
| appVersion | タイトルバーに出ている版（例 `v2026.1130.1000`）。ビルド版でないときは空 |
| rows | 行の並び。アプリ内の形式の順番（kind の順）で、各形式の行のすぐ後ろにその形式の補足行が続く |

## 2. 行（rows の1件）

`kind` が `row` なら1つのラベル形式、`note` なら直前の形式の補足（部署名の一覧・役職の一覧）です。
使わない列は空文字です。

| キー | 指示書デスクの列 | row での中身 |
|---|---|---|
| customer | 顧客 | 顧客名 |
| placement | 貼付け部位 | 貼り付け先（例「白衣：左胸」） |
| size | 大きさ | 大 ／ 小 ／ 不明 |
| color | 色 | 決まった色、または「区分で決まる（男性=青、女性=赤）」のような説明 |
| font | フォント | フォント名。上段だけ違うときは「上段: … / 本文: …」 |
| font_size | 文字サイズ | 「上段 14pt、氏名 36pt上限」など。指定がなければ「自動（文字数で決まる）」 |
| bold | 太字 | 太字 ／ 標準（上段と本文で違うときは両方） |
| lines | 列 | 段の組み方（例「2段（上段 定型文字／下段 氏名）」、または「2段（上は部署名と役職、下は氏名）、または1段」） |
| name_rule | 名前 | 「苗字のみ」「カタカナのみ」「番号必須（6桁）」など入力の決まり |
| fixed_text | 定型 | 定型文字（会社名など）。2行あるときは「 / 」でつなぐ |
| band | 段サイズ | 段の高さ（例「上12mm／下12mm」）。指定がなければ空 |
| note | 備考 | 備考、色の案内、印刷保留の理由、「顧客一覧に出さない」 |
| memo | 個人的メモ | 空 |
| assignee | 担当 | 空 |
| name_id | ネームID | 空（アプリはネームIDを持っていないため） |
| form_name | 形式名 | アプリの形式名（例「大ネーム」「小ネーム（帽子）」） |
| dims | 寸法mm | 「80×50」または「50×24」または「100×24（50×24を左右に2枚）」または「100×35（50×35を左右に2枚）」 |
| spec | （新しい列） | 下の 3. の構造。note 行では `{}` |

note 行は `customer`・`form_name`・`note` だけ入ります（例 `"note": "部署: 総務部、製造部"`、`"note": "役職: 課長、主任"`）。

## 3. spec（プログラムが読むための構造）

spec は1形式ぶんの印字・入力の決まりを全部持ちます。次の段階ではアプリがこれを読んでラベルを組み立てます。

```json
"spec": {
  "specVersion": 1,
  "app":    { ... },
  "label":  { ... },
  "text":   { ... },
  "fonts":  { ... },
  "bands":  { ... },
  "input":  { ... },
  "colors": { ... },
  "barcode":{ ... }
}
```

### 3.1 app（アプリ内での識別）

| キー | 型 | 内容 |
|---|---|---|
| kind | 数値 | アプリ内の形式番号（0 始まり）。印字位置調整・タスクの保存と対応するので変えない |
| customerIndex | 数値 | アプリ内の顧客番号 |
| customerReading | 文字 | 顧客検索・並び順に使う読み（無ければ顧客名と同じ） |
| settingsIdentity | 文字 | 印字位置調整を保存するときの鍵。空なら「顧客名｜形式名｜小か｜貼付け部位」で作る |
| sourceRow / previousSourceRow | 数値 | 元の仕分け Excel の行番号（今と前回） |
| hiddenCustomer | 真偽 | 顧客一覧に出さない（契約終了・重複） |
| pending | 文字 | 空でなければ印刷保留。その理由 |

### 3.2 label（ラベルの大きさと描き方）

| キー | 型 | 内容 |
|---|---|---|
| size | 文字 | `small`（50×24mm）／`large`（80×50mm） |
| unknownSize | 真偽 | 大きさ不明（画面の案内だけ変わる） |
| widthMm / heightMm | 数値 | 画面上の縦横（mm） |
| rotatePrint | 真偽 | 印刷時に 90° 回す（大ネームは原則 true） |
| renderer | 文字 | `catalog`（下の layout で描く）／`legacy-0`〜`legacy-3`（旧形式。固定座標で描く） |
| layout | 文字 | 段の組み方の種類（下の表） |

layout の種類（アプリに組み込みの描き方。データでは種類を選び、細かい値は他の欄で決める）:

| layout | 描き方 |
|---|---|
| Name | 1段（氏名） |
| BigName | 大きな名前を1行（200×100mm・TSC TTP-247 用。大きさ・プリンターはアプリ内で固定。フォントはネーム情報の「フォント」列。空なら MS ゴシック。半角カタカナは150ptで1行。かっこ付きは1行。半角スペースで区切って間を 20mm あける。長い名前は文字数で小さくする） |
| DeptNamePair | 部署・氏名2段（左右50×24）。用紙 100×24mm（TSC TTP-247）に 50×24mm を左右に2枚。左、右、次の用紙の順に埋める。奇数で終わったら右は白紙。ＭＳ ゴシック・画面の『太字』チェックで切り替え（最初は太字）・横幅の圧縮なし。書体・大きさ・位置・プリンターはアプリの中で固定する。 |
| DeptNamePair35 | 部署・氏名2段（左右50×35）。用紙 100×35mm（TSC TTP-247）に 50×35mm を左右に2枚。左、右、次の用紙の順に埋める。奇数で終わったら右は白紙。入力・覚える一覧・タスク不可は DeptNamePair と同じ。ＭＳ ゴシック・画面の『太字』チェックで切り替え（最初は太字）。1行が 46mm を超えるときは、文字の高さを変えずに横だけ縮める。書体・大きさ・位置・プリンターはアプリの中で固定する。 |
| Surname | 1段（苗字） |
| HeadingName | 2段（上段 定型文字／下段 氏名） |
| NumberName | 2段（上段 番号／下段 氏名） |
| CompanyCodeName | 2段（上段 定型文字＋3欄番号／下段 氏名） |
| CohortName | 2段（上段 番号／下段 期生の丸数字＋氏名） |
| PrefixName | 1段（番号の丸数字＋氏名） |
| SplitNumber / SplitCode | 左右に同じ番号／記号 |
| NumberOnly / SizeNumber | 1段（番号）／1段（サイズ＋番号） |
| DeptOnly / DeptName / DeptNumberName | 部署のみ／部署＋氏名／部署・番号＋氏名 |
| DeptRoleName / DeptFurigana | 3段（部署・役職・氏名）／3段（部署＋役職・ふりがな・氏名） |
| OptionalHeading / RoleName | 上段が空なら1段になる2段 |
| StarRoman | ☆の数・氏名・下段文字 |
| RepeatName / NameParts | 同じ氏名を上下に／氏名を上下に分ける |
| InitialName / InitialMixed / MixedName | 氏名＋1文字／大きい1文字／指定部分だけ大きく |
| FreeText | 自由文字 |
| Fixed / FixedSingle | 定型文字だけ（2段／1段） |
| Blank | 無地（印字なし） |
| Legacy / QR / Unavailable | 旧形式（固定座標）／旧形式（QR）／旧形式（印字対象外） |

### 3.3 text（印字・画面に出す文字）

| キー | 型 | 内容 |
|---|---|---|
| format | 文字 | 形式名 |
| placement | 文字 | 貼り付け先 |
| heading | 文字 | 定型文字（会社名・固定文字）。2行のときは改行 `\n` で区切る |
| headingLines | 文字の配列 | heading を行ごとに分けたもの |
| note | 文字 | 画面の注記 |
| colorGuide | 文字 | 色の案内 |
| inputCaption | 文字 | 氏名欄の見出しを変えるとき |
| numberPrefix | 文字 | 番号の前に付ける文字 |
| samplePerson | 文字 | 完成見本だけに使う名前（空なら標準の見本名） |
| garmentSummary | 文字 | 複数形式の顧客で画面に出す「白衣：大ネーム　帽子：小ネーム」のまとめ |
| showNoteBand | 真偽 | 画面の注記の帯（note・colorGuide）を出すか |

### 3.4 fonts（フォントと文字サイズ）

| キー | 型 | 内容 |
|---|---|---|
| family | 文字 | 本文（氏名など）のフォント |
| headerFamily | 文字 | 上段だけ別フォントのとき（空なら family） |
| forceBold | 真偽 | この形式だけ太字にする |
| bodyBold / headerBold | 真偽 | 実際に太字で描くか（フォント名による自動の太字も含めた結果） |
| maximumPt | 数値 | 氏名の文字サイズ上限（0 なら文字数で自動） |
| headingPt | 数値 | 上段の文字サイズ（0 なら既定） |
| strictFont | 真偽 | 縮小しない固定サイズ（収まらないときは印刷前に直してもらう） |
| surnameSizing | 真偽 | 2文字80pt・3文字64pt・4文字以上 maximumPt（無ければ48pt） |
| defaultHeadingPt / defaultRolePt | 数値 | 画面の pt 欄の初期値（上段／役職） |
| ptControls | オブジェクト | 画面に pt 欄を出す欄（header・role・person・number・lowerName が真偽） |

文字数で決まる自動サイズ（空白を除き4文字以下 小26/大48pt、5文字 小24/大38pt、6文字以上 小20/大30pt）と、枠に収まるまでの縮小は全形式共通なので spec には持たせません。

### 3.5 bands（段の高さと揃え）

| キー | 型 | 内容 |
|---|---|---|
| upperMm / middleMm / lowerMm | 数値 | 段の高さ mm（0 なら layout の既定） |
| upperLineAlign / middleLineAlign / lowerLineAlign | 文字 | 段の中での上下揃え `near`（上）／`center`／`far`（下） |
| upperAlign / middleAlign / lowerAlign | 文字 | 左右揃え `near`（左）／`center`／`far`（右） |
| indentUpper | 真偽 | 上段を左寄せ（upperAlign が near になる） |
| middleNudgeMm | 数値 | 中段を右へずらす量 mm |

### 3.6 input（入力欄と決まり）

| キー | 型 | 内容 |
|---|---|---|
| needsName / needsNumber | 真偽 | 氏名欄・番号欄を使うか |
| personMaxLength / numberMaxLength | 数値 | 入力できる最大文字数 |
| numberLength | 数値 | 番号の桁数（0 なら自由） |
| optionalNumber | 真偽 | 番号は空でもよい（空なら番号行なし） |
| nameOnlyOption | 真偽 | 「名前のみ」チェックを出す |
| surnameOnly | 真偽 | 最初の空白より前（苗字）だけ印字 |
| spaceSurname | 真偽 | 2文字の名前の間に空白 |
| spaceFurigana | 真偽 | ふりがなを1文字ずつ空白で区切る |
| katakanaOnly | 真偽 | カタカナだけ受け付ける |
| separateNameLines | 真偽 | 上段・下段を別欄で入力（上段必須、下段が空なら上段だけ1段） |
| reading | 文字 | 入力する文字の種類（`ひらがな`・`カタカナ`・`ローマ字`・`半角カタカナ`・空） |
| halfWidthKana | 真偽 | 半角カナに変えて印字 |
| departments | 文字の配列／null | 部署の選択肢（アプリ内で形式番号ごとに決めているものも含めた結果） |
| departmentsCatalogField | 文字の配列／null | 部署の選択肢のうちカタログに直接書いてあるもの |
| departmentFreeInput | 真偽 | 一覧にない部署を直接入力できる |
| titles | 文字の配列／null | 任意の役職の選択肢 |
| legacyDigitsChoice | 数値の配列 | 旧形式（legacy-0/1）の番号桁数の選択肢 [4, 5] |

### 3.7 colors（ラベル色）

| キー | 型 | 内容 |
|---|---|---|
| fixedColor | 文字 | 決まった色（空なら区分などで決まる） |
| white | 真偽 | 白ラベル |
| defaultColor | 文字 | 何も選ばないときの色表示 |
| colorCaption | 文字 | 区分の見出し（例「性別」「区分」「部署」） |
| groups / colors | 文字の配列 | 区分と色の対応（同じ順番） |
| groupAffectsPrint | 真偽 | 区分の値が印字にも出る（サイズ・期生・部署） |
| cohortColors | 文字の配列／null | 期生ごとの色（1期から順） |
| clientColorChoices | 文字の配列／null | 先方指定の手入力色の選択肢 |
| manualLabelColor / manualColors | 真偽／配列 | 部署なしで色を手で選ぶ形式と、その選択肢 |
| colorFromDepartment | 真偽 | 部署で色が決まる |
| colorDepartments / departmentColors | 文字の配列 | SizeNumber の形式だけ。サイズと色の対応表 |

### 3.8 barcode（バーコード）

| キー | 型 | 内容 |
|---|---|---|
| type | 文字 | `none` ／ `QR` ／ `Code39` |
| unit | 文字 | 座標の単位（`1/100inch`） |
| x / y / width / height | 数値 | 位置と大きさ。x が `centerOnNumber` なら番号の横中央に合わせる |
| content | 文字 | 中身（`number`＝番号欄） |

## 4. 例（架空）

```json
{
  "kind": "row",
  "customer": "サンプル商事",
  "placement": "白衣：左胸",
  "size": "大",
  "color": "性別で決まる（男性=青、女性=赤）",
  "font": "HG丸ｺﾞｼｯｸM-PRO",
  "font_size": "上段 14pt",
  "bold": "標準",
  "lines": "2段（上段 定型文字／下段 氏名）",
  "name_rule": "",
  "fixed_text": "サンプル商事",
  "band": "上12mm／下12mm",
  "note": "",
  "memo": "",
  "assignee": "",
  "name_id": "",
  "form_name": "大ネーム",
  "dims": "80×50",
  "spec": {
    "specVersion": 1,
    "app": { "kind": 999, "customerIndex": 999, "customerReading": "さんぷるしょうじ", "settingsIdentity": "", "sourceRow": 1, "previousSourceRow": 0, "hiddenCustomer": false, "pending": "" },
    "label": { "size": "large", "unknownSize": false, "widthMm": 80, "heightMm": 50, "rotatePrint": true, "renderer": "catalog", "layout": "HeadingName" },
    "text": { "format": "大ネーム", "placement": "白衣：左胸", "heading": "サンプル商事", "headingLines": ["サンプル商事"], "note": "", "colorGuide": "", "inputCaption": "", "numberPrefix": "", "samplePerson": "", "garmentSummary": "", "showNoteBand": true },
    "fonts": { "family": "HG丸ｺﾞｼｯｸM-PRO", "headerFamily": "", "forceBold": false, "bodyBold": false, "headerBold": false, "maximumPt": 0, "headingPt": 14, "strictFont": false, "surnameSizing": false, "defaultHeadingPt": 14, "defaultRolePt": 14,
               "ptControls": { "header": true, "role": false, "person": true, "number": false, "lowerName": false } },
    "bands": { "upperMm": 12, "middleMm": 0, "lowerMm": 12, "upperLineAlign": "center", "middleLineAlign": "center", "lowerLineAlign": "center", "upperAlign": "center", "middleAlign": "center", "lowerAlign": "center", "indentUpper": false, "middleNudgeMm": 0 },
    "input": { "needsName": true, "needsNumber": false, "personMaxLength": 20, "numberMaxLength": 10, "numberLength": 0, "optionalNumber": false, "nameOnlyOption": false, "surnameOnly": false, "spaceSurname": false, "spaceFurigana": false, "katakanaOnly": false, "separateNameLines": false, "reading": "", "halfWidthKana": false, "departments": null, "departmentsCatalogField": null, "departmentFreeInput": false, "titles": null },
    "colors": { "fixedColor": "", "white": false, "defaultColor": "未指定", "colorCaption": "性別", "groups": ["男性", "女性"], "colors": ["青", "赤"], "groupAffectsPrint": false, "cohortColors": null, "clientColorChoices": null, "manualLabelColor": false, "manualColors": null, "colorFromDepartment": false },
    "barcode": { "type": "none" }
  }
}
```

補足行の例:

```json
{ "kind": "note", "customer": "サンプル商事", "placement": "", "size": "", "color": "", "font": "", "font_size": "", "bold": "", "lines": "", "name_rule": "", "fixed_text": "", "band": "", "note": "部署: 総務部、製造部", "memo": "", "assignee": "", "name_id": "", "form_name": "大ネーム", "dims": "", "spec": {} }
```

## 5. データにしきれず、アプリ側に残る決まり

次の段階でも、これらはアプリの中（プログラム）に残します。spec はどれを使うかを選ぶだけです。

- layout ごとの描き方（段の位置・既定の高さ・文字の組み立て）。種類は layout で選ぶ。
- 文字数で決まる自動サイズと、枠に収まるまでの縮小のしかた（全形式共通）。
- 旧形式（renderer が legacy-0〜3）の固定座標の描き方と、その入力欄の見出し・桁数。
- フォント名から太字を自動で決める決まり（結果は bodyBold / headerBold に出す）。
- 入力の確認（期生 1〜999、丸数字 1〜50、☆ 0〜99、記号「英字-数字」、サイズ「3L」以上の形、3欄番号の分け方など）。
- 一部の形式で番号で決めている例外（部署の選択肢・色の既定・注記を出さない・氏名欄の文字数など）。書き出しではアプリが計算した結果を spec に入れているので、値としては残ります。
- 形式名から画面用の短い名前を作る決まり、顧客名の変更に合わせた保存データの読み替え。
- 大名前ラベル（layout が `BigName`）。文字の大きさ・用紙・プリンター・印刷の向きはアプリの中で固定する。フォントはネーム情報の「フォント」列（空なら MS ゴシック）。spec の fonts.family が入っているときは、そちらを優先する。半角カタカナが1文字でも入るときは、スペースを残して 150pt で1行に置く。かっこ付きはスペースを除き、全角のかっこを半角にして1行に置く（文字数はかっことスペースを除き、3文字以下は 194pt、4文字は 167pt、5文字以上は 130pt）。半角スペースだけがあるときは、スペースのところで分けて印字せず、かたまりの間を 20mm あけて全体を中央に置く。スペースもかっこもないときは、1文字は 264pt の太字、漢字などの2文字は左右に均等、カタカナだけの2文字と3・4文字は 225.5pt、5文字は 180pt、6文字は 150pt、7文字以上は 130pt。198.1mm を超えるときは横だけ縮める。
- 部署・氏名2段（layout が `DeptNamePair`）。用紙 100×24mm に 50×24mm を左右2枚。上段の縦の中心は上から 5.5mm、下段は 16mm、1段は 12mm。部署名と役職の間は 3.3mm、氏名のかたまりの間は 5mm。上段は 2〜6字 19.5pt、7字 17.5pt、8字 16.5pt、9字 15.5pt、10字以上は 15.5pt から小さくする。下段は 2字 36.5pt、3〜4字 34pt、5字 29.5pt、6字 30.5pt、7字 29pt、8字 25pt、9字以上は 25pt から小さくする。1段は 4字まで 46pt、5字以上は 37.5pt から小さくする。48mm を超えるときは文字の大きさと間を同じ割合で小さくし、横幅は縮めない。
- 部署・氏名2段（左右50×35）（layout が `DeptNamePair35`）。用紙 100×35mm に 50×35mm を左右2枚。上段の縦の中心は上から 9.7mm、下段は 24.4mm、1段は 17.5mm。部署名と役職の間は 3.3mm。氏名のかたまりの間は、合計4字以下なら 7mm、5字以上なら 3mm。上段は 1〜2字 31pt、3〜4字 27pt、5字以上 26pt。下段は 1〜4字 44.5pt、5字以上 37pt。1段は 4字まで 45pt、5字以上 42.5pt。1行が 46mm を超えるときは、文字の大きさは変えず、間も含めて横だけ縮めて 46mm に収める。
