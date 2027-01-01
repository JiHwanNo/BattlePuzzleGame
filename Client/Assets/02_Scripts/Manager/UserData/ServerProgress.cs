using System;
using System.Collections;
using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;

/// <summary>유저, 카드, 진행도와 대전 기록을 같은 변경 번호로 확인하고 서버에 행동을 한 건씩 요청한다.</summary>
internal static class ServerProgress
{
    [Serializable]
    private sealed class Command
    {
        public string uid;
        public long revision;
        public string requestId;
        public string kind;
        public string data;
        public int first;
        public int second;
        public bool option;
        public ulong skinPrice;
        public string opponent;
        public string offerId;
        public string replay;
        public string legacyBoard;
        public long legacyFullAt;
        public string[] legacyRecords;
        public int defenseSeconds;
        public bool allowUnchanged;
    }

    // 응답 필드는 JsonUtility가 채운다.
#pragma warning disable CS0649
    [Serializable]
    internal sealed class Grant
    {
        public RewardType currency;
        public string unitKey;
        public ulong amount;
    }

    [Serializable]
    private sealed class Receipt
    {
        public UserIdentity user;
        public long latestRevision;
        public long leagueEndsAtUtc;
        public LeagueData league;
        public LeagueData.Rules leagueRules;
        public LeagueData.Change leagueChange;
        public string lastRequest;
        public int seed;
        public ulong allCardPoint;
        public ulong potions;
        public ulong potions30;
        public ulong potions50;
        public ulong potions100;
        public HealingState healed;
        public long actionUtc;
        public long idleSince;
        public int idleWaves;
        public Grant[] idlePreview;
        public ulong pendingPuzzleGold;
        public bool supportsSnapshot;
        public int shopDay;
        public int shopMask;
        public bool supportsPacks;
        public bool supportsSkins;
        public int ownedSkins;
        public int blockSkin;
        public int boardSkin;
        public PackState pack;
        public Grant[] rewards;
    }

    /// <summary>서버가 물약을 적용한 직후의 체력과 남은 자연 회복 기준이다.</summary>
    [Serializable]
    private sealed class HealingState
    {
        public int remainingHealth;
    }

    /// <summary>서버가 확정한 획득 목록과 마지막 직접 선택에서 공개된 다섯 장이다.</summary>
    [Serializable]
    internal sealed class PackState
    {
        public int Total;
        public LobbyCard[] Won;
        public LobbyCard[] Revealed;
        public int Choice;
    }

    /// <summary>통합 조회 또는 해당 항목만 채워진 구형 서버의 개별 조회 응답이다.</summary>
    [Serializable]
    private sealed class Snapshot
    {
        public long revision;
        public Inventory inventory;
        public LobbyDefenseBoard.Progress defense;
        public bool motion;
    }

    [Serializable]
    private sealed class Inventory
    {
        public List<LobbyCard> Cards;
        public List<LobbyDefenseBoard.CardPointBalance> CardPoints;
        public ulong AllCardPoint;
        public ulong Potions;
        public ulong Potions30;
        public ulong Potions50;
        public ulong Potions100;
        public int RecoveryVersion;
    }

#pragma warning restore CS0649

    internal static event Action Approved;
    internal static bool SupportsSkins { get; private set; }
    internal static int OwnedSkins { get; private set; }
    internal static int BlockSkin { get; private set; }
    internal static int BoardSkin { get; private set; }
    internal static event Action AvailabilityChanged;
    internal static long IdleSince { get; private set; }

    /// <summary>요청 및 씬 전환 경계에서 로비 조작 가능 여부를 다시 확인하도록 알린다.</summary>
    internal static void NotifyAvailability() => AvailabilityChanged?.Invoke();

