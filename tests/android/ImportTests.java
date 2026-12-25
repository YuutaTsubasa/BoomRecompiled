package org.boomrecompiled.dev;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.DataOutputStream;
import java.io.File;
import java.io.IOException;
import java.nio.file.Files;
import java.security.MessageDigest;
import java.util.Arrays;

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
    }

    public static void main(String[] args) throws Exception {
        File root = new File(args[0]);
        if (!root.mkdir()) throw new AssertionError("Provide a fresh output directory");
        exercise(root, "sc", 4, "image.cci");
        exercise(root, "fi", 4, "image.cci");
        exercise(root, "rol", 5, "image.wux");
        try {
            new ImportFiles(root, "../outside");
            throw new AssertionError("Unexpected import path");
        } catch (IllegalArgumentException expected) {
            System.out.println("PASS private import framing, hashes, failed update recovery and path validation");
        }
    }
}
