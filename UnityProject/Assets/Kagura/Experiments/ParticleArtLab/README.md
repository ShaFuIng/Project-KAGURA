# Particle Art Lab (Unity) · ENV-01 櫻花 · E 區鳥居 v001

獨立實驗資料夾，不在 Build Settings。正式場景、HiFi Idle、ToriiPass 的檔案都不修改（建構器只「另存」ToriiPass v005 場景的副本）。

## 建立 / 重建
選單 `Tools/Project KAGURA/Experiments/T05 Particle Art Lab/Build Scene (ENV-01 sakura, zone E)`
（batch：`-executeMethod Kagura.Experiments.ParticleArtLab.EditorTools.ParticleArtLabBuilder.RunBatch`）
1. 讀 `ArtSource/Approved/VFX/env01_sakura_v001/px64/env01_64_v001.json`：approved=true、64×64，核對圖集與 8 張單圖 SHA-256。
2. 只複製 256×128 圖集到 `Art/env01_64_v001/`：Sprite Multiple（8 格，依 manifest 左下原點矩形）、Full Rect、中心 pivot、Point、無 mipmap、無壓縮、Alpha Is Transparency、PPU 100。128 版與原圖不匯入。
3. 開 `ToriiPass/Scenes/ToriiPassTest_v005.unity`，加入櫻花與面板，另存為 `Scenes/ParticleArtLab_E_v001.unity`。相機、角色（含使用者 preset、探索 idle）、gate_back → 角色 → 櫻花 → gate_front 完全沿用。

## 操作（Play 後）
| 鍵 | 功能 |
|---|---|
| Space | 暫停 / 繼續 |
| R | Reset（清空、用同一亂數種子重播，預設預熱 20 秒，讓遠景層也鋪滿） |
| H | 隱藏 / 顯示面板 |
| L | 八款靜態排列（目前尺寸） |
| 0 / 1 / 2 / 3 | 無風 / 微風 −65 / 強風 −150 / 逆風 +65 |
| V | 第一輪 / 第二輪外觀切換（保留目前風向，方便同鏡頭比較） |
| A / D | 移動角色（ToriiPass 原功能） |

面板每個滑桿顯示即時數值並有 ↺（回預設）；「All defaults」全部回預設；Save / Load preset 存 `Presets/sakura_lab_user.json`。

## 第二輪外觀（預設）
- **樹冠範圍源**（中景，16 px）：建構器從已核准 `shrine_estate_v005/gate_back.png`（唯讀）找出櫻花粉色像素，8 px 格點取樣，存進場景（約 456 點）。每瓣從隨機花朵點 ±4 px 出生，3 瓣/秒。
- **環境層**（整個畫面，1.2 瓣/秒）：從畫面上緣與上風側外面進來；70% 是遠景（12 px，使用者 2026-12-16 指定；原 8 px、速度 ×0.6、不透明度 0.7、再壓暗 0.8、排在角色後面），30% 是中景。各區可用「Ambient rate」單獨調，0 = 只有樹。
- **近景**（24 px、速度 ×1.5、排在 gate_front 前面，0.25 瓣/秒）：直接掉出畫面下緣，不落地。
- 出生淡入 0.3 秒；夜間乘色 0.88（只會變暗，不會變亮）；中景落地線 Y=747 ±10 px，遠景在平台後緣 Y=718 ±10 px 很快消失（像落到平台後面）。
- 第一輪外觀 = `SakuraLabSettings.Round1()`：三錨點 2 瓣/秒、只有中景、無淡入 / 乘色 / 深度帶，跟第一輪審查時一樣。
- 已知限制：遠景排序在 gate_back 之上，所以飄過後方柱子時會畫在柱子前面（gate_back 是一整張圖，無法插到天空與柱子之間）。

## 第三輪：ENV-02 落葉（獨立測試）與 C 區神樂廣場
選單 `Tools/Project KAGURA/Experiments/T05 Particle Art Lab/` 下新增兩項（batch：`...EditorTools.ZoneLabBuilder.RunBatch`）。E 區場景與 ENV-01 匯入不會被重建。