    private static readonly SessionCheck _session = new SessionCheck();
    private static bool _retrySession;
    private static Command _pending;
    private static PendingActionStore _store;
    private static bool _recovering;
    private static string _server;
    private static bool _paused;
    private static bool _pauseRequested;
    private static bool _supportsSnapshot;
    private static long _version;
    private static int _confirmedSeconds;
    internal static Grant[] IdlePreview { get; private set; }
    internal static int IdleClaims { get; private set; }
    /// <summary>서버가 한 요청에서 재현할 수 있는 남은 전투 시간이다.</summary>
    internal static int RemainingDefenseSeconds => 60 - (Board.Seconds - _confirmedSeconds);
    internal static bool SavingDefense => Busy && _pending?.kind == "heartbeat";
    private static IdentityLayer _identity;
    private static string _uid;
    private static double _receivedAt;
    private static long _serverUtc;
    private static readonly List<Grant> _pendingAwardChecks = new List<Grant>();
    internal static LobbyDefenseBoard.Progress Board { get; private set; }
    internal static LobbyDefenseBoard Defense { get; private set; }

    /// <summary>서버가 확정한 카드와 진행도를 <paramref name="rules"/>에 맞춰 한 세션에서 한 번만 복원한다.</summary>
    internal static bool TryOpenDefense(LobbyStageRules rules)
    {
        if (Defense != null)
        {
            return true;
        }
        if (Board == null || !Board.TryRestoreLayout(rules))
        {
            return false;
        }
        Defense = new LobbyDefenseBoard(rules, Seed, Board);
        return true;
    }

    /// <summary>현재 계정의 라이프와 다음 회복까지 남은 <paramref name="secondsToNext"/>를 반환한다.</summary>
    internal static ulong RemainingLives(out int secondsToNext) =>
        PlayerLives.Remaining(FullAt, Now, ExtraLives, out secondsToNext);

    private static bool _confirmedMotion;

    /// <summary>저장 요청 중에도 새로 여는 팝업과 로비가 선택한 모션 옵션을 즉시 따른다.</summary>
    internal static bool Motion => _pending?.kind == "motion" ? _pending.option : _confirmedMotion;
    private static int _shopDay;
    private static int _shopMask;
    internal static long ShopResetUtc => SpendingCosts.NextShopReset(Now);
    internal static int ShopMask => SpendingCosts.ShopDay(Now) == _shopDay ? _shopMask : 0;
    internal static int ShopReceipts { get; private set; }
    internal static bool SupportsPacks { get; private set; }
    internal static PackState Pack { get; private set; }
    internal static bool RoundActive { get; private set; }
    internal static bool CanRetry { get; private set; }
    internal static bool IsRetry { get; private set; }
    internal static ulong RoundGold { get; private set; }
    internal static ulong PendingPuzzleGold { get; private set; }
    /// <summary>현재 잔액과 이미 적립된 금액을 제외하고 다음 재도전으로 받을 수 있는 골드다.</summary>
    internal static ulong RetryGold
    {
        get
        {
            ulong room = ulong.MaxValue - Board.Gold;
            return room > PendingPuzzleGold ? Math.Min(SpendingCosts.Current.RetryGold, room - PendingPuzzleGold) : 0;
        }
    }
    /// <summary>승인이 끝나지 않은 카드 성장 요청은 재전송 중에도 같은 결과창에서 기다린다.</summary>
    internal static bool SavingGrowth => _pending?.kind is "salvage" or "upgrade" or "fuse";
    internal static bool Busy { get; private set; }
    internal static bool Failed { get; private set; }
    internal static bool NeedsReload { get; private set; }
    /// <summary>서버가 게임 데이터 버전을 거절했거나 받은 보상이 이 기기의 게임 데이터와 맞지 않는지 나타낸다.</summary>
    internal static bool DataMismatch { get; private set; }
    internal static bool CanAct => Board != null && !Busy && !Failed && !_paused &&
        Main.Instance != null && !Main.Instance.IsMovingScene && !Main.Instance.IsAppInactive;
    internal static int Seed { get; private set; }
    internal static long FullAt { get; private set; }
    internal static ulong ExtraLives { get; private set; }
    internal static LeagueData League { get; private set; }
    internal static LeagueData.Rules LeagueRules { get; private set; }
    internal static LeagueData.Change LeagueChange { get; private set; }
    /// <summary>현재 리그의 종료 시각(UTC 초). 일정이 없는 응답에서는 0이다.</summary>
    internal static long LeagueEndsAtUtc { get; private set; }
    internal static long Now => _serverUtc + (long)(Time.realtimeSinceStartupAsDouble - _receivedAt);

