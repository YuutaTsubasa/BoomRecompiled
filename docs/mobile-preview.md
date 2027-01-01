# Boom Recompiled mobile previews

Starting with v0.1.4, the launcher checks GitHub for new releases, including pre-releases, once at startup. Choose **View release notes** to open the release page in your browser or **Later** to dismiss the notice for this session. Downloads and installation remain manual. You can still play offline.

## Direct ROM import (new builds after v0.1.12)

Use your own supported images. Keep the app open during preparation. The
first import can take several minutes and several GB of RAM. Leave room for
a private copy, temporary compiler files and any existing installation.
Wait for a successful launch before removing your original from device
storage. Keep a backup elsewhere. Uninstalling removes imports and saves.
On an AYN Thor, initial preparation took about 1–2 minutes per 3DS game
and about 6 minutes for Rise of Lyric. Subsequent launches reuse the build.

| Game | Image | iOS folder under Boom/ROMs |
| --- | --- | --- |
| Shattered Crystal | Decrypted .cci, .3ds or .cia | sc |
| Fire & Ice | Decrypted .cci, .3ds or .cia | fi |
| Rise of Lyric | .wua or .wux | rol |

**Android preview** requires arm64, Android 13 or later and Vulkan 1.3.
Tap **No File** for the game, select the image in local storage and wait
for preparation. For WUX, select your 16-byte disc key followed by your
16-byte Wii U common key when prompted. Tap the game again to start.
Use **Settings → Change ROM** to replace it. Cancelling leaves the previous import in place.
Only desktop-created `.boomimport` files require a verification code.

**iOS (untested)** still requires signing the app and embedded frameworks.
Open the app once. In Files, go to **On My iPhone (or iPad) → Boom Recompiled
→ Boom → ROMs**. Place one image in the matching folder. For WUX include
`<image name without extension>.disckey` and `wiiu-common.key` beside it.
Tap the game to prepare it or use Settings to replace a previous import.
Reopen the app before starting another game.

## Desktop export (required for v0.1.12, optional for new builds)

Download the matching Windows x64, Linux x64 or Apple Silicon desktop ZIP.
Extract it to a writable local folder. Use **Settings → Mobile Export** in
the desktop launcher. Left and Right change the target. Press Enter or
click the value to open the file picker. No SDK, Python or PowerShell
installation is required to prepare games.

Use only your own supported US copies. Keep the entire `__work__` folder
private. Back up saves before testing. Use a controller for gameplay.

### Android arm64

1. Install the APK directly on Android 13 or newer with Vulkan 1.3. The
   separate `.idsig` is for verification tools. You do not need ADB or USB
   debugging for file import.
2. Select your game on the computer. Choose **Mobile Export → Android** and
   pick your image and any required keys. Wait for the export to finish.
3. Copy only your `.boomimport` file from `__work__/android-export/` into
   local storage on the device. Allow space for both the file and the
   imported game. Large images require a transfer method supporting files
   over 4 GB.
4. Tap **No File** for that game and choose your file in the Android picker.
   To replace a previous import, use its Settings row. Enter the 16 hex digits
   shown on your own computer, also saved beside the export as a text file.
   The import contains executable code. Never use files or codes from others.
5. After verification, tap the game again. Android Back returns to the picker.
   Clearing app data or uninstalling removes saves and imports.

### iPhone and iPad arm64

1. Select **Mobile Export → iOS** on the computer and choose the image.
   Repeat for all games you want on the device.
2. Choose **Make IPA** and select the matching original unsigned download.
   The tool verifies the IPA and adds only your prepared assembly fingerprints.
   Move previous private outputs aside before repeating.
3. Sign `__work__/Boom-personal-unsigned.ipa` and its embedded frameworks
   locally with your development identity and provisioning profile. Preserve
   BoomTrust.plist as XML. Install your copy on iOS 16 or newer, run it once
   and close it.
4. Use USB and Files to copy the game folders under `__work__/ios-import/Boom/`
   to **On My iPhone (or iPad) → Boom Recompiled → Boom**. Avoid iCloud.
   Tap the matching panel to bind, then again to play. Reopen the app before
   starting another game. New or changed assemblies require personalization
   and signing again.

Physical iOS gameplay remains unverified. Mobile previews have no virtual
gamepad or Wii U title movie. Never share a personalized IPA or import.

## 繁體中文

### 直接匯入 ROM（v0.1.12 之後支援此功能的版本）

**Android** 點遊戲的 **No File**，從系統選檔器選自己的 ROM。3DS 支援已解密的
`.cci`、`.3ds` 或 `.cia`，Wii U 支援 `.wua` 或 `.wux`。選 WUX 後，依序選擇
自己的 16 位元組光碟金鑰與 Wii U 共用金鑰。只有 `.boomimport` 需要驗證碼。

**iOS** 仍須自行簽署 App 與內嵌框架，尚未測試。首次開啟後，在「檔案」的
「我的 iPhone 或 iPad → Boom Recompiled → Boom → ROMs」下，依上表把一份映像檔放進
`sc`、`fi` 或 `rol`。WUX 旁須放同名的 `.disckey` 和 `wiiu-common.key`。回到 App 點選遊戲。

首次準備可能需要數分鐘與數 GB 記憶體，請保持 App 開啟，並預留遊戲副本和暫存檔的空間。
AYN Thor 實測每款 3DS 遊戲約 1 至 2 分鐘，Rise of Lyric 約 6 分鐘，之後可直接啟動。
可從設定更換 ROM。確認能啟動且已有備份後，可移除裝置上原先的匯入來源。

### 桌面版匯出（v0.1.12 必須使用，新版仍可選用）

在電腦解壓同版 Windows、Linux 或 Mac 桌面包。先選遊戲，在 **Settings → Mobile Export**
用左右鍵切換目標，按 Enter 或點選中間的值叫出選檔視窗。請用自己持有的美版映像檔和金鑰。
準備遊戲無須另裝 PowerShell、Python 或 .NET SDK。

- **Android** 需要 arm64、Android 13 以上及 Vulkan 1.3。直接安裝 APK 即可。
  電腦選 **Android** 匯出後，將 `__work__/android-export/` 內的 `.boomimport`
  複製到手機本機儲存空間，不用 ADB。手機點 **No File** 選取匯入檔，
  輸入自己電腦顯示的 16 位十六進位驗證碼。驗證碼也會存在匯入檔旁的文字檔。
  其中含可執行程式，請勿使用別人提供的匯入檔或驗證碼。請預留兩份遊戲的空間。
- **iOS** 在電腦選 **iOS** 逐款準備，再切到 **Make IPA** 選原始未簽署的 IPA。
  以自己的開發憑證與描述檔簽署 `__work__/Boom-personal-unsigned.ipa` 和內嵌框架，
  保留 XML 格式的 BoomTrust.plist。安裝開啟一次後關閉，用 USB 和「檔案」將
  `__work__/ios-import/Boom/` 下的遊戲資料夾複製到「我的 iPhone 或 iPad
  → Boom Recompiled → Boom」。重新準備後要重新個人化與簽署。每次遊戲結束後須完全關閉再重開。

請先備份存檔並準備手把。兩個平台都仍在測試中，尚未驗證實體 iOS 裝置。
所有遊戲檔、金鑰、匯入檔與個人化 IPA 請只保留在自己的裝置，勿上傳或分享。
