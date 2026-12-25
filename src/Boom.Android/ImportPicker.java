package org.boomrecompiled.dev;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ContentResolver;
import android.content.Intent;
import android.net.Uri;
import android.text.InputType;
import android.widget.EditText;
import android.widget.ProgressBar;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.nio.channels.FileLock;
import java.security.NoSuchAlgorithmException;
import java.util.concurrent.atomic.AtomicBoolean;

final class ImportPicker {
    private static final int REQUEST = 0x4249;
    private static final int WAITING = 0, DONE = 1, CANCELLED = 2, FAILED = 3, WRONG_CODE = 4;
    private static final int MIB = 1024 * 1024;
    private final Activity host;
    private volatile int status = CANCELLED;
    private String game;

    ImportPicker(Activity host) {
        this.host = host;
    }

    // Called on the SDL thread. Only the Android UI thread presents dialogs.
    int request(String id) {
        if (id == null) return status;
        if (status == WAITING || !host.getPackageName().equals("org.boomrecompiled.preview"))
            throw new IllegalStateException();
        status = WAITING;
        host.runOnUiThread(() -> {
            game = id;
            Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT)
                .addCategory(Intent.CATEGORY_OPENABLE)
                .setType("*/*")
                .putExtra(Intent.EXTRA_LOCAL_ONLY, true)
                .putExtra(Intent.EXTRA_TITLE, "Select your .boomimport file");
            try {
                host.startActivityForResult(picker, REQUEST);
            } catch (RuntimeException unavailable) {
                status = FAILED;
            }
        });
        return WAITING;
    }

    boolean result(int request, int result, Intent data) {
        if (request != REQUEST) return false;
        if (status != WAITING || game == null) return true;
        String id = game;
        game = null;
        Uri uri = data == null ? null : data.getData();
        if (result != Activity.RESULT_OK) status = CANCELLED;
        else if (uri == null || !ContentResolver.SCHEME_CONTENT.equals(uri.getScheme())) status = FAILED;
        else askForCode(id, uri);
        return true;
    }

    private void askForCode(String id, Uri uri) {
        EditText input = new EditText(host);
        input.setSingleLine(true);
        input.setHint("XXXX-XXXX-XXXX-XXXX");
        input.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_FLAG_CAP_CHARACTERS
                           | InputType.TYPE_TEXT_FLAG_NO_SUGGESTIONS);
        AlertDialog dialog = new AlertDialog.Builder(host)
            .setTitle("Verify your import")
            .setMessage("This file includes executable code. Only open a .boomimport you created yourself. "
                        + "Enter the 16-digit verification code shown on your own computer.")
            .setView(input)
            .setPositiveButton("Import", null)
            .setNegativeButton("Cancel", (d, button) -> status = CANCELLED)
            .setOnCancelListener(d -> status = CANCELLED)
            .show();
        dialog.getButton(AlertDialog.BUTTON_POSITIVE).setOnClickListener(view -> {
            byte[] code;
            try {
                code = ImportFiles.parseCode(input.getText().toString());
            } catch (IllegalArgumentException invalid) {
                input.setError("Enter 16 digits, using 0-9 and A-F.");
                return;
            }
            dialog.dismiss();
            importFile(id, uri, code);
        });
    }

    private void importFile(String id, Uri uri, byte[] code) {
        AtomicBoolean cancelled = new AtomicBoolean();
        AlertDialog dialog = new AlertDialog.Builder(host)
            .setTitle("Importing game")
            .setMessage("Verifying your file...")
            .setView(new ProgressBar(host))
            .setCancelable(false)
            .setNegativeButton("Cancel", null)
            .show();
        dialog.getButton(AlertDialog.BUTTON_NEGATIVE).setOnClickListener(view -> {
            cancelled.set(true);
            view.setEnabled(false);
            dialog.setMessage("Stopping...");
        });
        new Thread(() -> {
            int outcome = read(id, uri, code, cancelled, dialog);
            host.runOnUiThread(() -> {
                if (!host.isDestroyed()) dialog.dismiss();
                status = outcome;
            });
        }, "BoomFileImport").start();
    }

    private int read(String id, Uri uri, byte[] code, AtomicBoolean cancelled, AlertDialog dialog) {
        File root = host.getFilesDir();
        long[] next = {0};
        boolean installed = false;
        try (RandomAccessFile file = new RandomAccessFile(new File(root, "game.lock"), "rw");
             FileLock lock = file.getChannel().tryLock()) {
            if (lock == null) return FAILED;
            try (InputStream input = host.getContentResolver().openInputStream(uri)) {
                if (input == null) return FAILED;
                new ImportFiles(root, id).importPackage(input, code, cancelled::get, bytes -> {
                    if (bytes < next[0]) return;
                    next[0] = bytes + 16 * MIB;
                    host.runOnUiThread(() -> {
                        if (!cancelled.get() && dialog.isShowing()) dialog.setMessage(bytes / MIB + " MiB copied");
                    });
                });
                installed = true;
            }
        } catch (SecurityException error) {
            if (!installed) return WRONG_CODE;
        } catch (IOException | NoSuchAlgorithmException | RuntimeException error) {
            if (!installed) return cancelled.get() ? CANCELLED : FAILED;
        }
        return DONE;
    }
}
