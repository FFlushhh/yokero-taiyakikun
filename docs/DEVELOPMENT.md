# 開発環境・セットアップ

本ドキュメントでは、「よけろ！たいやきくん」の開発環境、Unityプロジェクトの起動方法、自動テストの実行方法を説明します。

ゲームの概要や操作方法は[README.md](../README.md)、ブランチ・コミット・Pull Requestの運用ルールは[CONTRIBUTING.md](../CONTRIBUTING.md)を参照してください。

## 1. 開発環境

- ゲームエンジン：Unity
- 開発言語：C#
- Unity Editor：`6000.6.8f1`
- 入力処理：Unity Input System `1.20.1`
- レンダリング：Universal Render Pipeline `17.6.0`
- 自動テスト：Unity Test Framework `1.8.0`

Unity Editorのバージョンは`ProjectSettings/ProjectVersion.txt`、パッケージのバージョンは`Packages/manifest.json`を参照してください。

## 2. プロジェクトのセットアップ

1. リポジトリをローカル環境にクローンします。

   ```bash
   git clone https://github.com/FFlushhh/yokero-taiyakikun.git
   ```

2. Unity Hubを起動し、クローンしたプロジェクトのルートフォルダを追加します。
3. `ProjectSettings/ProjectVersion.txt`に記載されたバージョンのUnity Editorでプロジェクトを開きます。
4. Unityによるアセットのインポートとパッケージの読み込みが完了したことを確認します。
5. Unity EditorのConsoleにコンパイルエラーが発生していないことを確認します。

プロジェクトが使用するパッケージは`Packages/manifest.json`で管理されています。依存関係の詳細は`Packages/packages-lock.json`を参照してください。

<a id="unityroom"></a>
### ランキング入りの祝福音

公開リポジトリには音源を含めません。再生する場合は[出典と条件](ASSET_CREDITS.md)を確認し、利用できる編集済みファイルを `Assets/Resources/RankingEntry.wav` に置きます。WAVと対応する `.meta` はローカルで管理し、強制追加しないでください。

- 採用版はステレオ、PCM 16 bit、48 kHz、67,138フレーム（約1.399秒）。末尾の残響を残しています。
- Audio Import Settings で Force To Mono と Load In Background をオフ、Preload Audio Data をオンにします。Default は Decompress On Load、PCM、Preserve Sample Rate に設定して Apply を押します。
- ResultScene の ResultManager 直下にある RankingEntrySE は2D、音量0.75、Play On Awake と Loop はオフです。クリップは割り当てません。入賞時だけ Awake で読み込み、ランキング表示時に一度だけ再生します。
- EditMode と PlayMode の LocalAudio カテゴリは実素材が必要です。未配置での無視は合格に含めません。公開前は両方を合格させ、WebGLで初回再生も確認してください。
- 60秒未満と以上で入賞と圏外を確認します。入賞時は文字と同時に聞こえ、連打や再挑戦で重複せず、圏外ではスキップの有無を問わず鳴らないことを確認します。ボタン表示は入賞表示の約1.8秒後です。

### unityroom版のランキング設定

