using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>대전 전장에 고정 배치와 실시간 방어 전투를 그린다.</summary>
internal sealed class BattleSummonFieldView
{
    private const float CellSize = 36f;
    private const float HeaderHeight = 36f;
    private readonly BattleSummonField _field;
    private readonly string _title;
    private readonly RectTransform _root;
    private readonly RectTransform _map;
    private readonly RectTransform[] _actorRows;
    internal RectTransform PreviewHost { get; }
    private readonly RectTransform _entranceMark;
    private readonly RectTransform _combatLayer;
    private readonly TextMeshProUGUI _label;
    private readonly Texture2D _raiderSheet;
    private readonly int[] _displayedPerCell;
    private readonly Dictionary<int, RaiderActor> _actorsById = new Dictionary<int, RaiderActor>();
    private readonly List<RaiderActor> _raiders = new List<RaiderActor>();
    private readonly Stack<RaiderActor> _spareRaiders = new Stack<RaiderActor>();
    private readonly List<RaiderImpact> _pendingImpacts = new List<RaiderImpact>();
    private readonly Defender[] _defenders;
    private readonly ulong[] _shownHitTicks;
    private readonly Stack<BattleHitGraphic> _spareHits = new Stack<BattleHitGraphic>();
    private readonly List<Defender> _rabbits = new List<Defender>();
    private readonly List<int> _traps = new List<int>();
    private readonly List<BattleHitGraphic> _visibleHits = new List<BattleHitGraphic>();
    private int _lastCount = -1;
    private int _lastOccupancyVersion = -1;
    private int _lastCombatVersion = -1;
    private int _lastSpawned;
    private float _spawnPulseUntil;
    private Vector2 _lastSize;

    /// <summary>정찰병 한 개체의 걸음·피격·체력 바와 무리 숫자를 표시하는 재사용 배우다.</summary>
    private sealed class RaiderActor
    {
        public RectTransform Root;
        public RawImage Body;
        public RectTransform Bar;
        public RectTransform Fill;
        public RectTransform Badge;
        public TextMeshProUGUI Number;
        public BattleSummonField.Monster Monster;
        public int RemainingHealth;
        public int PendingDamage;
        public int VisibleHealth => RemainingHealth + PendingDamage;
        public int Pending;
        public int GroupCount;
        public bool Seen;
        public bool Companion;
        public bool FacesLeft;
        public bool Falling;
        public float RecoilAt;
        public Vector2 HitPosition;
    }

    /// <summary>탄착 시점에 반영할 정찰병의 체력과 피격 자세를 보관한다.</summary>
    private struct RaiderImpact
    {
        public RaiderActor Actor;
        public float At;
        public int Damage;
        public bool IsTrap;
    }

    /// <summary>방어 카드의 실제 시트 또는 프리팹에서 표적을 향한 대기와 공격 자세를 재생한다.</summary>
    private sealed class Defender
    {
        public RawImage Art;
        public Animator Rig;
        public bool Rabbit;
        public int Cell;
        public Vector2 Center;
        public Vector2 Aim;
        public float FiredAt = float.NegativeInfinity;
        public bool FinishingBlow;

        /// <summary><paramref name="pose"/>에 해당하는 프리팹 동작을 현재 조준 방향에서 시작한다.</summary>
        public void PlayRig(string pose)
        {
            if (Rig != null)
            {
                Rig.Play(LobbyDefenseView.PoseState(pose, LobbyDefenseView.DirectionIndex(Aim)), 0, 0f);
            }
        }
    }

    /// <summary><paramref name="host"/> 안에서 <paramref name="template"/>의 폰트와 <paramref name="field"/>의 배치를 사용해
    /// <paramref name="isPlayer"/>에 해당하는 전장을 표시한다.</summary>
    internal BattleSummonFieldView(RectTransform host, TMP_Text template, BattleSummonField field, bool isPlayer)
    {
        _field = field;
        _title = isPlayer ? LocalizationManager.Text("battle.my_field") : LocalizationManager.Text("battle.opponent_field");
        _root = Rect(_title, host, Vector2.zero, Vector2.zero);
        _root.anchorMin = Vector2.zero;
        _root.anchorMax = Vector2.one;
        _root.offsetMin = _root.offsetMax = Vector2.zero;
        if (isPlayer)
        {
            Canvas canvas = _root.gameObject.AddComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingLayerName = "Ingame";
        }

        RawImage ground = _root.gameObject.AddComponent<RawImage>();
        ground.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyBattleMeadow");
        ground.raycastTarget = false;
        _root.gameObject.AddComponent<RectMask2D>();
        Image shade = Rect("전장 이름 배경", _root, new Vector2(12f, -12f), new Vector2(187f, HeaderHeight)).gameObject.AddComponent<Image>();
        LagoonUI.Surface(shade, new Color32(23, 78, 67, 230));
        shade.raycastTarget = false;
        RectTransform header = Rect("소환 수", _root, new Vector2(25f, -12f), new Vector2(162f, HeaderHeight));
        _label = Text(header, template, 22f);
        _label.alignment = TextAlignmentOptions.MidlineLeft;

        BattleDefenseSnapshot defense = field.Defense;
        _map = Rect("배치", _root, Vector2.zero, new Vector2(defense.Width, defense.Height) * CellSize);
        // 원점은 왼쪽 위이고 모든 자식은 같은 배율로 그려져 화면 비율이 변해도 셀은 정사각형이다.
        int cellCount = defense.Width * defense.Height;
        _displayedPerCell = new int[cellCount];
        _shownHitTicks = new ulong[cellCount];
        _defenders = new Defender[cellCount];
        DrawRoute();
        _entranceMark = Gate(defense.Entrance, LocalizationManager.Text("battle.entrance"), new Color32(24, 106, 84, 255));
        Gate(defense.Exit, LocalizationManager.Text("battle.exit"), new Color32(93, 69, 102, 255));
        _actorRows = new RectTransform[defense.Height];
        for (int row = 0; row < _actorRows.Length; row++)
        {
            _actorRows[row] = Rect("배우 행 " + row, _map, Vector2.zero, _map.rect.size);
        }
        _raiderSheet = AssetManager.Instance.LoadAsset<Texture2D>("LobbyRaiders");
        foreach (BattleDefenseSnapshot.PlacedCard card in defense.Cards)
        {
            _defenders[card.Cell] = CreateDefender(card);
            if (card.RechargeSeconds > 0)
            {
                _traps.Add(card.Cell);
            }
        }
        _combatLayer = Rect("전투 효과", _map, Vector2.zero, _map.rect.size);
        if (isPlayer)
        {
            // 캐릭터와 투사체는 배치의 자식이므로 마지막 형제인 상대 보드가 항상 그 앞에 그려진다.
            PreviewHost = Rect("상대 퍼즐 영역", _root, Vector2.zero, Vector2.zero);
            PreviewHost.anchorMin = PreviewHost.anchorMax = PreviewHost.pivot = Vector2.one;
        }
        Refresh();
    }