    /// <summary>계정이 바뀌면 메모리만 비우고 미확정 요청 파일은 해당 계정의 재접속까지 유지한다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    internal static void Clear()
    {
        CancelSessionCheck();
        _retrySession = false;
        _pending = null;
        _store = null;
        _recovering = false;
        _server = null;
        _uid = null;
        SupportsSkins = false;
        OwnedSkins = BlockSkin = BoardSkin = 0;
        _identity = null;
        _version = 0;
        _supportsSnapshot = false;
        _confirmedSeconds = IdleClaims = 0;
        IdleSince = 0;
        IdlePreview = null;
        _shopDay = _shopMask = ShopReceipts = 0;
        SupportsPacks = false;
        Pack = null;
        FullAt = 0;
        ExtraLives = 0;
        League = null;
        LeagueRules = null;
        LeagueChange = null;
        LeagueEndsAtUtc = 0;
        _serverUtc = 0;
        _paused = _pauseRequested = Busy = Failed = NeedsReload = DataMismatch = RoundActive = CanRetry = false;
        Board = null;
        IsRetry = false;
        RoundGold = PendingPuzzleGold = 0;
        _pendingAwardChecks.Clear();
        Defense = null;
    }

    /// <summary>정기 조회는 진행 요청 슬롯을 사용하지 않아 조작과 씬 이동을 기다리게 하지 않는다.</summary>
    internal static void CheckSession()
    {
        if (CanAct)
        {
            _session.Request(ReceiveSession);
        }
    }

    /// <summary>씬 전환이나 진행 저장을 시작할 때 이전 상태의 조회를 취소한다.</summary>
    internal static void CancelSessionCheck() => _session.Cancel();

    /// <summary>정기 조회 <paramref name="status"/>의 계정과 버전을 대조한다. 로컬에서 예측한 전투와 잔액은 덮어쓰지 않는다.</summary>
    private static void ReceiveSession(SessionCheck.Status status)
    {
        if (status == null || status.uid != _uid || status.serverUtc <= 0 || status.revision < 1 || status.idleWaves < 0)
        {
            Failed = true;
        }
        else if (status.dataVersion != GameDataManager.Instance.DataVersion)
        {
            Failed = DataMismatch = true;
        }
        else if (status.revision != _version)
        {
            Failed = NeedsReload = true;
        }
        else
        {
            _retrySession = false;
            _serverUtc = status.serverUtc;
            _receivedAt = Time.realtimeSinceStartupAsDouble;
            if (Board.Seconds == _confirmedSeconds && Board.IdleWaves != status.idleWaves)
            {
                Board.IdleWaves = status.idleWaves;
                NotifyAvailability();
            }
            return;
        }
        _retrySession = true;
        NotifyAvailability();
    }

    /// <summary>진행 요청이 끝난 뒤 비활성 시작을 서버에 알린다.</summary>
    internal static void Pause()
    {
        // 조회 실패 중에는 뒤이어 승인될 저장 요청이 없다. 복구 후 첫 행동에 과거의 일시 정지를 붙이지 않는다.
        if (_uid == null || _paused || (Failed && _pending == null))
        {
            return;
        }
        _pauseRequested = true;
        if (!Busy && !Failed)
        {
            Send("pause");
        }
    }

