package org.boomrecompiled.dev;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.database.Cursor;
import android.net.Uri;
import android.os.Binder;
import android.os.Bundle;
import android.os.ParcelFileDescriptor;
import android.util.Log;
import java.io.File;
import java.io.FileNotFoundException;
import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.nio.channels.FileChannel;
import java.nio.channels.FileLock;
import java.security.NoSuchAlgorithmException;
import java.util.concurrent.atomic.AtomicBoolean;

// The preview runs this write-only USB import endpoint in a separate process.
public final class ImportProvider extends ContentProvider {
    private static final int ADB_SHELL_UID = 2000;
    private final AtomicBoolean busy = new AtomicBoolean();

    @Override public boolean onCreate() { return true; }

    private void checkCaller() {
        if (Binder.getCallingUid() != ADB_SHELL_UID) throw new SecurityException("ADB shell only");
    }

    @Override public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        checkCaller();
        String path = uri.getEncodedPath();
        if (!"w".equals(mode) || path == null || !path.matches("/(sc|fi|rol)/[0-9a-f]{32}"))
            throw new FileNotFoundException("Invalid request");
        String[] parts = path.split("/");
        ImportFiles game = new ImportFiles(getContext().getFilesDir(), parts[1]);
        if (!busy.compareAndSet(false, true)) throw new FileNotFoundException("Import busy");
        try {
            ParcelFileDescriptor[] pipe = ParcelFileDescriptor.createPipe();
            new Thread(() -> receive(pipe[0], game, parts[2]), "BoomImport").start();
            return pipe[1];
        } catch (IOException error) {
            busy.set(false);
            throw new FileNotFoundException(error.getMessage());
        }
    }

    private void receive(ParcelFileDescriptor read, ImportFiles game, String token) {
        File path = new File(getContext().getFilesDir(), "session.lock");
        try (InputStream input = new ParcelFileDescriptor.AutoCloseInputStream(read);
             RandomAccessFile file = new RandomAccessFile(path, "rw");
             FileChannel channel = file.getChannel();
             FileLock lock = channel.tryLock()) {
            if (lock == null) throw new IOException("Close the launcher first");
            game.receive(input, token);
        } catch (IOException | NoSuchAlgorithmException error) {
            Log.e("Boom", "Private import failed", error);
        } finally {
            busy.set(false);
        }
    }

    @Override public Bundle call(String method, String arg, Bundle extras) {
        checkCaller();
        if (!"installed".equals(method) || arg == null || !arg.matches("(sc|fi|rol):[0-9a-f]{32}"))
            throw new IllegalArgumentException();
        String[] parts = arg.split(":");
        try {
            ImportFiles game = new ImportFiles(getContext().getFilesDir(), parts[0]);
            Bundle result = new Bundle();
            result.putBoolean("installed", game.installed(parts[1]));
            return result;
        } catch (IOException failure) {
            throw new IllegalStateException(failure);
        }
    }

    @Override public String getType(Uri uri) { return null; }
    @Override public Cursor query(Uri uri, String[] columns, String where, String[] args, String order) {
        throw new UnsupportedOperationException();
    }
    @Override public Uri insert(Uri uri, ContentValues values) { throw new UnsupportedOperationException(); }
    @Override public int update(Uri uri, ContentValues values, String where, String[] args) {
        throw new UnsupportedOperationException();
    }
    @Override public int delete(Uri uri, String where, String[] args) { throw new UnsupportedOperationException(); }
}