    /// <summary>보드가 실제 다음 걸음으로 사용하는 칸을 따라 입구에서 출구까지 길을 그린다.</summary>
    private void DrawRoute()
    {
        BattleDefenseSnapshot defense = _field.Defense;
        int cell = defense.Entrance;
        int gateDistance = Mathf.Abs(cell % defense.Width - defense.Exit % defense.Width) + Mathf.Abs(cell / defense.Width - defense.Exit / defense.Width);
        List<Vector2> points = new List<Vector2> { CellCenter(cell) };
        for (int step = 0; step < _field.NextCells.Count; step++)
        {
            int next = _field.NextCells[cell];
            bool reachesAdjacentExit = cell == defense.Entrance && gateDistance == 1;
            if (next == cell && !reachesAdjacentExit)
            {
                break;
            }
            // 출구에 들어서는 틱에 즉시 입구로 복귀하는 모델을 화면에서는 출구까지의 길로 그린다.
            if (next == defense.Entrance)
            {
                next = defense.Exit;
            }
            points.Add(CellCenter(next));
            if (next == defense.Exit)
            {
                break;
            }
            cell = next;
        }
        BattleRouteGraphic route = Rect("정찰병 경로", _map, Vector2.zero, _map.rect.size).gameObject.AddComponent<BattleRouteGraphic>();
        route.raycastTarget = false;
        route.SetPath(points, _field.Defense);
    }

    /// <summary><paramref name="card"/>에 저장된 카드 ID로 로비와 같은 방향 시트, 트랩 보석 또는 애니메이션 프리팹을 배치한다.</summary>
    private Defender CreateDefender(BattleDefenseSnapshot.PlacedCard card)
    {
        bool trap = card.RechargeSeconds > 0;
        Vector2 position = CellCenter(card.Cell);
        if (!trap)
        {
            position.y += CellSize * 0.43f;
        }
        RectTransform root = Centered("방어 카드 " + card.Cell, ActorRow(card.Cell), position, Vector2.one * CellSize);
        Defender defender = new Defender { Cell = card.Cell, Center = position, Aim = (CellCenter(_field.Defense.Entrance) - CellCenter(card.Cell)).normalized };
        if (LobbyUnit.TryGetById(card.UnitKey, out LobbyUnit unit))
        {
            defender.Rabbit = unit.Visual == LobbyUnit.VisualStyle.RabbitAtlas;
            if (unit.PrefabPath != null)
            {
                GameObject prefab = AssetManager.Instance.LoadResource<GameObject>(unit.PrefabPath);
                if (prefab != null)
                {
                    RectTransform rig = (RectTransform)Object.Instantiate(prefab, root, false).transform;
                    rig.anchorMin = rig.anchorMax = rig.pivot = new Vector2(0.5f, 0.5f);
                    rig.anchoredPosition = Vector2.zero;
                    rig.localScale = Vector3.one * (CellSize * 1.92f / rig.rect.width);
                    CanvasGroup group = rig.gameObject.AddComponent<CanvasGroup>();
                    group.blocksRaycasts = false;
                    defender.Rig = rig.GetComponent<Animator>();
                    defender.PlayRig("Idle_");
                    return defender;
                }
            }
        }

        RawImage art = root.gameObject.AddComponent<RawImage>();
        art.raycastTarget = false;
        defender.Art = art;
        if (defender.Rabbit)
        {
            art.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyArcher8Way");
            root.sizeDelta = Vector2.one * (CellSize * 2.05f);
            _rabbits.Add(defender);
        }
        else if (trap)
        {
            art.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyCardIcons");
            art.uvRect = LobbyDefenseView.CardIconRegion(3);
            root.sizeDelta = Vector2.one * (CellSize * 0.74f);
        }
        else
        {
            // 과거 기록에서 카탈로그 원화가 사라져도 해당 칸의 차단과 공격은 계속 보인다.
            root.sizeDelta = Vector2.one * (CellSize * 0.55f);
            art.color = new Color32(66, 89, 102, 255);
        }
        return defender;
    }