### 落葉獨立測試場景 `Scenes/ParticleArtLab_LeafTest_v001.unity`
- 只借用 E 區畫面當背景，場景裡沒有櫻花。發射點是**人工指定的測試葉簇**（面板會標示 TEST MODE），不是任何區域的正式發射器。C、E 區場景都沒有落葉。
- `LeafField`：24 個子 ParticleSystem（遠 / 中 / 近 × 8 款）。先抽景深（25 / 70 / 5），再依該層權重抽葉型，出生後固定。04 銀杏在遠景權重強制為 0；04、07 可用開關停用，其餘權重自動重算。數值讀自 `spawn_weights.json`。
- 運動：鐘擺式擺盪（擺到兩端變慢）、每隔幾秒一次短滑翔（幾乎水平、側移）後接一次下墜、陣風時依風場的陣風強度往上托（超過下落速度就被捲起）。陣風峰值會多掉 1–3 片，間隔至少 8 秒。落地停留 0.8 秒再淡出 0.5 秒。
- 風：場景裡有櫻花時設定 `windSource` 就共用同一個風向；獨立測試場景用自己的風。其餘運動參數都獨立。
- 按鍵：Space / R / H / L（8 款 × 3 尺寸排列）/ G（手動陣風）/ 0 無風、1 微風、2 陣風、3 逆風。

### C 區場景 `Scenes/ParticleArtLab_C_v001.unity`
- 背景 `zonec_l00_back`（排序 0）→ 角色（10）→ 前景 `zonec_l20_front`（20）。花瓣：遠 5、中 15、近 25。相機、角色大小與 E 區相同。
- 櫻花沿用第二輪預設值與 E 區種子，樹上的花瓣只從 C 區自己的 1,150 個樹冠點出生。
- 角色站位：Z / X / C = X 405 / 816 / 1188，A / D 移動。
- 遮罩診斷：F1–F6 = canopy / drip / eave / ground / shelter / wet，F7 錨點，F8 全開全關，Tab 收起左側面板。疊色與標記點是執行時畫的除錯圖，不是美術素材。水系效果尚未製作，只驗證遮罩資料與事件位置。

## 單位
- 動態數值：E 區美術座標 px（1632×918，左上原點）。1 美術 px = 1/300 世界單位 = 1080p 下 1.176 螢幕 px。
- 顯示尺寸：1080p 螢幕 px，指未旋轉的 64×64 完整方格（含透明留白）。世界邊長 = px × 2 × orthographicSize ÷ 渲染高度；相機 size 1.53 → 16 px = 0.045333 單位。

## 架構
- `SakuraPetalField`：24 個子 ParticleSystem（遠 / 中 / 近三層 × 8 款；中景沿用第一輪的名字）（每款一個，Texture Sheet Animation 單一 Sprite），所以每瓣出生後造型固定，也能只顯示單款。系統不自動播放；`Step(dt)` 依序：發射（樹：樹冠點或第一輪三錨點；環境層；近景，間隔 0.4–1.6 × 1/頻率）、`Simulate` 計壽命、逐粒驅動位置 / 旋轉 / 翻轉（水平壓縮 + 背面 0.86 暗化）/ 落地淡出。固定種子可重現，與 FPS 無關。
- `WindField`：共用水平風，兩個不可公約正弦做陣風，依 X 延遲（陣風會「吹過」畫面）。之後雨、落葉、霧可讀同一風場。
- 材質：URP `Sprite-Lit-Default`（一般 Alpha 混合，白色乘色，無自發光 / 加亮 / 拖尾 / 光暈）。
- 正式版對應：一個 ParticleSystem + Texture Sheet Animation（Sprites 8 張，Frame over Time = Random Between Two Constants 0–1）即可取代 8 個子系統；翻轉用 3D Rotation 或 Size over Lifetime X；風用 Force over Lifetime 由腳本寫入。

## 測試
EditMode `Kagura.Experiments.ParticleArtLab.Tests.EditMode`；PlayMode `Kagura.Experiments.ParticleArtLab.Tests.PlayMode`（需 GPU，輸出截圖 / MP4 到 `KAGURA_PAL_EVIDENCE`，預設 `Evidence/ClaudeCode/T05/ParticleArtLab`）。
