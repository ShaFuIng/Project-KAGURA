# Claude｜T05 Particle Art Lab · D 森林參道與手水舍 v001
依 [D 區核准提示檔](../../../../Evidence/ClaudeCode/T05/ParticleArtLab/CODEX_PROMPT_zone_D_approval_v001.md) 記載，2026-12-17 核准靜態場景與遮罩，Unity 整合及動態測試待 Claude 進行。讀取 [manifest](manifest.json)、[錨點](anchors_D.json) 和 [分層](layers.json)。以本目錄 manifest.approved 為核准依據。anchors_D.json 保留原始匯出時的 approved=false，與候選逐位元組相同。[原貌](view.png)、[標示圖](review.png)、[水鉢特寫](basin_review.png) 僅供核對。
 
## 圖層與地面
- 畫布 1632×918，左上原點。轉 Unity 左下像素索引用 (x,917−y)。兩圖同 PPU、中心 pivot、同座標。固定鏡頭，[後層](zoned_l00_back_v001.png) 0 → 角色 10 → [前層](zoned_l20_front_v001.png) 20。手水舍位於角色後方。前緣與牆面重疊 142 px，沒有獨立視差延伸。
- 腳底 Y=747，角色框高 288 px，試站 X=340、800、1280。X=800 適合看全鉢，X=1280 檢查角色遮擋。
- 可落地 X=0–1631。後緣約 Y=714，依濕石帶上界與畫面目估，遠景葉到此淡出。中景跨 Y=747 判定落地，避免漏過單像素線。最後一列路面 Y=775，前景從 Y=776 開始。近景越過前緣後請逐層錄影確認，不將牆面當路面。
 
## 遮罩
原圖同尺寸。Point、無壓縮、無 mipmap，按 Alpha=255 計有效像素。水系先顯示診斷點與範圍，保留正式效果到後續批次。
 
|檔案|有效像素|本輪用途|
|---|---:|---|
|[mask_canopy.png](mask_canopy.png)|12,509|闊葉發射範圍，從 CSV 抽樣|
|[mask_ground.png](mask_ground.png)|1,632|角色腳底及中景落葉終止線|
|[mask_eave.png](mask_eave.png)|1,422|手描簷線含上下各 1 px，檢查葉片穿簷，水系僅診斷|
|[mask_shelter.png](mask_shelter.png)|105,727|僅診斷手水舍中景遮雨，前方角色走道獨立|
|[mask_drip.png](mask_drip.png)|10|僅診斷左右兩個簷滴源，各 5 px|
|[mask_basin.png](mask_basin.png)|961|僅診斷鉢內水面，排除兩支柄杓與石沿|
|[mask_wet.png](mask_wet.png)|55,208|僅診斷濕石反光，不能當碰撞面|
 
## 發射與驗收
- [127 個候選點](canopy_points.csv) 來自五組闊葉簇。由左至右代表點 (244,92)、(580,228)、(956,28)、(1260,44)、(1412,140)。綠色門檻和目視圈選只支持闊葉分類，未辨明具體樹種。杉木、樹幹、苔石、未選葉簇均不發射。D 無櫻花發射區。04 銀杏、07 三裂葉預設停用並重算權重，等樹種確認再開啟，04 不進遠景。
- [ENV-02 v001](../../VFX/env02_leaves_v001/HANDOFF.md) 為已核准圖集。沿用 12 月 17 日 Lab 基準，1080p 遠中近 24／32／48 px，20／70／10%，微風全鏡頭共 1.3 片／秒。舊交接尺寸與比例僅供追溯。D 核准不包含落葉候選版。
- 簷滴與落點依序 (1048,402) → (1041,743)、(1491,396) → (1498,744)。鉢面 Y=581–589，中心 (1232,586)、(1278,586)、(1333,586)，各留 13×5 px。簷滴不觸發鉢內漣漪。簷線、遮雨深度、滴水 X、落點、站位及鉢面為美術估計，未經 Unity 實測。
- 請先核對 [雜湊清單](../../../../Evidence/Codex/T05/zone_D_v001/approved_sha256.txt)，關閉角色及特效比對 view，再回傳三站、七遮罩、微風與陣風、遠景消失與近景越界、重置一致性測試。請保留 C、E 場景。