    /// <summary>정사각형 셀을 유지하며 가용 공간에 전장을 맞추고 실제 점유·타격·생존 수를 갱신한다.</summary>
    internal void Refresh()
    {
        Vector2 size = _root.rect.size;
        if (size != _lastSize && size.x > 0f && size.y > 0f)
        {
            _lastSize = size;
            FitField(size);
        }
        if (_lastSpawned != _field.TotalSpawned)
        {
            _lastSpawned = _field.TotalSpawned;
            _spawnPulseUntil = Time.unscaledTime + 0.35f;
        }
        if (_lastOccupancyVersion != _field.OccupancyVersion || _lastCombatVersion != _field.CombatVersion)
        {
            _lastOccupancyVersion = _field.OccupancyVersion;
            int total = _field.Monsters.Count;
            if (_lastCount != total)
            {
                _lastCount = total;
                _label.text = LocalizationManager.Text("battle.field_count", _title, total);
            }
            BindRaiders();
        }
        if (_spawnPulseUntil > 0f)
        {
            float remaining = Mathf.Clamp01((_spawnPulseUntil - Time.unscaledTime) / 0.35f);
            _entranceMark.localScale = Vector3.one * (1f + 0.18f * remaining);
            if (remaining == 0f)
            {
                _spawnPulseUntil = 0f;
            }
        }
        RefreshCombat();
        AnimateRaiders(Time.time);
        foreach (int cell in _traps)
        {
            RawImage gem = _defenders[cell].Art;
            if (gem != null)
            {
                gem.color = _field.IsTrapReady(cell) ? Color.white : new Color32(152, 136, 165, 215);
            }
        }
    }

    /// <summary><paramref name="size"/>의 상단 HUD 아래에 배우의 머리·발과 공격 동작까지 들어가는 정사각 격자를 놓는다.</summary>
    private void FitField(Vector2 size)
    {
        float header = Mathf.Min(HeaderHeight + 18f, size.y * 0.25f);
        if (PreviewHost != null)
        {
            // 낮은 화면에서는 상대 점수가 읽히는 크기를 우선하고 전장과 겹치는 부분은 HUD가 앞에 그려진다.
            float previewScale = Mathf.Clamp(size.y / (3f * BattleReplayPreview.MaxHeight), 0.78f, 1f);
            previewScale = Mathf.Min(previewScale, size.y / BattleReplayPreview.MaxHeight);
            PreviewHost.localScale = Vector3.one * previewScale;
            header = Mathf.Max(header, Mathf.Min(BattleReplayPreview.MaxHeight * previewScale, size.y * 0.30f));
        }

        // 첫 행은 위로 올린 몸통과 공격 자세, 양쪽 끝은 반동, 마지막 행은 체력 바와 무리 표시까지 포함한다.
        const float headroom = 1.35f * CellSize;
        const float footroom = 0.65f * CellSize;
        float scale = Mathf.Min(size.x / (_map.rect.width + 2f * CellSize),
            (size.y - header) / (_map.rect.height + headroom + footroom));
        float actorsHeight = (_map.rect.height + headroom + footroom) * scale;
        float actorsTop = header + (size.y - header - actorsHeight) * 0.5f;
        _map.localScale = Vector3.one * scale;
        _map.anchoredPosition = new Vector2((size.x - _map.rect.width * scale) * 0.5f, -actorsTop - headroom * scale);

        RawImage meadow = _root.GetComponent<RawImage>();
        if (meadow.texture != null)
        {
            // 초지 원화의 위 20%는 숲과 성, 아래 16%는 수풀이다. 배우가 서는 구간을 그 사이의 잔디와 맞춘다.
            float fullWidthHeight = size.y / size.x * meadow.texture.width / meadow.texture.height;
            float sampleHeight = Mathf.Min(fullWidthHeight, Mathf.Min(0.8f, 0.64f * size.y / actorsHeight));
            float sampleWidth = sampleHeight / fullWidthHeight;
            float top = Mathf.Min(1f, 0.8f + sampleHeight * actorsTop / size.y);
            meadow.uvRect = new Rect((1f - sampleWidth) * 0.5f, Mathf.Max(0f, top - sampleHeight), sampleWidth, sampleHeight);
        }
    }

