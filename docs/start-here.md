# Boom Recompiled desktop preview

Extract the entire ZIP into a new writable folder. Keep it separate from
older builds. Install the .NET 11 SDK for your CPU and PowerShell 7.
Windows x64 and Linux x64 need OpenGL 4.5 for the default game renderer.
On Apple Silicon, follow docs/building.md for Xcode and the three Homebrew
dependencies before you start. Linux and macOS are experimental.

1. Open BoomRecompiled.exe on Windows or run ./BoomRecompiled on Linux or
   macOS. The three gray No File panels are expected. Close the launcher.
2. Open a terminal in the extracted folder. Run the matching command below
   for a US game you own. Substitute your path. The build can take a while.
3. On macOS run ./tools/build-macos.sh install after building your games.
4. Reopen the launcher and select the panel. Choose the same image. This
   returns to the picker. Select the panel again to play. Keep the image
   available. Save in-game before choosing F1 → Return to Games.

    pwsh -File ./scripts/build-game.ps1 -Game sc  -Image "/path/to/sc.cci"
    pwsh -File ./scripts/build-game.ps1 -Game fi  -Image "/path/to/fi.3ds"
    pwsh -File ./scripts/build-game.ps1 -Game rol -Image "/path/to/rol.wux"

Shattered Crystal (sc) and Fire & Ice (fi) require decrypted images.
Rise of Lyric (rol) needs the matching .disckey and wiiu-common.key beside
the .wux. See docs/local-games.md for supported versions and docs/building.md
for optional video, audio and Vulkan setup. No games or keys are included.
Keep your images, keys and generated files private.

# 桌面預覽版

請完整解壓縮到新的可寫入資料夾，安裝對應架構的 .NET 11 SDK 和 PowerShell 7。
Windows 與 Linux 預設遊戲渲染器需要 OpenGL 4.5。Linux、macOS 仍為實驗版。
Apple Silicon 請先依 docs/building.md 安裝 Xcode 工具和 Homebrew 相依套件。

1. 在 Windows 開啟 BoomRecompiled.exe，Linux 或 macOS 執行 ./BoomRecompiled。
   第一次會看到三個灰色的 No File 選項。確認後先關閉啟動器。
2. 在解壓縮的資料夾開啟終端機，選上方對應遊戲的指令，換成自己的美版映像檔路徑。
   sc、fi 需要已解密的 3DS 映像檔。rol 需要在 .wux 旁放同名 .disckey 和
   wiiu-common.key。首次建置可能需要一些時間。
3. macOS 建置遊戲後請再執行 ./tools/build-macos.sh install。
4. 重開啟動器，選擇遊戲並指定剛才的映像檔。回到三款遊戲的選單後再選一次即可遊玩。
   請保留原始映像檔。先在遊戲內存檔，再按 F1 選 Return to Games 返回選單。

壓縮檔不含遊戲或金鑰。請勿分享映像檔、金鑰及本機產生的遊戲檔案。
其他設定請看 README.zh-TW.md、docs/local-games.md 和 docs/building.md。
