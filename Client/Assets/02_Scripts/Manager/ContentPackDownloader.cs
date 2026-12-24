using System;
using System.Collections;
using System.IO;
using System.IO.Compression;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>CDN에 게시한 독립 콘텐츠 팩의 목록 정보와 ZIP을 받아 기기의 팩 설치 폴더에 풀어 놓는다.
/// 이미 읽은 팩은 세션 중에 바꾸지 않고 대기 폴더에 두었다가 다음 시작 때 교체한다.</summary>
internal static class ContentPackDownloader
{
    private const string CatalogFile = "catalog.bin";
    private const string HashFile = "catalog.hash";
    // ZIP 수신량이 이 시간 동안 늘지 않으면 연결이 멈춘 것으로 본다.
    private const float StallSeconds = 30f;
    private static readonly char[] _pathSeparators = { '/', '\\', ':' };

    /// <summary>빌드 도구가 팩과 함께 내는 build.json에서 설치에 필요한 값이다.</summary>
    [Serializable]
    private sealed class Manifest
    {
        public string platform;
        public string pack;
        public string catalogHash;
    }

    /// <summary>팩을 설치하는 플랫폼 폴더 이름이다. 팩을 쓰지 않는 플랫폼은 null이다.</summary>
    internal static string Platform
    {
        get
        {
            if (Application.platform == RuntimePlatform.Android)
            {
                return "Android";
            }
            return Application.platform == RuntimePlatform.IPhonePlayer ? "iOS" : null;
        }
    }

    /// <summary><paramref name="baseUrl"/>에서 <paramref name="pack"/>의 최신 팩을 받아 설치하고 <paramref name="onProgress"/>에 ZIP 수신 비율을, <paramref name="completed"/>에 결과를 전달한다.
    /// <paramref name="applyNow"/>가 false이면 다음 시작 때 교체한다. <paramref name="forceDownload"/>는 검증 실패한 기존 팩을 건너뛴다.</summary>
    internal static IEnumerator Install(string baseUrl, string pack, bool applyNow, Action<float> onProgress, Action<bool> completed, bool forceDownload = false)
    {
        string platform = Platform;
        bool installed = false;
        if (platform != null && !string.IsNullOrEmpty(baseUrl))
        {
            string remote = $"{baseUrl.TrimEnd('/')}/{platform}/{pack}/";
            Manifest manifest = null;
            yield return ReadManifest(remote + "build.json", platform, pack, result => manifest = result);
            string target = Path.Combine(Application.persistentDataPath, "ContentPacks", platform, pack);
            if (!forceDownload && manifest != null && IsComplete(target) && ReadHash(target) == manifest.catalogHash)
            {
                installed = true;
            }
            else if (manifest != null)
            {
                string staging = Path.Combine(Application.persistentDataPath, "ContentPackStaging", platform);
                yield return Download(remote + $"{platform}-{pack}.zip", staging, platform, pack, manifest.catalogHash, onProgress, ok => installed = ok);
                if (installed && applyNow)
                {
                    installed = Replace(Path.Combine(staging, pack), target);
                }
            }
        }
        if (completed != null)
        {
            completed(installed);
        }
    }

