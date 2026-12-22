# タイトル画面の通常泡：破裂演出

対象は Unity 6000.6.8f1、Input System 1.20.1、URP 17.6.0、Test Framework 1.8.0。
設計の基準は main の 3f88317 と「通常泡のインタラクション_調査と改善提案.md」の推奨案B。
v2ではクリック判定と破裂幅を変更。クリック前の泡、巨大泡、隠し演出、音源・重み・音量、遷移の挙動を維持する。

## 仕様

| 時間（シミュレーション時間） | 表現 |
|---|---|
| 押下を受理 | 元の粒を削除、通常SEを再生要求、中心が開いた絵を発生、BubblePoppedを通知 |
| 0〜約33 ms | 白い反射の残る切れた3本の弧 |
| 約33〜67 ms | 弧が外に開き、短い線や点に分かれる |
| 約67〜100 ms | 光の3片が残る |
| 約100〜133 ms | 左上の光1片が少し上へ移動し、消える |

4コマは128×32 pxのRGBA画像に収録。各コマ32×32 px。青白のドット、透明な中心と周囲の余白をもつ。
Texture Sheet Animationが寿命に沿って表示する。図形そのものに広がりと上昇を描き込む。
押下時に粒子の現在サイズとScaleから可視直径 D（画像全幅の7/8）を求める。
判定半径は max(12 px, 画面上の D/2 + 3 px × カメラの描画高さ / 1080)。
UI優先。可視円内を補助範囲より優先し、同区分では中心への画面距離が短い順。
完全同距離ならInspector配列の順、同一系統ではGetParticlesが返した順で1粒だけ選ぶ。
Pop全幅はワールド単位で D × 1.05 × 32/22。絵の幅は最初が105%、次が約138.4%。
固定の破裂下限は設けない。高さ・飛沫の面積ではなく、透明余白を除いた横幅を合わせる。
円形Billboard、中央Pivot、均等Scale、等倍Worldの専用VFXが前提。
ドット絵は円で近似し、コマごとのアルファ判定や非等方変形の追跡は行わない。

クリック位置による破片の偏り、ホバー反応、新しいSEやゲーム内設定メニューは初版の対象外。試作を比較してから追加する。
InspectorのReduce Pop Motionを起動前にオンにすると、最初の絵のみを約83 msでフェードする。通常版が初期値。この設定は起動時に反映される。

## 構成と設定

- TitleScene のルート NormalBubblePopVfx を専用の描画先とし、TittleBubbleInteraction の TitleBubblePopController._popEffect に割り当てる。
- 本体は別の3つのParticle System。破裂用システムをクリック対象や巨大泡の破裂システムに登録しない。
- 1命中につき1粒の手動Emit。上限16。上限やVFXの欠落で追加描画できない場合も削除・SE・通知は維持。
- Simulation Space World、Scaling Mode Local、Transform等倍、Looping、Play On Awakeオフ、Culling Mode Always Simulate、Start Lifetime 4/30秒、Start Speed 0、Emission・Shape・Noise・Force・Velocity・Size over Lifetimeオフ。Color over Lifetimeは減動設定時のみ有効。
- RendererはBillboard、Sorting Order 5（通常泡0より手前、Canvas20と巨大泡破裂30より奥）。
- M_NormalBubblePopはURP Particles/Unlitを使用し、透明ブレンド、Flipbook Blendingオフ。画像はPoint・Mip Mapなし・圧縮なし。
- 既存配列を再利用し、追加するサイズ計算と粒子の発生は命中時のみ。クリック単位でGameObjectを生成しない。コルーチン、非同期タスク、追加パッケージなし。
- 別ルートの演出はコントローラ無効化時に停止・消去する。再有効化時は次の命中で再生する。シーンの破棄とともに解放される。

## テストと合格基準

実行結果は未取得。以下は期待値。既存テストも含めUnity上で実行する。

### EditMode — NormalBubblePopConfigurationTests

