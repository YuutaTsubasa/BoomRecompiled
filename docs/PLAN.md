# Sonic Boom Recompiled 技術架構

[回到使用說明](../README.zh-TW.md) · [建置指南](building.md)

## 從原作到本機程式

三款遊戲共用一個啟動器。主機的指令集、系統服務與繪圖方式不同，因此各平台有自己的重編譯器與執行階段。

| 元件 | 3DS | Wii U |
| --- | --- | --- |
| 遊戲 | Shattered Crystal、Fire & Ice | Rise of Lyric |
| 指令轉譯 | [Boom.Arm](../src/Boom.Arm/README.md) 處理 ARM、Thumb 與 VFP | [Boom.Ppc](../src/Boom.Ppc/README.md) 處理 PowerPC 與成對浮點運算 |
| 執行階段 | [Boom.Ctr.Runtime](../src/Boom.Ctr.Runtime/README.md) 提供 Horizon 系統服務與 PICA200 繪圖 | [Boom.Wiiu.Runtime](../src/Boom.Wiiu.Runtime) 提供 Cafe OS 介面與 [GX2 著色器轉譯](../src/Boom.Wiiu.Runtime/Gpu/ShaderDecompiler.md) |
| 畫面來源 | 上螢幕與下方觸控螢幕 | 電視與 GamePad |

[Boom.Formats](../src/Boom.Formats) 負責讀取本機映像檔。[Boom.Cli](../src/Boom.Cli) 呼叫各平台的重編譯器，將找到的函式寫成 C#，再由 .NET SDK 編譯並連結對應的執行階段。原始映像檔仍用於遊玩時讀取素材。

[Boom.Launcher](../src/Boom.Launcher) 記錄玩家選取的檔案位置以及各款遊戲的設定。啟動器在背景依序準備遊戲，確認選擇後把遊戲畫面接回同一個視窗。進入遊戲前可取消啟動，進入後由原作處理暫停。

## 單螢幕整合

3DS 版依原作介面判斷目前是選檔、地圖、讀取、關卡或影片，再決定如何放置觸控畫面的內容。部分關卡會調整投影範圍以支援 16:9。當場景無法辨識時，保留雙螢幕讓玩家能看到完整資訊。Wii U 版預設顯示電視畫面，可隨時叫出 GamePad。

## 分開輸出兩個畫面

[TouchWindow](../src/TouchWindow.cs) 在遊戲準備完成後才開啟副視窗。桌面版在 GPU 執行緒上切換同一個 OpenGL context 的繪製目標，兩個畫面共用同一幀的紋理。離開雙視窗模式時先隱藏副視窗，避免 GPU 還在使用它時銷毀視窗。Windows 由啟動器控制主視窗的全螢幕狀態，Linux 由遊戲自行控制。3DS 原生 Vulkan 在原生幀率下透過 SDL renderer 顯示副視窗。啟用補幀時，兩個畫面各自使用 Vulkan swapchain，F4 換位時重設取樣歷史。

## 寬螢幕與補幀

啟動器在每款遊戲的設定目錄保存 .video 選項。單獨執行時可用 --widescreen 及 --interpolate 60 或 --interpolate 120。WideView 以 720 為邏輯高度，依比例計算寬度。3DS 在轉向後的 PICA 投影修正水平座標，Wii U 在相機矩陣及部分繪製指令修正。HUD 以左右和中央位置分組，保留到上下邊界的距離。這些規則依已測關卡建立，其他場景仍可能需要個別調整。

FramePacer 使用單調時鐘，在 GPU 執行緒處理完指令及閒置時檢查顯示期限。兩個相鄰來源影格以 8×8 區塊估計位移，再依取樣時間反向查找兩端顏色。靜止區域沿用來源像素，畫面差異過大時直接顯示新影格。錯過期限會跳過該次輸出。OpenGL 使用運算著色器，Vulkan 使用獨立的圖像與管線。補出的影格不回寫遊戲畫面，也不增加遊戲的垂直同步或輸入次數。

[DisplayPair](../src/DisplayPair.cs) 使用 SDL 顯示器清單的順序，0 表示自動，1 起對應設定頁的編號。F4 直接交換兩個視窗繪製的內容與觸控對應，保持兩個視窗原來的全螢幕狀態。啟動器將每款遊戲的配置存放在 `__work__/launcher/<id>.displays`。

3DS 分別以 400×240 和 320×240 為基準縮放。以 AYN Thor 的橫向尺寸為例，上屏 1920×1080 的左右各留 60 像素，下屏 1240×1080 的上下各留 75 像素。測試以這組尺寸檢查觸控範圍。

Android 與 iOS 開發版目前只支援單一視窗。Android 之後可透過 Android 的 [Presentation](https://developer.android.com/reference/android/app/Presentation) 找到能接收副畫面的顯示器，將下螢幕繪製到獨立的 Surface，依該視窗的位置換算觸控。顯示器編號應在執行時查詢，副螢幕停用或系統拒絕顯示時應退回單一視窗。

## 仍待驗證

- 3DS 的間接跳躍可能需要額外函式入口。CLI 會核對程式和標頭的 SHA-256，再加入[已驗證的入口](local-games.md)。仍需要更多關卡測試以找出遺漏的入口。
- 3DS 場景切換時可能短暫跳回雙螢幕。Shattered Crystal 的地圖資訊與兩款遊戲的關卡提示仍需更多場景測試。
- 目前透過關閉遊戲視窗回到三款遊戲的選單。遊戲內另開啟動器選單的操作方式尚未定案。

## 檔案界線

Git 存放工具與執行階段原始碼、啟動器、合成測試、文件和獨立授權的字型。[設定檔](../config/games.json)記錄版本、雜湊與經核對的函式位址。玩家自己的映像檔與金鑰放在本機。解出的資料、私人追蹤記錄、產生的程式碼、執行檔、存檔及快取都留在 `__work__/`。維護者只在自己的桌機建置遊戲與發版，禁止使用 CI 發版。