通常の開発やEditorでのテストに認証キーは不要です。[公式SDK v0.1.0](https://github.com/unityroom/unityroom-sdk/tree/v0.1.0) はPackage Managerで取得します。

1. [unityroomの設定手順](https://help.unityroom.com/2e9dc3ed5de980d5a10ce7ebb145e069)に沿って対象ゲームの「API利用設定」でAPIを有効にし、HMAC認証用キーを発行します。
2. スコアボード **1** を「生存時間」用に設定します。単位は秒、表示は小数2桁、長い記録を上位とする降順で自己ベストを残します。別の番号を使う場合は `Assets/Scripts/UnityroomRanking.cs` の `ScoreboardId` を合わせてください。
3. unityroom用のWebビルド時だけ、`Assets/Resources/UnityroomHmacKey.txt` にキーのみを1行で保存します。ファイルとその `.meta` はGit管理対象外です。キーをIssueやPRに貼らないでください。
4. Web向けにビルドしてunityroomにアップロードします。キーは配布データに含まれるため、他の配布先向けにビルドする前にファイルを取り除いてください。キーを変更したときは再ビルドします。

被弾またはタイムアップで確定した秒数をリザルトと同じ小数2桁にして、端末内の順位に関係なく1回送信します。Editor、Web以外のビルド、キー未設定、デバッグ用の開始時間を指定した場合は送信しません。通信失敗時は警告を出し、再送は行いません。端末内の保存・順位判定には1/100秒未満を切り捨てた整数を使い、送信時に100で割って秒に戻します。

**公開前の確認**

- unityroom上で被弾して、リザルトの秒数とスコアボード1の記録が一致することを確認します。再挑戦で短い記録を出しても自己ベストが残り、より長い記録で更新されることを確認します。
- 180秒のタイムアップ時に180.00秒が登録されること、送信中や通信失敗時にもリザルトの表示・リトライ・タイトル復帰ができることを確認します。

## 3. ゲームの実行

Unity Editorで`Assets/Scenes/TitleScene.unity`を開き、Playボタンから実行します。

主なSceneは以下の3つです。

| Scene | 役割 |
|---|---|
| `TitleScene.unity` | タイトル画面、ゲーム開始 |
| `MainScene.unity` | プレイヤー操作、敵の生成、ゲーム進行 |
| `ResultScene.unity` | 生存時間・ランキングの表示、リトライ |

各Sceneは`Assets/Scenes/`に配置されています。

ビルド対象のSceneとその順序は`ProjectSettings/EditorBuildSettings.asset`で管理されています。

なお、`MainScene_old.unity`もリポジトリ内に存在しますが、現在のビルド設定では無効になっています。

## 4. 自動テスト

本プロジェクトではUnity Test Frameworkを使用し、Edit ModeおよびPlay Modeのテストを実装しています。

テストコードは`Assets/Tests/`に配置されています。

### 4.1 主なテスト対象

- プレイヤーの高速移動時の衝突判定
- プレイヤーの移動方向・回転制御
- プレイヤーとMainSceneの設定
- ゲームオーバー理由の管理
- タイトル画面のオブジェクト設定
- タイトルロゴのインタラクション
- 泡の破壊処理と隠し演出
- [海藻の操作と判定マスクの更新・検証](SEAWEED_INTERACTION.md)。素材変更時は Unity の `Tools > Yokero > Title Background > Rebuild Seaweed Hit Masks` で再生成し、7素材の照合テストを実行します。
- [水中背景のクリック・タッチ演出と検証手順](UNDERWATER_CLICK_FEEDBACK.md)
- [通常泡の破裂演出・テストと合格基準](NORMAL_BUBBLE_POP.md)
- タイトル画面の各種エフェクト

### 4.2 テストの実行方法

1. Unity Editorを開きます。
2. メニューから`Window > General > Test Runner`を選択します。
3. `EditMode`タブで対象のテストを選択し、実行します。
4. `PlayMode`タブでも対象のテストを選択し、実行します。
5. テスト結果を確認します。

テストの実行方法については、[Unity公式ドキュメント](https://docs.unity3d.com/ja/current/Manual/testing-editortestsrunner.html)も参照してください。

### 4.3 手動での動作確認

画面表示や操作感、演出などについては、必要に応じてUnity Editor上で手動確認を行います。

主な確認対象は以下のとおりです。

- タイトル画面からゲーム画面への遷移
- マウスによるプレイヤー操作
- 敵との接触によるゲーム終了
- 生存時間とランキングの表示
- リトライおよびタイトル画面への復帰
- タイトル画面のインタラクションと各種演出

バブルカーテンとタイトル登場の設定・検証手順は[バブルカーテンとタイトル登場演出](BUBBLE_TRANSITION.md)を参照してください。

### 4.4 開始合図と操作の同期

「よ〜い」の間は操作を止めます。「スタート！」を表示するフレームに計時、開始音、操作、敵の生成タイマー、背景の難易度に応じた加速を開始します。登場中の等速スクロールは続けたまま、開始時の位置を引き継ぎます。

開始合図は最初の0.30秒を不透明にし、残り0.20秒で消します。0.50秒間不透明な案では、画面中央から真上に泳ぐ自機が文字と重なる間、文字が自機を隠し続けます。フェードすると最初の0.30秒は同じ濃さで読め、0.40秒時点の不透明度は50%です。`ReadyText` の位置、サイズ、描画順は維持しています。

- EditMode の GameStartConfigurationTests で表示時間と開始音の参照・自動再生・ループ設定を確認します。
- PlayMode の `GameStartSequenceTests.StartSignal_` で始まるテストで、30・60・120fpsでの開始前からの上方向入力、計時、開始音の再実行防止、背景3層の加速、初回生成、被弾時の即時消去、`readyText` 未設定時の開始を確認します。開始音なし、表示時間ゼロ、デバッグ時刻からの開始、開始処理の再呼び出しも検証します。
- 1920×1080、1280×720、16:10（例 1680×1050）で、開始とリトライの両方を確認します。「よ〜い」の途中からマウスを動かし、開始直後に画面下から高さの72%付近まで真上に泳がせ、文字と自機の見分けやすさを確認します。
- フレーム落ちを含め、表示が消えても時計が戻らず開始音が重ならないこと、最初のアミキリ（約0.60秒後）とツマグロ（約0.99秒後）を見分けられることを確認します。

## 5. 主なディレクトリ構成

| ディレクトリ | 内容 |
|---|---|
| `Assets/Scenes/` | ゲームのScene |
| `Assets/Scripts/` | ゲームシステムや操作処理のC#スクリプト |
| `Assets/Scripts/Collision/` | 衝突判定関連の処理 |
| `Assets/Scripts/TitleBackground/` | タイトル画面の背景・インタラクション |
| `Assets/Tests/` | Unity Test Frameworkによる自動テスト |
| `Assets/Art/` | キャラクターやタイトル背景などの画像 |
| `Assets/Animations/` | アニメーション関連のファイル |
| `Assets/Prefabs/` | 再利用するGameObject |
| `Assets/AudioSources/` | BGM・効果音 |
| `Packages/` | Unityパッケージの依存関係 |
| `ProjectSettings/` | Unityプロジェクトの設定 |

## 6. 開発時の注意事項

- Unity Editorは原則として`ProjectSettings/ProjectVersion.txt`に記載されたバージョンを使用してください。
- Unityのアセットと対応する`.meta`ファイルを適切に管理してください。
- `Assets`、`Packages`、`ProjectSettings`の変更をコミットする際は、意図しない差分が含まれていないことを確認してください。
- スクリプトやSceneを変更した場合は、関連する自動テストと手動テストを実施してください。
- ブランチ、コミット、Pull Requestの運用については[CONTRIBUTING.md](../CONTRIBUTING.md)に従ってください。

## 敵の遊泳と判定

[自機・敵の判定比較と手動確認項目](HITBOX_55.md)に、原画と判定の重ね合わせ、経路の比較条件、ランキングの保存先を記載しています。

[通常敵・巨大敵の設定、Editor検査、EditMode・PlayModeと実機検証](ENEMY_SWIM_AND_HITBOX.md)を参照してください。

## メインゲームの背景スクロール

### 速度の調整

`MainScene` の `GameManager` を選択し、再生前にInspectorで `Max Background Speed Multiplier` を設定します。
設定できるのは1以上の有限値です。現在の設定は1.8倍です。1にすると加速せず、各層が基準速度でスクロールします。
倍率は背景の初期化時に読み込まれるため、変更後は再生し直してください。

背景はゲーム開始前から基準速度で流れます。ゲーム開始後は、敵の生成に使う難易度に応じて、遠景・中景・前景に共通の倍率を適用します。
開始から30秒までは緩やかに加速し、30秒を過ぎると加速が強まります。60秒以降は最高速度を維持します。

最大倍率を1.8倍にした場合、各層の速度は次のように変化します。表の速度は、1秒間に移動する距離をワールド単位で示しています。

| ゲーム内の経過時間 | 基準速度に対する倍率 | 遠景・中景 | 前景 |
|---|---:|---:|---:|
| 0秒 | 1.00倍 | 0.50 | 1.00 |
| 30秒 | 1.24倍 | 0.62 | 1.24 |
| 45秒 | 1.52倍 | 0.76 | 1.52 |
| 60秒以降 | 1.80倍 | 0.90 | 1.80 |

### 変更後の確認

再生前に `GameManager` の `Debug Start Time` を秒単位で指定すると、ゲーム開始時にその時点の速度が適用されます。
指定した時間に相当する距離だけ背景が先に進むことはありません。

1. `0` で開始し、背景が滑らかに加速することと、背景が暗くなっても自機と敵を見分けられることを確認します。
2. `29` と `59` からそれぞれ開始し、30秒と60秒の前後で背景の位置や速度が急に変わらないことを確認します。
3. 序盤、加速中、最高速度に達した後に、通常敵や巨大敵に接触します。敵と同時に背景3層が停止し、タイルの並びが変わったり、画面がちらついたりしないことを確認します。
4. 被弾演出からリザルト画面への遷移が完了し、リトライすると背景が再び動き出すことを確認します。
5. 再生を停止し、`Debug Start Time` を `0` に戻してシーンを保存します。

第4.2節の手順で、次のテストを実行します。

- EditModeの `MainBackgroundSceneConfigurationTests` では、背景3層の参照先、倍率の有効性、難易度と加速による移動距離の計算を検証します。
- PlayModeの `SeamlessBackgroundScrollerTests` では、複数の倍率での移動距離、途中開始、停止と再初期化、不正値を指定した場合の動作、定常更新時のメモリ割り当てを検証します。

最大倍率だけを調整する場合、テストコードの変更は不要です。テストでは採用値を固定していないため、保存した倍率が意図した値かどうかは `MainScene.unity` の差分で確認してください。

## タイトル画面の魚影

[魚影の設定・判定マスク再生成・検証](FISH_INTERACTION.md)を参照してください。