| テスト名 | 検証目的 |
|---|---|
| HitSettings_UseReferencePaddingAndMinimumRadius | 初期値、正投影、Billboard、Pivot、単一サイズ、描画順 |
| SourceImage_VisibleBoundsStayCentered | 元画像3枚の四辺の透明余白と中心 |
| PopEffect_IsSeparateFromTargetsAndGiantBurst_AndBehindUi | 保存済み参照、シーン所属、スケール、描画順 |
| PopEffect_OnlyEmitsOnDemand_AndExpiresOffscreen | 無入力時発生なし、寿命・上限・モジュール設定、画面外更新 |
| TextureSheet_VisitsAllFourFramesInOrder_Once | Lifetime、4コマ、開始0、1周、カーブ中央のフレーム番号 |
| Material_UsesUncompressedPointFilteredSheet | 正しいShader、画像・サイズ・Point・圧縮・ミップマップ |
| Sheet_HasOpenCenter_AndFadingFragments | 先頭2コマの幅22・29px、実PNGの透明中心、コマ間余白、破片の減少、左上の最後の光 |
| ReducedMotion_IsOptIn_WithFadePrepared | 初期OFF、フェード設定の準備 |
| PopSounds_KeepSevenEqualWeightsAndOriginalVolume | 7本の音源、順序、各Weight 1、音量0.7 |

### PlayMode — NormalBubblePopEffectTests

| テスト名 | 検証目的 |
|---|---|
| OffsetClick_EmitsOneStationaryEffectAtBubbleCenter_BeforeNotification | 端への押下でも正しい中心位置に1粒、イベントより先に発生、速度・寿命 |
| EffectWidth_TracksCurrentDiameterWithoutPixelFloor | 540～1440pxの投影、大小、補助から独立した105%・138.4% |
| TransformedSource_EmitsAtWorldCenter_WithScaledSize（2例） | Local/Custom座標からWorldへ変換、スケール反映 |
| MinimumHitRadius_RejectsOutside_AcceptsBoundary | 半径12pxの境界と範囲外 |
| Overlap_UsesWinningBubbleSize_AndLeavesOtherBubbleAvailable | 重なった泡の優先順位、他の泡と演出に影響しない |
| Padding_ScalesWithViewportHeight | 4つのカメラ高さで余白の内外 |
| Outline_AcceptsCardinalAndDiagonalClicks | 上下左右と斜め、旧判定外の輪郭補助 |
| Overlap_VisibleBeatsCloserPaddingAcrossSystems | 2系統の登録順を反転しても可視円を優先 |
| EqualDistance_UsesFirstSystem | 同心なら先に登録した系統 |
| MovingAndGrowing_UsesCurrentPositionAndSize | 1秒を30、60、120分割して移動・拡縮し、古い位置の拒否と破裂寸法を検証 |
| BlockedOrDisabled_IgnoresClick_ThenConsumesOnce | ロック、無効化、復帰、同じ粒子への連続入力 |
| InvalidClickAndInactiveSource_DoNotConsumeBubble | 非数座標と非アクティブな発生源を無視 |
| DestroyedSource_OtherSystemRemainsClickable | 発生源破棄後も別系統で処理を継続 |
| Afterimage_IsNotClickable_AndExpiresWithoutFurtherInput | 残像の非当たり判定、寿命経過と再発生 |
| FullEffectPool_PreservesNotifications_SecretLockAndRecovery | 16粒の上限、10個目の発動、演出中非加算、解放後と寿命経過後の復帰 |
| Disable_ClearsEffect_ReenableRestartsWithoutDuplicateNotification | 無効化で消去、再有効化で再発生 |
| MissingEffect_DoesNotBlockPop | 未設定でも破壊通知が続く |
| InactiveEffect_IsSkipped_AndRecoversWhenActive | VFX無効時と復帰 |
| MiswiredEffect_DoesNotEmitIntoOrStopSource | 誤った参照で元の泡を停止しない |
| ReducedMotion_StaysOnFirstFrame_WithShorterLifetimeAndFade | 減動時に初期フレーム・寿命・フェードを設定 |
| DestroyedEffect_DoesNotBlockNextPop | VFX破棄後も削除・通知 |
| DestroyedCamera_IgnoresClickWithoutConsumingSource | カメラ破棄後の安全な無視 |