    /// <summary>카드별 새 타격에서만 발사를 시작하고 이동하는 표적까지의 투사체, 착탄과 트랩을 재생한다.</summary>
    private void RefreshCombat()
    {
        float now = Time.time;
        if (_lastCombatVersion != _field.CombatVersion)
        {
            _lastCombatVersion = _field.CombatVersion;
            foreach (BattleDefenseSnapshot.PlacedCard card in _field.Defense.Cards)
            {
                BattleSummonField.CombatHit hit = _field.LastHits[card.Cell];
                if (!hit.HasHit || _shownHitTicks[card.Cell] == hit.Frame + 1)
                {
                    continue;
                }
                _shownHitTicks[card.Cell] = hit.Frame + 1;
                RegisterRaiderHit(hit, now);
                Defender defender = _defenders[card.Cell];
                defender.Aim = (CellCenter(hit.TargetCell) - CellCenter(card.Cell)).normalized;
                defender.FiredAt = now;
                defender.FinishingBlow = hit.Defeated;
                defender.PlayRig(hit.Defeated ? "Special_" : "Attack_");
                BeginEffect(defender, hit, now);
            }
        }
        foreach (Defender rabbit in _rabbits)
        {
            float breath = 0.04f * Mathf.Sin(now * Mathf.PI + rabbit.Cell);
            LobbyDefenseView.AnimateRabbit(rabbit.Art, rabbit.Center, rabbit.Aim, CellSize, now - rabbit.FiredAt, breath, rabbit.FinishingBlow);
        }
        for (int i = _visibleHits.Count - 1; i >= 0; i--)
        {
            BattleHitGraphic flash = _visibleHits[i];
            if (flash.Refresh(RaiderHitPosition(flash.Hit), now))
            {
                continue;
            }
            flash.gameObject.SetActive(false);
            _visibleHits.RemoveAt(i);
            _spareHits.Push(flash);
        }
    }

    /// <summary><paramref name="defender"/>의 <paramref name="hit"/>을 <paramref name="now"/>부터 재생하고 발사 주기가 짧으면 이전 탄도 함께 유지한다.</summary>
    private void BeginEffect(Defender defender, BattleSummonField.CombatHit hit, float now)
    {
        BattleHitGraphic flash;
        if (_spareHits.Count > 0)
        {
            flash = _spareHits.Pop();
            flash.gameObject.SetActive(true);
        }
        else
        {
            RectTransform rect = Rect("전투 효과", _combatLayer, Vector2.zero, _map.rect.size);
            flash = rect.gameObject.AddComponent<BattleHitGraphic>();
            flash.raycastTarget = false;
            RawImage projectile = Centered("투사체", rect, Vector2.zero, Vector2.zero).gameObject.AddComponent<RawImage>();
            projectile.texture = _raiderSheet;
            projectile.raycastTarget = false;
            flash.Projectile = projectile;
        }
        if (flash.CardCell != defender.Cell)
        {
            flash.gameObject.name = (hit.IsTrap ? "트랩 발동 " : "사격 ") + defender.Cell;
        }
        flash.Show(defender.Cell, defender.Center, defender.Rabbit, hit, now);
        _visibleHits.Add(flash);
    }

    /// <summary>각 칸의 앞선 정찰병을 고유 소환 순번으로 연결하고, 여유가 있는 칸에는 두 번째 몸체를 함께 표시한다.</summary>
    private void BindRaiders()
    {
        foreach (RaiderActor actor in _raiders)
        {
            actor.Seen = false;
        }
        System.Array.Clear(_displayedPerCell, 0, _displayedPerCell.Length);
        IReadOnlyList<BattleSummonField.Monster> monsters = _field.Monsters;
        for (int i = 0; i < monsters.Count; i++)
        {
            BattleSummonField.Monster monster = monsters[i];
            int cell = monster.Cell;
            int rank = _displayedPerCell[cell]++;
            bool companion = rank == 1 && HasRoomForCompanion(cell);
            if (rank > 0 && !companion)
            {
                if (_actorsById.TryGetValue(monster.Id, out RaiderActor hidden))
                {
                    hidden.Monster = monster;
                    hidden.RemainingHealth = monster.Health;
                    hidden.Companion = false;
                    hidden.GroupCount = 0;
                    hidden.Badge.gameObject.SetActive(false);
                    RectTransform hiddenRow = ActorRow(cell);
                    if (hidden.Root.parent != hiddenRow)
                    {
                        hidden.Root.SetParent(hiddenRow, false);
                    }
                }
                continue;
            }
            RaiderActor actor = GetRaider(monster);
            actor.Monster = monster;
            actor.RemainingHealth = monster.Health;
            RectTransform row = ActorRow(cell);
            if (actor.Root.parent != row)
            {
                actor.Root.SetParent(row, false);
            }
            actor.Seen = true;
            actor.Companion = companion;
            int count = companion ? 1 : _field.CellCounts[cell];
            if (actor.GroupCount != count)
            {
                actor.GroupCount = count;
                actor.Badge.gameObject.SetActive(count > 1);
                if (count > 1)
                {
                    actor.Number.SetText("{0}", count);
                }
            }
        }
    }

    /// <summary><paramref name="cell"/>의 양옆 칸에 다른 무리가 있는지 확인해 두 번째 정찰병의 표시 공간을 정한다.</summary>
    private bool HasRoomForCompanion(int cell)
    {
        int width = _field.Defense.Width;
        int x = cell % width;
        return (x == 0 || _field.CellCounts[cell - 1] == 0) && (x == width - 1 || _field.CellCounts[cell + 1] == 0);
    }

