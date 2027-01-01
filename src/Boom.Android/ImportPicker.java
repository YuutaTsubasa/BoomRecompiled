package org.boomrecompiled.dev;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.ContentResolver;
import android.content.Intent;
import android.net.Uri;
import android.text.InputType;
import android.view.WindowManager;
import android.widget.EditText;
import android.widget.ProgressBar;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.nio.channels.FileLock;
import java.security.NoSuchAlgorithmException;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.function.LongConsumer;

final class ImportPicker {
    private static final int REQUEST = 0x4249;
    private static final int WAITING = 0, DONE = 1, CANCELLED = 2, FAILED = 3, WRONG_CODE = 4;
    private static final int PREPARE_A = 5, PREPARE_B = 6, STOPPING = 7;
    private static final int MIB = 1024 * 1024;
    private final Activity host;
    private volatile int status = CANCELLED;
    private String game;
    private final Uri[] inputs = new Uri[3];
    private int index;
    private ImportFiles.Kind kind;
    private AlertDialog preparing;
    private AtomicBoolean stopping;
    private boolean success;

    ImportPicker(Activity host) {
        this.host = host;
    }

    // Called on the SDL thread. Only the Android UI thread presents dialogs.
    synchronized int request(String id) {
        if (preparing != null) {
            if (id == null) return stopping.get() ? STOPPING : status;
            if (id.startsWith("+")) {
                AlertDialog dialog = preparing;
                AtomicBoolean cancelled = stopping;
                host.runOnUiThread(() -> {
                    if (!cancelled.get() && dialog.isShowing()) dialog.setMessage(id.substring(1));
                });
                return WAITING;
            }
            if (!id.equals("!done") && !id.equals("!fail") && !id.equals("!cancel"))
                throw new IllegalStateException();
            success = id.equals("!done");
            if (id.equals("!cancel")) stopping.set(true);
            preparing = null;
            stopping = null;
            status = WAITING;
            notifyAll();
            return WAITING;
        }
        if (id == null) return status;
        if (status == WAITING || !host.getPackageName().equals("org.boomrecompiled.preview")
                || !(id.equals("sc") || id.equals("fi") || id.equals("rol")))
            throw new IllegalStateException();
        status = WAITING;
        host.runOnUiThread(() -> {
            game = id;
            index = 0;
            pick(id.equals("rol") ? "Select a WUA, WUX or .boomimport file" :
                                    "Select a decrypted 3DS, CCI, CIA or .boomimport file");
        });
        return WAITING;
    }

    private synchronized boolean prepare(boolean first, AlertDialog dialog, AtomicBoolean cancelled) {
        if (cancelled.get()) return false;
        preparing = dialog;
        stopping = cancelled;
        status = first ? PREPARE_A : PREPARE_B;
        host.runOnUiThread(() -> {
            if (!cancelled.get() && dialog.isShowing()) dialog.setMessage("Preparing game on this device...");
        });
        while (preparing != null) {
            try { wait(); }
            catch (InterruptedException interrupted) { cancelled.set(true); }
        }
        return success;
    }

    private void pick(String title) {
        Intent picker = new Intent(Intent.ACTION_OPEN_DOCUMENT)
            .addCategory(Intent.CATEGORY_OPENABLE)
            .setType("*/*")
            .putExtra(Intent.EXTRA_LOCAL_ONLY, true)
            .putExtra(Intent.EXTRA_TITLE, title);
        try {
            host.startActivityForResult(picker, REQUEST);
        } catch (RuntimeException unavailable) {
            status = FAILED;
        }
    }

    private InputStream open(int part) throws IOException {
        InputStream input = host.getContentResolver().openInputStream(inputs[part]);
        if (input == null) throw new IOException("Cannot open file");
        return input;
    }

