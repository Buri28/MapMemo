マップごとにローカルメモを残すMODです。  
マップの特徴や課題を残して、再度プレイする時などに確認ができます。  

<img width="50%" height="50%" alt="image" src="https://github.com/user-attachments/assets/e022f62c-b296-4dbb-aee9-f0455bb3b6f6" />

更新日時が表示されるため、メモを残した日時も確認できます。  
設定が有効の場合、マップのBSRとRatingが表示されます。【v1.1】

<sup>$\color{green}{\text{※BSRとRatingはBeatSaverから最後にデータ取得したときのものが表示されます。}}$</sup>

<img width="50%" height="50%" alt="image" src="https://github.com/user-attachments/assets/9f549ec2-9286-4079-b6c4-b9a20e58211c" />

辞書ファイルや入力履歴から入力候補が表示されます。  

<img width="50%" height="50%" alt="image" src="https://github.com/user-attachments/assets/9e0a38a0-7945-4e42-a541-5822f1548433" />

「🛈」タブには、BeatSaverのマップ説明文などが表示されます。【v1.1】

## インストール

[Releases](https://github.com/Buri28/MapMemo/releases/latest)から、使用中のBeat Saberのバージョンに合うZIPをダウンロードします。\
ZIP内の「Plugins」と「Docs」をBeat Saberのインストール先に展開し、ゲームを起動します。

## 操作方法

### マップ選択画面

ペンアイコンを押すとメモ編集画面が開きます。\
初期位置はジャケットの右下です。

<img width="30%" height="30%" alt="image" src="https://github.com/user-attachments/assets/44d48c05-91ae-4b53-be06-9dd8624034a6" />

v1.4.0から、ペンアイコンを鉛筆のデザインに変更しました。\
メモがあるときはペンアイコンが塗りつぶされ、メモがないときは輪郭だけが表示されます。\
ペンアイコンにカーソルを合わせると、ツールチップでメモの内容を確認できます。

<img width="30%" height="30%" alt="image" src="https://github.com/user-attachments/assets/f0771c7d-d2e1-470b-ba10-b168d9d4a05f" />

#### ScoreSaberのリウェイト履歴【v1.4】

ペンアイコンの左上の★は、リウェイト履歴があることを示します。\
右下の矢印は選択中の難易度の直近の変化を示します。赤い上矢印は★の上昇、青い下矢印は低下です。

<img width="48%" alt="メモあり・★上昇" src="./docs/images/v1.4/pen-up.png" /> <img width="48%" alt="メモなし・★下降" src="./docs/images/v1.4/pen-down.png" />

ペンアイコンにカーソルを合わせると、難易度ごとに★の推移が表示されます。\
選択中の難易度は太字で表示されます。メモを作成する前でも確認できます。

<img width="70%" alt="選択中のExpert+を太字で表示したリウェイト履歴（動作確認用の表示例）" src="./docs/images/v1.4/history.png" />

履歴はメニューの表示中にScoreSaber Wikiから取得し、`UserData/MapMemo/#scoresaber_reweights.json` に保存します。\
現在の★はScoreSaberから取得します。初回は履歴が表示されるまで時間がかかる場合があります。

### メモ編集画面

  編集したメモは「Save」で保存し、「Close」で画面を閉じます。  

- 仕様
  - 「Save」を押したあとも編集を続けられます。  
  - 内容を空にして「Save」を押すと、メモが削除されます。  
  - メモは既定で10行まで入力できます。「Memo Max Lines」で5～30行に変更できます。
  - ツールチップにはメモの改行が反映され、表示上限を超えた部分は「…」で省略されます。
- 「A」タブ  
    英字、数字、記号が入力できます。  
    <img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/ef2d3ae8-71b4-4854-a961-d0e2a430a86f" />

- 「あ/ア」タブ  
    ひらがな、カタカナが入力できます。  
    <img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/b9a90605-94ef-456b-8d1b-fa71545eabfa" />

- 「🙂」タブ  
    絵文字が入力できます。  
    絵文字1字を入力すると入力候補に関連する絵文字が表示されます。  
    <img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/fa83e474-f3a1-486e-8464-261276546684" />

- 「Quick」タブ【v1.4】\
  難易度名や記号をボタンで入力できます。\
  「PPv2.9」「PPv3」で各難易度の★を、「Reweight history」で★の推移を挿入できます。\
  データが取得できていない項目は選択できません。\
  「Prev line」「Next line」で前後の行末に移動できます。

  <img width="70%" alt="Quickタブでリウェイト履歴を入力した例（動作確認用の数値）" src="./docs/images/v1.4/quick.png" />

- 「🛈」タブ【v1.1】  
    BeatSaverのマップ情報(説明文、パブリッシュ日、Rating)が表示されます。  
    「GET LATEST」ボタンを押すとBeatSaverから最新情報を取得します。\
    説明文は自動翻訳できます（既定はオフ）。詳しくは[譜面説明の翻訳](#譜面説明の翻訳)を参照してください。【v1.3】  
     <sup>$\color{green}{\text{※BSRとRatingはBeatSaverから最後にデータ取得したときのものが表示されます。(設定画面のBeatSaver Access Modeを参照)}}$</sup>
    <img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/9e0a38a0-7945-4e42-a541-5822f1548433" />

- ImageCoverExpanderと一緒に使う場合【v1.3】  
    カバー画像が詳細画面全体に広がっているときは、カバーの左上の角に「i」の印が表示され、その印にカーソルを当てたときだけカバー画像のツールチップ（BeatSaverの説明文）が表示されます。  
    明るいカバーでも読めるよう、お気に入り（♡）と譜面情報（NPS・ノーツ数など）の後ろに暗い下地を表示します（「Show description in cover hover hint」が有効のときだけ）。  

### 設定画面

表示や入力履歴を設定できます。\
括弧内はゲーム内の設定名です。

  <sup>$\color{green}{\text{※メモ編集画面の入力候補には、辞書ファイルの候補より上に入力履歴の候補が新しい順に表示されます。}}$</sup>

v1.4.1から、設定画面の先頭にある「[Icons]」でペンアイコンの大きさと位置を調整できます。変更はその場で反映されます。100%はv1.4.1の標準サイズで、v1.4.0より小さくなります。

  <img width="50%" alt="Map Memo の設定画面に表示された Translation Engine と TinyHonyakuRouter の導入ボタン" src="./docs/images/v1.3/settings-translation-engine.png" />

  <img width="50%" alt="Map Memo の設定画面で Translation Language に Japanese を選んだ例" src="./docs/images/v1.3/settings-translation-language.png" />

| 項目 | 説明 |
| ------------ | -------------------------- |
| アイコンの大きさ（Icon Size） | ペンアイコンと★・矢印の大きさを50～150%の範囲で5%ずつ調整できます（既定は100%）。イベント専用アイコンの大きさは変わりません。 |
| アイコンの大きさをリセット（Reset Icon Size） | 位置を変えずに大きさだけを100%に戻します。 |
| ペンアイコンの横位置（Pen Horizontal Position） | −30～50（既定は0）。値を大きくすると右に移動します。 |
| ペンアイコンの縦位置（Pen Vertical Position） | −36～16（既定は0）。値を大きくすると上に移動します。 |
| ペンアイコンの位置をリセット（Reset Pen Position） | 横位置と縦位置を両方とも0に戻します。 |
| BSRの表示（Show BSR in Tooltip） | ツールチップにマップのBSR(※)を表示します。(デフォルト値:有効) 【v1.1】 |
| 評価の表示（Show Rating in Tooltip） | ツールチップにマップのRating(※)を表示します。(デフォルト値:有効) 【v1.1】 |
| リウェイト履歴（Show Reweight History in Tooltip） | 難易度ごとの★の推移を表示します（既定は有効）。オフにしてもデータの取得とペンアイコンの★・矢印の表示は続きます。 |
| メモの表示文字数（Tooltip Max Chars） | ツールチップに表示するメモの上限です。全角換算で20～170文字（既定は85文字）。 |
| メモの表示行数（Tooltip Max Lines） | ツールチップに表示するメモの上限です。3～10行（既定は5行）。 |
| メモの入力行数（Memo Max Lines） | 入力できる行数の上限です。5～30行（既定は10行）。 |
| カバー画像に説明文を表示（Show description in cover hover hint） | カバー画像にカーソルを当てたときに、BeatSaverの説明文をツールチップで表示します。(デフォルト値:有効) |
| 説明文の最大文字数（Cover Hint Max Chars） | カバー画像のツールチップに表示する説明文の最大文字数です。超えた分は「…」で省略します。20～500(デフォルト値:200) |
| イベント表示（Enable Event Mode） | ハロウィン(10/31)・エイプリルフール(4/1)・クリスマス(12/24、12/25)・お正月(1/1～1/3)に ？？？ (デフォルト値:有効) |
| 空のメモを自動作成（Auto Create Empty Memo After Play） | プレイ後に空のメモを作成します。BeatSaverの情報を取得できなかったとき(オフラインなど)は、BSRなしで作成します。(デフォルト値:無効) 【v1.1】 |
| BeatSaverの取得タイミング（BeatSaver Access Mode） | 手動（Manual）は「GET LATEST」を押したときに取得します。<br>半自動（Semi-Auto、既定）は、手動更新・メモ編集画面の初回表示・プレイ終了時に取得します。自動翻訳がオンの場合は、情報が未取得のマップを選んだときにも取得します。<br>自動（Auto）は、手動更新・メモ編集画面の初回表示・プレイ終了・マップ選択時に取得します。 |
| 翻訳エンジン（Translation Engine） | TinyHonyakuRouter、Ollama、MTranServerから選びます（既定はTinyHonyakuRouter）。 |
| 翻訳先（Translation Language） | 説明文を翻訳する言語を選びます。 |
| 入力履歴の保存件数（Max History Count） | 履歴ファイルに保存する件数を設定します。0～5000(デフォルト値:1000) |
| 入力候補に出す履歴の件数（History Show Count） | 入力候補に表示する件数を設定します。0～10(デフォルト値:3) |
| 入力履歴を削除（CLEAR HISTORY） | 履歴ファイルを削除し、入力履歴をクリアします。 |

<sup>$\color{green}{\text{※BSRとRatingはBeatSaverから最後にデータ取得したときのものが表示されます。}}$</sup>

### メモファイル形式

bsrCode、beatSaverUrl、autoCreateEmptyMemoを追加しています。【v1.1】  
読み込めない(壊れた)メモファイル・設定ファイル(#settings.json)・BeatSaverのキャッシュ(#beatsaver_cache.json)は、「元のファイル名.corrupt-日時.bak」に名前を変えて残します。設定ファイルが読めないときは既定値で起動します。【v1.3】  
<img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/676a0db7-a2a8-4f94-89fc-9d6f47bc8f34" />

## カスタマイズ

### 辞書ファイルをカスタマイズ

  `<BeatSaber>\UserData\MapMemo`フォルダの`#dictionary.txt`を編集することで入力候補に表示される単語を追加/変更できます。

### キーバインディングをカスタマイズ

 `<BeatSaber>\UserData\MapMemo`フォルダの`#key_bindings.json`を編集することでキーバインドを変更できます。\
 (文字や絵文字の追加も可能です)

- 「A」タブのキーのバインド
  - keyNo:1～72 (type:Literal)  
     並び順:左上から右
- 「あ/ア」タブのキーバインド
  - keyNo:101～175 (type:Literal)  
     並び順:右上から下  
- 「🙂」タブのキーバインド  
   絵文字の範囲を文字コードで複数設定することで絵文字が入力候補に表示されます。
  - keyNo:1～64 (type:Emoji)  
     並び順:左上から右  
     <sup>$\color{green}{\text{※比較的新しい絵文字は使用できません。(ゲーム画面で?と表示されます)}}$</sup>
  - デフォルトで表示される全絵文字一覧はこちら  
     [全絵文字リスト(v1.0.0)](https://github.com/Buri28/MapMemo/blob/v1.2.0/docs/all_emoji_list_v1.0.0.txt)  
     <sup>$\color{green}{\text{※ゲーム画面ではフォントが異なるため表示は異なります。}}$</sup>

## 譜面説明の翻訳

既定の翻訳エンジンは、自作の翻訳ツール TinyHonyakuRouter（THR）です。\
メモ編集画面の「🛈」タブで自動翻訳（Auto Translate）をオンにすると、譜面説明をこの PC 上で自動翻訳します。\
訳文は「🛈」タブとカバー画像のツールチップに表示されます。

<img width="50%" alt="「🛈」タブに日本語の訳文を表示した例" src="./docs/images/v1.3/translation.png" />

THR が未導入の状態で自動翻訳をオンにすると、「🛈」タブに「Install TinyHonyakuRouter」が表示されます。\
このボタンからゲーム内で配布元と容量を確認し、Windows 版を導入できます。

<img width="50%" alt="THR が未導入のときに「🛈」タブに表示される Install TinyHonyakuRouter ボタン" src="./docs/images/v1.3/translation-install.png" />

### TinyHonyakuRouter

**Chrome・Edgeのブラウザー翻訳とLibreTranslateのモデル取得【v1.4】**

譜面説明の翻訳に必要なモデルがない場合は、ゲーム内の「Download a translation model」で候補を選び、「Download」を押します。\
取得が完了すると、選択したエンジンで譜面説明を翻訳します。

設定画面の「Check TinyHonyakuRouter model」からも、取得できるモデルを確認できます。\
LibreTranslateのモデルをゲーム内から追加できるのは、TinyHonyakuRouterが管理するLibreTranslateを使用している場合です。

- MapMemo では英語と日本語の翻訳に対応します。設定の「Translation Language」で翻訳先を選びます。
- 導入済みの THR が停止しているときは、「Start TinyHonyakuRouter」から起動できます。
- 翻訳モデルが必要なときは、「Download Model」から配布元と容量を確認してダウンロードできます。
- 翻訳できないときは原文が表示されます。
- 以前の Managed MTranServer を選んでいた場合は、翻訳エンジンの設定が THR に移行します。

### ほかの翻訳アプリ

- MTranServer や Ollama を起動している場合は、設定の「Translation Engine」で切り替えられます。
- MTranServer の接続先は `http://127.0.0.1:8989` です。モデルは接続先のサーバーが管理します。
- Ollama の接続先は `http://127.0.0.1:11434` です。翻訳元は「Ollama Source Language」で選びます。モデルが必要な場合は、「🛈」タブの「Review Download」から取得内容を確認できます。

## 謝辞・参考文献

入力候補に表示される辞書ファイルの作成にあたり  
hibitさんの[ビーセイゆるふわ用語集](https://docs.google.com/document/d/1Zl8jh0djB80o3tbTmGR1MF9gV9pkYPfxqTC4IuRQmd0/edit?tab=t.0#heading=h.i3l4hzm490vv)を参考にさせていただきました🙇‍♂️