    /// <summary><paramref name="monster"/>의 이동·피격을 계속 표시할 배우를 찾거나 빈 배우에 연결한다.</summary>
    private RaiderActor GetRaider(BattleSummonField.Monster monster)
    {
        if (_actorsById.TryGetValue(monster.Id, out RaiderActor actor))
        {
            return actor;
        }
        actor = _spareRaiders.Count > 0 ? _spareRaiders.Pop() : CreateRaider();
        actor.Monster = monster;
        actor.GroupCount = 0;
        actor.Pending = 0;
        actor.RemainingHealth = monster.Health;
        actor.PendingDamage = 0;
        actor.Seen = false;
        actor.Companion = false;
        actor.FacesLeft = false;
        actor.Falling = false;
        actor.RecoilAt = float.NegativeInfinity;
        actor.Root.SetParent(ActorRow(monster.Cell), false);
        actor.Root.anchoredPosition = ScoutCenter(monster.Cell);
        actor.Root.gameObject.SetActive(true);
        actor.Badge.gameObject.SetActive(false);
        _actorsById.Add(monster.Id, actor);
        _raiders.Add(actor);
        return actor;
    }

    /// <summary><paramref name="hit"/>의 사격은 탄착에 맞춰 체력을 갱신하고, 트랩 피격은 <paramref name="now"/>에 바로 처리한다.</summary>
    private void RegisterRaiderHit(BattleSummonField.CombatHit hit, float now)
    {
        RaiderActor actor = GetRaider(hit.Target);
        if (!actor.Seen && hit.Defeated)
        {
            actor.Monster = hit.Target;
            actor.Root.SetParent(ActorRow(hit.TargetCell), false);
            actor.Badge.gameObject.SetActive(false);
        }
        // 판정이 끝난 체력에 아직 화면에서 도착하지 않은 피해만 더해, 먼저 밟은 트랩과 비행 중인 사격을 각각 표시한다.
        int remaining = Mathf.Max(0, hit.HealthAfter);
        int damage = hit.Target.Health - remaining;
        actor.RemainingHealth = Mathf.Min(actor.RemainingHealth, remaining);
        actor.PendingDamage += damage;
        float impactTime = hit.IsTrap ? now : now + LobbyDefenseView.ImpactTime;
        _pendingImpacts.Add(new RaiderImpact { Actor = actor, At = impactTime, Damage = damage, IsTrap = hit.IsTrap });
        actor.Pending++;
    }

    /// <summary><paramref name="hit"/>의 정찰병이 이동하거나 쓰러지는 중에도 같은 배우의 몸통을 투사체가 따라간다.</summary>
    private Vector2 RaiderHitPosition(BattleSummonField.CombatHit hit)
    {
        if (_actorsById.TryGetValue(hit.Target.Id, out RaiderActor actor))
        {
            return actor.Root.anchoredPosition;
        }
        return ScoutCenter(hit.TargetCell);
    }

    /// <summary>정찰병의 발이 <paramref name="cell"/> 중심에 닿도록 몸통을 로비의 발높이만큼 들어 올린다.</summary>
    private Vector2 ScoutCenter(int cell) => CellCenter(cell) + Vector2.up * (CellSize * 0.43f);

    /// <summary><paramref name="now"/>에 도착한 사격과 트랩 반동을 반영하고, 쓰러짐이 끝난 정찰병은 풀로 돌려보낸다.</summary>
    private void AnimateRaiders(float now)
    {
        for (int index = _pendingImpacts.Count - 1; index >= 0; index--)
        {
            RaiderImpact impact = _pendingImpacts[index];
            if (now < impact.At)
            {
                continue;
            }
            RaiderActor actor = impact.Actor;
            actor.Pending--;
            actor.PendingDamage -= impact.Damage;
            actor.RecoilAt = Mathf.Max(actor.RecoilAt, impact.At);
            if (actor.VisibleHealth == 0 && !actor.Falling)
            {
                actor.Falling = true;
                actor.HitPosition = impact.IsTrap ? ScoutCenter(actor.Monster.Cell) : WalkingPosition(actor, out _);
                actor.Badge.gameObject.SetActive(false);
            }
            _pendingImpacts.RemoveAt(index);
        }
        float reactionDuration = LobbyDefenseView.ImpactEnd - LobbyDefenseView.ImpactTime;
        for (int index = _raiders.Count - 1; index >= 0; index--)
        {
            RaiderActor actor = _raiders[index];
            float reaction = Mathf.Clamp01((now - actor.RecoilAt) / reactionDuration);
            if (!actor.Seen && actor.Pending == 0 && reaction >= 1f)
            {
                _actorsById.Remove(actor.Monster.Id);
                actor.Root.gameObject.SetActive(false);
                _raiders.RemoveAt(index);
                _spareRaiders.Push(actor);
                continue;
            }
            float walk = 0f;
            Vector2 body = actor.Falling ? actor.HitPosition : WalkingPosition(actor, out walk);
            float facing = actor.FacesLeft ? -1f : 1f;
            float recoil = Mathf.Sin(Mathf.PI * reaction);
            float fall = actor.Falling ? reaction : 0f;
            body.x -= facing * recoil * 4f;
            body.y += Mathf.Abs(walk) * 3.2f - fall * 5f;
            actor.Root.anchoredPosition = body;
            RectTransform art = actor.Body.rectTransform;
            float span = actor.Companion ? 0.80f : 1f;
            art.localScale = new Vector3(facing * span * (1f - Mathf.Abs(walk) * 0.045f), span * (1f + Mathf.Abs(walk) * 0.06f), 1f);
            art.localEulerAngles = new Vector3(0f, 0f, facing * (walk * 5f + fall * 40f - recoil * 6f));
            bool stunned = actor.Monster.NextStepFrame > _field.CurrentFrame + _field.StepFrames;
            Color tint = stunned ? new Color32(194, 163, 255, 255) : Color.white;
            tint = Color.Lerp(tint, new Color32(255, 128, 91, 255), recoil);
            tint.a = 1f - fall;
            actor.Body.color = tint;
            bool showBar = actor.VisibleHealth > 0 && actor.VisibleHealth < _field.ScoutHealth && !actor.Companion;
            actor.Bar.gameObject.SetActive(showBar);
            if (showBar)
            {
                actor.Fill.anchorMax = new Vector2((float)actor.VisibleHealth / _field.ScoutHealth, 1f);
            }
        }
    }

