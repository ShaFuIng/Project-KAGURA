# B 拜殿與參拜前庭｜v001 靜態場景已核准

[原貌](view.png) · [遮罩及站位](review.png) · [錨點](anchors_B.json) · [層級](layers.json) · [檔案雜湊](manifest.json)

固定鏡頭 1632×918，左上原點。後層 0 → 角色 10 → 前層 20。角色框 288 px，水平站立線 Y=747，前景自 Y=792 開始。階梯是背景，steps.csv 為各踏面 y、x0、x1（含端點）。遮罩採用 Alpha 255，Point、無壓縮、不產生 mipmap。mask_wet 僅供反光。mask_shelter 只影響建築深度。

四個簷滴位置請按 anchors_B.json 的 drip 與 impact 依序配對。兩盞吊燈與兩盞石燈另有 lights 座標。不在杉幹發射花瓣或落葉。

分層已通過離線合成比對。前後層重疊僅供固定鏡頭。所有粒子位置仍待 Unity 驗證。原始提示詞、素材路徑及 SHA-256 見 manifest.json。

## Claude 交接

2026-12-17 使用者審閱 A、B 靜態場景後回覆「OK 可以」。以本目錄 manifest.json 的 approved 為準。anchors_B.json 保留原始匯出旗標。review.png 僅供核對。

先比對 files_sha256，再以固定鏡頭、相同 PPU 與中心 pivot 疊合兩層，關閉動態後與 view.png 比較。將左上像素索引換算為 Unity 左下索引時用 (x,917−y)。在 X=[325, 816, 1307] 以腳底 Y=747 測試前景遮擋。分開輸出遮罩、踏面與光源診斷，核對階梯立面沒有被當成踏面。請記錄實測結果及差異。尚未核准動態效果、晨夜或霧效。