TitleBubblePopControllerTests の Transition_HeldPressDoesNotCarryOver_NewPressPopsOnce は遷移中の押しっぱなしと解除後の再押下を検証。実マウスの代わりにInputTestFixtureで仮想入力を作る。UI上や空振りは通常泡の破裂がゼロ、押下は1粒、解放で増えない。
この入力テストでは模擬VFXのsimulationSpeedを0にして寿命切れによる不安定さを避けている。短い寿命は別のPlayModeテストでSimulateを使って検証する。
既存の TitleBubbleSecretTriggerTests、TitleSceneInteractionTests、巨大泡・ロゴ・シーン設定テスト、および遷移関連テストを回帰確認する。

### 手動確認

UnityでTitleSceneを開き、1920×1080のGame ViewでPlay。v5導入済みでは初回演出が終わってから操作する。

| 操作 | 合格基準 |
|---|---|
| 左右の大きな泡と中央の小さな泡を複数回割る | 押した瞬間に割れ、音と絵のずれを感じにくい。輪郭の変化が見え、約0.13秒で消える。カーソルから破片が見える |
| 泡の中心・縁、重なる泡、空白、破裂後の位置を押す | 1押下1個、対象位置に演出。空白・残像のみの箇所では破裂、SE、BubblePopped通知なし。受付可能な背景では[水の輪・微細な泡・ハイライト](UNDERWATER_CLICK_FEEDBACK.md)のみ発生 |
| 数秒間連打、押しっぱなし | 押下ごとに独立して反応、押しっぱなしで反復なし、取り残された残像なし |
| 泡を10個割り、隠し演出を最後まで実行する | 抽選・発動SEが従来どおり。巨大泡は4クリックで破壊、小気泡12個の演出は変更なし |
| ロゴ上、スタートボタン、ダイブ演出、通常のゲームプレイ、リトライ・タイトル復帰 | 意図しない泡の消滅やSEがなく、UIと遷移が従来どおり。v5では幕の間の入力禁止を維持 |
| 720pと1080p、30/60/120 fps付近、画面端、明暗の背景 | 可能なフレームレートで確認。小泡も開いた形が読める。マゼンタ表示や隣のコマ混入、白い全画面明滅がない |
| BGMと同時にSEを聴く | 原音7種のばらつきも含め、聞こえ方が適切。連打や発動SEの重なりで不快な音・クリップを感じない |
| Play開始前にReduce Pop Motionをオンにし、Playし直す | 開いた縁の位置が変わらず、短いフェード。判定・SE・通知は同じ。確認後はOFFに戻す |
| Profilerで待機中と連打中を比較 | CPU、GC Alloc、GPU、Frame Debuggerで描画負荷を確認。追加コード由来のクリック外のGC Allocなしを目標にする。基準値は同じ実機で記録する |

手触り感・見た目・聴感、児童の反復操作への効果は自動テストの合格だけで判断しない。現行と比較して本人が違いを評価すること。

## 参考

- [Unity GetParticles](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ParticleSystem.GetParticles.html)
- [Unity SetParticles](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ParticleSystem.SetParticles.html)
- [Unity Texture Sheet Animation](https://docs.unity3d.com/6000.0/Documentation/Manual/PartSysTexSheetAnimModule.html)
- [Unity Simulate](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ParticleSystem.Simulate.html)
- [Unity MainModule.cullingMode](https://docs.unity3d.com/6000.0/Documentation/ScriptReference/ParticleSystem.MainModule-cullingMode.html)
- [Microsoft C# identifier names](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/identifier-names)

## 制約

Unityでのコンパイル、インポート時のシリアライズ、各テスト、実描画と音の同期は未確認。保存済みのシーンと既存の巨大泡用マテリアルを参照して作成した。
粒子の更新間隔は実際のフレームレートとUnityのシミュレーション時間によるため、処理落ち時に全4コマ表示できる保証はない。
既存のAudioSource.PlayOneShotの音の重なりは従来と同じ。極端な連打の聴感や実機性能に問題があれば計測を基に調整する。
