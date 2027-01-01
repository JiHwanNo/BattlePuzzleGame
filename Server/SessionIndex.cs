namespace PuzzleGame.Server;

/// <summary>UID별 인증 변경을 예약하고 접근 토큰·파일 계정의 보조 색인을 관리한다.</summary>
internal sealed partial class GameSessions
{
    /// <summary>계정 복구는 원래 UID와 대상 UID를 한 번에 예약한다. 두 UID의 잠금 순서에 따른 교착을 방지한다.</summary>
    private sealed class Reservation(GameSessions owner, string uid, string? other) : IDisposable
    {
        private TaskCompletionSource? _released;

        // 실제로 기다리는 요청이 있을 때만 완료 신호를 만든다. 읽기와 해제는 모두 _gate 안에서 한다.
        internal Task Released => (_released ??= new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously)).Task;

        /// <summary>오류나 조기 반환 시에도 예약을 해제하고 같은 계정을 기다리는 요청을 깨운다.</summary>
        public void Dispose()
        {
            lock (owner._gate)
            {
                owner._changing.Remove(uid);
                if (other != null)
                {
                    owner._changing.Remove(other);
                }
                _released?.SetResult();
            }
        }
    }

    private readonly Dictionary<string, Reservation> _changing = new Dictionary<string, Reservation>();
    private readonly Dictionary<(AccountKey, string), string> _fileIndex = new Dictionary<(AccountKey, string), string>();
    private readonly Dictionary<string, SessionAccount> _pending = new Dictionary<string, SessionAccount>();

    /// <summary>같은 <paramref name="uid"/>에서 시작한 브라우저 인증만 순서대로 처리한다.</summary>
    internal IDisposable ReserveFlow(string uid) => Reserve("flow:" + uid);

    /// <summary>인증 변경을 위해 <paramref name="uid"/>와 선택한 <paramref name="other"/>를 함께 예약한다.</summary>
    private Reservation Reserve(string uid, string? other = null)
    {
        ValueTask<Reservation> pending = ReserveAsync(uid, other);
        return pending.IsCompletedSuccessfully ? pending.Result : pending.AsTask().GetAwaiter().GetResult();
    }

    /// <summary>게임 요청은 <paramref name="uid"/>와 선택한 <paramref name="other"/>의 선행 변경만 비동기로 기다린다.</summary>
    private async ValueTask<Reservation> ReserveAsync(string uid, string? other = null)
    {
        while (true)
        {
            Task released;
            lock (_gate)
            {
                if (!_changing.TryGetValue(uid, out Reservation? current) &&
                    (other == null || !_changing.TryGetValue(other, out current)))
                {
                    Reservation created = new Reservation(this, uid, other);
                    _changing.Add(uid, created);
                    if (other != null && other != uid)
                    {
                        _changing.Add(other, created);
                    }
                    return created;
                }
                released = current.Released;
            }
            await released;
        }
    }

    /// <summary><paramref name="key"/>가 <paramref name="value"/>인 기존 계정을 저장소별 색인에서 읽는다.</summary>
    private SessionAccount? Find(AccountKey key, string value)
    {
        if (_database != null)
        {
            return _database.Find(key, value);
        }
        lock (_fileGate)
        {
            if (key == AccountKey.Uid)
            {
                return _accounts.GetValueOrDefault(value);
            }
            return _fileIndex.TryGetValue((key, value), out string? uid) ? _accounts[uid] : null;
        }
    }

    /// <summary>파일 계정 <paramref name="account"/>의 고유 키를 <paramref name="add"/>에 따라 추가하거나 해제한다.</summary>
    private void IndexFile(SessionAccount account, bool add)
    {
        SetKey(AccountKey.Refresh, account.RefreshHash);
        SetKey(AccountKey.Google, account.Google);
        SetKey(AccountKey.Apple, account.Apple);

        /// <summary><paramref name="key"/>의 값 <paramref name="value"/>가 중복된 저장본은 복구하지 않는다.</summary>
        void SetKey(AccountKey key, string? value)
        {
            if (value == null)
            {
                return;
            }
            if (!add)
            {
                _fileIndex.Remove((key, value));
            }
            else if (!_fileIndex.TryAdd((key, value), account.Uid))
            {
                throw new InvalidDataException("중복된 인증 정보입니다.");
            }
        }
    }

    /// <summary>서버가 현재 허용한 자격 하나와 그 만료 시각이다.</summary>
    private sealed class Access(SessionAccount account, string hash, DateTimeOffset until)
    {
        internal SessionAccount Account = account;
        internal readonly string Hash = hash;
        internal readonly DateTimeOffset Until = until;
    }

    private readonly Dictionary<string, Access> _byUid = new Dictionary<string, Access>();
    private readonly Dictionary<string, Access> _tokens = new Dictionary<string, Access>();
    private readonly SortedSet<Access> _expiry = new SortedSet<Access>(Comparer<Access>.Create(CompareExpiry));

    /// <summary>만료 시각이 같은 두 세션 <paramref name="first"/>와 <paramref name="second"/>는 해시로 구분한다.</summary>
    private static int CompareExpiry(Access first, Access second)
    {
        int order = first.Until.CompareTo(second.Until);
        return order == 0 ? string.CompareOrdinal(first.Hash, second.Hash) : order;
    }

    /// <summary>로그아웃, 만료, 재발급 시 <paramref name="uid"/>의 기존 접근 토큰을 모든 색인에서 지운다.</summary>
    private void Revoke(string uid)
    {
        if (_byUid.Remove(uid, out Access? old))
        {
            _tokens.Remove(old.Hash);
            _expiry.Remove(old);
        }
    }

    /// <summary>기존 탈퇴 정리 주기마다 만료된 항목만 제거한다. 요청 시 유효 기간도 별도로 판정한다.</summary>
    private void ExpireTokens()
    {
        DateTimeOffset now = _time.GetUtcNow();
        while (_expiry.Min is Access expired && expired.Until <= now)
        {
            Revoke(expired.Account.Uid);
        }
    }

    /// <summary>저장에 성공한 <paramref name="account"/>만 세션에 반영하고 <paramref name="remove"/>이면 정리까지 끝낸다.</summary>
    private void ApplyCommitted(SessionAccount account, bool remove)
    {
        string uid = account.Uid;
        if (!remove && account.Deleting)
        {
            _pending[uid] = account;
        }
        else
        {
            _pending.Remove(uid);
        }
        if (_byUid.TryGetValue(uid, out Access? access))
        {
            if (remove || account.RefreshHash == null || account.RefreshHash != access.Account.RefreshHash)
            {
                Revoke(uid);
            }
            else
            {
                access.Account = account;
            }
        }
    }

    /// <summary>접근 자격 <paramref name="hash"/>의 현재 소유자를 읽는다. 변경 예약을 기다린 뒤에는 다시 확인한다.</summary>
    private SessionAccount? Lookup(string hash)
    {
        lock (_gate)
        {
            if (!_tokens.TryGetValue(hash, out Access? access))
            {
                return null;
            }
            if (access.Until <= _time.GetUtcNow())
            {
                Revoke(access.Account.Uid);
                return null;
            }
            return access.Account;
        }
    }
}