    /// <summary>기기에 설치했거나 받아 둔 <paramref name="pack"/>을 지운다. 이번 세션에 아직 읽지 않은 팩에만 쓴다.</summary>
    internal static void Remove(string pack)
    {
        string platform = Platform;
        if (platform == null)
        {
            return;
        }
        foreach (string root in new[] { "ContentPacks", "ContentPackStaging" })
        {
            string folder = Path.Combine(Application.persistentDataPath, root, platform, pack);
            try
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[콘텐츠 팩] 이전 팩을 지우지 못했습니다. {pack}: {error.Message}");
            }
        }
    }

    /// <summary><paramref name="url"/>의 목록 정보를 읽어 <paramref name="platform"/>의 <paramref name="pack"/>이 맞으면 <paramref name="completed"/>에 전달하고 아니면 null을 전달한다.</summary>
    private static IEnumerator ReadManifest(string url, string platform, string pack, Action<Manifest> completed)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 15;
            yield return request.SendWebRequest();
            Manifest manifest = null;
            if (request.result == UnityWebRequest.Result.Success)
            {
                try
                {
                    manifest = JsonUtility.FromJson<Manifest>(request.downloadHandler.text);
                }
                catch (ArgumentException error)
                {
                    Debug.LogWarning($"[콘텐츠 팩] 목록 정보 형식 오류. {pack}: {error.Message}");
                }
            }
            else
            {
                Debug.LogWarning($"[콘텐츠 팩] 목록 정보를 받지 못했습니다. {pack}: {request.error}");
            }
            bool matches = manifest != null && manifest.platform == platform && manifest.pack == pack && !string.IsNullOrEmpty(manifest.catalogHash);
            completed(matches ? manifest : null);
        }
    }

    /// <summary><paramref name="url"/>의 ZIP을 <paramref name="staging"/>에 받아 <paramref name="pack"/> 폴더로 풀고 카탈로그 해시가 <paramref name="expectedHash"/>와 같을 때만 성공을 <paramref name="completed"/>에 알린다.
    /// <paramref name="platform"/>은 ZIP 안의 경로 검사에 쓰고 수신 비율은 <paramref name="onProgress"/>에 전달한다.</summary>
    private static IEnumerator Download(string url, string staging, string platform, string pack, string expectedHash,
        Action<float> onProgress, Action<bool> completed)
    {
        string archive = Path.Combine(staging, pack + ".zip");
        string folder = Path.Combine(staging, pack);
        if (!Prepare(staging, archive, folder))
        {
            completed(false);
            yield break;
        }
        using (UnityWebRequest request = new UnityWebRequest(url, UnityWebRequest.kHttpVerbGET))
        {
            request.downloadHandler = new DownloadHandlerFile(archive) { removeFileOnAbort = true };
            UnityWebRequestAsyncOperation operation = request.SendWebRequest();
            ulong received = 0;
            float lastProgressAt = Time.realtimeSinceStartup;
            while (!operation.isDone)
            {
                if (onProgress != null)
                {
                    onProgress(request.downloadProgress);
                }
                if (request.downloadedBytes != received)
                {
                    received = request.downloadedBytes;
                    lastProgressAt = Time.realtimeSinceStartup;
                }
                else if (Time.realtimeSinceStartup - lastProgressAt > StallSeconds)
                {
                    // 연결이 멈춘 채 끝나지 않으면 재시도 안내로 넘어갈 수 있게 요청을 끊는다.
                    request.Abort();
                }
                yield return null;
            }
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning($"[콘텐츠 팩] 내려받기 실패. {pack}: {request.error}");
                completed(false);
                yield break;
            }
        }
        bool extracted = Extract(archive, folder, $"ContentPacks/{platform}/{pack}/") && ReadHash(folder) == expectedHash;
        if (!extracted)
        {
            Debug.LogWarning($"[콘텐츠 팩] 받은 팩이 목록 정보와 다릅니다. {pack}");
            Prepare(staging, archive, folder);
        }
        completed(extracted);
    }

    /// <summary><paramref name="staging"/> 폴더를 만들고 이전에 남은 <paramref name="archive"/>와 <paramref name="folder"/>를 지운다.</summary>
    private static bool Prepare(string staging, string archive, string folder)
    {
        try
        {
            Directory.CreateDirectory(staging);
            if (File.Exists(archive))
            {
                File.Delete(archive);
            }
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, true);
            }
            return true;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            Debug.LogWarning($"[콘텐츠 팩] 대기 폴더를 준비하지 못했습니다. {error.Message}");
            return false;
        }
    }

    /// <summary><paramref name="archive"/>에서 <paramref name="prefix"/> 바로 아래의 카탈로그와 번들만 <paramref name="folder"/>에 풀고 압축 파일을 지운다.
    /// 다른 경로나 종류의 항목이 하나라도 있으면 전체를 거부한다.</summary>
    private static bool Extract(string archive, string folder, string prefix)
    {
        try
        {
            Directory.CreateDirectory(folder);
            int bundles = 0;
            using (ZipArchive zip = ZipFile.OpenRead(archive))
            {
                ZipArchiveEntry hash = null;
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName.StartsWith(prefix, StringComparison.Ordinal) ? entry.FullName.Substring(prefix.Length) : null;
                    bool bundle = name != null && name.EndsWith(".bundle", StringComparison.Ordinal);
                    // 폴더 구분자가 남은 이름은 설치 폴더 밖을 가리킬 수 있으므로 받지 않는다.
                    if (name == null || name.Length == 0 || name.IndexOfAny(_pathSeparators) >= 0 ||
                        (!bundle && name != CatalogFile && name != HashFile))
                    {
                        return false;
                    }
                    if (name == HashFile)
                    {
                        hash = entry;
                        continue;
                    }
                    entry.ExtractToFile(Path.Combine(folder, name), true);
                    bundles += bundle ? 1 : 0;
                }
                // 해시 파일은 마지막에 풀어, 도중에 끊긴 폴더가 완성된 팩으로 보이지 않게 한다.
                if (hash == null || bundles == 0)
                {
                    return false;
                }
                hash.ExtractToFile(Path.Combine(folder, HashFile), true);
            }
            File.Delete(archive);
            return bundles > 0 && File.Exists(Path.Combine(folder, CatalogFile));
        }
        catch (Exception error) when (error is IOException || error is InvalidDataException || error is UnauthorizedAccessException ||
            error is NotSupportedException || error is ArgumentException)
        {
            Debug.LogWarning($"[콘텐츠 팩] 압축을 풀지 못했습니다. {error.Message}");
            return false;
        }
    }

    /// <summary><paramref name="folder"/>에 카탈로그와 해시, 번들이 모두 있어 끝까지 풀린 팩인지 확인한다.</summary>
    private static bool IsComplete(string folder)
    {
        try
        {
            return File.Exists(Path.Combine(folder, CatalogFile)) && File.Exists(Path.Combine(folder, HashFile)) &&
                Directory.GetFiles(folder, "*.bundle").Length > 0;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary><paramref name="folder"/>에 설치한 팩의 카탈로그 해시를 읽고 없으면 null을 반환한다.</summary>
    private static string ReadHash(string folder)
    {
        try
        {
            string path = Path.Combine(folder, HashFile);
            return File.Exists(path) ? File.ReadAllText(path).Trim().TrimStart('\uFEFF') : null;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>검증을 마친 <paramref name="staged"/> 폴더를 <paramref name="target"/> 설치 폴더로 옮기고 이전 설치본을 대체한다.</summary>
    private static bool Replace(string staged, string target)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            if (Directory.Exists(target))
            {
                Directory.Delete(target, true);
            }
            Directory.Move(staged, target);
            return true;
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            Debug.LogWarning($"[콘텐츠 팩] 설치 폴더로 옮기지 못했습니다. {error.Message}");
            return false;
        }
    }

    /// <summary>지난 세션에 받아 둔 팩 중 끝까지 풀린 것만 카탈로그를 읽기 전에 <paramref name="root"/> 설치 폴더로 교체한다.</summary>
    internal static void ApplyStaged(string root)
    {
        string staging = Path.Combine(Path.GetDirectoryName(Path.GetDirectoryName(root)), "ContentPackStaging", Path.GetFileName(root));
        string[] folders;
        try
        {
            folders = Directory.Exists(staging) ? Directory.GetDirectories(staging) : Array.Empty<string>();
        }
        catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
        {
            return;
        }
        foreach (string folder in folders)
        {
            if (IsComplete(folder))
            {
                Replace(folder, Path.Combine(root, Path.GetFileName(folder)));
            }
        }
    }
}