    /// <summary><paramref name="actor"/>가 실제로 지난 두 칸의 보간 위치와 걸음의 흔들림 <paramref name="walk"/>를 구한다.</summary>
    private Vector2 WalkingPosition(RaiderActor actor, out float walk)
    {
        BattleSummonField.Monster monster = actor.Monster;
        Vector2 end = ScoutCenter(monster.Cell);
        if (actor.Companion)
        {
            end += new Vector2(-CellSize * 0.25f, CellSize * 0.19f);
        }
        Vector2 delta = CellCenter(monster.Cell) - CellCenter(monster.PreviousCell);
        walk = 0f;
        // 출구를 통과해 입구로 복귀할 때는 전장을 가로질러 걷지 않는다.
        if (delta.sqrMagnitude < 1f || delta.sqrMagnitude > CellSize * CellSize * 1.01f)
        {
            return end;
        }
        if (delta.x != 0f)
        {
            actor.FacesLeft = delta.x < 0f;
        }
        if (monster.NextStepFrame > monster.EnteredFrame + _field.StepFrames)
        {
            return end;
        }
        float duration = 0.85f * _field.StepFrames;
        float ticks = _field.CurrentFrame - monster.EnteredFrame;
        float t = Mathf.Clamp01(ticks / duration);
        walk = Mathf.Sin(t * 4f * Mathf.PI);
        return end - delta * (1f - t);
    }

    /// <summary>로비에 쓰는 정찰병 원화와 같은 크기의 몸체, 피격 체력 바와 무리 숫자를 한 번 만들어 재사용한다.</summary>
    private RaiderActor CreateRaider()
    {
        RectTransform root = Centered("정찰병", _map, Vector2.zero, Vector2.zero);
        RectTransform rect = Centered("몸체", root, Vector2.zero, Vector2.one * CellSize * 1.64f);
        RawImage body = rect.gameObject.AddComponent<RawImage>();
        body.texture = _raiderSheet;
        body.uvRect = new Rect(0f, 0.5f, 1f / 3f, 0.5f);
        body.raycastTarget = false;
        RectTransform bar = Centered("체력", root, new Vector2(0f, -CellSize * 0.73f), new Vector2(30f, 4f));
        Image track = bar.gameObject.AddComponent<Image>();
        track.color = new Color32(18, 65, 67, 255);
        track.raycastTarget = false;
        RectTransform fill = Rect("남은 체력", bar, Vector2.zero, Vector2.zero);
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        Image health = fill.gameObject.AddComponent<Image>();
        health.color = new Color32(124, 242, 155, 255);
        health.raycastTarget = false;
        RectTransform badge = Centered("무리", root, new Vector2(CellSize * 0.25f, -CellSize * 0.50f), new Vector2(23f, 15f));
        Image background = badge.gameObject.AddComponent<Image>();
        background.color = new Color32(72, 42, 35, 244);
        background.raycastTarget = false;
        TextMeshProUGUI number = Text(Rect("마릿수", badge, Vector2.zero, badge.sizeDelta), _label, 15f);
        number.fontSizeMin = 8f;
        number.alignment = TextAlignmentOptions.Center;
        return new RaiderActor { Root = root, Body = body, Number = number, Badge = badge, Bar = bar, Fill = fill };
    }

    /// <summary><paramref name="cell"/> 통로에서 캐릭터와 겹치지 않는 옆줄에 <paramref name="title"/>과 <paramref name="color"/>의 표지를 붙인다.</summary>
    private RectTransform Gate(int cell, string title, Color color)
    {
        Vector2 position = CellCenter(cell);
        position.y += cell < _field.Defense.Width ? -CellSize * 0.71f : CellSize * 0.71f;
        RectTransform rect = Centered(title, _map, position, new Vector2(39f, 19f));
        Image background = rect.gameObject.AddComponent<Image>();
        LagoonUI.Surface(background, color);
        background.raycastTarget = false;
        TextMeshProUGUI label = Text(Rect("이름", rect, Vector2.zero, rect.sizeDelta), _label, 13f);
        label.text = title;
        label.alignment = TextAlignmentOptions.Center;
        return rect;
    }

    /// <summary><paramref name="rect"/>에 <paramref name="template"/>의 폰트로 <paramref name="size"/> 크기의 전장 글자를 추가한다.</summary>
    private static TextMeshProUGUI Text(RectTransform rect, TMP_Text template, float size)
    {
        TextMeshProUGUI text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.font = template.font;
        text.fontSharedMaterial = template.fontSharedMaterial;
        text.raycastTarget = false;
        text.enableAutoSizing = true;
        text.fontSizeMin = size * 0.75f;
        text.fontSizeMax = size;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.color = Color.white;
        return text;
    }