    /// <summary>서버 행동 <paramref name="kind"/>과 대상 <paramref name="first"/>, <paramref name="second"/>, 선택값 <paramref name="option"/>,
    /// 완주 기록 <paramref name="replay"/> 또는 상대 식별값 <paramref name="opponent"/>와 선조회 번호 <paramref name="offerId"/>를 보낸다.</summary>
    internal static void Send(string kind, int first = 0, int second = 0, bool option = false,
        string replay = null, string opponent = null, string offerId = null, ulong skinPrice = 0)
    {
        if (_pending != null || Busy || Failed)
        {
            throw new InvalidOperationException("이전 진행 요청이 아직 완료되지 않았습니다.");
        }
        CancelSessionCheck();
        if (kind == "idle")
        {
            IdlePreview = null;
        }
        _pending = new Command
        {
            uid = _uid, revision = _version, requestId = Guid.NewGuid().ToString("N"), kind = kind,
            data = GameDataManager.Instance.DataVersion,
            defenseSeconds = Board == null ? 0 : Board.Seconds - _confirmedSeconds,
            first = first, second = second, option = option, replay = replay, opponent = opponent, offerId = offerId,
            skinPrice = skinPrice
        };
        _pending.allowUnchanged = kind == "heartbeat" && _pending.defenseSeconds == 0;
        bool firstOpen = kind == "open" && _version == 0;
        if (firstOpen && (GameSession.Enabled || NetworkManager.Instance.TestUid.Length > 0))
        {
            // UID가 없는 구형 기기 저장본을 로그인 계정이나 테스트 계정마다 복제하지 않는다.
            _pending.option = true;
        }
        else if (firstOpen)
        {
            _pending.legacyBoard = PlayerPrefs.GetString("Lobby.Defense.Cards.v1", "");
            long.TryParse(PlayerPrefs.GetString("StageLives.FullAtUtc", ""), out _pending.legacyFullAt);
            if (!ReplayStorage.TryReadLegacy(out _pending.legacyRecords))
            {
                Clear();
                Failed = true;
                return;
            }
            _pending.option = PlayerPrefs.GetInt("Lobby.TabMotion", 1) == 1;
        }
        Dispatch();
    }

    /// <summary>기기 파일 오류와 역직렬화 오류만 저장 실패로 처리한다.</summary>
    private static bool IsStorageError(Exception error) =>
        error is System.IO.IOException or System.IO.InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or NotSupportedException or System.Security.SecurityException;

    /// <summary>인증한 서버와 계정의 요청 한 건을 복구한다. 다른 계정의 파일은 열지 않는다.</summary>
    private static bool RestorePending()
    {
        try
        {
            _server = NetworkManager.Instance.BaseUrl.TrimEnd('/');
            string mode = GameSession.Enabled ? "session" : NetworkManager.Instance.TestUid.Length > 0 ? "test" : "local";
            _store = new PendingActionStore(Application.persistentDataPath, _server, _uid, mode + ":" + _identity.Profile.LocalStore);
            string json = _store.Read();
            if (json == null)
            {
                return true;
            }
            Command saved = JsonUtility.FromJson<Command>(json);
            if (saved == null || saved.uid != _uid || saved.revision < 0 || saved.revision == long.MaxValue ||
                !Guid.TryParseExact(saved.requestId, "N", out _) || string.IsNullOrWhiteSpace(saved.kind) ||
                string.IsNullOrWhiteSpace(saved.data) || JsonUtility.ToJson(saved) != json)
            {
                throw new System.IO.InvalidDataException();
            }
            if (saved.kind is "enter" or "retry")
            {
                // 재실행 시 경기를 이어갈 수 없다. 이미 승인한 비용은 조회한 프로필에 반영되어 있다.
                _store.Resolve(json);
                return true;
            }
            _pending = saved;
            // 과거 open의 영수증도 당시 게임 데이터와 시즌을 담고 있으므로 새 open으로 현재 상태를 읽는다.
            _recovering = true;
            return true;
        }
        catch (Exception error) when (IsStorageError(error))
        {
            Debug.LogError("대기 중인 진행 요청을 확인할 수 없어 새 접속을 보류합니다.");
            Clear();
            Failed = true;
            return false;
        }
    }

