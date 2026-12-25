# Boom Recompiled desktop preview

Extract the entire ZIP into a new writable folder. Use your own legally
obtained US copy. Shattered Crystal and Fire & Ice need a decrypted .cci
or .3ds file. Rise of Lyric needs a .wux, its disc key and the Wii U common key.

Windows x64
The launcher includes .NET, the C# compiler and SDL3. You can play without
installing the .NET SDK or PowerShell 7.

1. Open BoomRecompiled.exe and choose a gray No File panel. Select your
   image and, if prompted, the two Wii U keys. If you already linked an
   image but have no game build, press Enter on its panel.
2. Leave the launcher open while it prepares your game locally. The first
   build can take a while. If you choose more images, they wait in a queue.
   Select the panel again to play after preparation finishes.
3. OpenGL 4.5 is the default. To use Vulkan, choose Settings → Renderer
   → Vulkan on a compatible driver. For Rise of Lyric in two windows or
   on separate displays, keep OpenGL.

Linux x64 and Apple Silicon (experimental)
Install the .NET 11 SDK for your CPU and PowerShell 7.

1. Linux needs OpenGL 4.5. On Mac, install Xcode command line tools and
   Homebrew in /opt/homebrew, then run
   brew install molten-vk vulkan-headers glslang
2. Run the matching build command below. On Mac, also run
   ./tools/build-macos.sh install
3. Run ./BoomRecompiled and choose the same image on its panel.
   Select the panel again to play.

Manual build for Linux and Mac
Open a terminal in the extracted folder. Replace the example path with
your own. Leave scripts/build.zip intact. The script opens it automatically.
For Rise of Lyric (rol), put the matching .disckey and
wiiu-common.key beside the .wux, or pass -DiscKey and -CommonKey paths.

    pwsh -File ./scripts/build-game.ps1 -Game sc  -Image "/path/to/sc.cci"
    pwsh -File ./scripts/build-game.ps1 -Game fi  -Image "/path/to/fi.3ds"
    pwsh -File ./scripts/build-game.ps1 -Game rol -Image "/path/to/rol.wux"

All platforms
Keep the image available. Save in-game before choosing F1 → Return to Games.
No games or keys are included. Keep images, keys and generated files private.

# 桌面預覽版

請完整解壓縮到新的可寫入資料夾，準備自己合法持有的美版遊戲映像檔。
Shattered Crystal 和 Fire & Ice 需要已解密的 .cci 或 .3ds。
Rise of Lyric 需要 .wux、該光碟的金鑰和 Wii U 共用金鑰。

Windows x64
啟動器已內建 .NET、C# 編譯器與 SDL3，無須另裝 .NET SDK 或 PowerShell 7。

1. 開啟 BoomRecompiled.exe，選擇灰色的 No File 區塊，指定映像檔。
   Wii U 如有提示，請再指定兩個金鑰檔。若先前已指定映像檔但尚未建置，
   在該遊戲上按 Enter 即可開始準備。
2. 啟動器會在電腦上自動建置遊戲。首次建置需要一些時間，請保持啟動器開啟，
   連續選取其他映像檔時會依序準備。完成後再選一次遊戲即可遊玩。
3. 預設使用 OpenGL 4.5。顯示卡驅動支援 Vulkan 時，可以直接在
   Settings → Renderer 選 Vulkan。Rise of Lyric 的雙視窗與雙螢幕請使用 OpenGL。

Linux x64 與 Apple Silicon（實驗版）
請安裝對應架構的 .NET 11 SDK 與 PowerShell 7。

1. Linux 需要 OpenGL 4.5。Mac 請安裝 Xcode 命令列工具、Homebrew 到 /opt/homebrew，
   再執行 brew install molten-vk vulkan-headers glslang。
2. 手動建置遊戲。Mac 完成後請再執行 ./tools/build-macos.sh install。
3. 執行 ./BoomRecompiled，選擇遊戲並指定同一份映像檔，回到選單後再選一次即可遊玩。

Linux 與 Mac 手動建置
在解壓縮的資料夾開啟終端機，選上方對應遊戲的 pwsh 指令，換成自己的檔案路徑。
請原樣保留 scripts/build.zip，建置時會自動讀取。
rol 需要在 .wux 旁放同名 .disckey 和
wiiu-common.key，也可以用 -DiscKey 和 -CommonKey 指定路徑。

所有平台
遊玩時仍需要原始映像檔。
請先在遊戲內存檔，再按 F1 選 Return to Games 返回選單。
壓縮檔不含遊戲或金鑰。請勿分享映像檔、金鑰及本機產生的遊戲檔案。
