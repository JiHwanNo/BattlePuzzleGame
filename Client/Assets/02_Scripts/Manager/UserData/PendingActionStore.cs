using System;
using System.IO;
using System.Security.Cryptography;
using System.Text;

/// <summary>서버 주소와 UID마다 전송 전의 행동 JSON 한 건만 보관한다.
/// 임시 파일의 쓰기가 끝나기 전에는 요청을 전송하지 않는다. 인증 헤더는 저장하지 않는다.</summary>
internal sealed class PendingActionStore
{
    private static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
    private readonly string _path;
    private readonly string _scope;

    /// <summary>기기 경로 <paramref name="root"/>에서 <paramref name="server"/>와 <paramref name="uid"/>, 접속 모드와 저장소 <paramref name="scope"/>가 같은 저장본만 읽는다.</summary>
    internal PendingActionStore(string root, string server, string uid, string scope)
    {
        if (string.IsNullOrWhiteSpace(root) || string.IsNullOrWhiteSpace(server) || string.IsNullOrWhiteSpace(uid) || string.IsNullOrWhiteSpace(scope))
        {
            throw new ArgumentException("진행 요청 저장 위치가 없습니다.");
        }
        _scope = Digest(server.TrimEnd('/') + "\n" + uid + "\n" + scope);
        _path = Path.Combine(root, "PendingActions", _scope + ".pending");
    }

    /// <summary>파일 이름과 손상 검사에 쓸 <paramref name="text"/>의 고정 길이 표현을 만든다.</summary>
    private static string Digest(string text)
    {
        using (SHA256 sha = SHA256.Create())
        {
            return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(text))).Replace("-", "");
        }
    }

    /// <summary>같은 개발 계정을 연 두 창이 서로 다른 대기 요청을 덮어쓰거나 지우지 않도록 파일 작업만 잠근다.</summary>
    private FileStream Acquire()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path));
        return File.Open(_path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    /// <summary>확정된 요청이 없을 때만 null을 반환한다. 손상되거나 다른 계정에서 복사된 파일은 보존한다.</summary>
    internal string Read()
    {
        string record;
        try
        {
            record = File.ReadAllText(_path, Utf8);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
        catch (DirectoryNotFoundException)
        {
            return null;
        }
        if (record.Length <= 65 || record[64] != '\n')
        {
            throw new InvalidDataException("진행 요청 저장 형식 오류");
        }
        string json = record.Substring(65);
        if (record.Substring(0, 64) != Digest(_scope + json))
        {
            throw new InvalidDataException("진행 요청 저장 내용 오류");
        }
        return json;
    }

    /// <summary>새 요청 <paramref name="json"/>을 확정한다. 같은 요청의 재전송은 허용하고 다른 미확정 요청은 보존한다.</summary>
    internal void Save(string json)
    {
        if (string.IsNullOrEmpty(json))
        {
            throw new ArgumentException(nameof(json));
        }
        using (Acquire())
        {
            string current = Read();
            if (current == json)
            {
                return;
            }
            if (current != null)
            {
                throw new InvalidOperationException("이전 진행 요청이 남아 있습니다.");
            }
            byte[] bytes = Utf8.GetBytes(Digest(_scope + json) + "\n" + json);
            string temp = _path + ".next";
            using (FileStream stream = File.Open(temp, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes, 0, bytes.Length);
                stream.Flush(true);
            }
            File.Move(temp, _path);
        }
    }

    /// <summary>응답을 확인한 <paramref name="json"/>과 같은 요청만 지운다. 늦은 응답으로 새 요청을 지우지 않는다.</summary>
    internal void Resolve(string json)
    {
        using (Acquire())
        {
            string current = Read();
            if (current == null)
            {
                return;
            }
            if (current != json)
            {
                throw new InvalidOperationException("다른 진행 요청이 저장되어 있습니다.");
            }
            File.Delete(_path);
        }
    }
}