    /// <summary>전송할 때는 <paramref name="sent"/>를 먼저 기록하고, 승인·거절이 확정된 경우에만 <paramref name="resolved"/>로 지운다.</summary>
    private static bool UpdatePending(Command sent, bool resolved)
    {
        try
        {
            if (_store == null || _server != NetworkManager.Instance.BaseUrl.TrimEnd('/') || sent.uid != _uid)
            {
                throw new InvalidOperationException();
            }
            string json = JsonUtility.ToJson(sent);
            if (resolved)
            {
                _store.Resolve(json);
            }
            else
            {
                _store.Save(json);
            }
            return true;
        }
        catch (Exception error) when (IsStorageError(error))
        {
            Debug.LogError("진행 요청 파일을 갱신할 수 없습니다. 기기 저장 공간과 다른 실행 창을 확인하세요.");
            Busy = false;
            Failed = true;
            return false;
        }
    }

    /// <summary>응답을 잃었을 때 최초 요청 번호와 입력을 그대로 다시 보낸다.</summary>
    private static void Dispatch()
    {
        Busy = true;
        NotifyAvailability();
        Command sent = _pending;
        if (!UpdatePending(sent, false))
        {
            NotifyAvailability();
            return;
        }
        NetworkManager.Instance.Post<Command, Receipt>("user/actions", sent,
            result => Complete(sent, result), error => Reject(sent, error));
    }

    /// <summary>요청 <paramref name="sent"/>의 오류 <paramref name="error"/>가 서버의 명시적 거절이면 잘못된 예측을 다시 제출하지 않는다.</summary>
    private static void Reject(Command sent, string error)
    {
        if (sent != _pending)
        {
            return;
        }
        bool mismatch = error != null && error.StartsWith("HTTP 412 ", StringComparison.Ordinal);
        if (error == null || !(mismatch || error.StartsWith("HTTP 409 ", StringComparison.Ordinal) ||
            error.StartsWith("HTTP 422 ", StringComparison.Ordinal) || error.StartsWith("HTTP 400 ", StringComparison.Ordinal) ||
            error.StartsWith("HTTP 413 ", StringComparison.Ordinal)))
        {
            Complete(sent, null);
            return;
        }
        if (UpdatePending(sent, true))
        {
            if (Board == null)
            {
                Clear();
            }
            else
            {
                _pending = null;
                Busy = false;
                NeedsReload = true;
            }
            DataMismatch = mismatch;
            Failed = true;
        }
        NotifyAvailability();
    }

    /// <summary><paramref name="sent"/>와 대응되는 <paramref name="result"/>만 반영한다.</summary>
    private static void Complete(Command sent, Receipt result)
    {
        if (_pending != sent)
        {
            return;
        }
        Busy = false;
        try
        {
            ApplyReceipt(sent, result);
            if (!Failed && !_recovering)
            {
                Approved?.Invoke();
            }
        }
        finally
        {
            NotifyAvailability();
        }
    }

