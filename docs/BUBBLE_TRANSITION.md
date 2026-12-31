# 浮上トランジション v8

## 組み込みと設定

Unity 6000.6.8f1を閉じ、変更を退避した作業ブランチで同梱READMEの手順でv7に差分を適用する。既存のUniTask、Input System、uGUI、Test Frameworkを利用する。追加素材・パッケージは不要。開き直してコンパイルエラーとMissing Scriptがないことを確認する。

- Build ProfilesにTitleScene、MainScene、ResultSceneが有効な状態で登録されていること。
- Assets/Prefabs/Transitions/BubbleTransitionSettings.asset をTitleManagerとResultManagerが共有する。両シーンに手動でオーバーレイを置かない。
- TitleManager のDisplay CameraはMain Camera、Display CanvasはタイトルのCanvas、EventsはEventSystemのGameObject、Bubble PopはTittleBubbleInteraction。カメラにAudioListener、CanvasにGraphicRaycasterが必要。タイトルの音源はPlay On Awakeを無効にする。シーン参照はパッチ設定済み。
- Cover Seconds 0.45、Reveal Seconds 0.35、Return Tail Seconds 0.10、Lead In Seconds 0.10。初回はIntro Seconds 1.20、Intro Tail Seconds 0.24。復帰の基本0.90秒にはロード待ち、描画確認フレーム、押しっぱなし待ちは含まない。30fps未満では急な位置飛びを抑えるため演出時計が遅れる。
- Preload Titleは廃止。旧assetの値は読み取らない。タイトルBGMのLoad In BackgroundとDefaultのPreload Audio Dataを両方オンにしてApply。Load TypeはDecompress On Loadを維持。Editor Hold Secondsは通常0。3または10で遮蔽待ちを延長できる。これはメインスレッド停止の再現ではない。
- Wave Height 0.045（画面高比、範囲0.01〜0.055）、Emission Scale 1（0.5〜1.5）。Light Opacity 0.24、復帰時は展開に合わせて光芒を強める。色は既存のDeep/Middle/Surface Colorを共有。
- Depthsの順序はBubble_1、2、3。Count 64/48/36、Size 58–88/106–152/184–260、Rise Speed 1.72–2.03/2.12–2.65/2.8–3.36、Opacity 0.30–0.50/0.53–0.73/0.75–0.94、Sway 16/30/45。初回と共有のため復帰時はCountに0.34/0.46/0.17とEmission Scaleを掛け、既定22/22/6枠。Sizeは0.48/0.66/0.92倍、速度は0.91/1.05/1.18倍に退場時刻から求めた下限を適用。Sizeは1080p基準の画像全体の幅。大きな泡は左右を優先する。

## 実装と変更理由

- ResultManagerでの先読みを廃止。復帰を受理したときだけTitleScenePreloaderでAdditive読み込みを開始。リトライ時に非表示タイトルを読み込まない。
- 音源がLoadingなら完全遮蔽のまま泡を進める。TitleManagerのStartと音源の待機が終わってから表示と再生を開始。初回起動は従来経路。
- 遠景の発生期限は上端までの距離÷速度に加速損失の上限0.42/k秒を加えて逆算。最初の泡をボタン中心に固定し、光の筋と波紋は既存の水流メッシュの頂点色で表現。待機で再利用した枠はいつ発生が止まっても退出できるよう初速を決める。待機が長いと遠景も速くなるため、速度差と密集感を録画で比較する。
- TitleManagerは追加読み込み時だけカメラ、Listener、UI、EventSystem、通常泡入力、BGMを保留し、sceneLoadedで既存Rendererを非表示にする。FixedGameResolutionは既に同一設定なら追加読み込み中の再設定を省く。
- BubbleSceneTransitionが入力を遮断し、Overlay Canvas（1100）を維持。水流の不透明領域が全列を覆うメッシュを生成し描画機会を経た後、タイトルStart完了を待ち、旧入力と音声を止めて新カメラを先に有効化。表示移管後に発生を止め、全泡退場と基本時間経過後に旧シーンを解放。フォーカスとボタン解放を確認して操作を戻す。
- BubbleWaterFlowLayerは標準uGUIの49列×15頂点で泡の間を覆う。端は透過、内部は色と波が動く。不透明域の上下各1行の余裕を全列で判定する。専用シェーダーのビルド設定依存を避けた。画素の実測判定ではない。
- BubbleCurtainEffectとBubbleCurtainLayerが先行泡、加速、発生範囲、二重の横揺れ、光芒を制御。最初の3個はボタン付近、以降は画面下端。遮蔽待機中は上端を出た枠だけ再利用。初回は既存の専用カバーと泡の設定を維持。DiveSceneTransition、通常泡破裂、ロゴ、巨大泡のコードには変更なし。