    /// <summary>전장의 UI와 그 아래 생성한 배치 배우를 정리한다.</summary>
    internal void Dispose()
    {
        if (_root != null)
        {
            Object.Destroy(_root.gameObject);
        }
    }

    /// <summary><paramref name="cell"/>의 중심 위치를 고정 셀 크기의 전장 좌표로 변환한다.</summary>
    private Vector2 CellCenter(int cell) => new Vector2((cell % _field.Defense.Width + 0.5f) * CellSize, -(cell / _field.Defense.Width + 0.5f) * CellSize);

    /// <summary><paramref name="cell"/>의 발 위치에 맞춰 화면 아래쪽 배우를 앞에 그리는 부모를 고른다.</summary>
    private RectTransform ActorRow(int cell) => _actorRows[cell / _field.Defense.Width];

    /// <summary><paramref name="parent"/>의 왼쪽 위 기준 <paramref name="position"/>에 중심이 오는 <paramref name="name"/>을 <paramref name="size"/>로 만든다.</summary>
    private static RectTransform Centered(string name, Transform parent, Vector2 position, Vector2 size)
    {
        RectTransform rect = Rect(name, parent, position, size);
        rect.pivot = new Vector2(0.5f, 0.5f);
        return rect;
    }

    /// <summary><paramref name="parent"/> 왼쪽 위에 <paramref name="name"/> 영역을 <paramref name="position"/>과 <paramref name="size"/>로 만든다.</summary>
    private static RectTransform Rect(string name, Transform parent, Vector2 position, Vector2 size)
    {
        GameObject item = new GameObject(name, typeof(RectTransform));
        item.layer = parent.gameObject.layer;
        RectTransform rect = (RectTransform)item.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }
}


