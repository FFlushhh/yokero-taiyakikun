# 敵魚の遊泳と接触判定

対象は MainScene のツマグロ、アミキリ、ノコギリザメ。旧版の導入手順と下表はサメ2種が対象。基準は [10820bf](https://github.com/FFlushhh/yokero-taiyakikun/tree/10820bf029393a7915db517e574853de20214eff)。Unity 6000.6.8f1、Test Framework 1.8.0。実行前の手順書であり、合格記録ではない。

## アミキリの設定と確認

- `MainScene` の `EnemyManager` にある `Bluefish Spawn Interval` で出現間隔を秒単位で設定する。初期値は0.6秒で、0なら出現しない。プレイ開始前と終了後は生成しない。
- ツマグロとノコギリザメの出現抽選を維持し、アミキリを別のタイマーで1匹ずつ追加する。高さ、速度のばらつき、泳ぎの開始コマも独立して抽選する。出現時の高さを保ち、左へ直進する。
- `Assets/Prefabs/Bluefish.prefab` は `NormalEnemy_Bluefish` の8コマと `Bluefish = 2` を使用する。セル寸法、PPU、倍率、遊泳周期と判定開始点はツマグロと共通。25頂点の専用判定は `Validate Hitboxes` で全8姿勢に対して検証する。
- 再挑戦後にもアミキリが出現し、プレイヤーが上下に移動しても進路が変わらないことを確認する。[比較図・動画と出現設定](../Exports/enemy_candidate/README.md) を参照。

## v8の組み込み（未導入のmain用。導入済みの場合は同梱のREADMEを参照）

1. 変更前に同じEditorで全テストを実行し、結果・ログ・同一条件の録画を保存する。Unityを閉じ、git status で未保存の作業がないことを確認。プロジェクト直下で次を実行する。パッチの場所は手元の保存先に合わせる。

```sh
git switch -c feat/enemy-swim-hitboxes 10820bf029393a7915db517e574853de20214eff
git apply --check --index ../Enemy_v8_main.patch
git apply --index ../Enemy_v8_main.patch
git diff --cached --check
git diff --cached --stat
```

2. Unity Hubから開き、インポートとコンパイルの完了を待つ。参照は設定済み。再スライス、Scene保存、手作業での頂点入力は不要。Consoleの新規エラー、Missing Script、Missing Sprite、再インポートによるID変更があれば停止。MainSceneのEnemyManagerが従来と同じ2つのPrefabを参照することを確認する。
3. 再生前に Tools > Yokero > Enemies > Validate Hitboxes。保存済み判定と全姿勢を読み取り検査する。Apply Validated Hitboxes は設計配列からの再適用専用。両候補の事前検査後に順番に保存する。既存値が許容差内なら保存しない。二度目の実行前後で git diff に変化がないこと。ディスクエラーによる部分保存時は2体まとめて戻す。
4. 差し戻すときはUnityを閉じ、本パッチ以外の変更がないことを確認し、未コミットなら git apply --reverse --check --index ../Enemy_v8_main.patch の後に --check を外して実行。コミット後は変更一式を git revert する。MainSceneは描画順設定を含む。旧画像、別のLargeEnemy、Player、物理設定、サウンド、Packagesは変更しない。

## 正式素材名

`Assets/Animations/Enemies` と `Assets/Art/Characters/Enemies` の直下には共通の正式素材名をフォルダ名として使う。通常敵（ツマグロ）は `NormalEnemy_BlacktipReefShark`、巨大敵（ノコギリザメ）は `LargeEnemy_Sawshark`。
Prefab の species は BlacktipReefShark = 0、Sawshark = 1 を維持する。
素材名に Controller は `.controller`、Clip は `_Swim.anim`、画像は `_Swim_SpriteSheet.png`、分割Spriteは `_Swim_00` ～ `_Swim_07` を付ける。
上記の旧導入パッチだけでは改名は反映されない。改名後は再スライスせず、Validate Hitboxes と SwimAssets_PreserveOriginalReferences を実行する。

## 実装と契約

| 対象 | 通常敵 | 巨大敵 |
|---|---|---|
| Prefab | Enemy | LargeEnemyReverse |
| セル／全体 | 384×288／1536×576 | 768×432／3072×864 |
| PPU／Scale XY | 936.63717／3.5 | 1548.8968／6.2 |
| 1080pでの00可視幅 | 113px | 281px |
| 固定Polygon | 23頂点 | 45頂点 |
| 判定開始点（原画左上原点） | (60,164) | (71,247.5) |
| 生成中心 | 右端+0.5 | 右端+1.55 |
| State Speed／基準周期 | 5/3／0.60秒 | 1.25／0.80秒 |

[変更前の判定図（巨大敵は30頂点）](ENEMY_HITBOX.png)。現行の判定は Unity で `LargeEnemyReverse` プレハブの `PolygonCollider2D` を選択し、Scene ビューで確認する。

[Issue #77](https://github.com/FFlushhh/yokero-taiyakikun/issues/77) で巨大敵の吻、背中、尾の判定を広げた。全8姿勢で α が128以上の共通領域は原画の64,974画素。これに対する固定判定の面積は41,977.5平方px（64.6%）から51,212.5平方px（78.8%）になった。姿勢により透明になる縁や細い突起は引き続き判定から除く。右端の判定開始点、倍率、通常敵の形状は変更しない。

- Art/Characters/Enemies の各シートは上段00～03、下段04～07。Multiple、Full Rect、Center、Point、Clamp、sRGB、入力α、透過処理オン、無圧縮、ミップ・読込・自動物理形状なし。最大2048／4096。Animations/Enemies はルートのSpriteのみ8キー、8 samples/s、1秒ループ。AnimatorはNormal、Always Animate、Root Motionなし。Prefabの初期値は1。MainSceneでは有効化順に2から割り当て、巨大敵を通常敵の手前、Player.Visualを32767に固定。v8では原画の配色を維持するため旧版の色補正を廃止。更新時は2枚のシートをReimportする。
- EnemySpawnerは演出専用のSystem.Random(1701)を使用。生成タイマーとゲーム用の抽選順序を維持する。巨大敵は初期方向固定、生成フレーム移動なし。水平進入は従来の座標との差だけで約0.117秒遅くなる。これに生成フレームの差が加わり得る。斜行時の角度も変化する。Player欠落時は警告して巨大敵生成を中止する。
- EnemyController.BeginEntry は生成直後に判定を止め、口先または吻芯が画面内かつ右端から基準2px以上に達したフレームを描画してから一度だけ有効化する。低fpsで進入位置を飛び越える場合は先端の移動を右端から基準4pxで止め、次の移動からCastを行う。判定はルートの回転にのみ追従。左端破棄は透明余白込みのRenderer.boundsを維持。EnemySwimVisualは速度1.5、2、2.5、3、3.5を周期0.75、0.68、0.60、0.55、0.50秒へ区間線形補間し、範囲外は両端に固定。巨大敵は一定。Controller無効化時は泳ぎを止める。
- Editor/EnemySwim/EnemyHitboxAuthoring.cs に設計頂点を集約。原画座標を ((x−幅/2)/PPU, (高さ/2−y)/PPU) に変換。全8姿勢のα128以上が共通する領域で、内部画素中心と0.25px以下の辺サンプルから透明画素矩形まで2px以上を要求。幾何学上の距離とUnityの物理接触余白は別々に検査する。
- プレイヤーと敵は移動前に有効なColliderをCastし、移動経路上で最初に接触する位置まで進む。CastとTriggerはどちらも `PlayerCollision.ReportEnemyHit` に通知する。Castで重なる場合は、両者のRigidbody2Dを使い、移動経路上で重ならない位置まで戻す。静的ColliderにはCastの距離を使う。
- 自機の右端の余白は従来の2%と、初期スプライトの半幅・Colliderの右端までの距離のうち最大の値を使う。左端と上下の余白は従来どおり。
- 接触時に自機のVisualだけを最後の移動方向に合わせ、生存時間を確定し、自機・敵の移動と敵の生成を停止する。描画待ちの間は重複通知とタイムアップを無視する。接触フレームの描画後に終了理由とスコアを保存し、効果音と暗転を開始する。バッチ実行時は描画待ちの代わりに1フレーム待つ。

## 自動テスト実行プラン

Window > General > Test Runner を使う。Editorの専用テストセッションで実行し、他の作業シーンは保存して閉じる。実シーンの読込はSingle。入力、乱数、時間、保存キーを隔離する。CIは同一バージョン、同一Build Profile、MainSceneとResultSceneが有効な環境で、モードごとに別プロセスで順次実行。既存の描画試験もあるためグラフィックスを有効にする。次の UNITY はEditor実行ファイルの絶対パスに設定する。

```sh
"$UNITY" -batchmode -projectPath "$PWD" -runTests -testPlatform EditMode -testResults "$PWD/../edit.xml" -logFile "$PWD/../edit.log"
"$UNITY" -batchmode -projectPath "$PWD" -runTests -testPlatform PlayMode -testResults "$PWD/../play.xml" -logFile "$PWD/../play.log"
```

まず以下の直接関連群を実行し、その後に全件を実行する。変更前後で失敗数だけでなくテスト名、未検出・スキップ・新規警告、XMLとログを比較する。新規ケースはEditor PlayModeが対象。Playerビルド用テストではUNITY_EDITORのケースが含まれない。

| テスト | 既存の不足点と今回の検査 |
|---|---|
| LargeEnemyConfigurationTests | 既存の46秒・5秒・巨大敵参照に通常Prefabと速度9を追加 |
| EnemySwimAssetTests | 00の左下起点RGBAハッシュ、固定領域、外周、8近傍連結、異なる8枚、Spriteの順序・Pivot・インポート・Clip・State |
| EnemyHitboxTests | 保存済みPrefabとEditor検査を照合。順序付き頂点の独立ハッシュ、面積、レイヤー、参照、無効Capsuleの維持 |
| LargeEnemySpawnTests | 代替物での45.999／46／46.001秒、50／51秒、停止中の検査を維持。本番2種の抽選列・開始姿勢・位置・速度・初期方向・Player欠落を追加 |
| EnemySwimPlaybackTests | 各8開始位相、3周期、速度の両端・中間・範囲外、無効化と復帰、頂点不変。速度更新だけをウォームアップ後1024回計測し管理ヒープ割当0 |
| EnemyEntryTests | 右上・中央・右下の1.99／2.01px、再退出、Cast遮断、発射後の目標移動と再照準防止、左端破棄 |
| EnemyContactTests | 本番の開始演出後、生成と入力を隔離。2種×8姿勢×7角度。通常敵6点・巨大敵9点の各点と上下左右の近傍を検査。独立した辺交差と包含検査で前・上・下の境界を0.5px刻みで推定し±4pxで比較。前後斜めCast、実マウス入力系の仮想デバイス、静止接触、重複通知、被弾中の姿勢保持、180秒と終了理由、Result遷移 |
| PlayerPathCollision2DTests、PlayerControllerPlayModeTests、GameOverReasonContextTests | 従来の経路判定・入力停止・理由の消費を回帰確認。既存は個別機能が中心で新しい魚の形状と描画の関係は未検査 |
| 全テスト | 既存38ファイルのうち残りはタイトル、背景、リザルト、遷移など。特にシーン再読込、ランキングと入力復旧を確認 |

合格は必須ケースの欠落・失敗・新規エラー0。逆順で関連群を再実行し、前の試験からの入力や保存値の持ち越しがないこと。純粋なCPU時間とメモリは以下の実機比較で判定する。

## 手動検証と採否

1. 1920×1080で開始前、0、30～45、45.99、46、50、51、60、179～180秒、被弾、再挑戦を録画する。1280×720と16:10でも端を確認。開始前と終了後の生成0。46秒到達後の最初の更新で巨大敵1～2体、以後5秒経過ごとに1～2体。50秒の余分な波なし。速度9、通常の追尾・加速、音、背景、スコア、再挑戦を比較。個体数はEnemyControllerで数える。
2. 右端の上・中・下で静止、上下半身差、逆走、斜行、すれ違いを各3回。30／60／120fpsと単発100ms停止で録画とPhysics Debuggerを照合。生成、初描画、吻芯進入、判定有効化、接触、移動前座標と入力先を記録。見えない初撃、明確な胴抜け、装飾だけの被弾、二重記録、完全退出後の接触は1件で差し戻す。Castで最初に接触した位置が暗転前に描画されることを確認する。生成フレームと最初の描画は区別する。
3. 00→07→00を原寸・300%・実表示で確認。単独、複数、巨大敵2体、混在、上下抜けを各3回。頭と吻芯の揺れ、ひれの離脱、ちらつき、不自然な同期、回避路の遮蔽、停止後の泳ぎがないこと。斜行時に上端・下端へ抜けた個体の寿命も記録する。
4. 練習後、A旧版、B新判定と新位置で00静止、C今回の遊泳ありを6順序に均等配分。Bは検証用コピーでAnimatorを停止し00に固定し保存しない。低・高学年を含め同意を得た12人以上、通常と46秒以後の混在を同じ乱数系列で各2回、途中休憩。「どこに当たった？」「どっちに来た？」「どっちが楽しい？」を誘導せず聞く。敵が進行軸上でプレイヤーを通過またはその前に被弾した1個体を1接近とする。各条件各種30接近以上で上下・端中央別に分母を残す。Cの方向正答90%以上、不納得被弾10%以下、回避率がBから5ポイント超低下せず、Cを楽しいとした人が過半数。AとBで回避率差が10ポイント超なら再審査。速度を独断で調整しない。
5. 同一端末・Quality・Development Build、Deep Profileオフで60秒以降、同一敵数・同一軌跡の30秒×3回。初期読込を除きMain Thread、Animation、Physics2D、GC、バッチ、生存数、Memory Profilerを記録。遊泳の定常GC 0 B/frame、CPUフレーム時間p95増分は基準の5%と0.5msの大きい方以内。60fps対象は16.67ms以内も確認。テクスチャは理論上11.25MiB。個体ごとの複製や再挑戦後の増加なし。実測値を別記する。

実装の静的確認とUnity実測を分ける。全項目を満たすまではリリース判定を保留する。出現予告や寿命対策が必要になった場合は再現記録を添えて別途協議する。
