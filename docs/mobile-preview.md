# Boom Recompiled v0.1.1 mobile previews

Use **BoomRecompiled-0.1.1-mobile-tools.zip** for both devices. Extract it
into a fresh, writable folder on your computer. Keep the matching APK or IPA
next to this file. Run the commands below from this folder in PowerShell 7
with the .NET 11 SDK installed. The mobile additions use the source revision
in SOURCE-REVISION.txt. The original desktop archives and v0.1.1 source tag
predate these import tools.

Use your own supported US copies. Shattered Crystal (sc) and Fire & Ice (fi)
need decrypted .cci or .3ds files. Rise of Lyric (rol) needs a .wux with its
matching .disckey and wiiu-common.key. See docs/local-games.md. Keep all
images, keys, generated files and personalized IPAs on your own devices.
Avoid cloud-synced folders. Only use downloads you have verified against
the SHA-256 values in the release notes.

## Android arm64

Requires Android 13 or later, Vulkan 1.3, a controller for gameplay and
Android SDK Platform Tools (adb) on your computer. The .apk.idsig is a
separate verification file. Keep it beside the APK when using ADB.

1. Install BoomRecompiled-0.1.1-android-arm64.apk on your device. Open
   **Boom Recompiled** once, then quit using the picker. The preview and
   **Boom Recompiled Dev** have separate storage.
2. Connect to your own computer over USB. Enable USB debugging for this
   computer only. Run `adb devices` and replace SERIAL with the device ID.
3. Choose the command for your game. Replace the example paths.

~~~powershell
./tools/install-android-game.ps1 -Preview -Serial SERIAL -Game sc  -Image ./sc.cci
./tools/install-android-game.ps1 -Preview -Serial SERIAL -Game fi  -Image ./fi.3ds
./tools/install-android-game.ps1 -Preview -Serial SERIAL -Game rol -Image ./rol.wux
~~~

The tool builds the game locally. Keep the app closed and the USB cable
connected until the import succeeds. Allow space for a second copy during
replacement. Only authorize a trusted computer because it can install
executable code. Disable USB debugging after import.

Open the app, tap the matching **No File** panel and select it again to
play. Android Back returns to the picker. Clearing app data or uninstalling
removes your imports and saves.

## iPhone and iPad arm64

This unsigned IPA is for local developer testing on iOS 16 or later.
It requires Python 3.12 on your computer and your own iOS development
signing identity and provisioning profile. The device build is experimental.
Physical iPhone and iPad gameplay is unverified.

1. Run one preparation command for each game you own.

~~~powershell
./tools/prepare-ios-game.ps1 -Preview -Game sc  -Image ./sc.cci
./tools/prepare-ios-game.ps1 -Preview -Game fi  -Image ./fi.3ds
./tools/prepare-ios-game.ps1 -Preview -Game rol -Image ./rol.wux
~~~

2. Personalize the **original unsigned IPA**. List only the IDs you prepared.
   This example authorizes Shattered Crystal and Fire & Ice.

~~~powershell
python tools/ios_preview.py ./BoomRecompiled-0.1.1-ios-arm64.ipa --games sc fi
~~~

3. The helper checks the download and your locally prepared assemblies,
   then adds only their fingerprints to `__work__/Boom-personal-unsigned.ipa`.
   Sign the embedded frameworks and app locally using your own Apple
   development profile. Preserve BoomTrust.plist as XML inside the bundle.
   Install your signed copy and launch it once, then close it.
4. Use a local USB connection and Files to copy the individual game folders
   from `__work__/ios-import/Boom/` into **On My iPhone (or iPad) → Boom
   Recompiled → Boom**. Do not use iCloud Drive. Tap the matching panel to
   bind, then tap again to play.
5. Use three fingers together or L3 + R3 to return. Fully close and reopen
   the app before starting another game. If an assembly changes, repeat
   preparation and personalization with all desired IDs and sign again.
   Move previous private outputs aside first. Never share your signed copy.

Use a controller. These mobile previews have no virtual gamepad. On mobile
the Wii U panel has no title movie or music. Back up saves before testing.

## 繁體中文

先把 **BoomRecompiled-0.1.1-mobile-tools.zip** 解壓到電腦上新的可寫入資料夾。
請使用這份行動版工具，原有桌面 ZIP 與 v0.1.1 的 GitHub 自動原始碼包不含新版匯入功能。
將下載的 APK 或 IPA 放在本檔案旁邊，依發版說明核對 SHA-256。
電腦需要 .NET 11 SDK 和 PowerShell 7。請使用自己持有的美版遊戲，
在此資料夾執行上方對應的指令，並換成自己的路徑。

- **Android** 需要 Android 13 以上、arm64、Vulkan 1.3 及電腦端的 adb。
  安裝 APK，開啟一次再從主選單退出。只對自己的電腦開啟 USB 偵錯，
  用 `adb devices` 查詢裝置序號，取代指令裡的 SERIAL。執行上方帶
  `-Preview` 的 Android 指令，等到匯入成功後關閉 USB 偵錯。
  .idsig 是驗證檔。預覽版和 Dev 版的存檔互相獨立。
- **iPhone / iPad** 需要 iOS 16 以上、Python 3.12 和個人開發簽署環境。
  原始 IPA 未簽署，不能直接安裝。先用上方 iOS 指令準備自己持有的遊戲，
  再用 `ios_preview.py` 將對應的指紋加入 IPA。請自行在本機簽署內嵌框架和
  `__work__/Boom-personal-unsigned.ipa`，保留套件內 BoomTrust.plist
  的 XML 格式。安裝後先開啟一次再關閉。透過本機 USB 和「檔案」將
  `__work__/ios-import/Boom/` 下各遊戲資料夾放進「我的 iPhone 或 iPad
  → Boom Recompiled → Boom」。重編遊戲後須重新加入指紋及簽署。
  三指同時觸碰或 L3 + R3 可返回選單，每次遊戲結束後須完全關閉再重開。
- 匯入後選擇對應的 **No File**，回到選單再選一次即可開始。請準備手把。
  兩個平台都仍在測試中，尚未驗證完整遊玩。解除安裝會清除存檔。
  映像檔、金鑰、本機建置結果和個人化 IPA 請保留在自己的裝置，勿上傳或分享。
