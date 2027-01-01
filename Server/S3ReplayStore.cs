using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Amazon;
using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration.Ini;
using Puzzle.Core;

namespace PuzzleGame.Server;

/// <summary>서버가 선택한 한 건의 원문과 매칭 화면에 공개할 프로필이다.</summary>
internal sealed record ReplayMatch(string Record, string Nickname, string? LeagueRank, bool Ranked, int? LeaguePoints = null);

/// <summary>저장된 경기 원문을 다시 게시할 때도 완주 당시의 버킷과 버전, 공개 프로필을 유지한다.</summary>
internal sealed record ReplayPublication(string RecordId, string Bucket, string DataVersion, string Nickname,
    string? LeagueRank, int? LeaguePoints);

/// <summary>같은 버킷의 계정별·퍼즐별 최신 완주본을 교환한다. AWS 인증과 객체 선택은 서버에서만 수행한다.</summary>
internal sealed class S3ReplayStore : IDisposable
{
    private const string Prefix = "replays/v1/";
    private const int MaxBytes = 32 * 1024 * 1024;
    // 서버별로 재검증한 원문만 잠시 보관한다. 키와 프로필을 포함한 추산 크기로 상한을 둔다.
    private readonly MemoryCache _validated = new MemoryCache(new MemoryCacheOptions { SizeLimit = 8 * 1024 * 1024 });
    private readonly AmazonS3Client? _s3;
    private readonly string? _bucket;
    private readonly GameRules _rules;
    private readonly GameSessions _sessions;
    internal bool Enabled => _s3 != null;

    /// <summary>게임 판정에 사용한 데이터 버전과 표시용 프로필을 검증된 기록과 함께 저장한다.</summary>
    private sealed record StoredReplay(string DataVersion, string Nickname, string? LeagueRank, JsonElement Replay, int? LeaguePoints = null);

    /// <summary>서버 <paramref name="configuration"/>에서 버킷과 리전, 키 파일 경로를 읽고 <paramref name="rules"/>로 기록 호환성을 확인한다.</summary>
    public S3ReplayStore(IConfiguration configuration, GameRules rules, GameSessions sessions)
    {
        _sessions = sessions;
        _rules = rules;
        _bucket = configuration["ReplayS3:Bucket"];
        if (string.IsNullOrWhiteSpace(_bucket))
        {
            return;
        }
        string? path = configuration["ReplayS3:CredentialsFile"];
        string? usbMode = configuration["ReplayS3:UsbMode"];
        if (string.IsNullOrWhiteSpace(path) && !string.IsNullOrWhiteSpace(usbMode))
        {
            path = FindUsbCredentials();
            if (path == null)
            {
                if (usbMode == "Optional")
                {
                    return;
                }
                throw new FileNotFoundException(@"S3 키 USB를 연결하세요. BattlePuzzleGame_Key\AWS\credentials");
            }
        }
        string region = configuration["ReplayS3:Region"] ?? "ap-northeast-2";
        AmazonS3Config config = new AmazonS3Config
        {
            RegionEndpoint = RegionEndpoint.GetBySystemName(region),
            MaxErrorRetry = 1,
            ForcePathStyle = true
        };
        _s3 = string.IsNullOrWhiteSpace(path)
            ? new AmazonS3Client(config)
            : new AmazonS3Client(ReadCredentials(path), config);
    }

    /// <summary>드라이브 문자와 무관하게 준비된 이동식 디스크에서 프로젝트의 AWS 폴더를 하나만 선택한다.</summary>
    private static string? FindUsbCredentials()
    {
        string? path = null;
        foreach (DriveInfo drive in DriveInfo.GetDrives())
        {
            if (drive.DriveType != DriveType.Removable || !drive.IsReady)
            {
                continue;
            }
            string folder = Path.Combine(drive.Name, "BattlePuzzleGame_Key", "AWS");
            if (!Directory.Exists(folder))
            {
                continue;
            }
            if (path != null)
            {
                throw new InvalidOperationException("S3 키 USB가 여러 개입니다. 하나만 연결하거나 ReplayS3:CredentialsFile을 지정하세요.");
            }
            path = Path.Combine(folder, "credentials");
        }
        return path;
    }