## ゲーム開始・リトライ時の潜水音（#58）

- タイトルの「スタート」とリザルトのリトライでは、`DiveSceneTransition` が遷移を受け付けたときだけ `_diveSE` を1回再生する。音量は共通Prefabの0.6を維持する。操作解禁時の `GameManager._startSE` は別の合図。
- EditMode の `Scenes_UseSharedSettings` で両シーンの潜水音の参照先が各1個であることを、PlayMode の `StartGame_PlaysDiveOnlyOnAcceptedInput` と `Retry_WithoutTitleLoad_UnloadsResult` で受付前・受付時・連打時の再生を検証する。
- Editor と WebGL で開始とリトライを繰り返す。連打しても潜水音が重ならず、シーン切り替えや演出オブジェクトの破棄で余韻が途切れないこと、BGMのフェードや操作解禁の合図を聞き取れることを確認する。

## 検証順序と合格条件

1. 作業前にセーブデータを退避。Window > General > Test RunnerでEditModeのBubbleTransitionConfigurationTests、PlayModeのBubbleTransitionPlayModeTestsを実行。既定設定で全件成功、Consoleに例外・参照切れ・重複警告なし。続けて既存の両モード全件を実行。テストは実シーンとPlayerPrefsを使うためシーンを保存する。
2. 初回起動で1.20秒の登場が1回。通常泡、連続クリック、巨大泡、隠し演出、ロゴ、スタート、ダイブが動く。リザルトでランキング内外、スキップ可否、連打、ゲームクリアとゲームオーバー、リトライをそれぞれ検証。追加読み込み中のBGM・タイトル映り込み・入力・スコア更新なし。リトライ後はMainSceneのみがゲームシーンとして残る。
3. 60fps以上で録画し、入力時にボタン付近から1個、約35ms後と75ms後に後続。0.10秒から扇状に広がり、手前が奥を追い越す。格子、同じ塊の平行移動、白い点滅、急な音量変化なし。画面下から開き、最後の泡が抜けるまで操作不可。戻った後に通常泡、巨大泡、スタートが操作可能。マウス、タッチ、Submit長押し、フォーカス離脱・復帰も試す。
4. 16:9、4:3、21:9、30/60/120fpsで確認。Editor Hold Seconds 0/3/10で各3回。遮蔽中に泡と水流が毎描画フレーム進む。コマ送りで四隅まで背後の文字が見えず、切替に伴う色飛び、泡の再配置、カメラ不在、二重演出なし。終わったら0に戻す。
5. 同じ端末・解像度で同じ音源設定のv7とv8を比較。EditorとDevelopment BuildでProfilerのCPU Usage Timeline、Rendering、Memory、GC Allocを記録。Deep Profileを切り、リザルト開始からタイトル操作復帰まで記録。BubbleTransition.PrepareTitle（Renderer非表示区間）、Hold、PresentTitle、StopEmission、UnloadResultの周辺で長いフレームを選び、Loading、Awake/Start、UI再構築、GC、描画待ちを照合。初回と10往復後の最大フレーム時間、常駐メモリ、描画回数を比較。リザルト側に停止が移っていないこと。60fps対象機で16.67ms以内、定常演出更新0B/frameを目標。目に見える停止、継続的なメモリ増加、持ち越し入力は不合格。
6. 設定欠落、タイトルのカメラ欠落、演出オブジェクト破棄時はConsoleと復帰可否を確認。失敗時に操作不能や無音が残らないこと。設定破損試験はシーンのコピーで行う。

## 未確認事項

Unity実行、見た目、フレーム時間、メモリ、音量、実機入力は未確認。復帰中は2シーンが同時常駐し、非表示の背景ロジックも更新される。新たにStart以降に生成されるRendererや独自入力を追加するときは非表示制御を追加する。メインスレッドが止まる環境では動きを保証できない。音源がLoadingのまま戻らない場合は待機が続く。Failedは待機対象外で音が出ない可能性がある。端末別のAudio設定も確認する。

## フレーム測定

PlayModeのReturn_FrameIntervalsAt60HzはExplicit指定。60Hzの対象環境で単独選択しRun Selected。Consoleのframes、p99、maxを保存する。入力処理からロック解除まで実時間で測る。最大33.33ms（1/30秒）以下、p99が25ms以下。50ms・100ms以上の停止も必ず不合格。30fps設定でこの基準を判定しない。Test Runner自身の負荷、フォーカス、垂直同期、初回読み込みが影響する。録画なしの実機計測も併用し、コマ送り用の録画は別に取る。コルーチン間隔では同じ映像の再提示を検出できない。

