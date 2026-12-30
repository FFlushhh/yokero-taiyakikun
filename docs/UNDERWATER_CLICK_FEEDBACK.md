# 水中背景のクリック・タッチ演出（v1.3・両画面の演出統一）

## 仕様と依存関係

基準は fbf4395 に第1段階からv1.2までのパッチを適用した状態、Unity 6000.6.8f1、Input System 1.20.1、Test Framework 1.8.0。追加パッケージ・音源・画像ファイルなし。
操作できるタイトルとリザルトの背景を左クリックまたは先頭の指でタップすると、その位置に小さな反射と水の輪が出て、泡が広がりながら上昇する。長押し、ドラッグ中、解放、追加の指では発生しない。魚・岩も背景に含む。タイトルでは背景演出の直前に[海藻の固有反応](SEAWEED_INTERACTION.md)と[魚影の逃避](FISH_INTERACTION.md)を近景、魚影、遠景の順に判定する。命中にかかわらず、受理した背景入力につき演出は1回。

- TitleBubblePopController は従来の UI 優先・可視円優先・距離・同距離の順序を維持。マウスの空振りだけを BackgroundPressed で通知する。タッチは IsBubbleAt で判定し、命中しても通常泡の削除や音・通知を新たに行わない。
- ResultManager.CanPlayBackgroundFeedback は Ready・フォーカス・遷移状態の読み取り専用。ランキング入り時のスキップ禁止や解放待ちは従来どおり。
- UnderwaterClickController は Update で集めたマウス候補と先頭タッチを LateUpdate で統合する。通常泡を同じフレームで消した位置を照合し、タッチ中のマウス候補と、離してから0.10秒以内・開始点から画面高の24/1080以内の互換マウス候補を背景演出から除外。Raycast対象のUI、画面外、無効座標、遷移、フォーカス喪失中も除外。
- UnderwaterClickEffect は初期化時に輪と十字をPointで生成し、既存の Bubble_1 を参照する。全Imageの Raycast Target はオフ。16組×6枚を確保し、満杯時のみ最古の組を再利用。無効化で停止し、破棄時は生成したSpriteとTextureを解放する。専用の System.Random を使用。
- UnderwaterClickSettings は各シーンの Effect に保存。基準1920×1080のCanvas単位、秒、アルファ0〜1。輪の直径は EaseOutCubic、アルファは線形。反射は二次減衰。泡は寿命の40%からフェードし、非スケール時間で進む。

| 設定 | タイトル・リザルト共通 |
|---|---|
| 輪の直径・寿命・アルファ | 12→72 / 0.25 / 0.70 |
| 泡の数・直径 | 2〜4 / 4〜10 |
| 泡の寿命・浮上・拡散・アルファ | 0.30〜0.45 / 20〜40 / 6〜20 / 0.80 |
| 反射の幅・寿命・アルファ | 8 / 0.08 / 0.80 |

両シーンの設定は個別に保存し、SavedScene_HasExpectedWiring で全14項目を同一基準で検証する。比較時は同じ解像度で各画面を複数回押し、輪の最大径と消える速さが揃い、順位と秒数が読めることを確認する。泡の個数と軌道は押下ごとに抽選する。

## 組み込み確認

1. Unityを閉じ、作業対象と重なる変更がないことを確認する。パッチ適用後、同じUnityバージョンで開き、ConsoleとMissing Scriptを確認する。両シーンと.metaはパッチに含まれる。手作業でオブジェクトを追加しない。
2. TitleScene の UnderwaterClickCanvas は初期無効。Screen Space - Camera、既存Canvasと同じカメラ・Scaler、Order 25、GraphicRaycasterなし。EffectRoot の Controller は専用Canvas、既存のCanvas、TittleBubbleInteraction の通常泡コントローラを参照。操作可能時だけ専用Canvasを有効にする。Frame Debuggerで通常泡0、破裂5、UI20、水の輪・反射・微細な泡25、巨大泡破裂30の実際の前後を確認する。
3. ResultScene は既存Overlay Canvasで UnderwaterClickEffectRoot を両パネル・両ボタンの後、ResultTransitionOverlay と InputBlocker の前に置く。Controllerの Result Manager を確認。Ready時には秒数・順位・ラベル・行間・余白を含めた位置で文字の前面に演出を出す。表示要素の Raycast Target はオフ、両ボタンと InputBlocker はオン。両シーンともルートは全域ストレッチ、中央Pivot。Effect の Bubble Sprite は Assets/Art/TitleBackground/Bubbles/Bubble_1.png。
4. MainScene、既存サウンド、ロゴ、巨大泡、遷移の設定には変更なし。背景演出のためにInput Actionを追加しない。

