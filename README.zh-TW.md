# Sonic Boom Recompiled

[English](README.md) · [建置指南](docs/building.md) · [操作方式](#操作方式)

用一個 Windows 啟動器玩三款《Sonic Boom》。選好遊戲，從標題畫面進入原作選單，遊玩結束後就能回到同一個視窗選下一款。兩款 3DS 遊戲支援單螢幕模式，會把觸控按鈕整合到主畫面，部分關卡也能以 16:9 寬螢幕遊玩。

這是非官方的靜態重編譯移植專案。重編譯器在你的電腦上將 Wii U 的 PowerPC 與 3DS 的 ARM、Thumb 指令轉成 C#。兩套執行階段透過 .NET 11、SDL3 和 OpenGL 處理繪圖、音效、輸入和系統服務。

含 `Vulkan` 資料夾的 Windows x64 預覽版已附原生渲染器，可到 **Settings → Renderer → Vulkan** 為每款遊戲分別啟用。從原始碼建置時，請先在本機[安裝原生 Vulkan 後端](docs/building.md#native-vulkan-in-the-launcher)。預設仍使用 OpenGL。桌面版的 OpenGL 和 Vulkan 都支援雙視窗與雙螢幕全螢幕。

> [!IMPORTANT]
> 請自行準備合法取得且支援的遊戲映像檔。專案不含 ROM、金鑰、遊戲素材或從遊戲轉譯出的程式碼。
> v0.1.13 桌面免安裝版已內建 .NET 和編譯器。完整解壓縮到可寫入的本機資料夾後，Windows x64 執行 `BoomRecompiled.exe`，Linux x64 和 Apple Silicon 執行 `./BoomRecompiled`，無須另裝 PowerShell、.NET SDK 或執行環境。選取映像檔後，等候 **Verifying** 和 **Building** 完成。已選過檔案時可按 **Prepare**。v0.1.1 等舊版請參考[本機建置步驟](docs/local-games.md)。

從 v0.1.4 開始，啟動器會在每次開啟時向 GitHub 查詢一次新版（含預覽版）。選 **View release notes** 可用瀏覽器開啟發版頁面，選 **Later** 則本次不再提醒。下載和安裝都由你決定，離線也能玩。

桌面版可從 **Mods** 分頁匯入 ZIP、啟用或停用 MOD，同名但內容不同的 MOD 也能分開安裝。選擇 **View conflicts** 可查看哪些 MOD 替換了同一路徑，以及實際採用哪一份檔案。詳見[安裝步驟與範例](docs/mods.md)。

## 目前進度

三款遊戲在 Windows x64 都已測到能進入原作選單、調整視窗大小，以及返回啟動器。尚未完整測試通關。

[Linux x64 實驗版](docs/building.md#linux-x64-preview)已提供免安裝版。遊戲就緒時會隱藏啟動器，關閉遊戲視窗後會回到三款遊戲的選單。

[Apple Silicon Mac](docs/building.md#macos-on-apple-silicon) 實驗版已內建 MoltenVK，遊戲透過 Metal 顯示。已在 M1 測試啟動器與合成畫面，尚未驗證實際遊玩。

自 v0.1.13 起，可在 **Android** 點 **No File** 直接選取自己的 ROM，或在 **iOS** 用「檔案」放進 **Boom/ROMs** 下的對應資料夾。
Android 需要 arm64、Android 13 以上與 Vulkan 1.3。iOS 仍須自行簽署，每次開啟只能執行一款遊戲，尚未實機驗證。
v0.1.12 請繼續使用桌面版 **Settings → Mobile Export**，詳見[行動版說明](docs/mobile-preview.md)。
如需自行建置開發版，請參考 [Android](docs/building.md#android-arm64) 和 [iOS](docs/building.md#ios-arm64)。

v0.1.0 下載包只支援 Windows。

| 遊戲 | 需自行準備 | 啟動後的選單 |
| --- | --- | --- |
| **Rise of Lyric** · Wii U | 桌面版可選 Loadiine 資料夾、`.wua` 或 `.wux` 加兩把金鑰 | 以 File 1 進主選單。已有 File 2 或 3 時先選擇存檔 |
| **Shattered Crystal** · 3DS | 已解密的 `.cci`、`.3ds` 或相符的 `.cia` | Load Game |
| **Fire & Ice** · 3DS | 已解密的 `.cci`、`.3ds` 或相符的 `.cia` | Load Game |

目前原始碼建置的桌面版支援兩款 3DS 遊戲已驗證的美版精簡映像檔，以及美版、歐版完整卡帶映像檔。已解密的 `.cia` 若內含與上述版本完全相符的遊戲主程式分區，也能直接匯入並沿用對應卡帶的存檔。加密的 CIA 和日版目前無法使用。歐版存檔獨立保存。詳見[支援版本](docs/local-games.md#supported-versions)。

桌面版支援兩種免填金鑰的 *Rise of Lyric* 來源。選 **Choose Folder** 指定已解密的美版遊戲資料夾（內含 `code`、`content`、`meta`），或選 **Choose File** 指定資料夾中的 `code/WiiULauncher.rpx` 或含本體的 Cemu `.wua`。遊玩時請保留原始檔案。[美版 v16 更新支援仍在實驗中](docs/local-games.md#rise-of-lyric-sources)。

選取 WUX 後，啟動器會依序詢問缺少的光碟金鑰與 Wii U 共用金鑰。可以選取 **16 位元組的二進位檔**，或複製自己的 **32 位十六進位字元**，按 **Paste Key**（Ctrl+V，Mac 用 Cmd+V）。可包含空格、Tab 和換行。**Mobile Export** 也支援這個流程。金鑰視窗只在按下貼上時讀取剪貼簿，會保留剪貼簿原有內容。綁定遊戲後，貼上的金鑰會以二進位檔保存在本機 `__work__/launcher/keys/`，請勿分享。

首次啟動時，Rise of Lyric 會視需要建立 File 1，兩款 3DS 遊戲則預設關閉 StreetPass。測試期間建議先備份存檔。

## 從原始碼開始遊玩

1. 在 Windows x64 安裝 .NET 11 SDK，確認顯示卡驅動程式支援 OpenGL 4.5。先[建置啟動器](docs/building.md#build-the-tools)，再依照[本機建置步驟](docs/local-games.md)準備想玩的遊戲。
2. 執行 `src/Boom.Launcher/bin/Release/net11.0/BoomRecompiled.exe`。選擇灰色的 **No File** 欄位，再指定映像檔。Wii U 版可能會提示選取兩份金鑰檔。選好後會回到三款遊戲的選單。
3. 再次選擇遊戲展開標題畫面，按 **Enter** 或 **Start** 進入原作選單。首次啟動可能需要一些時間。
4. 關閉遊戲視窗即可回到三款遊戲的選單。遊戲中按 **Esc** 相當於按下原作的 Start 或 Plus，啟動途中則可用 **Esc** 取消。
   兩款 3DS 遊戲播放開場或關卡劇情影片時，按一次 **Start**（鍵盤預設 **Esc** 或 **Enter**）就能跳過。漫畫和對話維持原本的操作方式。

啟動器已內建 [Boom.Titles](src/Boom.Titles) 動態標題渲染器，不需要其他 Remake 專案。三個欄位會從你提供的遊戲檔讀取動態標題，只有目前選取的遊戲會播放音樂。[Rise of Lyric 的標題畫面](docs/building.md#animated-titles)會直接使用本機遊戲建置中的原版影音解碼器，無需另裝套件。若想節省記憶體，可加上 `--no-preload` 關閉背景預載。

## 寬螢幕與補幀

桌面版視窗標題每秒更新一次。3DS 在原生模式（Native）下顯示上螢幕內容變化的幀率。上螢幕靜止時，即使觸控畫面仍在更新，也可能顯示 0 FPS。Wii U 與開啟補幀的 3DS 顯示主畫面的輸出幀率，包含送出的補幀。螢幕實際顯示的幀數可能較少。舊版 Vulkan 模組只能計算嘗試送出的次數。

在 **Settings** 裡可以為每款遊戲分別設定。遊戲中修改這兩項設定後，選擇 **Resume** 就會套用。

- **Aspect Ratio → 16:9** 保留原本的畫面配置。選 **Widescreen** 後，支援的關卡會依視窗比例調整 3D 視野。上下兩排 HUD 各自靠左、置中或靠右。建議搭配 Single Screen。選單、影片和獨立觸控畫面保留原比例，Rise of Lyric 左右並排時也保留原配置。原遊戲可能不繪製視野外的物件，因此加寬後邊緣可能出現物件突然冒出的情形。Render Scale 可另外調整。
- 《Rise of Lyric》原版可在 **Extras → Improvement → Graphics** 開啟 **Native 60 FPS (Experimental)**，讓單人關卡與城鎮以每秒 60 次遊戲更新為目標。預設關閉，遊戲中變更後選 **Resume** 即可套用。開啟期間會暫停插幀，保留原本的插幀設定。Sonic 在 Lyric’s Tomb 最後一座彈跳板起跳時，遊戲會短暫恢復原本的 30 FPS 上限，讓他對準管口。實際幀率依場景和硬體而異。若移動、碰撞或音畫同步出現異常，關閉此選項即可恢復原本的幀率上限與插幀設定。
- **Interpolation → Native** 保留原生幀率。選 **60 FPS** 或 **120 FPS** 後，GPU 會估算前後兩幀的移動並產生中間畫面。遊戲速度和音訊時序維持原樣。補幀會增加約一個來源影格以內的顯示延遲，快速移動或 UI 邊緣可能出現殘影。重視操作反應時可選 Native。
- 實際輸出取決於 GPU 負載與螢幕更新率。想看到每秒 120 幀，請使用至少 120 Hz 的螢幕。啟動器、執行階段和 Vulkan 模組需一起更新，舊版 Vulkan 模組會退回原生幀率。OpenGL 只對遊戲主畫面補幀，獨立觸控視窗維持原生幀率。

### Rise of Lyric 畫質

桌面版在 **Settings** 裡有兩項獨立設定，預設都為 **1× Native**，重新啟動遊戲後生效。

- **TV Resolution** 選擇 **2× Native**，會將主畫面的渲染解析度從 1280 × 720 提升至 2560 × 1440。GamePad 維持原始解析度。
- **Shadow Maps** 選擇 **2× Native**，會將支援的 256 × 256 陰影貼圖提升至 512 × 512。若只想改善陰影邊緣，可以單獨開啟這項。

較高的設定會增加顯示記憶體用量，也可能降低幀率。原始貼圖、UI 圖片和影片的細節仍受來源素材限制。

## 雙視窗與雙螢幕全螢幕

在 **Settings → Screen Layout** 可分別為三款遊戲選擇版面。
匯入後，**Layout Preview** 會顯示《Rise of Lyric》的 GamePad 啟動畫面，或兩款 3DS 遊戲的下螢幕開場畫面。桌面版遊玩時按 **F1** 或 **L3 + R3** 開啟啟動器設定，可預覽當下的雙畫面。快照只留在記憶體，離開設定時釋放。

部分標題會使用你匯入的遊戲字型。《Rise of Lyric》使用英文字幕字型，兩款 3DS 遊戲使用美版選單的大寫字母。缺字或讀取失敗時會用回啟動器字型。選項小字與按鍵提示維持原樣。

- **Two Windows（雙視窗）** 會把 3DS 下螢幕或 Wii U GamePad 拆成獨立視窗。兩個視窗都能移動、縮放，副視窗可以直接點選或拖曳。
- **Dual Fullscreen（雙螢幕全螢幕）** 會展開 **Main Display**（3DS 上螢幕或 Wii U 電視）和 **Touch Display**（下螢幕或 GamePad）。可依編號和解析度分別指定螢幕。選 **Auto** 時，主畫面優先使用目前螢幕，觸控畫面使用另一台。若選到另一邊已指定的螢幕，兩邊會自動對調。

選 **Swap Screens** 或在設定頁、雙全螢幕遊玩時按 **F4**，即可交換畫面，觸控區會跟著移動。啟動器會分別記住三款遊戲的螢幕編號。調整螢幕排列後請確認編號，找不到指定螢幕時會自動選擇。只有一台螢幕或桌面環境不允許自動定位時，會維持雙視窗。

關閉副視窗會回到左右並排，關閉主視窗會回到啟動器。這兩種桌面版配置需要一起更新啟動器和遊戲執行階段。行動版使用單一視窗。

## 單螢幕遊玩

桌面版按 **F11** 或在 **Settings → Window Mode** 切換視窗與全螢幕。
三款遊戲共用這項設定，重新啟動後仍會保留。單畫面、子母畫面和左右並排
會維持原本的配置。雙視窗和雙螢幕全螢幕各自管理顯示方式。

桌面版遊玩時按 **F12** 可儲存 BMP 截圖。若已將 F12 指派給其他操作，會優先使用自訂按鍵。
3DS 會將上下螢幕合成一張圖，《Rise of Lyric》會分別儲存電視和 GamePad 畫面（若有）。
截圖存放在本機應用程式資料夾下的 `BoomRecompiled/Screenshots`。Windows 在
`%LOCALAPPDATA%`，Linux 通常在 `~/.local/share`，macOS 通常在 `~/Library/Application Support`。

**《Rise of Lyric》拍照模式（桌面版）**

遊戲中按 **F8**，或從 **F1** 選單開啟 **Photo Mode**。若 F8 已綁定其他操作，請從選單進入。
左右選擇工具、上下調整數值，也可以用滾輪縮放後拖曳構圖。可調整傾斜角度、曝光和濾鏡，或開啟構圖格線。
能取得乾淨的電視畫面時，預設會隱藏 HUD，否則 HUD 選項會顯示 N/A。

- 按 **Enter**、**F12** 或確認鍵將 PNG 存到上述 Screenshots 資料夾。照片不會包含格線或拍照工具。
- 按 **Tab** 隱藏工具、**R** 重設，按 **Esc** 返回選單後選 **Resume** 繼續遊戲。
- 支援的單人場景可按 **Q/E** 或手把肩鍵切到 **Free Camera**。也可以直接按 **WASD** 或推左搖桿移動。
  拖曳滑鼠或推右搖桿轉向，按空白鍵／Ctrl 或右／左扳機升降，滾輪調視角。
  直接移動每步最多 0.125 公尺，輕推搖桿可微調。下方工具列每步 0.25 公尺，每軸最多 30 公尺。
  左右轉時保持水平，前後移動不改變高度。Free Camera 的 **Roll** 每次可將鏡頭側傾 1°。
  Photo Tools 的 **2D Roll** 則會旋轉並裁切照片。
  選 **Hide** 隱藏單一角色或全隊。移鏡時會重新繪製場景，部分特效可能繼續播放，
  原視野外的物件也可能未載入。重設即可回到最初的畫面。

在 **Settings** 可分別為三款遊戲選擇單螢幕（Single Screen）、子母畫面（Picture in Picture）或左右並排（Side by Side）。

單螢幕模式下，Rise of Lyric 預設顯示電視畫面。兩款 3DS 遊戲會依場景整合觸控按鈕、地圖與提示，渲染倍率可選 1～4 倍，預設 3 倍。

單螢幕模式辨識到關卡提示後，左下角會顯示角色頭像和簡短提示。點 **＋** 可展開完整提示並操作原本的觸控按鈕，點 **−** 收起。按 **F2** 或 **R3** 可放大觸控畫面，按 **F3** 可直接切換版面。部分選單仍會顯示雙螢幕，場景切換時版面偶爾會短暫跳動。

在《Shattered Crystal》使用 Enerbeam 發射台時，單螢幕模式會在右下角顯示觸控面板。把紫色圓環往下拉，放開就能發射。使用手把時，直接將右搖桿往下拉再放開回到中央即可發射，不需額外設定。起飛後面板會自動收起。按 **F2** 或 **R3** 放大觸控畫面時，右搖桿仍用來移動游標。

## Recompiled Settings

在桌面版從 **Boom Recompiled** 啟動遊戲後，按 **F1** 或同時按下同一支手把的 **L3 + R3**，就能暫停並開啟啟動器裡該遊戲的 **Settings** 分頁。用方向鍵、十字鍵或滑鼠調整，再按一次快捷鍵、按 **Esc / B** 或選 **Resume** 都能回到開啟前的畫面。遊戲中的 **Esc** 仍是原版的 Start 或 Plus。單獨執行遊戲檔時沒有啟動器選單。

啟動器會分別儲存每款遊戲的設定。畫面配置、螢幕分配和操作設定會在返回時套用，渲染倍率與渲染器會在下次啟動時生效。選擇 **Return to Games** 會再次確認，離開前請先在遊戲中存檔。兩款 3DS 遊戲單按 R3 時，放開才會切換放大狀態。

### Rise of Lyric 主線雙人模式

桌面版在 P2 加入主線時會把 **Single Screen** 切成 **Side by Side**，其他配置維持原樣。若已存過雙人偏好，則優先套用。從遊戲暫停選單選 **Player 2 Dropout** 退出後，畫面會回到 P2 加入前的配置。

雙人遊玩時，用 **F3** 或 **Screen Layout (2P)** 選擇的配置會單獨保存。切回單畫面可能會看不到 P2 的畫面，這時會先詢問。選 **Yes** 只套用到這次雙人遊玩結束，**No** 維持目前配置，**Yes, Remember My Choice** 則讓下次 P2 加入時也使用單畫面。

自動切換已用美版原始版本（v0）驗證。若無法辨識遊戲版本，仍可手動切換畫面。

## 本機 Nintendo 3DS Connect 連動

匯入兩款遊戲後，Windows 版可在 **Extras → Improvement → Local Link** 切換連動模式，兩款共用設定。全程不需另一台裝置或網路。

**Live 即時連動**（Windows 上兩款遊戲都準備好時預設啟用）可從任一款的連動選單開始。另一款會自動在同一個視窗中開啟，請在那邊也選擇存檔並開始連線。

- 左邊《Rise of Lyric》選擇要領取獎勵的存檔，進入 **Nintendo 3DS Connect** 並確認搜尋。
- 右邊《Shattered Crystal》同時顯示上下螢幕。讀取存檔後，在大地圖按 **Start → Connect to Wii U → Start connection**。

操作會交給後開的遊戲。等待期間按 **F1** 或同按 **L3 + R3** 可取消。雙方確認收到進度後，結果會保留五秒，接著關閉後開的遊戲，回到原本的畫面配置。

**Quick 快速連動**（其他桌面平台也使用此模式）會讀取本機進度。先建立《Shattered Crystal》存檔。在大地圖按 **Start → Connect to Wii U → Start connection**，就能指定目前這格存檔。回到啟動器，開啟《Rise of Lyric》，選擇要領取獎勵的存檔，再進入 **Nintendo 3DS Connect**。

啟動《Rise of Lyric》時會讀取指定欄位的進度。尚未指定時，採用目前匯入區域中進度最高的有效存檔。指定的欄位為空或無法讀取時不發放獎勵，可回《Shattered Crystal》重新指定。首次連動可提升金環上限，與 Sticks 和 Metal Sonic 賽跑獲勝、擊敗 Lyric 可進一步解鎖 Money Bags 升級。

## 桌面版 EXTRAS

從 Launcher 或遊戲中的自製設定選單開啟 **EXTRAS**。左右切換功能，上下選取項目，按確認執行。原本的按鍵對照仍在 **Control Guide**。

- **Completion Tracker** 顯示《Rise of Lyric》各欄位上次存檔時的完成度及七項目標。累計金環以跨關卡收集 25,000 枚為目標，主線以進度節點計算。
- **Extras → Achievements** 收錄《Rise of Lyric》64 項、《Shattered Crystal》50 項和《Fire & Ice》100 項本機成就，各分五類。按上下鍵翻閱、確認鍵跳到下一類，也能用滑鼠點選分類或下方的圓環。
- 《Fire & Ice》解鎖第 1 至 94 項即可取得第 95 項，另有 5 項選玩彩蛋。各主關須在同一格存檔內收齊 3 個槌子零件、3 個廢料零件及該關挑戰房的卡片。Rival Race 賽道解鎖即算完成。美版和歐版共用清單，遊玩中的動作判定需使用支援的美版遊戲程式與更新過的執行檔。
- 《Shattered Crystal》解鎖第 1 至 44 項即可取得第 45 項，另有 5 項選玩彩蛋。每個冒險關會分別列出 6 張藍圖碎片和 5 枚水晶碎片的收集進度。各項收集和里程碑須在同一格存檔內達成。美版和歐版共用清單，角色動作與單次挑戰需使用支援的美版遊戲程式。若使用舊版獨立執行檔，請重新建置遊戲。
- 舊存檔會自動解鎖符合條件的成就，開新檔仍保留已解鎖的項目。解鎖時，右下角的通知卡會顯示成就徽章、角色名牌、分類和標題。通知卡沿用各款遊戲的配色與字型，讀不到遊戲字型時會改用啟動器字型。每張卡出現時會透過遊戲音訊播放該款遊戲檔內的短音效。遊戲靜音或讀不到音效時，通知卡仍會照常顯示。選 **Clear achievements** 並確認後，只會重設所選遊戲的成就和計數器，保留存檔與備份。現有存檔仍符合條件的成就會再度解鎖。
- 《Rise of Lyric》解鎖第 1 至 55 項即可取得第 56 項，另有 8 項選玩彩蛋。任一格存檔完成主線即可解鎖城鎮加速。同一格存檔達成 Completion Tracker 的全部七項目標，即可解鎖關卡加速。僅靠四捨五入顯示 100% 不算達標。
- **Save Backups** 在開始和結束遊戲時備份，每個遊戲存檔目錄保留最多五份不同的快照。請先回到三遊戲選單再還原，確認視窗預設選「取消」。還原前會先備份目前的存檔，接著替換**所有存檔欄位**。3DS 美版與歐版各自保留備份。
- 《Rise of Lyric》可在 **Extras → Improvement → Gameplay** 分別調整 **Faster Hub Movement**（城鎮）和 **Faster Stage Movement**（一般關卡）。按確認鍵依序切換 **OFF、1.25×、1.5×、1.75×、2×**，選 **Resume** 後生效。兩項預設關閉，灰色選項會列出所需成就。先前儲存的倍率會在對應成就解鎖後生效。倍率只影響玩家角色的水平跑步與衝刺，AI 隊友、垂直速度及自動追逐動作維持原速。高速時轉彎較容易跑過頭，助跑起跳也可能跳得更遠。
- 《Rise of Lyric》未更新版可在 **Extras → Improvement → Gameplay → Knuckles Jump Fix** 修正無限跳。開啟後，Knuckles 在空中攻擊上升時暫停，恢復遊戲會接續原本的動作，無法藉此反覆升高。預設關閉，遊戲中切換後選擇 **Resume** 即可套用。若開啟後桌面版顯示 **Prepare**，請選一次以更新本機建置。
- 《Rise of Lyric》在 **Extras → Improvement → Gameplay → Luminous Suits DLC** 選擇自己的美版 DLC 展開資料夾（內含 `code`、`content`、`meta`）。若跳出選檔視窗，請選同一份 DLC 的 `title.tik`。啟動器只記住本機路徑。重新進入遊戲、選擇存檔後，在 **Nintendo 3DS Connect** 下方將 **Alternate Outfits** 切為 **On**。選 **Unlink** 會恢復自動偵測遊戲的 `dlc` 資料夾或 WUA。此功能取代原先的自製發光配色。
- 《Rise of Lyric》可在 **Extras → Improvement → Gameplay → Accurate Completion** 開啟精確完成度，預設關閉。選檔畫面和完成度追蹤會依上次存檔的七項目標計算到小數點後兩位，扣除原版額外加成。未全數達成時最高顯示 99.99%，不會改動存檔或解鎖條件。
- **Improvement** 以分組清單顯示選項。也可以從 **Settings → Advanced Options** 直接進入，按返回會回到原本的設定列。用上下方向鍵、滑鼠滾輪或右側捲軸瀏覽，按確認或點選項目可變更數值。
  - **Music → Lower music** 預設關閉，可選對話時（Dialogue）、兩個遊戲視窗都失去焦點時（Background）、兩者任一發生時（Dialogue or background）或全程（Always）。**Reduce by** 可將音樂降低 25%、50%、75% 或 100%。兩種情況同時發生時只降低一次，對話與音效維持原音量。桌面版三款共用這項設定，遊戲中調整後選 **Resume** 套用。
  - 對話判定依遊戲的語音播放狀態，3DS 也包含角色喊聲。只有可單獨辨識的音樂會降低，影片內已混音的聲音維持原樣。Rise of Lyric 需要支援的遊戲本體音訊分類。
  - **Background** 可在遊戲視窗失去焦點時靜音或暫停。兩項預設都關閉，三款遊戲共用。雙視窗模式下，只要其中一個視窗有焦點就算前景。
  - **Graphics** 與 **Settings** 共用目前遊戲的畫面比例、補幀、解析度設定。《Rise of Lyric》也能調整陰影解析度。

## 操作方式

桌面版在 **Controls**（F6）點選 **Prompts**、按 **P** 或按下左搖桿，
即可切換自動、Nintendo、Xbox 和 PlayStation 標示。自動模式會跟隨最後使用的手把，
無法辨識的型號沿用 Nintendo 標示。使用鍵盤時會切回鍵盤提示。

用手把在啟動器或遊戲內暫停選單開啟 **Extras → Control Guide**，可查看目前手把按鍵和遊戲按鍵
的對照。改鍵後對照表會跟著更新。原作圖像內的提示仍保留原樣。

桌面版選好遊戲後，開啟 **Settings** 和 **Extras** 之間的 **Controls** 分頁，也可以在啟動器或暫停選單按 **F6**。三款遊戲與啟動器各自保存設定，鍵盤與手把可以分開調整。

PlayStation 手把在啟動器預設用 **× 確認、○ 返回**。已儲存的按鍵配置優先。重設 Launcher 設定檔可恢復自動判斷，遊戲操作維持獨立設定。

1. 按 **Tab** 或手把上方的面鍵，在所選遊戲與啟動器之間切換。用 **PgUp / PgDn** 或左右扳機翻頁。**Q / E** 或左右肩鍵切換上方分頁。
2. 點選想改的欄位，或用方向鍵、十字鍵移動後，按 **Enter** 或手把確認鍵（PlayStation 按 ×，其餘按右側面鍵）。接著按新的鍵、按鈕或扳機。若已分配給其他功能，再按一次即可確認交換或取代。
3. 等待輸入時可按 **F6** 或點一下滑鼠取消。連按兩次 **R** 會重設目前顯示的設定檔。按 **Esc** 回到設定選單。

編輯器使用固定操作方式。**F1**、**F6**、**F11** 和 **L3 + R3** 暫停組合鍵保留給系統。遊戲暫停期間修改的設定會在繼續遊戲時套用。類比搖桿仍照常運作，也可另設按鈕控制移動。

### Rise of Lyric 區域網路雙人遊玩（實驗功能）

兩台電腦須在同一個可信任的區域網路上，各自準備相同版本的桌面啟動器和美版遊戲。兩邊各自執行遊戲、繪製畫面，不串流影音。目前僅供測試故事模式開場，使用全新的暫存進度，兩邊可能會不同步。

1. 主機選 **Extras → LAN Play → Host LAN Game**。遊戲啟動後會以一次性邀請取代剪貼簿內容，請私下傳給對方。
2. 另一位玩家複製完整邀請後，選 **Extras → LAN Play → Join LAN Game**。主機等待連線的時間為兩分鐘。
3. 主機（P1）開始故事模式，等可以操作角色後，另一位玩家按自己電腦上 P1 設定的 **Plus** 加入為 P2。詳見[區網遊玩指南（英文）](docs/lan-play.md)。

### Rise of Lyric 滑鼠操作

桌面版請在 **Controls** 選擇使用鍵盤的玩家，點選 **Mouse** 或按 **M**，開啟 **Mouse controls**。若已把 **F7** 指派給其他動作，請先替該動作換鍵。

若顯示 **On (inactive)**，請切到持有鍵盤的玩家，或在 **Device** 指定 **Keyboard**。P1 設為 **Auto** 時，只要鍵盤沒有分給其他玩家，就能使用滑鼠。

進入遊戲後，**左鍵點一下電視畫面**就能控制鏡頭。第一次點擊只接管游標，不會攻擊。點擊 GamePad 畫面仍為觸控。按 **F1** 開啟設定並放開游標，選 **Resume** 或切回遊戲後，再點一下電視畫面即可。**F7** 仍可單獨切換接管狀態，接管時會收起 **F2** 放大的 GamePad 畫面。靈敏度 6–10 只需較短的滑動距離就能把右搖桿推到底，轉速上限仍由遊戲決定。

左鍵預設對應 **Y**（攻擊）。五個滑鼠按鍵都能用左右箭頭改綁或取消綁定，並能調整鏡頭靈敏度和垂直反轉。設定依玩家分開保存。在滑鼠頁面按兩次 **R** 只會重設該玩家的滑鼠設定。

### 預設操作

啟動器支援手把、鍵盤及滑鼠。用方向鍵移動，**Enter** 確認，**Esc** 返回，**X / Tab** 開啟設定，**LB / RB** 或 **Q / E** 切換分頁。

| 遊戲內操作 | 3DS 鍵盤 | Wii U 鍵盤 |
| --- | --- | --- |
| 類比滑墊／左搖桿 | 方向鍵 | W A S D |
| 十字鍵 | I J K L | 方向鍵 |
| A / B / X / Y | X / Z / S / A | Z / X / C / V |
| L / R | Q / W | Q / E |
| ZL / ZR | — | 1 / 3 |
| Start / Plus | Enter 或 Esc | Enter 或 Esc |
| Select / Minus | Backspace | Tab |
| 放大觸控畫面／切換版面 | F2 / F3 | F2 / F3 |
| 雙全螢幕交換畫面 | F4 | F4 |

用滑鼠在觸控畫面上點選或拖曳。3DS 也可以按 R3 放大觸控畫面，移動右搖桿瞄準，按住 L3 模擬觸碰。

## 開發與問題回報

- [建置、本機檔案位置與疑難排解](docs/building.md)
- [支援的映像檔與本機建置腳本](docs/local-games.md)
- [合成資料回歸測試](tests/README.md) · [檔案及散布原則](LEGAL.md)
- [架構與待改善項目](docs/PLAN.md)
- [ARM 和 Thumb](src/Boom.Arm/README.md) · [PowerPC](src/Boom.Ppc/README.md) · [3DS 執行階段](src/Boom.Ctr.Runtime/README.md)

回報問題時，請附上遊戲名稱、重現步驟、畫面配置與顯示卡型號。貼出紀錄片段前請移除個人路徑。請勿將遊戲檔、金鑰、存檔或產生的遊戲程式碼附在問題回報、Git 提交或分享的建置產物中。

## 致謝

感謝所有回報問題或提交 PR 的參與者。[@CEOofBoomSonic](https://x.com/CEOofBoomSonic) 提供設定頁設計概念，並建議簡化 Wii U 金鑰輸入、顯示第二個畫面的預覽、使用各遊戲的字型，以及加入滑鼠控制與畫質選項。[@arielxhxrdfg](https://github.com/arielxhxrdfg) 回報《Rise of Lyric》的當機和 GamePad 觸控定位問題，也提供了畫面異常和同伴跟隨問題的截圖，協助我們查出 Crater Lake、Slowpoke Isle 和 Ocean Purification Plant 的問題，也回報了《Shattered Crystal》和《Fire & Ice》的手把輸入問題，並協助我們確認《Shattered Crystal》漫畫、潛水艇與競速關卡的畫面配置。

感謝 [@AtlasRevv](https://github.com/AtlasRevv) 回報《Fire & Ice》的介面問題和《Rise of Lyric》的 WUA 匯入問題，以及 [@jaksonic06-rgb](https://github.com/jaksonic06-rgb) 建議加入自訂模型匯入功能。

感謝 [@marco14qm-byte](https://github.com/marco14qm-byte) 提出在 Android 裝置上直接匯入遊戲的需求、[@AtlasRevv](https://github.com/AtlasRevv) 回報《Fire & Ice》切換角色時的當機問題，以及 [@arielxhxrdfg](https://github.com/arielxhxrdfg) 記錄 Lyric’s Tomb 的管道彈跳問題和《Shattered Crystal》挖掘途中暫停後的地圖異常。

《Sonic Boom》與角色的權利歸各權利人所有。本專案由愛好者獨立製作，與 SEGA 和任天堂無關。啟動器使用依 SIL Open Font License 授權的 [Rubik 字型](src/Boom.Launcher/Fonts/OFL.txt)，並與執行階段一同透過 `ppy.SDL3-CS` 使用 SDL3。

[專案授權狀態](LICENSE) · [第三方授權與共用程式來源](THIRD_PARTY.md)