    /// <summary>지정한 <paramref name="path"/>의 기본 프로필에서 키 쌍과 선택적 세션 토큰만 읽는다.</summary>
    private static AWSCredentials ReadCredentials(string path)
    {
        if (!File.Exists(path))
        {
            throw new FileNotFoundException($"S3 키 파일을 찾을 수 없습니다. ReplayS3:CredentialsFile = {path}");
        }
        // AWS 프로필 탐색은 PC의 config와 값을 합칠 수 있어 지정 파일만 파싱한다.
        using FileStream file = File.OpenRead(path);
        IDictionary<string, string?> keys;
        try
        {
            keys = IniStreamConfigurationProvider.Read(file);
        }
        catch (FormatException)
        {
            // 파서 예외에는 오류가 난 원문이 포함될 수 있다.
            throw new InvalidDataException("S3 키 파일의 [default]와 key = value 형식을 확인하세요.");
        }
        if (!keys.TryGetValue("default:aws_access_key_id", out string? accessKey) || string.IsNullOrWhiteSpace(accessKey) ||
            !keys.TryGetValue("default:aws_secret_access_key", out string? secretKey) || string.IsNullOrWhiteSpace(secretKey))
        {
            throw new InvalidDataException("S3 키 파일의 [default] 아래에 aws_access_key_id와 aws_secret_access_key를 입력하세요.");
        }
        if (keys.TryGetValue("default:aws_session_token", out string? token) && !string.IsNullOrWhiteSpace(token))
        {
            return new SessionAWSCredentials(accessKey, secretKey, token);
        }
        return new BasicAWSCredentials(accessKey, secretKey);
    }

