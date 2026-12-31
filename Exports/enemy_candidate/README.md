# 海の強敵図鑑　よけろ！たいやきくん

[4種の比較図](00_FieldGuide.png)　・　[通常背景](01_Normal.png)　・　[暗転背景](02_Dark.png)　・　[遊泳動画（15.6秒）](03_Swim.mp4)

[調整前後の比較](04_BeforeAfter.png) では、左が初版、右が調整後です。4種とも濃紺の輪郭を太くして、歯、目、背中の反射と影の境目を明確にしました。

## アミキリの出現設定

MainScene の EnemyManager にある **Enemy Spawner → Bluefish Spawn Interval** で、アミキリが1匹ずつ現れる間隔を秒単位で指定できます。初期値は **0.6秒** です。0.3秒にすると出現回数が約2倍になり、0で停止します。ツマグロとノコギリザメの出現間隔は変わりません。

アミキリは出現時の高さを維持し、左へ直進します。通常敵と同じ速度変化と泳ぎを使います。ムラサメモンガラ、ロウニンアジ、オニカマスは比較用の候補です。

## 実際の攻撃行動とデザイン

ここでは相手に向かって攻撃する場面が記録された魚を選びました。魚同士の攻撃、捕食、繁殖期の防衛を区別しています。人への危険度の順位ではありません。

### 大型 01　[ロウニンアジ](sprites/LargeEnemy_GiantTrevally.png)　*Caranx ignobilis*

パラオでロウニンアジが成魚のツマグロ2匹に体当たりし、致命傷を負わせた観察例があります。ツマグロはゲームの通常敵と同種です。突進の先端に分厚い額を置き、閉じた口と暗い銀色の体で重量感を出しました。金色の反射は暗転時に背中を見失わないための演出です。

出典は [Lethal Ramming of Sharks by Large Jacks](https://laro.lanl.gov/esploro/outputs/journalArticle/Lethal-Ramming-of-Sharks-by-Large/9916364919603761) と [Fishes of Australia の形態解説](https://fishesofaustralia.net.au/home/species/4268) です。

### 直進 02　[アミキリ](sprites/NormalEnemy_Bluefish.png)　*Pomatomus saltatrix*

水面付近で群れが小魚を襲い、鋭い歯と強いあごで獲物を食いちぎります。青緑の背、銀色の腹、開いた口を描きました。動画では開始位置と尾びれの位相をずらし、2匹が続いて迫る様子を見せています。

出典は [NOAA Fisheries の Bluefish](https://www.fisheries.noaa.gov/species/bluefish) と [消費者庁の魚介類名称資料](https://www.caa.go.jp/policies/policy/food_labeling/meeting_materials/assets/food_labeling_cms202_250731_08.pdf#page=14) です。

### 大型 02　[オニカマス](sprites/LargeEnemy_GreatBarracuda.png)　*Sphyraena barracuda*

待ち伏せから短い加速で獲物を捕らえます。離れた2枚の背びれ、銀色の細長い体、体側下部の黒い斑点と長い歯を強調しました。ノコギリザメより上下に薄く、直進する軌道を読みやすい形です。画面内での待機や追加の加速は設けていません。

出典は [フロリダ博物館の Great Barracuda](https://www.floridamuseum.ufl.edu/discover-fish/species-profiles/great-barracuda/) です。

### 追尾 01　[ムラサメモンガラ](sprites/NormalEnemy_PicassoTriggerfish.png)　*Rhinecanthus aculeatus*

繁殖期には卵を守るため、自分より大きな相手にも向かっていき、噛みつくことがあります。黄色い口、目の上の青い線、腹の斜めの黒帯を残しました。近づいたときだけ進路を曲げる通常敵の挙動と相性がよい候補です。

出典は [沖縄美ら海水族館の観察記事](https://www.churaumi.okinawa/blog/1725587072/)、[同館の魚類図鑑](https://churaumi.okinawa/fishbook/00000143/) と [Fishes of Australia](https://fishesofaustralia.net.au/home/species/769) です。

## 比較用データ

- 通常・暗転画像は同じ配置です。左にたいやき、中央上に通常候補2種、右中央と中央下に大型候補2種を配置しました。紫のノコギリザメと右下のツマグロは比較用です。
- 動画の冒頭は既存敵と候補を拡大し、通常敵を0.60秒、大型敵を0.80秒周期で再生します。7.6秒からは実寸の移動例です。背景の暗転と出現間隔を短縮し、たいやきの回避経路を設定した合成映像です。Unityでの録画や当たり判定の検証は含みません。
- [sprites](sprites/) は左向きの先頭コマ、[swim](swim/) は透過PNGシートです。上段00〜03、下段04〜07の順で、顔を固定し、胴の後半から尾びれへ動きを伝えています。拡大縮小はPointを想定しています。

| 枠 | 1コマ | シート | PPU / 倍率 | 1周 |
|---|---|---|---|---|
| 通常 | 384×288 | 1536×576 | 936.63715 / 3.5 | 速度に応じて0.75〜0.50秒 |
| 大型 | 768×432 | 3072×864 | 1548.8969 / 6.2 | 0.80秒 |

4種とも8コマがすべて異なること、頭部の固定、外周の透明余白、孤立画素がないこと、既存の判定開始点が絵の内側に入ることを確認しました。アミキリは専用の25頂点の判定を設定しました。他の3種を採用する際は魚種ごとに全8コマで共通する内側に判定を作る必要があります。特にロウニンアジの厚い胴とオニカマスの細い腹で既存サメの判定を使い回すと、絵と判定がずれます。

[現行の遊泳仕様](../../docs/ENEMY_SWIM_AND_HITBOX.md)　・　[原画の生成プロンプト](prompts.txt)