    boolean result(int request, int result, Intent data) {
        if (request != REQUEST) return false;
        if (status != WAITING || game == null) return true;
        Uri uri = data == null ? null : data.getData();
        if (result != Activity.RESULT_OK) status = CANCELLED;
        else if (uri == null || !ContentResolver.SCHEME_CONTENT.equals(uri.getScheme())) status = FAILED;
        else {
            inputs[index] = uri;
            if (index == 0) {
                new Thread(() -> {
                    ImportFiles.Kind choice;
                    try (InputStream input = open(0)) {
                        choice = new ImportFiles(host.getFilesDir(), game).identify(input);
                    } catch (IOException | RuntimeException error) {
                        status = FAILED;
                        return;
                    }
                    host.runOnUiThread(() -> {
                        if (host.isDestroyed() || host.isFinishing()) return;
                        kind = choice;
                        if (kind == ImportFiles.Kind.PACKAGE) askForCode();
                        else nextInput();
                    });
                }, "BoomIdentify").start();
            } else nextInput();
        }
        return true;
    }

    private void nextInput() {
        if (kind != ImportFiles.Kind.WUX || index == 2) {
            importFile(null);
            return;
        }
        String title = ++index == 1 ? "Choose the 16-byte disc key" : "Choose the 16-byte Wii U common key";
        new AlertDialog.Builder(host)
            .setTitle(title)
            .setMessage("Select your own local key file. Never share keys or game files.")
            .setPositiveButton("Choose file", (d, button) -> pick(title))
            .setNegativeButton("Cancel", (d, button) -> status = CANCELLED)
            .setOnCancelListener(d -> status = CANCELLED)
            .show();
    }

    private void askForCode() {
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
            importFile(code);
        });
    }

    private void importFile(byte[] code) {
        AtomicBoolean cancelled = new AtomicBoolean();
        AlertDialog dialog = new AlertDialog.Builder(host)
            .setTitle("Importing game")
            .setMessage("Verifying your file...")
            .setView(new ProgressBar(host))
            .setCancelable(false)
            .setNegativeButton("Cancel", null)
            .show();
        dialog.getWindow().addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON);
        dialog.getButton(AlertDialog.BUTTON_NEGATIVE).setOnClickListener(view -> {
            cancelled.set(true);
            view.setEnabled(false);
            dialog.setMessage("Stopping...");
        });
        new Thread(() -> {
            int outcome = read(code, cancelled, dialog);
            host.runOnUiThread(() -> {
                if (!host.isDestroyed()) dialog.dismiss();
                status = outcome;
            });
        }, "BoomFileImport").start();
    }

    private int read(byte[] code, AtomicBoolean cancelled, AlertDialog dialog) {
        File root = host.getFilesDir();
        long[] next = {0};
        boolean installed = false;
        try (RandomAccessFile file = new RandomAccessFile(new File(root, "game.lock"), "rw");
             FileLock lock = file.getChannel().tryLock()) {
            if (lock == null) return FAILED;
            LongConsumer progress = bytes -> {
                if (bytes < next[0]) return;
                next[0] = bytes + 16 * MIB;
                host.runOnUiThread(() -> {
                    if (!cancelled.get() && dialog.isShowing()) dialog.setMessage(bytes / MIB + " MiB copied");
                });
            };
            ImportFiles files = new ImportFiles(root, game);
            if (kind == ImportFiles.Kind.PACKAGE) {
                try (InputStream input = open(0)) {
                    files.importPackage(input, code, cancelled::get, progress);
                    installed = true;
                }
            } else {
                files.importImage(kind, this::open, cancelled::get, progress,
                    slotA -> prepare(slotA, dialog, cancelled));
                installed = true;
            }
        } catch (SecurityException error) {
            if (!installed) return code == null ? FAILED : WRONG_CODE;
        } catch (IOException | NoSuchAlgorithmException | RuntimeException error) {
            if (!installed) return cancelled.get() ? CANCELLED : FAILED;
        }
        return DONE;
    }
}
