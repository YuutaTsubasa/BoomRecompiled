package org.boomrecompiled.dev;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataOutputStream;
import java.io.File;
import java.io.IOException;
import java.nio.file.Files;
import java.nio.charset.StandardCharsets;
import java.security.MessageDigest;
import java.util.Arrays;
import java.util.concurrent.atomic.AtomicBoolean;

// Run with a fresh temporary directory as the first argument. No Android device required.
public final class ImportTests {
    private static byte[] stream(int count, int sample) throws Exception {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        DataOutputStream out = new DataOutputStream(bytes);
        for (int index = 0; index < count; index++) {
            byte[] payload = new byte[128 * 1024 + 1];
            Arrays.fill(payload, (byte)(sample + index));
            out.writeLong(payload.length);
            out.write(MessageDigest.getInstance("SHA-256").digest(payload));
            out.write(payload);
        }
        return bytes.toByteArray();
    }

    private static void rejected(ImportFiles game, byte[] data) throws Exception {
        try {
            game.receive(new ByteArrayInputStream(data), "invalid");
            throw new AssertionError("Invalid stream accepted");
        } catch (IOException expected) {
            if (!game.installed("first")) throw new AssertionError("Old import lost");
        }
    }

    private static byte[] code(byte[] file) throws Exception {
        return Arrays.copyOf(MessageDigest.getInstance("SHA-256").digest(file), 8);
    }

    private static void rejectPackage(ImportFiles game, byte[] file, byte[] pin, boolean cancel) throws Exception {
        AtomicBoolean stop = new AtomicBoolean();
        try {
            game.importPackage(new ByteArrayInputStream(file), pin, stop::get, bytes -> stop.set(cancel));
            throw new AssertionError("Invalid import accepted");
        } catch (IOException | SecurityException | IllegalArgumentException expected) {
            if (!game.installed("second")) throw new AssertionError("Old import lost");
        }
    }

    private static void exercise(File root, String id, int count, String image) throws Exception {
        ImportFiles game = new ImportFiles(root, id);
        File imports = new File(root, "__work__/imports/" + id);
        if (game.installed("first")) throw new AssertionError("Expected empty import");
        game.receive(new ByteArrayInputStream(stream(count, 5)), "first");
        byte[] update = stream(count, 9);
        rejected(game, Arrays.copyOf(update, update.length - 1));
        rejected(game, Arrays.copyOf(update, update.length + 1));
        rejected(game, new byte[8]);
        byte[] corrupt = update.clone();
        corrupt[corrupt.length - 1] ^= 1;
        rejected(game, corrupt);
        File previous = new File(imports, "a/" + image);
        if (Files.readAllBytes(previous.toPath())[0] != 5) throw new AssertionError("Old import modified");
        game.receive(new ByteArrayInputStream(update), "second");
        File next = new File(imports, "b/" + image);
        if (!game.installed("second") || game.installed("first") || previous.exists()
                || Files.readAllBytes(next.toPath())[0] != 9) throw new AssertionError("Update failed");

        ByteArrayOutputStream packageBytes = new ByteArrayOutputStream();
        packageBytes.write("BOOMPK01".getBytes(StandardCharsets.US_ASCII));
        packageBytes.write(Arrays.copyOf(id.getBytes(StandardCharsets.US_ASCII), 3));
        packageBytes.write(stream(count, 12));
        byte[] file = packageBytes.toByteArray();
        if (game.identify(new ByteArrayInputStream(file)) != ImportFiles.Kind.PACKAGE)
            throw new AssertionError("Expected verification code for existing package");
        byte[] wrongCode = code(file);
        wrongCode[7] ^= 1;
        rejectPackage(game, file, wrongCode, false);
        rejectPackage(game, file, new byte[0], false);
        rejectPackage(game, file, code(file), true);
        for (int offset : new int[]{0, 8, 10, file.length - 1}) {
            byte[] changed = file.clone();
            changed[offset] ^= 1;
            rejectPackage(game, changed, code(changed), false);
        }
        for (int length : new int[]{3, file.length - 1, file.length + 1}) {
            byte[] changed = Arrays.copyOf(file, length);
            rejectPackage(game, changed, code(changed), false);
        }
        if (previous.exists() || Files.readAllBytes(next.toPath())[0] != 9)
            throw new AssertionError("Failed import did not preserve existing data");

        long[] copied = {0};
        game.importPackage(new ByteArrayInputStream(file), code(file), () -> false, bytes -> copied[0] = bytes);
        if (game.installed("second") || next.exists() || Files.readAllBytes(previous.toPath())[0] != 12
                || copied[0] != count * (128 * 1024 + 1)) throw new AssertionError("Package import failed");
    }

