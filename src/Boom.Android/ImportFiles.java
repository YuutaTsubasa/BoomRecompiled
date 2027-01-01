package org.boomrecompiled.dev;

import java.io.DataInputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.nio.file.FileVisitResult;
import java.nio.file.Files;
import java.nio.file.LinkOption;
import java.nio.file.Path;
import java.nio.file.SimpleFileVisitor;
import java.nio.file.attribute.BasicFileAttributes;
import java.nio.charset.StandardCharsets;
import java.nio.file.StandardCopyOption;
import java.security.DigestInputStream;
import java.security.MessageDigest;
import java.security.NoSuchAlgorithmException;
import java.util.Arrays;
import java.util.UUID;
import java.util.function.BooleanSupplier;
import java.util.function.LongConsumer;

// Both transports use the same fixed file order. The stream contains no filenames.
// The active marker switches a complete set of inputs, separate from settings and saves.
final class ImportFiles {
    private static final String BIN = "gen/bin/Release/net11.0/";
    private static final long MAX_INPUT = 12L << 30;
    private static final int HASH_SIZE = 32;
    private final File root;
    private final File active;
    private final String[] paths;
    private final String id;

    ImportFiles(File files, String game) {
        id = game;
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

    enum Kind { PACKAGE, CARD, WUA, WUX }

    Kind identify(InputStream stream) throws IOException {
        byte[] header = new byte[8];
        new DataInputStream(stream).readFully(header);
        if (Arrays.equals(header, "BOOMPK01".getBytes(StandardCharsets.US_ASCII))) return Kind.PACKAGE;
        if (!id.equals("rol")) return Kind.CARD;
        return new String(header, 0, 4, StandardCharsets.US_ASCII).equals("WUX0") ? Kind.WUX : Kind.WUA;
    }

    interface Source {
        InputStream open(int index) throws IOException;
    }

    interface Compiler {
        boolean prepare(boolean slotA) throws IOException;
    }

    void importImage(Kind kind, Source source, BooleanSupplier cancelled, LongConsumer progress,
                     Compiler compiler) throws IOException {
        if (kind == Kind.PACKAGE || (id.equals("rol") ? kind == Kind.CARD : kind != Kind.CARD))
            throw new IllegalArgumentException("Wrong game or format");
        File incoming = begin();
        try {
            String[] inputs = kind == Kind.WUA ? new String[]{"image.wua"} :
                              Arrays.copyOf(paths, kind == Kind.WUX ? 3 : 1);
            byte[] buffer = new byte[128 * 1024];
            for (int i = 0; i < inputs.length; i++) {
                long size = 0;
                try (InputStream input = source.open(i);
                     FileOutputStream output = new FileOutputStream(new File(incoming, inputs[i]))) {
                    while (true) {
                        if (cancelled.getAsBoolean()) throw new IOException("Cancelled");
                        int count = input.read(buffer);
                        if (count == -1) break;
                        size += count;
                        if (count == 0 || size > (i == 0 ? MAX_INPUT : 16)) throw new IOException("Invalid size");
                        output.write(buffer, 0, count);
                        if (i == 0) progress.accept(size);
                    }
                    if (size == 0 || (i != 0 && size != 16)) throw new IOException("Invalid size");
                    output.getFD().sync();
                }
            }
            if (cancelled.getAsBoolean() || !compiler.prepare(incoming.getName().equals("a")))
                throw new IOException("Preparation failed");
            for (int i = id.equals("rol") ? 3 : 1; i < paths.length; i++) {
                File file = new File(incoming, paths[i]);
                if (!file.isFile() || file.length() == 0) throw new IOException("Incomplete build");
            }
            publish(incoming, UUID.randomUUID().toString().replace("-", ""), cancelled);
        } catch (IOException | RuntimeException failure) {
            discard(incoming);
            throw failure;
        }
    }

    void receive(InputStream stream, String token) throws IOException, NoSuchAlgorithmException {
        receive(new DataInputStream(stream), token, null, null, () -> false, bytes -> {});
    }

    static byte[] parseCode(String text) {
        String hex = text.replace("-", "").replace(" ", "");
        if (!hex.matches("[0-9A-Fa-f]{16}")) throw new IllegalArgumentException("Enter 16 hex digits");
        byte[] code = new byte[8];
        for (int i = 0; i < code.length; i++)
            code[i] = (byte)Integer.parseInt(hex.substring(i * 2, i * 2 + 2), 16);
        return code;
    }

    void importPackage(InputStream stream, byte[] code, BooleanSupplier cancelled, LongConsumer progress)
            throws IOException, NoSuchAlgorithmException {
        if (code == null || code.length != 8) throw new IllegalArgumentException("Invalid code");
        MessageDigest digest = MessageDigest.getInstance("SHA-256");
        DataInputStream input = new DataInputStream(new DigestInputStream(stream, digest));
        byte[] header = new byte[11];
        input.readFully(header);
        byte[] expected = ("BOOMPK01" + id + (id.length() == 2 ? "\0" : "")).getBytes(StandardCharsets.US_ASCII);
        if (!Arrays.equals(header, expected)) throw new IOException("Wrong game or format");
        String token = UUID.randomUUID().toString().replace("-", "");
        receive(input, token, digest, code, cancelled, progress);
    }

    private void receive(DataInputStream input, String token, MessageDigest digest, byte[] code,
                         BooleanSupplier cancelled, LongConsumer progress) throws IOException, NoSuchAlgorithmException {
        File incoming = begin();
        byte[] buffer = new byte[128 * 1024];
        long total = 0;
        try {
            for (String path : paths) {
                if (cancelled.getAsBoolean()) throw new IOException("Cancelled");
                File file = new File(incoming, path);
                Files.createDirectories(file.getParentFile().toPath());
                long remaining = input.readLong();
                if (remaining <= 0 || remaining > MAX_INPUT) throw new IOException("Invalid size");
                byte[] expected = new byte[HASH_SIZE];
                input.readFully(expected);
                MessageDigest hash = MessageDigest.getInstance("SHA-256");
                try (FileOutputStream out = new FileOutputStream(file)) {
                    while (remaining > 0) {
                        if (cancelled.getAsBoolean()) throw new IOException("Cancelled");
                        int count = (int)Math.min(remaining, buffer.length);
                        input.readFully(buffer, 0, count);
                        hash.update(buffer, 0, count);
                        out.write(buffer, 0, count);
                        remaining -= count;
                        total += count;
                        progress.accept(total);
                    }
                    out.getFD().sync();
                }
                if (!MessageDigest.isEqual(expected, hash.digest())) throw new IOException("Digest mismatch");
            }
            if (input.read() != -1) throw new IOException("Excess data");
            if (digest != null && !MessageDigest.isEqual(code, Arrays.copyOf(digest.digest(), code.length)))
                throw new SecurityException("Incorrect import code");
            publish(incoming, token, cancelled);
        } catch (IOException | NoSuchAlgorithmException | RuntimeException failure) {
            discard(incoming);
            throw failure;
        }
    }

    private File begin() throws IOException {
        String current = marker();
        if (active.exists() && !current.startsWith("a:") && !current.startsWith("b:"))
            throw new IOException("Invalid active marker");
        File incoming = new File(root, current.startsWith("a:") ? "b" : "a");
        Files.deleteIfExists(new File(root, "pending").toPath());
        clearSlot(incoming);
        Files.createDirectories(incoming.toPath());
        return incoming;
    }

    private void publish(File incoming, String token, BooleanSupplier cancelled) throws IOException {
        String slot = incoming.getName();
        Path temp = new File(root, "pending").toPath();
        try {
            Files.write(temp, (slot + ":" + token).getBytes(StandardCharsets.UTF_8));
            if (cancelled.getAsBoolean()) throw new IOException("Cancelled");
            Files.move(temp, active.toPath(), StandardCopyOption.ATOMIC_MOVE);
        } catch (IOException | RuntimeException failed) {
            Files.deleteIfExists(temp);
            throw failed;
        }
        discard(new File(root, slot.equals("a") ? "b" : "a"));
    }

    private void discard(File slot) {
        try { clearSlot(slot); }
        catch (IOException | SecurityException ignored) { /* Retry before reusing this slot. */ }
    }

    // Only fixed, inactive slots in the private import directory. Never follow links.
    private void clearSlot(File directory) throws IOException {
        if (!Files.exists(directory.toPath(), LinkOption.NOFOLLOW_LINKS)) return;
        Files.walkFileTree(directory.toPath(), new SimpleFileVisitor<Path>() {
            @Override public FileVisitResult visitFile(Path file, BasicFileAttributes attrs) throws IOException {
                Files.delete(file);
                return FileVisitResult.CONTINUE;
            }
            @Override public FileVisitResult postVisitDirectory(Path dir, IOException failure) throws IOException {
                if (failure != null) throw failure;
                Files.delete(dir);
                return FileVisitResult.CONTINUE;
            }
        });
    }
}