    /// <summary>승인된 <paramref name="sent"/>의 <paramref name="result"/>를 화면 알림 전에 모두 반영한다.</summary>
    private static void ApplyReceipt(Command sent, Receipt result)
    {
        if (result == null || result.lastRequest != sent.requestId || !UserProfile.IsValid(result.user) ||
            result.user.uid != sent.uid || (result.user.revision != sent.revision + 1 &&
            !(sent.allowUnchanged && result.user.revision == sent.revision)))
        {
            Failed = true;
            return;
        }
        if (!UpdatePending(sent, true))
        {
            return;
        }
        _pending = null;
        if (_recovering)
        {
            // 재실행 시에는 복구 전 보드와 팩이 없다. 예전 보상이나 연출을 재적용하지 않고 open에서 다시 읽는다.
            _version = Math.Max(_version, Math.Max(result.user.revision, result.latestRevision));
            return;
        }
        // 요청은 이미 승인됐다. 이전 잔액·보상을 적용하거나 같은 행동을 재전송하지 않고 최신 확정본을 다시 읽는다.
        if (result.user.IsOutdated(result.latestRevision, _identity.Profile))
        {
            Failed = NeedsReload = true;
            return;
        }
        UserProfile profile = result.user.ProfileForReceipt(_identity.Profile);
        _version = profile.Revision;
        _retrySession = false;
        _confirmedSeconds += sent.defenseSeconds;
        if (sent.kind == "claim")
        {
            IdleClaims++;
        }
        IdleSince = result.idleSince;
        if (sent.kind is "idle" or "claim")
        {
            IdlePreview = result.idlePreview;
        }
        _supportsSnapshot = result.supportsSnapshot;
        SupportsSkins = result.supportsSkins;
        OwnedSkins = result.ownedSkins;
        BlockSkin = SkinCatalog.Equipped(OwnedSkins, true, result.blockSkin);
        BoardSkin = SkinCatalog.Equipped(OwnedSkins, false, result.boardSkin);
        _serverUtc = profile.ServerUtc;
        if (result.leagueRules != null && result.leagueRules.tiers != null && result.leagueRules.tiers.Length > 0)
        {
            LeagueRules = result.leagueRules;
        }
        if (result.league != null && result.league.current != null && result.league.current.id > 0)
        {
            if (result.league.history == null)
            {
                result.league.history = Array.Empty<LeagueData.Settlement>();
            }
            League = result.league;
            LeagueEndsAtUtc = result.leagueEndsAtUtc;
        }
        if (sent.kind == "enter" || sent.kind == "retry" || sent.kind == "lobby")
        {
            LeagueChange = null;
            IsRetry = sent.kind == "retry";
            RoundGold = 0;
            PendingPuzzleGold = result.pendingPuzzleGold;
        }
        if (sent.kind == "finish")
        {
            LeagueChange = result.leagueChange;
            // 승인된 입장과 완주 사이의 증가분만 이번 판에 표시한다. 실제 잔액 반영은 복귀 응답에서 한다.
            RoundGold = result.pendingPuzzleGold - Math.Min(result.pendingPuzzleGold, PendingPuzzleGold);
            PendingPuzzleGold = result.pendingPuzzleGold;
        }
        FullAt = profile.FullAtUtc;
        ExtraLives = profile.Lives > PlayerLives.Capacity ? profile.Lives - PlayerLives.Capacity : 0;
        _receivedAt = Time.realtimeSinceStartupAsDouble;
        Seed = result.seed;
        _shopDay = result.shopDay;
        _shopMask = result.shopMask;
        if (sent.kind == "shop")
        {
            ShopReceipts++;
        }
        SupportsPacks = result.supportsPacks;
        switch (sent.kind)
        {
            case "packBuy":
            case "packPick":
            case "packSkip":
                PackState pack = result.pack;
                if (pack == null || !LobbyCard.RestorePack(pack.Total, pack.Won, pack.Revealed, pack.Choice) ||
                    pack.Total != (sent.kind == "packBuy" ? sent.first : Pack?.Total) ||
                    pack.Won.Length != (sent.kind == "packBuy" ? 0 : sent.kind == "packPick" ? sent.second + 1 : pack.Total) ||
                    (sent.kind == "packPick" && (pack.Revealed.Length != 5 || pack.Choice != sent.first)))
                {
                    Failed = NeedsReload = true;
                    return;
                }
                if (sent.kind != "packBuy")
                {
                    if (Defense == null)
                    {
                        Failed = NeedsReload = true;
                        return;
                    }
                    Defense.ReceivePackCards(pack.Won, sent.second);
                }
                Pack = pack;
                break;
            case "packDone":
                Pack = null;
                break;
            case "open":
            case "lobby":
                if (result.pack != null && result.pack.Total != 0 &&
                    !LobbyCard.RestorePack(result.pack.Total, result.pack.Won, result.pack.Revealed, result.pack.Choice))
                {
                    Failed = NeedsReload = true;
                    return;
                }
                Pack = result.pack != null && result.pack.Total > 0 ? result.pack : null;
                break;
        }
        if (Board != null)
        {
            Board.Gold = profile.TotalGold;
            Board.AllCardPoint = result.allCardPoint;
            Board.Potions = result.potions;
            Board.Potions30 = result.potions30;
            Board.Potions50 = result.potions50;
            Board.Potions100 = result.potions100;
            if (sent.kind == "heal")
            {
                HealingState state = result.healed;
                if (state == null || Defense == null || (uint)sent.first >= Board.Cards.Count)
                {
                    Failed = NeedsReload = true;
                    return;
                }
                Defense.Save.Cards[sent.first].RemainingHealth = state.remainingHealth;
                Defense.NotifyHealthChanged();
            }
            Board.IdleWaves = result.idleWaves;
        }
        if (result.rewards != null)
        {
            foreach (Grant grant in result.rewards)
            {
                AssetType asset = grant == null ? AssetType.None : grant.currency.ToAssetType();
                if (asset == AssetType.None || grant.amount <= 0 ||
                    (asset == AssetType.CardPoint && string.IsNullOrWhiteSpace(grant.unitKey)))
                {
                    Failed = DataMismatch = true;
                    return;
                }
                if (Board != null && asset == AssetType.CardPoint)
                {
                    Board.Credit(asset, grant.amount, grant.unitKey);
                }
                _pendingAwardChecks.Add(grant);
            }
        }
        switch (sent.kind)
        {
            case "pause": _paused = true; _pauseRequested = false; break;
            case "resume": _paused = false; break;
            case "motion": _confirmedMotion = sent.option; break;
            case "enter":
            case "retry": RoundActive = true; CanRetry = false; break;
            case "finish": RoundActive = false; CanRetry = true; break;
            case "lobby": RoundActive = CanRetry = false; break;
        }
        _identity.SetProfile(profile);
        VerifyAwards();
        if (_pauseRequested && !Failed)
        {
            Send("pause");
        }
    }