/// <summary>로비 흙 아틀라스로 정찰병의 길과 배치 카드 발밑을 초지에 부드럽게 섞어 그린다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class BattleRouteGraphic : MaskableGraphic
{
    private readonly List<Vector2> _centers = new List<Vector2>();
    private BattleDefenseSnapshot _defense;
    private Texture2D _terrain;
    public override Texture mainTexture => _terrain != null ? _terrain : base.mainTexture;

    /// <summary><paramref name="points"/>의 꺾인 모서리를 둥글게 잇고 <paramref name="defense"/>의 카드 위치와 흙 무늬를 준비한다.</summary>
    internal void SetPath(List<Vector2> points, BattleDefenseSnapshot defense)
    {
        _defense = defense;
        _terrain = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTerrain");
        _centers.Clear();
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 center = points[i];
            if (i == 0 || i == points.Count - 1)
            {
                _centers.Add(center);
                continue;
            }
            Vector2 incoming = (center - points[i - 1]).normalized;
            Vector2 outgoing = (points[i + 1] - center).normalized;
            if (incoming == outgoing)
            {
                _centers.Add(center);
                continue;
            }
            Vector2 start = center - incoming * 12f;
            Vector2 end = center + outgoing * 12f;
            for (int step = 0; step <= 4; step++)
            {
                float t = step * 0.25f;
                _centers.Add(Vector2.Lerp(Vector2.Lerp(start, center, t), Vector2.Lerp(center, end, t), t));
            }
        }
        SetVerticesDirty();
    }

    /// <summary><paramref name="mesh"/>에 가장자리가 잔디로 번지는 흙길과 캐릭터 발밑 흙을 같은 텍스처로 그린다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (_defense == null)
        {
            return;
        }
        for (int i = 0; i < _centers.Count; i++)
        {
            Vector2 from = _centers[Mathf.Max(0, i - 1)];
            Vector2 to = _centers[Mathf.Min(i + 1, _centers.Count - 1)];
            Vector2 normal = Vector2.Perpendicular((to - from).normalized);
            Vector2 center = _centers[i];
            float width = 13f + Mathf.Sin(center.x * 0.037f + center.y * 0.053f);
            int row = mesh.currentVertCount;
            AddGroundVertex(mesh, center - normal * (width + 4f), 0);
            AddGroundVertex(mesh, center - normal * (width - 3f), 118);
            AddGroundVertex(mesh, center, 165);
            AddGroundVertex(mesh, center + normal * (width - 3f), 118);
            AddGroundVertex(mesh, center + normal * (width + 4f), 0);
            if (i > 0)
            {
                for (int across = 0; across < 4; across++)
                {
                    int index = row + across;
                    mesh.AddTriangle(index - 5, index, index - 4);
                    mesh.AddTriangle(index - 4, index, index + 1);
                }
            }
        }
        float cell = rectTransform.rect.width / _defense.Width;
        foreach (BattleDefenseSnapshot.PlacedCard card in _defense.Cards)
        {
            Vector2 center = new Vector2((card.Cell % _defense.Width + 0.5f) * cell, -(card.Cell / _defense.Width + 0.5f) * cell);
            AddFooting(mesh, center, cell);
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="point"/>에 연속적인 흙 UV와 가장자리 <paramref name="opacity"/>를 기록한다.</summary>
    private static void AddGroundVertex(VertexHelper mesh, Vector2 point, byte opacity)
    {
        // 흙은 아틀라스 오른쪽 절반이다. 지면 좌표로 타일을 왕복 샘플링하면 구간이 바뀌는 곳에도 이음매가 생기지 않는다.
        float u = 0.53f + 0.44f * Mathf.PingPong(point.x / 115f, 1f);
        float v = 0.05f + 0.90f * Mathf.PingPong(-point.y / 115f, 1f);
        mesh.AddVert(point, new Color32(255, 249, 225, opacity), new Vector2(u, v));
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="center"/> 발밑의 흙을 <paramref name="cell"/>에 비례하는 타원으로 그린다.</summary>
    private static void AddFooting(VertexHelper mesh, Vector2 center, float cell)
    {
        const int sides = 18;
        int first = mesh.currentVertCount;
        AddGroundVertex(mesh, center, 200);
        for (int i = 0; i < sides; i++)
        {
            float angle = 2f * Mathf.PI * i / sides;
            Vector2 edge = new Vector2(Mathf.Cos(angle) * cell * 0.62f, Mathf.Sin(angle) * cell * 0.25f);
            AddGroundVertex(mesh, center + edge * 0.73f, 150);
            AddGroundVertex(mesh, center + edge, 0);
        }
        for (int i = 0; i < sides; i++)
        {
            int spoke = first + 1 + i * 2;
            int next = first + 1 + ((i + 1) % sides) * 2;
            mesh.AddTriangle(first, next, spoke);
            mesh.AddTriangle(spoke, next, spoke + 1);
            mesh.AddTriangle(spoke + 1, next, next + 1);
        }
    }
}


/// <summary>로비 아틀라스의 화살·마법탄과 착탄 섬광, 트랩 보석에서 번지는 전격을 재생한다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class BattleHitGraphic : MaskableGraphic
{
    private Vector2 _source;
    private bool _arrow;
    private float _start;
    private float _trapProgress;
    internal BattleSummonField.CombatHit Hit { get; private set; }
    internal RawImage Projectile { get; set; }
    internal int CardCell { get; private set; } = -1;

    /// <summary><paramref name="cardCell"/>의 <paramref name="source"/> 지점에서 <paramref name="hit"/>에 해당하는 연출을 <paramref name="now"/>부터 시작한다.
    /// <paramref name="arrow"/>는 원거리 카드가 화살을 쓰는지 결정한다.</summary>
    internal void Show(int cardCell, Vector2 source, bool arrow, BattleSummonField.CombatHit hit, float now)
    {
        CardCell = cardCell;
        _source = source;
        _arrow = arrow;
        Hit = hit;
        _start = now;
        _trapProgress = 0f;
        Projectile.enabled = false;
        SetVerticesDirty();
    }

    /// <summary><paramref name="now"/>에 맞춰 실제 <paramref name="target"/>을 향해 탄을 날리거나 트랩을 발동하고 재생이 남았는지 반환한다.</summary>
    internal bool Refresh(Vector2 target, float now)
    {
        float elapsed = now - _start;
        if (Hit.IsTrap)
        {
            _trapProgress = Mathf.Clamp01(elapsed / 0.48f);
            SetVerticesDirty();
            return _trapProgress < 1f;
        }
        LobbyDefenseView.RenderProjectile(Projectile, _source, target, _arrow, elapsed, 38f);
        return elapsed < LobbyDefenseView.ImpactEnd;
    }

    /// <summary><paramref name="mesh"/>에 트랩 보석을 둘러싼 파동과 짧게 솟는 섬광을 그린다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (!Hit.HasHit || !Hit.IsTrap)
        {
            return;
        }
        float fade = 1f - _trapProgress;
        float radius = Mathf.Lerp(9f, 28f, 1f - fade * fade);
        Color32 violet = new Color(0.53f, 0.24f, 0.88f, fade);
        Color32 mint = new Color(0.64f, 1f, 0.93f, fade);
        Vector2 previous = _source + Vector2.right * radius;
        for (int side = 1; side <= 16; side++)
        {
            float angle = side * Mathf.PI / 8f;
            Vector2 next = _source + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle) * 0.52f) * radius;
            Stroke(mesh, previous, next, 3.2f * fade, violet);
            Stroke(mesh, previous, next, 1.4f * fade, mint);
            previous = next;
        }
        for (int side = -1; side <= 1; side += 2)
        {
            Vector2 basePoint = _source + Vector2.right * (side * radius * 0.44f);
            Vector2 bend = basePoint + new Vector2(side * 4f, 9f * fade);
            Vector2 notch = bend + Vector2.left * (side * 6f);
            Vector2 tip = notch + new Vector2(side * 5f, 12f * fade);
            Stroke(mesh, basePoint, bend, 2.4f, mint);
            Stroke(mesh, bend, notch, 2.4f, mint);
            Stroke(mesh, notch, tip, 2.4f, mint);
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="start"/>에서 <paramref name="end"/>까지 <paramref name="width"/> 두께로 <paramref name="tint"/> 색 선을 그린다.</summary>
    private static void Stroke(VertexHelper mesh, Vector2 start, Vector2 end, float width, Color32 tint)
    {
        Vector2 direction = (end - start).normalized;
        Vector2 offset = new Vector2(-direction.y, direction.x) * (width * 0.5f);
        int index = mesh.currentVertCount;
        mesh.AddVert(start + offset, tint, Vector2.zero);
        mesh.AddVert(end + offset, tint, Vector2.zero);
        mesh.AddVert(end - offset, tint, Vector2.zero);
        mesh.AddVert(start - offset, tint, Vector2.zero);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index, index + 2, index + 3);
    }
}
