using System;
using System.IO;

/// <summary>실제 기기 자격 없이 임시 디렉터리에서 전송과 응답 사이의 중단을 재현한다.</summary>
internal static class PendingActionRegression
{
    /// <summary>계정·서버 분리, 미확정 입력 재사용, 파일 손상과 늦은 응답을 확인한다.</summary>
    internal static void Verify()
    {
        using DirectoryInfoCleanup temp = new DirectoryInfoCleanup();
        string root = temp.Path;
        const string host = "https://test.invalid";
        const string request = "{\"kind\":\"finish\",\"revision\":17,\"requestId\":\"one\",\"replay\":\"경기\\n기록\",\"skinPrice\":18446744073709551615}";
        PendingActionStore source = new PendingActionStore(root, host, "user", "test:");
        Check(source.Read() == null);
        source.Save(request);
        PendingActionStore resumed = new PendingActionStore(root, host + "/", "user", "test:");
        Check(resumed.Read() == request);
        Check(new PendingActionStore(root, host, "User", "test:").Read() == null);
        Check(new PendingActionStore(root, host + "/alpha", "user", "test:").Read() == null);
        Check(new PendingActionStore(root, host, "user", "local:").Read() == null);
        Check(new PendingActionStore(root, host, "user", "test:db").Read() == null);
        Check(new PendingActionStore(root, host, "user", "session:").Read() == null);
        resumed.Save(request);
        Expect<InvalidOperationException>(() => source.Save("different"));
        Check(source.Read() == request);
        resumed.Resolve(request);
        Check(source.Read() == null);
        resumed.Save("second");
        Expect<InvalidOperationException>(() => source.Resolve(request));
        Check(source.Read() == "second");

        string path = Directory.GetFiles(root, "*.pending", SearchOption.AllDirectories)[0];
        File.AppendAllText(path, "x");
        Expect<InvalidDataException>(() => source.Read());
        Expect<InvalidDataException>(() => source.Save(request));
        Expect<InvalidDataException>(() => source.Resolve("second"));
        Check(File.Exists(path));
        File.Delete(path);
        File.WriteAllText(path + ".next", "incomplete");
        Check(source.Read() == null);
        source.Save(request);
        Check(resumed.Read() == request);
        source.Resolve(request);
        using (File.Open(path + ".lock", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            Expect<IOException>(() => source.Save(request));
        }
        Check(source.Read() == null);
    }

    /// <summary>검사 프로세스가 직접 만든 임시 디렉터리만 정리한다.</summary>
    private sealed class DirectoryInfoCleanup : IDisposable
    {
        internal readonly string Path = Directory.CreateTempSubdirectory("PuzzleAction-").FullName;

        /// <summary>검사로 생성한 임시 파일을 정리한다.</summary>
        public void Dispose() => Directory.Delete(Path, true);
    }

    /// <summary><paramref name="action"/>이 지정한 예외를 내야 하는 경로를 검사한다.</summary>
    private static void Expect<T>(Action action) where T : Exception
    {
        try
        {
            action();
        }
        catch (T)
        {
            return;
        }
        throw new InvalidOperationException("대기 요청 오류를 감지하지 못했습니다.");
    }

    /// <summary><paramref name="ok"/>가 거짓이면 복구 검사를 실패로 처리한다.</summary>
    private static void Check(bool ok)
    {
        if (!ok)
        {
            throw new InvalidOperationException("대기 요청이 일치하지 않습니다.");
        }
    }
}
