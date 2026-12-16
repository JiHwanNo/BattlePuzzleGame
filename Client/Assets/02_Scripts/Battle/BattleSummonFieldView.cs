using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>대전 전장에 고정 배치와 실시간 방어 전투를 그린다.</summary>
internal sealed class BattleSummonFieldView : MonoBehaviour
{
    private const float CellSize = 36f;
    [SerializeField] private RawImage _ground;
    [SerializeField] private Image _shade;
    [SerializeField] private TextMeshProUGUI _label;
    [SerializeField] private RectTransform _map;
    [SerializeField] private BattleRouteGraphic _route;
    [SerializeField] private Image _entrance;
    [SerializeField] private Image _exit;
    [SerializeField] private TMP_Text _entranceLabel;
    [SerializeField] private TMP_Text _exitLabel;
    [SerializeField] private RectTransform _combatLayer;
    [SerializeField] private BattleRaiderView _raiderPrefab;
    [SerializeField] private BattleHitGraphic _hitPrefab;
    [SerializeField] private RawImage _defenderPrefab;
    [SerializeField] internal RectTransform PreviewHost;
    private BattleSummonField _field;
    private string _title;
    private RectTransform[] _actorRows;
    private Texture2D _raiderSheet;
    private int[] _displayedPerCell;
    private readonly Dictionary<int, BattleRaiderView> _actorsById = new Dictionary<int, BattleRaiderView>();
    private readonly List<BattleRaiderView> _raiders = new List<BattleRaiderView>();
    private readonly Stack<BattleRaiderView> _spareRaiders = new Stack<BattleRaiderView>();
    private readonly List<RaiderImpact> _pendingImpacts = new List<RaiderImpact>();
    private Defender[] _defenders;
    private ulong[] _shownHitTicks;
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

    /// <summary>탄착 시점에 반영할 정찰병의 체력과 피격 자세를 보관한다.</summary>
    private struct RaiderImpact
    {
        public BattleRaiderView Actor;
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