    private static void raw(File root, String id, String assembly, ImportFiles.Kind kind) throws Exception {
        ImportFiles game = new ImportFiles(root, id);
        File imports = new File(root, "__work__/imports/" + id);
        File active = new File(imports, "active");
        byte[] marker = Files.readAllBytes(active.toPath());
        File slot = new File(imports, marker[0] == 'a' ? "b" : "a");
        File pending = new File(imports, "pending");
        Files.write(pending.toPath(), new byte[]{1});
        String image = kind == ImportFiles.Kind.WUX ? "image.wux" :
                       kind == ImportFiles.Kind.WUA ? "image.wua" : "image.cci";
        byte[] data = new byte[200000];
        if (kind == ImportFiles.Kind.WUX)
            System.arraycopy("WUX0".getBytes(StandardCharsets.US_ASCII), 0, data, 0, 4);
        if (game.identify(new ByteArrayInputStream(data)) != kind) throw new AssertionError("Wrong image type");
        ImportFiles.Source source = index -> new ByteArrayInputStream(index == 0 ? data : new byte[16]);
        File dll = new File(slot, "gen/bin/Release/net11.0/" + assembly + ".dll");
        Files.createDirectories(dll.getParentFile().toPath());
        Files.write(dll.toPath(), new byte[]{1});
        ImportFiles.Compiler build = first -> {
            if (!slot.getName().equals(first ? "a" : "b") || dll.exists())
                throw new AssertionError("Stale build or wrong slot");
            if (!Arrays.equals(data, Files.readAllBytes(new File(slot, image).toPath())))
                throw new AssertionError("Missing image");
            if (kind == ImportFiles.Kind.WUX && (new File(slot, "image.disckey").length() != 16
                    || new File(slot, "wiiu-common.key").length() != 16))
                throw new AssertionError("Missing keys");
            String[] outputs = id.equals("rol") ? new String[]{"code/WiiULauncher.rpx"} :
                                                  new String[]{"code.bin", "exheader.bin"};
            for (String output : outputs) {
                File file = new File(slot, output);
                Files.createDirectories(file.getParentFile().toPath());
                Files.write(file.toPath(), new byte[]{1});
            }
            Files.createDirectories(dll.getParentFile().toPath());
            Files.write(dll.toPath(), new byte[]{1});
            return true;
        };
        for (String mode : new String[]{"copy", "failed", "missing", "cancel", "badKey"}) {
            if (mode.equals("badKey") && kind != ImportFiles.Kind.WUX) continue;
            AtomicBoolean stop = new AtomicBoolean();
            try {
                game.importImage(kind, i -> mode.equals("badKey") && i == 1 ?
                        new ByteArrayInputStream(new byte[17]) : source.open(i), stop::get,
                    bytes -> stop.set(mode.equals("copy")), first -> {
                        if (mode.equals("missing")) return true;
                        build.prepare(first);
                        if (mode.equals("cancel")) stop.set(true);
                        return !mode.equals("failed");
                    });
                throw new AssertionError("Accepted " + mode);
            } catch (IOException expected) {
                if (pending.exists()) throw new AssertionError("Stale pending marker on " + mode);
                if (slot.exists() || !Arrays.equals(marker, Files.readAllBytes(active.toPath())))
                    throw new AssertionError("Lost existing install on " + mode);
            }
        }
        game.importImage(kind, source, () -> false, bytes -> {}, build);
        if (!dll.isFile() || marker[0] == Files.readAllBytes(active.toPath())[0])
            throw new AssertionError("Raw game not installed");
    }

    public static void main(String[] args) throws Exception {
        File root = new File(args[0]);
        if (!root.mkdir()) throw new AssertionError("Provide a fresh output directory");
        if (!Arrays.equals(ImportFiles.parseCode("0123-4567 89Ab-cDeF"),
                new byte[]{1, 35, 69, 103, -119, -85, -51, -17})) throw new AssertionError("Code parsing failed");
        for (String invalid : new String[]{"", "1234", "0123456789abcdef0", "0123456789abcdeg"}) {
            try {
                ImportFiles.parseCode(invalid);
                throw new AssertionError("Accepted malformed code");
            } catch (IllegalArgumentException expected) { }
        }
        exercise(root, "sc", 4, "image.cci");
        exercise(root, "fi", 4, "image.cci");
        exercise(root, "rol", 5, "image.wux");
        raw(root, "sc", "ShatteredCrystal", ImportFiles.Kind.CARD);
        raw(root, "fi", "FireAndIce", ImportFiles.Kind.CARD);
        raw(root, "rol", "RiseOfLyric", ImportFiles.Kind.WUX);
        raw(root, "rol", "RiseOfLyric", ImportFiles.Kind.WUA);
        System.out.println("PASS raw image staging, publication, rollback and stale file recovery");
        try {
            new ImportFiles(root, "../outside");
            throw new AssertionError("Unexpected import path");
        } catch (IllegalArgumentException expected) {
            System.out.println("PASS ADB and file imports, codes, hashes, cancellation, recovery and path validation");
        }
    }
}
