# Project KAGURA｜環境特效技術資料

對應[公開簡報第 5–10 頁](https://shafuing.github.io/Project-KAGURA/vfx/#5)與 Unity 6000.3.24f1 的 KaguraFinalDemo。這份文件整合展示專案的 Docs/ENVIRONMENT、場景操作指南與公開簡報程式節錄。程式路徑供有完整專案的人定位，公開網站提供展示媒體及節錄。瀏覽器的曲線與網格是教學示意，影片取自 Unity。頁碼與報告分配不代表實作歸屬。美術生成使用 ChatGPT，素材處理、程式與測試有 Codex 和 Claude Code 協助。

## 頁面與影片索引

| 簡報 | 對應技術文件 | 公開影片 |
|---|---|---|
| [5　櫻花風場](https://shafuing.github.io/Project-KAGURA/vfx/#5) | 02、03 | [sakura](https://shafuing.github.io/Project-KAGURA/vfx/media/sakura.mp4) |
| [6　落葉](https://shafuing.github.io/Project-KAGURA/vfx/#6) | 03、04 | [leaves](https://shafuing.github.io/Project-KAGURA/vfx/media/leaves.mp4) |
| [7　降雨與水面](https://shafuing.github.io/Project-KAGURA/vfx/#7) | 05、06 | [Light](https://shafuing.github.io/Project-KAGURA/vfx/media/Light.mp4) · [Medium](https://shafuing.github.io/Project-KAGURA/vfx/media/Medium.mp4) · [Heavy](https://shafuing.github.io/Project-KAGURA/vfx/media/Heavy.mp4) |
| [8　環境光影](https://shafuing.github.io/Project-KAGURA/vfx/#8) | 07、08 | [off](https://shafuing.github.io/Project-KAGURA/vfx/media/off.mp4) · [on](https://shafuing.github.io/Project-KAGURA/vfx/media/on.mp4) |
| [9　分層霧](https://shafuing.github.io/Project-KAGURA/vfx/#9) | 09 | [fog](https://shafuing.github.io/Project-KAGURA/vfx/media/fog.mp4) · [hero](https://shafuing.github.io/Project-KAGURA/vfx/media/hero.mp4) |
| [10　角色受光與 URP 後製](https://shafuing.github.io/Project-KAGURA/vfx/#10) | 08、10 | [walk](https://shafuing.github.io/Project-KAGURA/vfx/media/walk.mp4) · [postOff](https://shafuing.github.io/Project-KAGURA/vfx/media/postOff.mp4) · [postOn](https://shafuing.github.io/Project-KAGURA/vfx/media/postOn.mp4) |

第 6 頁上方微風、下方陣風。第 9 頁左側關霧、右側開霧。第 10 頁兩段後製影片取自不同時刻，精確比較時需以 Unity 暫停在同一幀。第 5–10 頁原訂時間依序為 20、20、25、20、15、20 秒，合計 120 秒。

## 01　場景分層

LabStage（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/LabStage.cs`） 管理站位和角色水平移動。D 區角色由組合控制器對齊舞台的位置。地面座標使用美術像素，顯示解析度變動時不要直接拿螢幕像素當成發射位置。

D 區的 layers.json（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Art/zone_D_v001/layers.json`）、anchors_D.json 與 view.png 保留分層、錨點和整體構圖。zoned_l00_back_v001 與 zoned_l20_front_v001 分開繪製。mask_canopy、mask_ground、mask_shelter、mask_wet、mask_drip、mask_eave、mask_basin 分別描述樹冠、地面、遮蔽、濕面、滴水、屋簷及水面範圍。部分範圍已轉為取樣點及常數，修改 PNG 未必改變播放結果。

E 區參考 ToriiPassController（`UnityProject/Assets/Kagura/Experiments/ToriiPass/Runtime/ToriiPassController.cs`）。水平移過兩柱時，前景左柱遮住角色，後方右柱保留在角色後。用 E 區站位比較前後順序。

## 02　櫻花

C、E 使用 SakuraPetalField（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/SakuraPetalField.cs`）。檢查 emitMode 和 canopyPoints。樹冠模式需具備取樣點。每片花瓣保留自己的水平位置、下落、旋轉和風力倍率。更新時以當前 x 和模擬時間取樣 WindField，水平增量包含風速、個體倍率、狀態倍率及時間步長。C# 把存活粒子寫入 ParticleSystem.SetParticles。

操作 C 區 Sakura petals 和 Wind。固定風向後觀察不同花瓣的位移差異，再切 Reverse。實際結果也取決於既有粒子生命週期。

## 03　風場

SakuraLabSettings.cs（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/SakuraLabSettings.cs`） 定義共用 WindField。KaguraShowcase.ApplyWind 寫入各自的設定。雨和 C78 讀取落葉風場，櫻花讀自己的設定。展示風向不驅動角色九尾。

| 預設 | D 速度、陣風比例 | 櫻花速度、陣風比例 |
|---|---|---|
| None | 0，0 | 0，0 |
| Breeze | −65，0.35 | −65，0.35 |
| Gust | −110，0.90 | −150，0.60 |
| Reverse | +65，0.35 | +65，0.35 |

速度單位為美術 px/s，正值向右。Evaluate 中 v 為設定速度，T 為週期，x/W 為水平位置比例。v 為零時直接回傳零。

    u = t/T − 0.5 × (x/W) × sign(v)
    n = 0.5 + 0.5 × (0.65 sin(2πu) + 0.35 sin(2πu/0.37 + 1.9))
    s = n²(3 − 2n)
    speed = v × max(0, 1 + gust × (1.6s − 0.6))

D 區 T 為 5 秒。風向向右時兩端的取樣時間差為 2.5 秒。GustExcess 只取超出基準的正向部分，供落葉上揚使用。D 區 Trigger gust now 另加手動脈衝。

## 04　ENV-02 落葉 v003 與動態 v006

LeafField（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/LeafField.cs`） 負責生成、逐步移動與寫入粒子。LeafLabSettings（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/LeafLabSettings.cs`） 定義參數。D 區有 127 個樹冠點（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Art/zone_D_v001/canopy_points.csv`）。遠景葉在石路後緣消失，中景落在腳底線，近景可移出畫面。

1. 弱風時 idleDrift 依個別頻率、相位與振幅產生側向漂移，減少固定落點形成的直柱。
2. 橫速絕對值 a 在 40 以下時保留原值。超過時用 40 + 35 × tanh((a − 40)/35)，最後還原方向。75 px/s 限制的是這一步的基礎速度。
3. gustVx 在限速後加入。增強和回落的時間常數為 0.25 和 0.8 秒。單次上揚時間上限 0.6 秒，之後減弱抬升。
4. 以 Falling leaves 控制顯示。切換 None、Gust 或手動陣風，觀察速度與落地點。

## 05　R07 分層降雨

D 區使用 RainFieldR04.cs（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/RainFieldR04.cs`） 的 r07 和 r05Water 分支。原 RainField.cs 是舊版。ApplyRate 設定強度與 streakProfile，Step 推進模擬，WriteParticles 送到 27 個粒子群組。五個雨絲群組對應遠景、中後景、步道角色後、步道角色前和近景。

| ApplyRate | intensity | 雨絲抽樣保留率 | 步道水花尺寸倍率 | 水花 Alpha 倍率 |
|---|---|---|---|---|
| −1 None | 0 | 停止生成 | — | — |
| 0 Light | 0.40 | 0.55 | 0.72 | 0.84 |
| 1 Med | 0.55 | 0.75 | 0.86 | 0.93 |
| 2 Heavy | 0.70 | 0.90 | 1.00 | 1.00 |

R07Kept 依雨滴 ID 和當前分級篩選。步道水花使用同一個 ID 的結果，避免沒有對應雨絲的飛濺。實際水花尺寸另受景深和影格影響。None 讓既有雨滴自然落完；Rain streaks 只切換繪製。

## 06　水滴與表面互動

對照 RainFieldR04.cs（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/RainFieldR04.cs`） 的 Move、TileHit、MakeBead、DrawRipple 和 WriteParticles。

| 面板 | 作用 |
|---|---|
| Stone path splashes | 步道雨滴到達 endY 後產生短暫水花。以落點深度把尺寸從 0.6 插值到 1，再乘以雨量倍率。 |
| Roof / lantern / step splashes | impacts 控制屋瓦、燈籠頂蓋、台階及台座的飛濺。依場景定義的接觸位置計算。 |
| Eave + canopy drips, basin ripple | r05Visible 共用開關。屋簷與樹冠生成較大的滴水，水鉢內繪製漣漪。 |

水鉢的 mask_basin.png（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Art/zone_D_v001/mask_basin.png`） 已轉成 wetBounds 的水平區間表。美術 y 581–589 逐列檢查，排除石邊與水杓。重設構圖時需同步更新取樣區間。石板步道的效果是撞擊飛濺，目前沒有獨立的積水圓形漣漪。

## 07　森林受光與樹冠遮光

入口為 ZoneDLightC78.cs（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/ZoneDLightC78.cs`） 及 ZoneDLightC78Sprite.shader（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/ZoneDLightC78Sprite.shader`）。工具台 ApplyLight 設置 forestOn、lanternGlowOn 和 wetOn。SetC78 管理背景材質。

- 讀取 zone_D_light_c78（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Art/zone_D_light_c78`） 下的夜色遮罩、L02 森林遮罩、樹冠投影圖及浮點場。資料檔部分以 .bytes 保留，需由元件解碼。
- C78 的森林倍率為 1.00。夜色調整、樹冠遮光和冷色光分開計算。投影的遮擋值與接收面權重相乘。暗部保護取 RGB 最大通道，用 smoothstep(0.0006, 0.004, pk) 淡出近黑區的額外壓暗。
- 風影時間讀取森林時鐘。固定風場並暫停後切換 C78，比較樹幹、濕石與燈籠周圍。單看森林分量時保持燈火設定不變。

## 08　燈籠與角色受光

C78 的 L01 遮罩用 R 標記燈窗、G 標記周圍受光面、B 標記濕石反射、A 區分燈具。每盞燈有自己的亮度訊號。搜尋 Shader（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Runtime/ZoneDLightC78Sprite.shader`） 的 _L01Signal、halo、stone、wet、core 及 _C78K.y。額外暖光係數 0.78 只縮放燈光貢獻，森林倍率維持 1。

ZoneDReviewR02V007（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/ReviewR02V007/ZoneDReviewR02V007.cs`） 管理角色與九尾的燈光及腳底接觸陰影。工具台 ApplyLight 對背景的 C78 材質、角色燈具與陰影各自切換。移動角色經過中央燈籠，檢查白髮、尾巴邊緣與鞋底。

濕石動態亮帶來自燈光。此展示未部署 R03 的長投影或角色鏡像倒影。相機 Bloom 另見相機後製。

## 09　D 區 F01–F05

ZoneDFogStack.cs（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Fog/Runtime/ZoneDFogStack.cs`） 在 C78 更新後讀取森林時鐘。工具台的 ApplyFog 把總開關、各層狀態與濃度寫給元件。D 預設開，Character 預設關，C、E 沒有本組遮罩。

| 層 | 來源 | 預設值與範圍 |
|---|---|---|
| F01 Forest Depth | 遠、中景深度遮罩 | C，t01 = 0.82 |
| F02 Ground Mist | 近地面流動薄霧 | k02 = 1，cap02 = 0.42 |
| F03 Light Scattering | 既有霧中的冷光與暖光 | C，k03 = 1。需有 F01 或 F02 |
| F04 Foreground Fog | 覆蓋樹幹與角色的前景霧 | C，k04 = 0.25，cap04 = 0.60 |
| F05 Camera Mist | 偶發掠過的近鏡頭霧 | B，p05 = 0.04 |

### 合成順序

- ZoneDFogStackSprite.shader（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Fog/Shaders/ZoneDFogStackSprite.shader`） 在原 C78 執行期材質中計算光影，再合成 F01–F03。C78 關閉時背景霧不顯示。F03 單獨開啟而沒有前兩層時沒有可散射的霧。
- ZoneDFogNear.shader（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Fog/Shaders/ZoneDFogNear.shader`） 在角色前用 SrcAlpha / OneMinusSrcAlpha 混合。兩張 Sprite 依場景排序計算，沒有依角色輪廓挖洞。C78 關閉時仍可見 F04、F05。
- Art（`UnityProject/Assets/Kagura/Experiments/ParticleArtLab/Fog/Art`） 的兩份 .bytes 是遮罩來源。無風時森林時鐘停止，靜止的霧仍可見。Volume 是後續相機處理。

### 重現

D 選 Full FX 和 Breeze，保持 C78 開啟。展開 Fog / Atmosphere，逐層加回 F01 到 F05。看林間、樹根、燈旁、腳踝和鏡頭前方。Fog Density 在 0–200% 間調整，Reset Fog 回到 100% 和五層全開。比對霧氣時固定相機後製設定。



已知限制：歷史 S3 f585 的 LDR 與 HDR 各記錄 2 個像素超過 3 階差異。使用者已接受此差異。舊測試仍記為未通過。展示載入檢查沒有重跑逐像素 S3。

## 10　相機後製

展示 Profile（`UnityProject/Assets/Kagura/Showcase/Settings/VP_KaguraShowcase.asset`） 是初始序列化設定。KaguraShowcase.ApplyPost（`UnityProject/Assets/Kagura/Showcase/Runtime/KaguraShowcase.cs`） 配置 Camera 的 renderPostProcessing、Volume Layer Mask、HDR、Volume.enabled 與 weight。調整 volume.profile 的執行期副本，切換每項 Override。查設定時以此資產和實際執行期狀態為準。

| Override | 初值 | 觀察區域 |
|---|---|---|
| Bloom | threshold 0.85，intensity 1，scatter 0.55 | 燈籠高亮外緣 |
| Color Adjustments | post exposure +0.2，contrast +10，saturation +12 | 深藍森林與暖光的色彩差 |
| Vignette | intensity 0.25，smoothness 0.45 | 邊角暗化 |

將 C78 固定開啟，Pause 後切換 Post Processing，將 Volume weight 設為 0、0.5、1。權重控制各項參數的混合，輸出亮度不一定呈線性。單獨比較燈光時需保持後製不變。

## 場景與工具台

以 主場景（`UnityProject/Assets/Kagura/Scenes/KaguraFinalDemo.unity`） 啟動。工具台 KaguraShowcase（`UnityProject/Assets/Kagura/Showcase/Runtime/KaguraShowcase.cs`） 保留單一實例。表格中的場景名相對 Assets/Kagura/Scenes。

| 按鈕 | 載入場景 | 可觀察功能 |
|---|---|---|
| Character | KaguraFinalDemo | 使用 D 區，停用環境特效，保留角色 Idle、眨眼與後製。 |
| C Sakura shrine | KaguraFinalDemo_C | 櫻花、風與神樂廣場。 |
| D Rain forest | KaguraFinalDemo | 初始場景。九尾 v007、落葉、雨、手水舍、C78、受光、接觸陰影與 F01–F05 霧氣。 |
| E Torii (beta) | KaguraFinalDemo_E | 鳥居前後遮擋與櫻花。只提供基本操作。 |

### 控制

- H 隱藏或顯示工具台。A/D 或方向鍵移動角色，Z/X/C 對應站位。依場景可用元件顯示控制項。舊實驗面板的按鍵不適用。
- Original 關閉展示特效，包含 Idle 與後製。Full FX 套用整組預設效果。Reset defaults 重新載入當前模式。切場會解除暫停。
- 比較單一功能時，固定其他選項。用 Pause 固定模擬時間，再切 C78 或 Post Processing。切雨量和風向時保持播放，等待舊粒子離場。
- 切換角色與 D 後等待九尾組合完成。若沒有控制項，先確認從主場景啟動並點擊 Game 視窗。出現粉色材質時先檢查 Console 的首個編譯或 URP 錯誤。

### 基本重現

1. D 選 Light 再選 Heavy，觀察雨絲與腳邊水花。關閉 Eave + canopy drips, basin ripple，觀察屋簷和水鉢。
2. 切 C，換 Breeze、Reverse，觀察花瓣方向。切 E，讓角色穿過鳥居。
3. 切 Character，開關 Shader Idle，調整 Breath speed，觸發 Blink。
4. 回 D，保持 C78 開啟，改變 Volume weight。工具台只應有一份。

# 公開簡報程式節錄

## 第 5 頁　櫻花風場

### 雙頻風場

`SakuraLabSettings.cs` 第 120 行起

```csharp
float lag = (artX / ParticleArtLabPaths.ArtW) * w.gustPeriod * 0.5f * -Mathf.Sign(w.speed);
float u = (t + lag) / w.gustPeriod;
float n = 0.5f + 0.5f * (0.65f * Mathf.Sin(2f * Mathf.PI * u) + 0.35f * Mathf.Sin(2f * Mathf.PI * u / 0.37f + 1.9f));
n = n * n * (3f - 2f * n);
return w.speed * Mathf.Max(0f, 1f + w.gust * (1.6f * n - 0.6f));
```

### 花瓣位移

`SakuraPetalField.cs` 第 370 行起

```csharp
p.x += WindField.Evaluate(settings.wind, t, p.x) * p.windMul * mul * dt;
```

## 第 6 頁　落葉

### 平滑限速

`LeafField.cs` 第 400 行起

```csharp
float knee = settings.driftKnee, cap = settings.maxDrift, av = Mathf.Abs(vx);
if (knee >= cap || av <= knee) vx = Mathf.Clamp(vx, -cap, cap);
else vx = Mathf.Sign(vx) * (knee + (cap - knee) * (float)System.Math.Tanh((av - knee) / (cap - knee)));
```

### 陣風回落

`LeafField.cs` 第 407 行起

```csharp
float tau = Mathf.Abs(pushTarget) > Mathf.Abs(p.gustVx) ? settings.gustAccel : settings.gustRelease;
p.gustVx = tau <= 0f ? pushTarget : p.gustVx + (pushTarget - p.gustVx) * Mathf.Min(1f, dt / tau);
vx += p.gustVx;
```

### 無風漂移

`LeafField.cs` 第 411 行起

```csharp
if (settings.idleDrift > 0f) vx += settings.idleDrift * Mathf.Clamp01(1f - Mathf.Abs(w) / settings.idleDriftWind) * p.driftAmp * Mathf.Sin(2f * Mathf.PI * p.driftFreq * p.age + p.driftPhase);
```

## 第 7 頁　降雨與水面

### 水花分級

`RainFieldR04.cs` 第 46 行起

```csharp
public static readonly float[] R07SplashSize = { 0.72f, 0.86f, 1f }, R07SplashAlpha = { 0.84f, 0.93f, 1f };
```

### 落點與景深

`RainFieldR04.cs` 第 377 行起

```csharp
float depth = Mathf.InverseLerp(settings.walkLand.x, settings.walkLand.y, d.endY);
bool paired07 = R07Kept(d.id, streakProfile); if (paired07) R07PairedTotal++;
_splashes.Add(new Splash { paired = paired07, id = d.id, x = Mathf.Round(d.x), y = d.endY, age = 0f, scale = Mathf.Lerp(0.6f, 1f, depth), front = d.front });
```

### 水鉢遮罩

`RainFieldR04.cs` 第 685 行起

```csharp
for(int i=0;i<6;i+=2)if(x>=wetBounds[j,i] && x<=wetBounds[j,i+1]){
    Ink(x,y,1,1,c,alpha);
    if(recordingHits){ringPoints++;rippleFootprint.Add(y*1632+x);}
```

## 第 8 頁　環境光影

### 燈火與反光

`ZoneDLightC78Sprite.shader` 第 217 行起

```hlsl
float g = (halo * 0.37 + stone * 0.48 + wet * 0.56 + core * 0.23) * sg * _C78K.y;
float h = (halo * (9.0 + 62.0 * p * p) + wet * (26.0 * p * p) + stone * 13.0 * p * p) * _C78K.y;
light += max(g, 0.0) * pos + min(g, 0.0) * neg;
```

### 保留暗部

`ZoneDLightC78Sprite.shader` 第 288 行起

```hlsl
float pk = max((float)c.r, max((float)c.g, (float)c.b));
cm = lerp(1.0, cm, smoothstep(0.0006, 0.004, pk));
c.rgb = (half3)((float3)c.rgb * cm);
```

## 第 9 頁　分層霧

### 前景混合

`ZoneDFogNear.shader` 第 31 行起

```hlsl
Blend SrcAlpha OneMinusSrcAlpha, One OneMinusSrcAlpha
```

### 分層霧量

`ZoneDFogNear.shader` 第 167 行起

```hlsl
if (_NearMode < 4.5) { a = min(_NearA.x * F04Density(px.x, px.y, t), _NearA.y); rgb = F04Rgb(px.x, px.y); }
else { a = min(_NearA.x * F05Shape(px.x, px.y, t), _NearA.y); rgb = F05Rgb(px.x, px.y); }
```

## 第 10 頁　角色受光與 URP 後製

### Volume 權重

`KaguraShowcase.cs` 第 246 行起

```csharp
volume.weight = postWeight;
var p = volume.profile; // runtime instance: the asset VP_KaguraShowcase is never modified
if (p == null) return;
if (p.TryGet<Bloom>(out var b)) b.active = bloomOn;
if (p.TryGet<ColorAdjustments>(out var c)) c.active = colorOn;
if (p.TryGet<Vignette>(out var v)) v.active = vignetteOn;
```

### 相機後製

`KaguraShowcase.cs` 第 240 行起

```csharp
data.renderPostProcessing = postOn;
```
