# Boom Recompiled desktop preview

Extract the entire ZIP into a writable local folder. Keep the folders next
to the launcher. .NET, Roslyn and SDL3 are included. No PowerShell or
separate SDK is needed. This preview contains no games or keys.

1. On Windows x64 open BoomRecompiled.exe. On Linux x64 or Apple Silicon
   run ./BoomRecompiled. If your Linux extractor dropped execute permission,
   run chmod +x BoomRecompiled. Windows and Linux use OpenGL 4.5 by default.
   Windows includes optional Vulkan. Mac uses the included MoltenVK backend.
2. Choose No File and select your own supported copy. Shattered Crystal
   and Fire & Ice accept decrypted US or European .cci and .3ds images
   or a matching decrypted base-game .cia. Use Choose Again if you select
   the wrong game. To replace a linked file, use Settings > Change ROM.
   If you moved the file, select Relink ROM and choose its new location.
   Keep the same region to use your saves. US and European saves are separate.
   For the US version of Rise of Lyric,
   choose a decrypted folder containing code, content and meta, a WUA
   containing the base game, or a WUX with both keys. Keep your source
   available. Mobile Export still needs WUX and both keys for Rise of Lyric.
3. Keep the launcher open while it verifies and prepares your game locally.
   If verification fails, use Settings > Change ROM. If the build fails,
   check free space and memory, then select Prepare again.
   The first build may take several minutes. Select the prepared panel again,
   then press Enter or Start. Save before using F1 and Return to Games.

Updates
Starting with v0.1.4, the launcher checks GitHub for new releases, including pre-releases, once at startup. Choose View release notes to open the release page in your browser or Later to dismiss the notice for this session. Downloads and installation remain manual. You can still play offline.

Mobile Export
Select a game and open Settings. Change Mobile Export with Left or Right.
Press Enter on the value and select your image. Keep __work__ private.
Android: install the APK, copy only your .boomimport from __work__/android-export
to the device, tap No File and enter the verification code from your computer.
iOS: export each game, then choose Make IPA and pick the original unsigned
IPA. Sign the personalized copy yourself. Follow docs/mobile-preview.md on
the project page for the Files transfer and signing requirements.

# 桌面預覽版

請完整解壓縮到可寫入的本機資料夾，保留執行檔旁的所有資料夾。
已內建 .NET、編譯器與 SDL3，無須安裝 PowerShell 或 SDK。

1. Windows 執行 BoomRecompiled.exe。Linux x64 與 Apple Silicon 執行 ./BoomRecompiled。
   Windows 和 Linux 預設使用 OpenGL 4.5。Windows 可選 Vulkan，Mac 已附 MoltenVK。
2. 選 No File，指定自己持有的遊戲。SC 和 FI 支援已解密的美版或歐版 .cci、.3ds，
   或內容相符的已解密 .cia 遊戲本體。選錯遊戲時按 Choose Again 重選。
   已連結的遊戲可以從 Settings > Change ROM 換檔。搬移檔案後選 Relink ROM，
   再指定新位置。美版與歐版存檔分開，請選相同區域以沿用原存檔。
   美版 RoL 可選已解密的遊戲資料夾（含 code、content 和 meta）、含本體的 .wua，
   或 .wux 加兩把金鑰。遊玩時請保留原檔。行動版匯出仍需 .wux 和兩把金鑰。
3. 驗證失敗時從 Settings > Change ROM 重選。建置失敗時請檢查剩餘磁碟空間和
   記憶體，再選 Prepare 重試。建置完成後再選遊戲，按 Enter 或 Start 進入原作選單。
   返回前請先存檔，再按 F1 選 Return to Games。

行動版匯出
先選遊戲，進入 Settings，用左右鍵切換 Mobile Export，按 Enter 選檔。
Android 直接安裝 APK，從 __work__/android-export 複製自己的 .boomimport 到手機，
在手機點 No File 選取檔案，輸入自己電腦顯示的驗證碼。
iOS 先逐款匯出，再切到 Make IPA 選擇原始未簽署 IPA，個人化後仍須自行簽署。
完整傳輸與簽署說明見專案的 docs/mobile-preview.md。
請勿分享映像檔、金鑰及本機產生的遊戲檔案。
