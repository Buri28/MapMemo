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
Pluginsフォルダに「MapMemo.dll」を格納してBeatSaberを起動します。

## 操作方法
### マップ選択画面
  ジャケットの右下のペンマークのアイコンを押すことでメモ編集画面が開きます。

  <img width="30%" height="30%" alt="image" src="https://github.com/user-attachments/assets/44d48c05-91ae-4b53-be06-9dd8624034a6" />  
  メモがある場合、ツールチップでメモの内容を確認できます。(ペンマークのアイコンが変わります)  
  <img width="30%" height="30%" alt="image" src="https://github.com/user-attachments/assets/f0771c7d-d2e1-470b-ba10-b168d9d4a05f" />
  
### メモ編集画面
  編集したメモは「Save」で保存し、「Close」で画面を閉じます。  
  - 仕様
    - 「Save」を押したあとも編集を続けられます。  
    - 内容を空にして「Save」を押すと、メモが削除されます。  
    - メモは5～6行まで入力できますが、ツールチップの表示では改行はスペースになります。  
      【v1.1 3行から変更、スクロール対応】    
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

  - 「🛈」タブ【v1.1】  
    BeatSaverのマップ情報(説明文、パブリッシュ日、Rating)が表示されます。  
    「GET LATEST」ボタンを押すとBeatSaverから最新情報を取得します。    
    説明文は自動翻訳できます（既定はオフ）。詳しくは[譜面説明の翻訳](#譜面説明の翻訳)を参照してください。【v1.3】  
     <sup>$\color{green}{\text{※BSRとRatingはBeatSaverから最後にデータ取得したときのものが表示されます。(設定画面のBeatSaver Access Modeを参照)}}$</sup>  
    <img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/9e0a38a0-7945-4e42-a541-5822f1548433" />  

  - ImageCoverExpanderと一緒に使う場合【v1.3】  
    カバー画像が詳細画面全体に広がっているときは、カバーの左上の角に「i」の印が表示され、その印にカーソルを当てたときだけカバー画像のツールチップ（BeatSaverの説明文）が表示されます。  
    明るいカバーでも読めるよう、お気に入り（♡）と譜面情報（NPS・ノーツ数など）の後ろに暗い下地を表示します（「Show description in cover hover hint」が有効のときだけ）。  

### 設定画面  
  表示や入力履歴を設定できます。括弧内はゲーム内の設定名です。  
  <sup>$\color{green}{\text{※メモ編集画面の入力候補には、辞書ファイルの候補より上に入力履歴の候補が新しい順に表示されます。}}$</sup>  
  <img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/de0fb5a1-2890-4904-b891-b1a60e3f1dcc" />
  <img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/72113253-6ec6-47a9-a306-4226d604bd51" />
| 項目       | 説明                     | 
|------------|--------------------------|
| BSRの表示（Show BSR in Tooltip） | ツールチップにマップのBSR(※)を表示します。(デフォルト値:有効) 【v1.1】 |
| 評価の表示（Show Rating in Tooltip） | ツールチップにマップのRating(※)を表示します。(デフォルト値:有効) 【v1.1】 |
| カバー画像に説明文を表示（Show description in cover hover hint） | カバー画像にカーソルを当てたときに、BeatSaverの説明文をツールチップで表示します。(デフォルト値:有効) |
| 説明文の最大文字数（Cover Hint Max Chars） | カバー画像のツールチップに表示する説明文の最大文字数です。超えた分は「…」で省略します。20～500(デフォルト値:200) |
| イベント表示（Enable Event Mode） | ハロウィン(10/31)・エイプリルフール(4/1)・クリスマス(12/24、12/25)・お正月(1/1～1/3)に、ペンのアイコンと色、ツールチップの文言をイベント用に変えます。(デフォルト値:有効) |
| 空のメモを自動作成（Auto Create Empty Memo After Play） | プレイ後に空のメモを作成します。BeatSaverの情報を取得できなかったとき(オフラインなど)は、BSRなしで作成します。(デフォルト値:無効) 【v1.1】 |
| BeatSaverの取得タイミング（BeatSaver Access Mode） | 手動（Manual）は「GET LATEST」を押したときに取得します。<br>半自動（Semi-Auto、既定）は、手動更新・メモ編集画面の初回表示・プレイ終了時に取得します。自動翻訳がオンの場合は、情報が未取得のマップを選んだときにも取得します。<br>自動（Auto）は、手動更新・メモ編集画面の初回表示・プレイ終了・マップ選択時に取得します。 |
| 翻訳エンジン（Translation Engine） | TinyHonyakuRouter、Ollama、MTranServerから選びます（既定はTinyHonyakuRouter）。 |
| 翻訳先（Translation Language） | 説明文を翻訳する言語を選びます。 |
| 入力履歴の保存件数（Max History Count）   | 履歴ファイルに保存する件数を設定します。0～5000(デフォルト値:1000)   | 
| 入力候補に出す履歴の件数（History Show Count） | 入力候補に表示する件数を設定します。0～10(デフォルト値:3)         | 
| 入力履歴を削除（CLEAR HISTORY） | 履歴ファイルを削除し、入力履歴をクリアします。 |  

<sup>$\color{green}{\text{※BSRとRatingはBeatSaverから最後にデータ取得したときのものが表示されます。}}$</sup>  

### メモファイル形式
bsrCode、beatSaverUrl、autoCreateEmptyMemoを追加しています。【v1.1】  
読み込めない(壊れた)メモファイル・設定ファイル(#settings.json)・BeatSaverのキャッシュ(#beatsaver_cache.json)は、「元のファイル名.corrupt-日時.bak」に名前を変えて残します。設定ファイルが読めないときは既定値で起動します。【v1.3】  
<img width="40%" height="40%" alt="image" src="https://github.com/user-attachments/assets/676a0db7-a2a8-4f94-89fc-9d6f47bc8f34" />
 
## カスタマイズ
### 辞書ファイルをカスタマイズ
  「<BeatSaber>\UserData\MapMemo」フォルダの「#dictionary.txt」を編集することで入力候補に表示される単語を追加/変更できます。    
### キーバインディングをカスタマイズ
 「<BeatSaber>\UserData\MapMemo」フォルダの「#key_bindings.json」を編集することでキーバインドを変更できます。  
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

![「🛈」タブに日本語の訳文を表示した例](/docs/images/v1.3/translation.png)

THR が未導入の状態で自動翻訳をオンにすると、「🛈」タブに「Install TinyHonyakuRouter」が表示されます。\
このボタンからゲーム内で配布元と容量を確認し、Windows 版を導入できます。

![THR が未導入のときに「🛈」タブに表示される Install TinyHonyakuRouter ボタン](/docs/images/v1.3/translation-install.png)

### TinyHonyakuRouter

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