    /// <summary><paramref name="identity"/>로 접속하거나 <paramref name="lobby"/>로 돌아올 때 카드와 진행도를 받는다.</summary>
    internal static IEnumerator Connect(IdentityLayer identity, bool lobby)
    {
        UserProfile user = identity.Profile;
        Failed = DataMismatch = false;
        if (_uid == null)
        {
            _identity = identity;
            _uid = user.Uid;
            _version = user.Revision;
            if (!RestorePending())
            {
                yield break;
            }
            if (_pending == null)
            {
                Send("open");
            }
            else
            {
                Dispatch();
            }
        }
        else if (_identity != identity || _uid != user.Uid || _server != NetworkManager.Instance.BaseUrl.TrimEnd('/') ||
            (_pending == null && user.Revision != _version))
        {
            if (Board == null)
            {
                Clear();
            }
            else
            {
                NeedsReload = _uid == user.Uid && user.Revision > 0;
            }
            Failed = true;
            yield break;
        }
        else if (_pending != null)
        {
            Dispatch();
        }
        else if (_retrySession)
        {
            // 필수 계정 조회에는 판정 버전이 없다. 실패했던 정기 조회까지 성공한 뒤에만 진행한다.
            _session.Request(ReceiveSession);
            while (_session.InFlight)
            {
                yield return null;
            }
        }
        while (Busy)
        {
            yield return null;
        }
        if (!Failed && _recovering)
        {
            // open은 진행 중 경기를 정리하므로 미확정 완주부터 승인 여부를 확인한다.
            _recovering = false;
            Send("open");
            while (Busy)
            {
                yield return null;
            }
        }
        if (!Failed && _paused)
        {
            Send("resume");
            while (Busy)
            {
                yield return null;
            }
        }
        if (!Failed && lobby && Board != null)
        {
            Send("lobby");
            while (Busy)
            {
                yield return null;
            }
        }
        if (!Failed && (Board == null || lobby))
        {
            yield return LoadSnapshot();
        }
    }

