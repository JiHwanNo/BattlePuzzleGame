using System;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;

/// <summary>서버별 갱신 토큰을 운영체제의 비밀 저장소에 보관한다. 읽기 실패와 미등록 상태를 구분한다.</summary>
internal static class DeviceSessionStore
{
    /// <summary>접속 환경 <paramref name="server"/>마다 별도 저장 키를 만든다.</summary>
    private static string Key(string server)
    {
        using (SHA256 hash = SHA256.Create())
        {
            byte[] bytes = hash.ComputeHash(Encoding.UTF8.GetBytes(server.TrimEnd('/')));
            return "BattlePuzzleGame-" + BitConverter.ToString(bytes).Replace("-", "");
        }
    }

    /// <summary><paramref name="server"/>의 갱신 자격이 없으면 null을 반환한다.</summary>
    internal static string Read(string server)
    {
        string token = Load(Key(server));
        if (token != null && token.Length != 43)
        {
            throw new InvalidOperationException("기기에 저장한 세션을 읽지 못했습니다.");
        }
        return token;
    }

    /// <summary>Windows에서는 <paramref name="server"/>의 복구 승인부터 기기 기록까지 다른 창의 변경을 막는다.</summary>
    internal static IDisposable Acquire(string server) => OpenLock(server, ".lock");

    /// <summary>Windows에서 <paramref name="server"/>의 기기 자격은 한 실행 창만 사용할 수 있다.</summary>
    internal static IDisposable AcquireSession(string server) => OpenLock(server, ".session.lock");

    /// <summary><paramref name="server"/>의 저장 키와 용도별 <paramref name="suffix"/>로 전용 파일을 연다.</summary>
    private static IDisposable OpenLock(string server, string suffix)
    {
#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
        string folder = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string path = System.IO.Path.Combine(folder, Key(server) + suffix);
        return System.IO.File.Open(path, System.IO.FileMode.OpenOrCreate, System.IO.FileAccess.ReadWrite, System.IO.FileShare.None);
#else
        return null;
#endif
    }

    /// <summary>요청 당시 <paramref name="expected"/>가 그대로일 때만 <paramref name="server"/>의 자격을
    /// <paramref name="next"/>로 바꾼다. <paramref name="held"/>는 복구 중 확보한 잠금이다.</summary>
    internal static bool TryReplace(string server, string expected, string next, IDisposable held)
    {
        if (next != null && next.Length != 43)
        {
            throw new ArgumentException(nameof(next));
        }
        string key = Key(server);
        using IDisposable guard = held == null ? Acquire(server) : null;
        string current = Read(server);
        if (current != expected)
        {
            return false;
        }
        if (current != next)
        {
            Save(key, next);
        }
        return true;
    }

#if UNITY_EDITOR_WIN || (UNITY_STANDALONE_WIN && !UNITY_EDITOR)
    /// <summary>Windows 자격 증명 관리자에 저장하는 일반 자격 증명이다.</summary>
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct Credential
    {
        internal uint Flags, Type;
        internal string Target, Comment;
        internal long Modified;
        internal int Size;
        internal IntPtr Blob;
        internal uint Persist, AttributeCount;
        internal IntPtr Attributes;
        internal string Alias, User;
    }

    /// <summary>사용자 보관함에서 자격을 찾는다.</summary>
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredReadW(string name, int type, int flags, out IntPtr ptr);
    /// <summary>자격을 장치에 저장한다.</summary>
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredWriteW(ref Credential cred, int flags);
    /// <summary>자격을 제거한다.</summary>
    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CredDeleteW(string name, int type, int flags);
    /// <summary>읽은 자격 메모리를 반환한다.</summary>
    [DllImport("advapi32.dll")]
    private static extern void CredFree(IntPtr ptr);

    /// <summary><paramref name="key"/>의 비밀을 읽고 운영체제의 메모리를 반환한다.</summary>
    private static string Load(string key)
    {
        if (!CredReadW(key, 1, 0, out IntPtr ptr))
        {
            if (Marshal.GetLastWin32Error() == 1168)
            {
                return null;
            }
            throw new InvalidOperationException();
        }
        try
        {
            Credential credential = Marshal.PtrToStructure<Credential>(ptr);
            return Marshal.PtrToStringUni(credential.Blob, credential.Size / 2);
        }
        finally
        {
            CredFree(ptr);
        }
    }

    /// <summary><paramref name="key"/>에 <paramref name="token"/>을 넣거나 제거한다.</summary>
    private static void Save(string key, string token)
    {
        if (token == null)
        {
            if (!CredDeleteW(key, 1, 0) && Marshal.GetLastWin32Error() != 1168)
            {
                throw new InvalidOperationException();
            }
            return;
        }
        IntPtr blob = Marshal.StringToCoTaskMemUni(token);
        try
        {
            Credential credential = new Credential
            {
                Type = 1, Target = key, User = "BattlePuzzleGame", Persist = 2, Blob = blob, Size = token.Length * 2
            };
            if (!CredWriteW(ref credential, 0))
            {
                throw new InvalidOperationException();
            }
        }
        finally
        {
            Marshal.ZeroFreeCoTaskMemUnicode(blob);
        }
    }
#elif UNITY_ANDROID && !UNITY_EDITOR
    private const string Plugin = "com.puzzlegame.auth.DeviceSecrets";

    /// <summary><paramref name="key"/>의 암호문을 Android Keystore 키로 읽는다.</summary>
    private static string Load(string key)
    {
        using (AndroidJavaClass plugin = new AndroidJavaClass(Plugin))
        {
            return plugin.CallStatic<string>("read", key);
        }
    }

    /// <summary><paramref name="key"/>에 <paramref name="token"/>을 넣거나 제거한다.</summary>
    private static void Save(string key, string token)
    {
        using (AndroidJavaClass plugin = new AndroidJavaClass(Plugin))
        {
            if (token == null)
            {
                plugin.CallStatic("clear", key);
            }
            else
            {
                plugin.CallStatic("write", key, token);
            }
        }
    }
#elif UNITY_IOS && !UNITY_EDITOR
    /// <summary>iOS 키체인의 <paramref name="key"/>를 읽는다.</summary>
    [DllImport("__Internal", EntryPoint = "PuzzleUidRead")]
    private static extern string Load(string key);
    /// <summary>키체인의 <paramref name="key"/>에 <paramref name="token"/>을 저장한다.</summary>
    [DllImport("__Internal")]
    private static extern int PuzzleUidWrite(string key, string token);
    /// <summary>키체인의 <paramref name="key"/>를 지운다.</summary>
    [DllImport("__Internal")]
    private static extern int PuzzleUidClear(string key);

    /// <summary><paramref name="key"/>에 <paramref name="token"/>을 넣거나 제거한다.</summary>
    private static void Save(string key, string token)
    {
        int result = token == null ? PuzzleUidClear(key) : PuzzleUidWrite(key, token);
        if (result != 0)
        {
            throw new InvalidOperationException();
        }
    }
#else
    /// <summary>지원하지 않는 플랫폼에서 <paramref name="key"/>를 평문으로 대체하지 않는다.</summary>
    private static string Load(string key) => throw new PlatformNotSupportedException();
    /// <summary>지원하지 않는 플랫폼에서는 <paramref name="key"/>의 <paramref name="token"/>을 저장하지 않는다.</summary>
    private static void Save(string key, string token) => throw new PlatformNotSupportedException();
#endif
}
