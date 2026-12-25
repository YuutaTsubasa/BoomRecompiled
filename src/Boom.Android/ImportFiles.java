package org.boomrecompiled.dev;

import java.io.DataInputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.file.Files;
import java.nio.charset.StandardCharsets;
import java.nio.file.StandardCopyOption;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;

// Only the shell provider can supply a stream. The stream contains no filenames.
// The active marker switches a complete set of inputs, separate from settings and saves.
final class ImportFiles {
    private static final String BIN = "gen/bin/Release/net11.0/";
    private static final long MAX_INPUT = 12L << 30;
    private static final int HASH_SIZE = 32;
    private final File root;
    private final File active;
    private final String[] paths;

    ImportFiles(File files, String game) {
        switch (game) {
            case "sc": paths = card("ShatteredCrystal"); break;
            case "fi": paths = card("FireAndIce"); break;
            case "rol":
                paths = new String[]{"image.wux", "image.disckey", "wiiu-common.key",
                    "code/WiiULauncher.rpx", BIN + "RiseOfLyric.dll"};
                break;
            default: throw new IllegalArgumentException("Unknown game");
        }
        root = new File(files, "__work__/imports/" + game);
        active = new File(root, "active");
    }

    private static String[] card(String assembly) {
        return new String[]{"image.cci", "code.bin", "exheader.bin", BIN + assembly + ".dll"};
    }

    private String marker() throws IOException {
        return active.isFile() ? new String(Files.readAllBytes(active.toPath()), StandardCharsets.UTF_8) : "";
    }

    boolean installed(String token) throws IOException {
        return marker().endsWith(":" + token);
    }

    void receive(InputStream stream, String token) throws IOException, NoSuchAlgorithmException {
        String current = marker();
        String slot = current.startsWith("a:") ? "b" : "a";
        File incoming = new File(root, slot);
        DataInputStream input = new DataInputStream(stream);
        byte[] buffer = new byte[128 * 1024];
        try {
            for (String path : paths) {
                File file = new File(incoming, path);
                Files.createDirectories(file.getParentFile().toPath());
                long remaining = input.readLong();
                if (remaining <= 0 || remaining > MAX_INPUT) throw new IOException("Invalid size");
                byte[] expected = new byte[HASH_SIZE];
                input.readFully(expected);
                MessageDigest hash = MessageDigest.getInstance("SHA-256");
                try (FileOutputStream out = new FileOutputStream(file)) {
                    while (remaining > 0) {
                        int count = (int)Math.min(remaining, buffer.length);
                        input.readFully(buffer, 0, count);
                        hash.update(buffer, 0, count);
                        out.write(buffer, 0, count);
                        remaining -= count;
                    }
                    out.getFD().sync();
                }
                if (!MessageDigest.isEqual(expected, hash.digest())) throw new IOException("Digest mismatch");
            }
            if (input.read() != -1) throw new IOException("Excess data");
            File temp = new File(root, "pending");
            Files.write(temp.toPath(), (slot + ":" + token).getBytes(StandardCharsets.UTF_8));
            Files.move(temp.toPath(), active.toPath(), StandardCopyOption.ATOMIC_MOVE);
        } catch (IOException failure) {
            discard(incoming);
            throw failure;
        }
        discard(new File(root, slot.equals("a") ? "b" : "a"));
    }

    private void discard(File directory) {
        for (String path : paths) {
            try { Files.deleteIfExists(new File(directory, path).toPath()); }
            catch (IOException ignored) { /* The next import replaces this inactive file. */ }
        }
    }
}