## 前面表示の差分検証

v1.1の「演出を文字より奥に置く」という期待を更新。入力の判定、既存の表示時間、泡数、直径は維持する。ロゴやボタンの直押しは固有反応だけを返し、外側で発生した輪や泡は境界を越えて描画する。画面遷移時の消去と入力遮断は従来どおり。

1. EditMode の UnderwaterClickConfigurationTests.SavedScene_HasExpectedWiring でタイトルのカメラ・Sorting Layer・UIと巨大泡破裂の間の順序、リザルトの通常UIと遷移・遮断UIの間の順序を検証する。
2. PlayMode の TitleSceneInteractionTests.ForegroundFeedback_UsesSeparateCanvasAboveLogoWithoutRaycastTargets で、読み込み後もロゴより前で、予備枠を含む96枚すべてが入力を遮らないことを確認する。
3. PlayMode の ResultPresentationPlayModeTests.ForegroundFeedback_OverlappingButton_PreservesEventTarget で両ボタン中央に演出を直接再生し、重なりを確認した同一フレームに先頭のRaycast結果からクリック先を検査する。実入力による新規発生禁止は既存の Background_ReadyButtons_BlockPressAndDragOff で確認する。
4. 既存の回帰テストと全件を下記の順序で実行する。実描画はFrame Debuggerと録画で別に確認する。ロゴ・ボタンの外縁から10〜15基準px外側を上下左右で各5回押し、輪が境界を越えても輪郭だけが切れず、泡が文字の背後に消えないことを確認する。秒数と順位を読みながら10秒連打し、数字を読み違えたり、強いちらつきがあれば不合格。通常泡破裂と重なる場合も破裂を識別できること。

## 既存テストの範囲と追加検証

第1段階適用後の34本のC#ファイル（補助コードを含む）を対象に構成・検証項目と関係する処理を調査。通常泡の選択・破裂、巨大泡、ロゴ、隠し演出、ランキング・スキップ、入力ロック、遷移に既存検証がある。従来の空振りは破裂がないことまでを確認していた。新しい演出の有無・寿命・追加指・互換入力・表示欄の前面反応とボタンの除外は別に検証する。本編の敵・衝突・プレイヤー・背景・終了理由は実装対象外で、全件回帰に含める。

### 自動テストの実行プラン

Unity Test Runner の Window → General → Test Runner から、変更前と変更後を同じ環境で実行する。先にシーンを保存し、PlayerPrefsを退避。実シーンのロード・保存領域を共有するため同じプロジェクトを並列実行しない。

| 順序・フィクスチャ | 検証目的と合格条件 |
|---|---|
| 1 EditMode / UnderwaterClickConfigurationTests | 3シーンをPreviewで読み、対象2シーンの参照・初期値・階層・描画順、本編への混入なしを確認。NaN、無限大、不正寿命、上下逆転、個数超過を拒否 |
| 2 PlayMode / UnderwaterClickEffectTests | 0.1秒の輪59.04±0.01、アルファ0.42±0.001、反射消失、0.25秒で泡のみ、0.46秒で全消去。17回目の最古再利用、256回追加後も96枚、乱数不変、無効化・復帰、停止時間、Sprite欠落、生成資源の解放 |
| 3 同上 WarmAnimationLoop_DoesNotAllocateManagedMemory | 事前に描画更新を20回行い、次の30回の同期更新に限り同スレッドの管理割り当て0B。Deep Profileとカバレッジ計測を切る。Canvas再構築、入力、GPUは別途計測 |
| 4 PlayMode / TitleBubblePopControllerTests（partial） | 副作用なし照会・空振り10回・無効座標、右ボタン・長押し・移動・ロック・再有効化、先頭指と全指解放、通常泡上のタッチ、UI・フォーカス復帰、同時入力、時間窓と画面外。寿命に左右されない累積再生数を照合 |
| 5 PlayMode / ResultPresentationPlayModeTests（partial） | 実シーンのランク外スキップとランク入り禁止、Ready後の両パネルの文字・中央・余白の左押下、秒数・順位のタッチ、両ボタン押下から領域外へのドラッグ、フォーカス喪失時の消去を検証。既存のマウスあり環境でReady到達後にタッチを送る |
| 6 既存回帰 | NormalBubblePop、TitleBubbleSecretTrigger、TitleSceneInteraction、巨大泡・ロゴ、ResultBackground、ResultPresentation、BubbleTransition の関連テスト、続いてEditModeとPlayMode全件を実行。Explicitの性能テストは別実施 |

