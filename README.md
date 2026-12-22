# Project KAGURA｜神樂計畫

[美術設定集](https://shafuing.github.io/Project-KAGURA/) · [Unity 互動簡報](https://shafuing.github.io/Project-KAGURA/vfx/)

從一張狐神立繪開始，讓九尾隨呼吸起伏，讓山林裡的風、雨與霧在神社石階上交會。

## Unity 專案

[瀏覽 UnityProject](UnityProject/) · [下載整個專案 ZIP](https://github.com/ShaFuIng/Project-KAGURA/archive/refs/heads/main.zip)

1. 安裝 Git 和 Unity **6000.3.24f1**。解壓縮後，在 Unity Hub 加入含有 Assets、Packages 和 ProjectSettings 的 `UnityProject` 資料夾。首次開啟需連網下載套件。
2. 開啟 [KaguraFinalDemo.unity](UnityProject/Assets/Kagura/Scenes/KaguraFinalDemo.unity)，按 **Play** 進入雨夜神社。
3. 點一下 Game 視窗，用 **A / D** 左右移動，按 **空白鍵** 開合傘。可從右側工具台切換場景，比較雨、霧與燈光效果。

## 生成式 AI 專案｜從像素小貓到九尾狐神

**[試玩神樂・月下參道](https://shafuing.github.io/Project-KAGURA/r74/)**　·　[製作過程、Prompt 與驗收規則](genai/)　·　[Unity 動作核心 C#](genai/R74Machine.cs)

按住 **D** 往右走，途中按一次 **空白鍵**，繼續按住 D。神樂會收步、握穩千機傘，等傘靠上左肩後再往前走。放開 D 停步，再按空白鍵就會收傘。

| 操作 | 功能 |
| --- | --- |
| A / D 或左右方向鍵 | 退步與前進，放開後收步 |
| 空白鍵 | 持傘時開傘、收傘 |
| 1 / 2 | 徒手、持傘 |
| 按住 Shift | 半速觀察手和袖口 |
| P / R | 暫停或繼續、重置 |

手機可橫向使用畫面下方的按鈕。首次操作會載入動作素材。網頁版在月下參道展示角色操作，Unity 版在雨夜神社展示角色與霧、光影及雨景的整合。

## 雨夜神社的即時特效

- [角色拆件與權重](https://shafuing.github.io/Project-KAGURA/vfx/#2)　切換部位圖和遮罩，下一頁可拖動呼吸幅度，觀察固定區如何保護鞋底。
- [風場與雨水](https://shafuing.github.io/Project-KAGURA/vfx/#5)　比較櫻花、落葉的運動，再切換三種雨量，觀察石板水花。
- [光影與分層霧](https://shafuing.github.io/Project-KAGURA/vfx/#8)　切換環境光影、比較霧氣前後，再看相機後製。

用左右鍵換頁，按 **O** 開啟總覽，按 **D** 看演算法和程式節錄，按 **F** 全螢幕。手機建議橫向觀看。

影片取自 Unity，網格與曲線為瀏覽器內的教學示範。公開內容包含美術設定集、簡報、網頁試玩、動作核心程式與展示媒體。Unity 專案收錄於 UnityProject 資料夾，原始模型未公開。

美術生成使用 ChatGPT，素材處理、程式開發與測試由 Codex 和 Claude Code 協助。
