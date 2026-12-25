package org.boomrecompiled.dev;

import android.content.Intent;
import android.os.Process;
import android.util.Log;
import java.io.File;
import java.io.IOException;
import java.io.RandomAccessFile;
import java.nio.channels.FileLock;
import java.io.InputStream;
import java.nio.file.Files;
import java.nio.file.StandardCopyOption;
import org.libsdl.app.SDLActivity;

public class BoomActivity extends SDLActivity {
    public static final class Game extends BoomActivity {}
    private static FileLock session;
    private static FileLock gameSession;
    private final ImportPicker picker = new ImportPicker(this);

    private static synchronized void beginSession(File root, boolean game) throws IOException {
        if (session != null) return;
        // The picker and the game hold shared locks until their respective processes exit.
        RandomAccessFile file = new RandomAccessFile(new File(root, "session.lock"), "rw");
        session = file.getChannel().tryLock(0, Long.MAX_VALUE, true);
        if (session == null) {
            file.close();
            throw new IOException("Finish importing before starting the launcher");
        }
        Files.createDirectories(new File(root, "__work__/imports").toPath());
        if (game) {
            RandomAccessFile playing = new RandomAccessFile(new File(root, "game.lock"), "rw");
            gameSession = playing.getChannel().tryLock();
            if (gameSession == null) {
                playing.close();
                throw new IOException("Finish importing before opening the game");
            }
        }
    }

    public int pickImport(String id) {
        if (this instanceof Game) throw new IllegalStateException();
        return picker.request(id);
    }

    @Override protected void onActivityResult(int request, int result, Intent data) {
        if (!picker.result(request, result, data)) super.onActivityResult(request, result, data);
    }

    @Override protected String[] getLibraries() {
        return new String[]{"SDL3", "System.Security.Cryptography.Native.Android", "main"};
    }

    // Android can keep a finished Activity's VM alive. Each game needs fresh
    // native GPU state, guest address space and managed static initializers.
    @Override protected void onDestroy() {
        super.onDestroy();
        if (isFinishing()) Process.killProcess(Process.myPid());
    }

    public void startGame(String id, String directory, String args) {
        if (this instanceof Game) throw new IllegalStateException();
        Intent intent = new Intent(this, Game.class);
        intent.putExtra("id", id);
        intent.putExtra("directory", directory);
        intent.putExtra("args", args);
        startActivity(intent);
    }

    private void extract(String path, File destination) throws IOException {
        Files.createDirectories(destination.toPath());
        for (String name : getAssets().list(path)) {
            String asset = path + "/" + name;
            File target = new File(destination, name);
            if (name.equals("Fonts")) {
                extract(asset, target);
                continue;
            }
            try (InputStream in = getAssets().open(asset)) {
                Files.copy(in, target.toPath(), StandardCopyOption.REPLACE_EXISTING);
            }
        }
    }

    @Override protected String[] getArguments() {
        File base = new File(getCodeCacheDir(), "managed");
        File root = getFilesDir();
        String assembly = new File(base, "BoomRecompiled.dll").getPath();
        String directory = root.getPath();
        String args = "";
        try {
            boolean preview = getPackageName().equals("org.boomrecompiled.preview");
            if (preview) beginSession(root, this instanceof Game);
            if (this instanceof Game) {
                Intent intent = getIntent();
                String id = intent.getStringExtra("id");
                String name;
                switch (id) {
                    case "rol": name = "RiseOfLyric"; break;
                    case "sc": name = "ShatteredCrystal"; break;
                    case "fi": name = "FireAndIce"; break;
                    default: throw new IllegalArgumentException("Unknown game");
                }
                File folder = new File(root, "__work__/" + id);
                if (preview) {
                    File imports = new File(root, "__work__/imports/" + id);
                    byte[] marker = Files.readAllBytes(new File(imports, "active").toPath());
                    folder = new File(imports, marker[0] == 'a' ? "a" : "b");
                }
                assembly = new File(folder, "gen/bin/Release/net11.0/" + name + ".dll").getPath();
                directory = intent.getStringExtra("directory");
                args = intent.getStringExtra("args");
            } else {
                // Android clears code_cache on package updates.
                File ready = new File(base, "ready");
                if (!ready.isFile()) {
                    extract("managed", base);
                    ready.createNewFile();
                }
            }
            if (!new File(assembly).isFile()) throw new IOException("Missing managed entry point");
            return new String[]{base.getPath(), getApplicationInfo().nativeLibraryDir,
                directory, assembly, args, new File(root, "silent").exists() ? "1" : "0"};
        } catch (IOException failure) {
            Log.e("Boom", "Cannot prepare managed files", failure);
            return new String[0];
        }
    }
}