CIでは同じEditor・パッケージと独立した作業ディレクトリ・ユーザー設定を用い、EditMode、PlayModeの順で各々 -batchmode -projectPath <プロジェクト絶対パス> -runTests -testPlatform EditMode または PlayMode -testResults <個別XML絶対パス> -logFile <個別ログ絶対パス> を指定。描画・フォーカス依存の確認には画面を利用可能な環境を用いる。XMLとログの両方を保存し、未検出・無効・Explicit・環境要因を成功と混同しない。新規全件成功、既存の新規失敗ゼロ、意図しない例外・警告ゼロを要求する。

## 手動検証と性能計測

| 操作 | 合格基準 |
|---|---|
| 同一端末・同一背景で変更前後を60fps以上で録画。明部・暗部・四隅・岩・魚・海藻を各5回押す | 押下位置から最初の描画で光と輪が現れる。中心ずれ、白い面の点滅、輪の長い欠け、反対端への回り込みがない。急に広がって減速し、泡が浮上して自然に消える |
| 同一点と異なる位置で10秒ずつ連打。長押し、ドラッグ、左右ボタンを切り替える | 左押下だけに反応。残像の蓄積や余分な音がない。通常泡の破裂の方が明瞭で、背景は穏やか。10秒見続けてもUIが読みやすい |
| 通常泡の中心・縁・重なり、破裂直後、ロゴ、スタート、巨大泡、各隠し演出中の背景を押す | 命中時は固有反応だけ。背景10回で隠し演出が進まない。通常泡10個で従来の抽選、巨大泡4回で破裂。巨大泡外の背景には反応 |
| 初回登場、ダイブ、クリア・ゲームオーバー、ランキング内外、リトライ・タイトル復帰を10往復。遷移中に長押し、フォーカス離脱・復帰 | 演出や入力の持ち越しなし。ボタンとロック中は背景演出なし。Ready後は秒数・順位・行間・パネル境界を横切って連続で押し、1押下1組、重なっても数字とラベルが判読可能、表示内容と順位が変化しないこと |
| 720p・1080p・1440p、16:9・4:3・21:9、30/60/120fpsで位置と寿命を比較 | 入力位置とのずれや端の誤反応なし。寿命の差は描画フレームの丸めの範囲。タップごとの泡に変化があり、背景を押したことと泡を割ったことを見分けられる |
| Webビルドをスマホ・タブレットで操作。単発、長押し、滑らせる、2指、先頭指のみ離す、全指を離して再タップ | 初回1組、追加指は0組、全指解放後に再び1組。互換マウスの二重反応、操作ボタン押下による誤発生なし。端末・OS・ブラウザ・倍率と録画を記録 |
| 同じ端末で待機、毎秒2回、毎秒10回を各30秒。初回と10往復後をProfilerで比較 | CPU Timeline、GC Alloc、Rendering、Memory、Frame Debuggerを記録。待機と更新の追加GC 0B/frame。初期化後の押下でGameObject・Texture新規生成なし。破棄後の残存・継続的増加・目視できる停止なし |

60Hz対象機で [遷移の既存手順](BUBBLE_TRANSITION.md) に従い Return_FrameIntervalsAt60Hz を単独実行。最大33.33ms以下、p99 25ms以下。録画なしの測定と映像評価を分ける。
手触りは単発の反応、連打の楽しさ、通常泡との区別、結果表示の読みやすさを別々に評価し、違和感があれば録画時刻・操作・解像度を記録する。合否をテスト件数だけで決めない。

## 既知の制約・検証状況

実装時点でUnity Test Runner・実描画・Profiler・端末検証は未実施。実施後に対象コミット、端末、XML、成功・失敗・除外・未実施、録画と測定値を記録する。
マウスがない場合にリザルトの解放待ちが続く可能性がある。既存操作のタッチ対応は [Issue #37](https://github.com/FFlushhh/yokero-taiyakikun/issues/37) に分離。Readyに到達できなかった場合はその事実を記録し、リザルトの実機確認を未実施扱いとする。
互換マウス判定は時間・距離による近似。遅延の大きな互換入力、同位置でタッチ直後に行う意図的なマウス操作、1フレーム内の複数押下は個別に確認する。
