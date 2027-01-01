package com.puzzlegame.auth;

import android.security.keystore.KeyGenParameterSpec;
import android.security.keystore.KeyProperties;
import android.system.Os;
import android.util.Base64;
import com.unity3d.player.UnityPlayer;
import java.io.DataInputStream;
import java.io.File;
import java.io.FileInputStream;
import java.io.FileOutputStream;
import java.io.IOException;
import java.nio.charset.StandardCharsets;
import java.security.KeyStore;
import java.security.MessageDigest;
import javax.crypto.Cipher;
import javax.crypto.KeyGenerator;
import javax.crypto.SecretKey;
import javax.crypto.spec.GCMParameterSpec;

/** 기기 키로 보호한 서버별 갱신 토큰을 백업 제외 영역에 보관한다. */
public final class DeviceSecrets
{
    private static final String ALIAS = "PuzzleGame.Session.v1";
    private static final int IV_BYTES = 12;
    private static final int TAG_BITS = 128;

    private DeviceSecrets() {}

    /** 서버 식별자가 파일 경로로 해석되지 않도록 고정 길이 파일명으로 바꾼다. */
    private static File tokenFile(String key) throws Exception
    {
        byte[] hash = MessageDigest.getInstance("SHA-256").digest(key.getBytes(StandardCharsets.UTF_8));
        String name = Base64.encodeToString(hash, Base64.URL_SAFE | Base64.NO_WRAP | Base64.NO_PADDING);
        File directory = UnityPlayer.currentActivity.getNoBackupFilesDir();
        if (directory == null || !directory.isDirectory())
        {
            throw new IOException();
        }
        return new File(directory, ALIAS + "." + name);
    }

    /** 읽기 중 기기 키가 사라져도 기존 암호문을 새 키로 덮어쓰지 않는다. */
    private static SecretKey secret(boolean create) throws Exception
    {
        KeyStore store = KeyStore.getInstance("AndroidKeyStore");
        store.load(null);
        SecretKey key = (SecretKey)store.getKey(ALIAS, null);
        if (key != null || !create)
        {
            return key;
        }
        KeyGenerator generator = KeyGenerator.getInstance(KeyProperties.KEY_ALGORITHM_AES, "AndroidKeyStore");
        generator.init(new KeyGenParameterSpec.Builder(ALIAS,
            KeyProperties.PURPOSE_ENCRYPT | KeyProperties.PURPOSE_DECRYPT)
            .setBlockModes(KeyProperties.BLOCK_MODE_GCM)
            .setEncryptionPaddings(KeyProperties.ENCRYPTION_PADDING_NONE)
            .setKeySize(256)
            .build());
        return generator.generateKey();
    }

    /** 저장된 적이 없으면 null, 저장소 오류나 인증 실패면 !를 반환한다. */
    public static synchronized String read(String key)
    {
        try
        {
            File file = tokenFile(key);
            if (!file.exists())
            {
                return null;
            }
            long length = file.length();
            if (length <= IV_BYTES + TAG_BITS / 8 || length > 16384)
            {
                return "!";
            }
            byte[] data = new byte[(int)length];
            try (DataInputStream input = new DataInputStream(new FileInputStream(file)))
            {
                input.readFully(data);
            }
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(Cipher.DECRYPT_MODE, secret(false), new GCMParameterSpec(TAG_BITS, data, 0, IV_BYTES));
            cipher.updateAAD(key.getBytes(StandardCharsets.UTF_8));
            return new String(cipher.doFinal(data, IV_BYTES, data.length - IV_BYTES), StandardCharsets.UTF_8);
        }
        catch (Exception error)
        {
            return "!";
        }
    }

    /** 새 초기화 벡터와 인증된 암호문을 모두 기록한 뒤 이전 파일을 교체한다. */
    public static synchronized void write(String key, String token)
    {
        try
        {
            File file = tokenFile(key);
            Cipher cipher = Cipher.getInstance("AES/GCM/NoPadding");
            cipher.init(Cipher.ENCRYPT_MODE, secret(true));
            cipher.updateAAD(key.getBytes(StandardCharsets.UTF_8));
            byte[] encrypted = cipher.doFinal(token.getBytes(StandardCharsets.UTF_8));
            byte[] iv = cipher.getIV();
            if (iv.length != IV_BYTES || token.isEmpty() || encrypted.length + IV_BYTES > 16384)
            {
                throw new IOException();
            }
            File pending = new File(file.getPath() + ".pending");
            try (FileOutputStream output = new FileOutputStream(pending))
            {
                output.write(iv);
                output.write(encrypted);
                output.getFD().sync();
            }
            Os.rename(pending.getPath(), file.getPath());
        }
        catch (Exception error)
        {
            throw new IllegalStateException("세션 저장 실패");
        }
    }

    /** 선택한 서버의 토큰과 미완료 파일만 지우고 다른 서버의 키는 보존한다. */
    public static synchronized void clear(String key)
    {
        try
        {
            File file = tokenFile(key);
            File pending = new File(file.getPath() + ".pending");
            if ((pending.exists() && !pending.delete()) || (file.exists() && !file.delete()))
            {
                throw new IOException();
            }
        }
        catch (Exception error)
        {
            throw new IllegalStateException("세션 삭제 실패");
        }
    }
}