60fps録画で入力、完全遮蔽、タイトル表示開始、最終泡の退出、入力復帰の時刻を記録。各層1個以上を追い、同じ個体の高さが途中で戻らず、境界の前後で位置・サイズが飛ばないこと。タイトルが開くときロゴが大泡に隠れ続けないこと。同じ端末で初見の人に説明なしで操作してもらい、押した場所から浮上して戻る流れが伝わったか、密集の不快感や待たされる印象がないかを自由回答で記録。違和感が出た時刻と端末条件を残し、数値合格だけで演出を承認しない。

## v8の追加検証

- BubbleTransitionSettings の Surface Detail Opacity は0.8、Outward Drift は1。Editor Hold Seconds は通常0。復帰時はボタン中央から発生する波紋が約0.18秒で収まり、ボタン側の水流が先行する。0.45秒で完全遮蔽し、待機後0.35秒で中央から視界を開く。残り0.10秒を含め泡が全て退出するまで入力を遮断。内側からの描画順は水流、光芒、水際の反射、泡3層、入力遮断。初回は専用カバーを維持。
- Editor再生とWindowsビルドのプロセス起動をそれぞれ3回録画。初回のゲーム映像が全面遮蔽で、ロゴが一瞬先に出ず、泡が上がりながら1.20秒を基本に開くこと。通常復帰では初回演出が再生されないこと。初回が映らない場合は起動直後のProfilerとGameビュー表示時刻を比較。カバーのアルファ値を調べる自動テストだけでは表示確認にならない。
- 復帰を10回確認。最初の泡は毎回ボタン位置にあり、後続の配置は変化する。先行泡を追い越す動き、ロゴ中央が読みやすくなること、反射が強く点滅しないこと、画面端での泡の出戻りや水面境界の分離がないこと。待機3秒と10秒も試す。通常テストはEditModeとPlayModeを個別実行後、各モードで全件実行。失敗0、既知の無効テストとExplicitは別記。
- Return_FrameIntervalsAt60Hz を60Hz対象機で初回と連続10回に分けて記録。各回とも最大1/30秒以下かつp99が25ms以下。59件ではp99は最大値になる。worstは最大間隔の両端のUnityフレーム番号、firstは入力、coveredは遮蔽進捗1到達、presentは表示移管開始、drainedは退出完了。over25は25ms超、atLeast50は50ms以上の件数。境界をまたぐ場合はProfilerの前後フレームと突き合わせる。単一処理の所要時間とは断定しない。測定条件とXMLを残す。

## タイトル復帰のProfiler診断（Editor、単独実行）

編集シーンを保存。Window > Analysis > Profiler の対象を Play Mode にし、
CPU Usage の Timeline を記録する。Deep Profile と Call Stacks は最初はオフ。
履歴は開始区間が残る長さにする。Test Runner の PlayMode で BubbleTransitionPlayModeTests の
Profile_C_LoadOnly（読み込み）と Profile_D_FullReturn（通常復帰）を順に各1回 Run Selected。
各回の終了直後に記録を止め、Profilerの記録を別名で保存してから次を記録する。
Consoleのpathにある Profile_Bubble_C または Profile_Bubble_D のtxtとcsvを同じ組で保存する。
必要なら GC.Alloc の Call Stacks だけ有効にして別記録を取る。設定を元に戻す。
テストはProfilerの録画操作をしない。profileValid=True は時刻順と遷移の成立を表し、
Profiler記録の有無や速度の合格を示さない。通常のTraceとReturnの性能判定は記録を止めて行う。

- firstFrame / requestFrame / loadedFrame / worst はゲームのフレーム番号。
  Profilerの表示番号との一致を仮定せず、BubbleTransition.LoadSceneAsync を起点にCSVと照合。
- callMs は要求直前からAPI復帰直後まで（計測処理を含む）。waitMs はその後の完了通知までの経過時間。
  両方とも単独のデシリアライズ時間ではない。firstGcBytes / worstGcBytes は区間末の
  GC Allocated In Frame の最終値。-1は欠測。GCの停止時間・割り当て元はTimelineで別途確認する。
- 開始区間と最大区間で Main Thread、ロード用スレッド、EditorLoop、GC、描画待ちを比較。
  Seaweed.BuildStrip 内の Seaweed.VerticalRange は可視範囲の検索であり、配列読み込みを含まない。
  親子の時間を合算しない。配列の読み込み元が見えない場合は未特定とし、容量だけで原因を決めない。
- Editor固有負荷の切り分けには同じ端末でDevelopment Buildの通常復帰も記録し、同じマーカーを比較する。