    /// <summary>카드와 전장을 한 변경 번호로 읽는다. 매칭 기록은 로비 진입 후 별도로 요청한다.</summary>
    private static IEnumerator LoadSnapshot()
    {
        NetworkManager network = NetworkManager.Instance;
        Snapshot snapshot = null;
        long version = _version;
        if (_supportsSnapshot)
        {
            yield return network.Get<Snapshot>("user/snapshot?replays=0", data => snapshot = data, error => Failed = true);
        }
        else
        {
            Snapshot cards = null;
            yield return network.Get<Snapshot>("user/cards", data => cards = data, error => Failed = true);
            yield return network.Get<Snapshot>("user/progress", data => snapshot = data, error => Failed = true);
            if (Failed || snapshot == null || cards == null || cards.revision != version)
            {
                Failed = true;
                yield break;
            }
            snapshot.inventory = cards.inventory;
        }
        if (Failed || snapshot == null || snapshot.inventory == null || snapshot.inventory.Cards == null ||
            snapshot.inventory.CardPoints == null || snapshot.defense == null ||
            snapshot.revision != version || version != _version)
        {
            Failed = true;
            yield break;
        }
        Board = snapshot.defense;
        Board.Cards = snapshot.inventory.Cards;
        Board.CardPoints = snapshot.inventory.CardPoints;
        Board.AllCardPoint = snapshot.inventory.AllCardPoint;
        Board.Potions = snapshot.inventory.Potions;
        Board.Potions30 = snapshot.inventory.Potions30;
        Board.Potions50 = snapshot.inventory.Potions50;
        Board.Potions100 = snapshot.inventory.Potions100;
        Board.RecoveryVersion = snapshot.inventory.RecoveryVersion;
        _confirmedSeconds = Board.Seconds;
        IdlePreview = null;
        Board.Gold = _identity.Profile.TotalGold;
        _confirmedMotion = snapshot.motion;
        Defense = null;
        VerifyAwards();
    }

    /// <summary>서버가 확인한 계정과 카드 정보에서 <paramref name="asset"/>의 잔액을 조회한다.
    /// 카드별 포인트는 <paramref name="unitKey"/>에 해당하는 카드 종류의 수량만 반환한다.</summary>
    internal static ulong GetBalance(AssetType asset, string unitKey = null)
    {
        UserProfile user = _identity.Profile;
        switch (asset)
        {
            case AssetType.FreeGold: return user.FreeGold;
            case AssetType.PaidGold: return user.PaidGold;
            case AssetType.FreeDia: return user.FreeDia;
            case AssetType.PaidDia: return user.PaidDia;
            case AssetType.Life: return user.Lives;
            case AssetType.AllCardPoint: return Board.AllCardPoint;
            case AssetType.CardPoint:
                if (string.IsNullOrWhiteSpace(unitKey))
                {
                    throw new ArgumentException("카드 종류 ID가 필요합니다.", nameof(unitKey));
                }
                LobbyDefenseBoard.CardPointBalance balance = Board.CardPoints.Find(item => item.UnitKey == unitKey);
                return balance == null ? 0 : balance.Amount;
            default:
                throw new ArgumentOutOfRangeException(nameof(asset));
        }
    }

    /// <summary>서버가 지급했다고 알린 방치형 보상을 이 기기의 게임 데이터로 한 번씩 다시 계산해, 나올 수 없는 값이면 불일치로 표시한다.
    /// 진행도를 받기 전이면 받은 뒤로 미룬다.</summary>
    private static void VerifyAwards()
    {
        LobbyStageRules rules = GameDataManager.Instance.LobbyStageRules;
        if (Board == null || rules == null)
        {
            return;
        }
        foreach (Grant grant in _pendingAwardChecks)
        {
            AssetType asset = grant.currency.ToAssetType();
            // 무료·유료 골드와 다이아는 합계에 한도를 적용한다.
            bool capped = asset switch
            {
                AssetType.FreeGold or AssetType.PaidGold => Board.Gold == ulong.MaxValue,
                AssetType.FreeDia or AssetType.PaidDia => _identity.Profile.TotalDia == ulong.MaxValue,
                _ => GetBalance(asset, grant.unitKey) == ulong.MaxValue
            };
            if (!rules.IsValidIdleGrant(Math.Max(1, Board.HighestClearedStage), grant.currency, grant.amount, grant.unitKey, capped))
            {
                Debug.LogError($"[게임 데이터] 서버 방치형 보상 불일치. 단계 {Board.HighestClearedStage}: {grant.currency} {grant.amount}");
                Failed = DataMismatch = true;
            }
        }
        _pendingAwardChecks.Clear();
    }
}