    /// <summary>프리팹에 <paramref name="template"/>의 글꼴과 <paramref name="field"/>에 확정된 배치를 연결한다.</summary>
    internal void Initialize(TMP_Text template, BattleSummonField field)
    {
        _field = field;
        _title = LocalizationManager.Text("battle.my_field");
        _ground.texture = AssetManager.Instance.LoadAsset<Texture2D>("LobbyBattleMeadow");
        LagoonUI.Surface(_shade, _shade.color);
        _label.font = template.font;
        _label.fontSharedMaterial = template.fontSharedMaterial;
        BattleDefenseSnapshot defense = field.Defense;
        _map.sizeDelta = new Vector2(defense.Width, defense.Height) * CellSize;
        // 원점은 왼쪽 위이고 모든 자식은 같은 배율로 그려져 화면 비율이 변해도 셀은 정사각형이다.
        int cellCount = defense.Width * defense.Height;
        _displayedPerCell = new int[cellCount];
        _shownHitTicks = new ulong[cellCount];
        _defenders = new Defender[cellCount];
        DrawRoute();
        BindGate(_entrance, _entranceLabel, defense.Entrance, "battle.entrance");
        BindGate(_exit, _exitLabel, defense.Exit, "battle.exit");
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
        _combatLayer.SetAsLastSibling();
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
        _route.SetPath(points, _field.Defense);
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
        Defender defender = new Defender { Cell = card.Cell, Center = position, Aim = (CellCenter(_field.Defense.Entrance) - CellCenter(card.Cell)).normalized };
        if (LobbyUnit.TryGetById(card.UnitKey, out LobbyUnit unit))
        {
            defender.Rabbit = unit.Visual == LobbyUnit.VisualStyle.RabbitAtlas;
            if (unit.PrefabPath != null)
            {
                LobbyUnitRig prefab = LobbyUnitRig.Load(unit.PrefabPath);
                if (prefab != null)
                {
                    RectTransform host = Centered("방어 카드 " + card.Cell, ActorRow(card.Cell), position, Vector2.one * CellSize);
                    LobbyUnitRig actor = Instantiate(prefab, host, false);
                    RectTransform rig = (RectTransform)actor.transform;
                    rig.anchorMin = rig.anchorMax = rig.pivot = new Vector2(0.5f, 0.5f);
                    rig.anchoredPosition = Vector2.zero;
                    rig.localScale = Vector3.one * (CellSize * 1.92f / rig.rect.width);
                    defender.Rig = actor.Animator;
                    defender.PlayRig("Idle_");
                    return defender;
                }
            }
        }

        RawImage art = Instantiate(_defenderPrefab, ActorRow(card.Cell), false);
        RectTransform root = art.rectTransform;
        root.anchoredPosition = position;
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
        Vector2 size = _ground.rectTransform.rect.size;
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
            _entrance.transform.localScale = Vector3.one * (1f + 0.18f * remaining);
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
        float header = Mathf.Min(_shade.rectTransform.rect.height + 18f, size.y * 0.25f);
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

        if (_ground.texture != null)
        {
            // 초지 원화의 위 20%는 숲과 성, 아래 16%는 수풀이다. 배우가 서는 구간을 그 사이의 잔디와 맞춘다.
            float fullWidthHeight = size.y / size.x * _ground.texture.width / _ground.texture.height;
            float sampleHeight = Mathf.Min(fullWidthHeight, Mathf.Min(0.8f, 0.64f * size.y / actorsHeight));
            float sampleWidth = sampleHeight / fullWidthHeight;
            float top = Mathf.Min(1f, 0.8f + sampleHeight * actorsTop / size.y);
            _ground.uvRect = new Rect((1f - sampleWidth) * 0.5f, Mathf.Max(0f, top - sampleHeight), sampleWidth, sampleHeight);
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
            flash = Instantiate(_hitPrefab, _combatLayer, false);
            flash.Projectile.texture = _raiderSheet;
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
        foreach (BattleRaiderView actor in _raiders)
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
                if (_actorsById.TryGetValue(monster.Id, out BattleRaiderView hidden))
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
            BattleRaiderView actor = GetRaider(monster);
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
    private BattleRaiderView GetRaider(BattleSummonField.Monster monster)
    {
        if (_actorsById.TryGetValue(monster.Id, out BattleRaiderView actor))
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
        BattleRaiderView actor = GetRaider(hit.Target);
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
        if (_actorsById.TryGetValue(hit.Target.Id, out BattleRaiderView actor))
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
            BattleRaiderView actor = impact.Actor;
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
            BattleRaiderView actor = _raiders[index];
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
    private Vector2 WalkingPosition(BattleRaiderView actor, out float walk)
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

    /// <summary>재사용할 정찰병에 전장의 공통 원화와 글꼴을 한 번 연결한다.</summary>
    private BattleRaiderView CreateRaider()
    {
        BattleRaiderView actor = Instantiate(_raiderPrefab, _map, false);
        actor.Body.texture = _raiderSheet;
        actor.Number.font = _label.font;
        actor.Number.fontSharedMaterial = _label.fontSharedMaterial;
        return actor;
    }

    /// <summary><paramref name="cell"/> 옆에 <paramref name="plate"/>를 맞추고 <paramref name="label"/>에 <paramref name="key"/> 번역을 적용한다.</summary>
    private void BindGate(Image plate, TMP_Text label, int cell, string key)
    {
        Vector2 position = CellCenter(cell);
        position.y += cell < _field.Defense.Width ? -CellSize * 0.71f : CellSize * 0.71f;
        plate.rectTransform.anchoredPosition = position;
        LagoonUI.Surface(plate, plate.color);
        label.font = _label.font;
        label.fontSharedMaterial = _label.fontSharedMaterial;
        label.text = LocalizationManager.Text(key);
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