    /// <summary>계정 <paramref name="uid"/>를 경로 구분자가 없는 고정 길이 파일명으로 변환한다.</summary>
    private static string FileName(string uid) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(uid))) + ".json";

    /// <summary><paramref name="account"/>의 완주 기록과 함께 저장할 <paramref name="profile"/>의 <paramref name="now"/> 시점 정보를 만든다.</summary>
    internal ReplayPublication PreparePublication(Account account, PlayerProfile profile, long now)
    {
        return new ReplayPublication(account.Events[^1].RecordId!, _bucket!, _rules.DataVersion, profile.Nickname,
            account.Rank(profile, now), account.League?.Current.Placed == true ? account.League.Current.Points : null);
    }

    /// <summary>현재 서버가 <paramref name="publication"/>을 저장한 버킷에 연결되어 있는지 확인한다.</summary>
    internal bool CanPublish(ReplayPublication publication) => Enabled && publication.Bucket == _bucket;

    /// <summary>탈퇴한 <paramref name="account"/>가 게시한 버킷 중 현재 연결된 곳만 정리한다. <paramref name="cancellation"/>으로 종료 요청을 받는다.</summary>
    internal async Task<SessionAccount> RemoveAsync(SessionAccount account, CancellationToken cancellation)
    {
        if (_s3 == null || account.Buckets == null || !account.Buckets.Contains(_bucket))
        {
            return account;
        }
        foreach (PuzzleType mode in new[] { PuzzleType.ThreeMatch, PuzzleType.Link, PuzzleType.TapMatch })
        {
            await _s3.DeleteObjectAsync(_bucket, Prefix + mode + "/" + FileName(account.Uid), cancellation);
        }
        return account with { Buckets = Array.FindAll(account.Buckets, name => name != _bucket) };
    }

    /// <summary>계정 <paramref name="uid"/>의 <paramref name="mode"/> 키에 확정 원문 <paramref name="record"/>와 완주 정보 <paramref name="publication"/>를 게시한다.
    /// <paramref name="cancellation"/>으로 요청에 속한 모든 게시의 제한 시간을 공유한다.</summary>
    internal async Task UploadAsync(string uid, PuzzleType mode, string record, ReplayPublication publication, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        _sessions.TrackPublication(uid, publication.Bucket);
        using JsonDocument document = JsonDocument.Parse(record);
        StoredReplay value = new StoredReplay(publication.DataVersion, publication.Nickname, publication.LeagueRank,
            document.RootElement, publication.LeaguePoints);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(value);
        if (bytes.Length > MaxBytes)
        {
            throw new InvalidDataException("리플레이 크기 초과");
        }
        using MemoryStream body = new MemoryStream(bytes, false);
        // 삭제 후 쓰면 요청이 실패한 동안 정상 기록까지 사라진다. 같은 키를 PUT으로 교체한다.
        await _s3!.PutObjectAsync(new PutObjectRequest
        {
            BucketName = _bucket, Key = Prefix + mode + "/" + FileName(uid),
            ContentType = "application/json", InputStream = body, UseChunkEncoding = false
        }, cancellation);
    }

    /// <summary>목록의 <paramref name="key"/>가 지정된 <paramref name="folder"/>의 계정 파일인지 검사한다.</summary>
    private static bool IsReplayKey(string key, string folder)
    {
        return key.Length == folder.Length + 69 && key.StartsWith(folder, StringComparison.Ordinal) &&
            key.EndsWith(".json", StringComparison.Ordinal) && !key.AsSpan(folder.Length, 64).ContainsAnyExcept("0123456789abcdef");
    }

    /// <summary><paramref name="mode"/> 목록을 <paramref name="cursor"/>부터 이어 읽고 <paramref name="uid"/> 본인을 제외하고 섞은 뒤
    /// 최대 다섯 후보에서 배치전은 예상 점수 <paramref name="target"/>, 공식전은 리그 점수 <paramref name="points"/>에 맞춘다.</summary>
    internal async Task<(ReplayMatch? Match, string? NextPage)> DrawAsync(string uid, PuzzleType mode, string? cursor,
        CancellationToken cancellation, int? target, int? points)
    {
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        timeout.CancelAfter(TimeSpan.FromSeconds(7));
        string folder = Prefix + mode + "/";
        string own = folder + FileName(uid);
        List<S3Object> candidatesByKey = [];
        ListObjectsV2Request request = new ListObjectsV2Request
        {
            BucketName = _bucket, Prefix = folder, MaxKeys = 128, ContinuationToken = cursor
        };
        for (int index = 0; index < 3; index++)
        {
            ListObjectsV2Response page = await _s3!.ListObjectsV2Async(request, timeout.Token);
            foreach (S3Object item in page.S3Objects ?? [])
            {
                if (item.Size is > 0 and <= MaxBytes && item.Key != own && IsReplayKey(item.Key, folder))
                {
                    candidatesByKey.Add(item);
                }
            }
            request.ContinuationToken = page.NextContinuationToken;
            if (string.IsNullOrEmpty(request.ContinuationToken))
            {
                if (cursor == null || candidatesByKey.Count > 0)
                {
                    break;
                }
                // 이어 읽은 끝쪽에 본인만 있으면 세 쪽 한도 안에서 첫 쪽부터 한 번 더 찾는다.
                cursor = null;
                request.ContinuationToken = null;
            }
        }

        ReplayMatch? closest = null;
        int distance = int.MaxValue;
        int candidates = 0;
        foreach (S3Object item in candidatesByKey.Shuffle().Take(10))
        {
            try
            {
                timeout.Token.ThrowIfCancellationRequested();
                ReplayMatch? match = await DownloadAsync(item, mode, timeout.Token);
                if (match == null)
                {
                    continue;
                }
                if (!target.HasValue && !points.HasValue)
                {
                    return (match, request.ContinuationToken);
                }
                int gap = int.MaxValue;
                if (target.HasValue)
                {
                    gap = Math.Abs(GameRules.Parse(match.Record).finalScore - target.Value);
                }
                else if (match.LeaguePoints is >= 0 && points.HasValue)
                {
                    gap = Math.Abs(match.LeaguePoints.Value - points.Value);
                }
                if (closest == null || gap < distance)
                {
                    distance = gap;
                    closest = match;
                }
                if (++candidates >= 5 || distance == 0)
                {
                    break;
                }
            }
            catch (OperationCanceledException) when (closest != null && timeout.IsCancellationRequested && !cancellation.IsCancellationRequested)
            {
                // 내부 탐색 시간만 끝났으면 검증을 마친 후보를 사용한다. 호출자의 취소는 그대로 전파한다.
                break;
            }
            catch (AmazonS3Exception error) when (error.StatusCode == HttpStatusCode.NotFound && error.ErrorCode == "NoSuchKey")
            {
                // 목록을 받은 뒤 없어진 객체는 건너뛴다.
            }
            catch (Exception error) when (error is JsonException or InvalidDataException or ArgumentException)
            {
                // 한 건의 손상된 JSON은 다른 상대 선택에 영향을 주지 않는다.
            }
        }
        cancellation.ThrowIfCancellationRequested();
        return (closest, request.ContinuationToken);
    }

    /// <summary>목록의 <paramref name="item"/>과 같은 버전만 재사용하고 나머지는 <paramref name="cancellation"/> 범위에서
    /// <paramref name="mode"/>와 입력 재생 결과를 검증한다.</summary>
    private async Task<ReplayMatch?> DownloadAsync(S3Object item, PuzzleType mode, CancellationToken cancellation)
    {
        if (!string.IsNullOrEmpty(item.ETag) && _validated.TryGetValue((item.Key, item.ETag), out ReplayMatch? cached))
        {
            return cached;
        }
        using GetObjectResponse response = await _s3!.GetObjectAsync(_bucket, item.Key, cancellation);
        if (response.ContentLength is <= 0 or > MaxBytes)
        {
            return null;
        }
        StoredReplay? value = await JsonSerializer.DeserializeAsync<StoredReplay>(response.ResponseStream, cancellationToken: cancellation);
        if (value == null || !_rules.SupportsReplayVersion(value.DataVersion) || string.IsNullOrWhiteSpace(value.Nickname) ||
            value.Replay.ValueKind != JsonValueKind.Object)
        {
            return null;
        }
        string text = value.Replay.GetRawText();
        ReplayData record = GameRules.Parse(text);
        if (string.IsNullOrWhiteSpace(record.recordId) || record.RecordedPuzzleType != mode ||
            !BattleDefenseSnapshot.IsPresent(record.playerDefense))
        {
            return null;
        }
        string[] valid = _rules.ValidateRecords([text]);
        if (valid.Length != 1)
        {
            return null;
        }
        ReplayMatch match = new ReplayMatch(valid[0], value.Nickname, value.LeagueRank, true, value.LeaguePoints);
        // 목록 조회와 다운로드 사이에 교체된 원문은 이전 버전으로 보관하지 않는다.
        if (!string.IsNullOrEmpty(response.ETag) && item.ETag == response.ETag)
        {
            long bytes = 512L + 2L * (match.Record.Length + item.Key.Length + item.ETag.Length +
                value.Nickname.Length + (value.LeagueRank == null ? 0 : value.LeagueRank.Length));
            _validated.Set((item.Key, item.ETag), match, new MemoryCacheEntryOptions
            {
                Size = bytes,
                AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(2)
            });
        }
        return match;
    }

    /// <summary>서버 종료 시 SDK 연결을 반환한다.</summary>
    public void Dispose()
    {
        _validated.Dispose();
        _s3?.Dispose();
    }
}
