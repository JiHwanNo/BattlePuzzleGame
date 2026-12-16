using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;
using UnityEngine.UI;

/// <summary>배치 좌표를 숲 공터의 발밑 위치로 바꾸고, 모델에서 일어난 이동·사격·피격을 전장 위에서 재생한다.</summary>
internal sealed partial class LobbyDefenseView
{
    private const float ReleaseTime = 0.12f;
    internal const float ImpactTime = 0.48f;
    internal const float ImpactEnd = 0.78f;
    internal const float CellWidth = FieldWidth / (float)LobbyDefenseBoard.Width;
    [SerializeField] private RectTransform[] _rows = new RectTransform[LobbyDefenseBoard.Height];
    private readonly List<LobbyRaiderView> _raiderActors = new List<LobbyRaiderView>();
    private readonly List<Shot> _shots = new List<Shot>();
    [SerializeField] private RectTransform _effects;
    private RectTransform _stageHeader;
    [SerializeField] private RectTransform _floor;
    private readonly List<Image> _soil = new List<Image>();
    private readonly List<Image> _seals = new List<Image>();
    private readonly List<RechargeView> _badges = new List<RechargeView>();
    [SerializeField] private Image _rim;
    [SerializeField] private RectMask2D _fieldMask;
    [SerializeField] private ScrollRect _fieldScroll;
    private Texture2D _raiders;
    private int _shotCount;
    private const float NormalHeight = 510f;
    private const float NormalCenterY = 90f;
    private BattleSummonField _battle;
    private LobbyUnit[] _battleUnits;
    private readonly List<int> _battleTraps = new List<int>();
    private int[] _recharge;
    private ulong _nextIdle = ulong.MaxValue;
    private float BattleTime => (float)_battle.CurrentFrame / GameSpec.LogicFramesPerSecond;
    internal RectTransform Effects => _effects;
    internal Texture2D RaiderSheet => _raiders;

    /// <summary>두 전장에서 방향과 발사 시점, 마무리 동작을 같은 기준으로 읽는다.</summary>
    private struct AttackPose
    {
        internal int Id;
        internal Vector2 Aim;
        internal float Age;
        internal bool FinishingBlow;
    }

    /// <summary>로비 전장에 배틀의 고정 배치 <paramref name="field"/>만 연결하고 로비 조작과 진행을 차단한다.</summary>
    internal void BindBattle(BattleSummonField field)
    {
        enabled = false;
        _raycaster.enabled = false;
        _fieldVisibility.blocksRaycasts = false;
        _previewActor.gameObject.SetActive(false);
        _battle = field;
        BindFieldArt();
        _battleUnits = new LobbyUnit[_rows.Length * LobbyDefenseBoard.Width];
        _recharge = new int[_battleUnits.Length];
        foreach (BattleDefenseSnapshot.PlacedCard card in field.Defense.Cards)
        {
            LobbyUnit.TryGetById(card.UnitKey, out _battleUnits[card.Cell]);
            if (card.RechargeSeconds > 0)
            {
                _battleTraps.Add(card.Cell);
                _recharge[card.Cell] = field.RechargeSecondsLeft(card.Cell);
            }
        }
        SetBoardFrame(FieldWidth, NormalHeight, 1f, Vector2.zero);
        RefreshGround();
        RefreshUnitIcons();
    }

    /// <summary>로비의 일반 전장을 <paramref name="size"/>에 맞춰 균일하게 축소하고 <paramref name="header"/> 아래로 옮긴다.</summary>
    internal void FitBattle(Vector2 size, float header)
    {
        float scale = Mathf.Min(size.x / 800f, (size.y - header) / (NormalHeight + 124f));
        _world.transform.localScale = Vector3.one * scale;
        Vector2 center = Vector2.down * (header * 0.5f / scale - 12f);
        _fieldScroll.viewport.anchoredPosition = center;
        // 로비 전장 위아래의 울타리를 같은 높이로 남기고 바깥 원화는 배틀 마스크로 자른다.
        RectTransform background = _background.rectTransform;
        background.anchoredPosition = center - Vector2.up * NormalCenterY;
        float height = Mathf.Max(1422f, size.y / scale + 2f * Mathf.Abs(background.anchoredPosition.y));
        background.sizeDelta = new Vector2(size.x / scale, height);
        _background.SetVerticesDirty();
    }

    /// <summary>배틀의 <paramref name="combatChanged"/>와 대기 복귀 틱, 트랩 재충전 초가 바뀔 때만 배치를 다시 표시한다.</summary>
    internal void RefreshBattle(bool combatChanged)
    {
        bool changed = false;
        foreach (int cell in _battleTraps)
        {
            int remaining = _battle.RechargeSecondsLeft(cell);
            if (remaining != _recharge[cell])
            {
                _recharge[cell] = remaining;
                changed = true;
            }
        }
        if (changed)
        {
            RefreshGround();
        }
        if (combatChanged || _battle.CurrentFrame >= _nextIdle)
        {
            _nextIdle = ulong.MaxValue;
            RefreshUnitIcons();
        }
        else
        {
            AnimateUnits();
        }
    }

    /// <summary><paramref name="cell"/>의 마지막 공격 방향과 경과 시간을 각 전장의 논리 시계로 구한다.</summary>
    private AttackPose GetAttackPose(int cell)
    {
        if (_battle == null)
        {
            LobbyDefenseBoard.UnitContact contact = _session.ContactAt(cell);
            return new AttackPose
            {
                Aim = new Vector2(contact.ColumnDelta, -contact.RowDelta),
                Age = contact.Second > 0 && contact.Second == _session.Seconds ? _elapsed : 1f,
                Id = contact.Second,
                FinishingBlow = contact.FinishingBlow
            };
        }
        BattleSummonField.CombatHit hit = _battle.LastHits[cell];
        if (!hit.HasHit)
        {
            return new AttackPose { Age = 1f };
        }
        ulong idle = hit.Frame + GameSpec.LogicFramesPerSecond;
        if (idle > _battle.CurrentFrame && idle < _nextIdle)
        {
            _nextIdle = idle;
        }
        int width = LobbyDefenseBoard.Width;
        return new AttackPose
        {
            Aim = new Vector2(hit.TargetCell % width - cell % width, cell / width - hit.TargetCell / width),
            Age = (float)(_battle.CurrentFrame - hit.Frame) / GameSpec.LogicFramesPerSecond,
            Id = (int)hit.Frame,
            FinishingBlow = hit.Defeated
        };
    }

    /// <summary><paramref name="cell"/>의 사수가 로비 토끼의 화살을 쓰는지 판정한다.</summary>
    internal bool FiresArrow(int cell) => _battleUnits[cell] != null && _battleUnits[cell].Visual == LobbyUnit.VisualStyle.RabbitAtlas;

    /// <summary>트랩이 놓인 <paramref name="cell"/>의 바닥 중심을 반환한다.</summary>
    internal Vector2 CellPosition(int cell) => CellCenter(cell, CellWidth);

    /// <summary>배틀의 <paramref name="cell"/>을 이동·사격·트랩에 맞는 <paramref name="defender"/> 발높이로 변환한다.</summary>
    internal Vector2 BattlePosition(int cell, bool defender = false) => ActorCenter(cell, CellWidth, defender);

    /// <summary><paramref name="cell"/>의 발밑을 기준으로 행별 표시 순서를 결정한다.</summary>
    internal RectTransform ActorRow(int cell) => _rows[cell / LobbyDefenseBoard.Width];

    /// <summary><paramref name="parent"/> 아래에 로비와 배틀이 공유하는 몬스터 프리팹을 연결한다.</summary>
    internal LobbyRaiderView CreateRaider(Transform parent)
    {
        LobbyRaiderView actor = Instantiate(_raiderPrefab, parent, false);
        actor.Initialize(_raiders);
        return actor;
    }

    /// <summary>이번 논리 초에 실제로 발사된 투사체와 목표를 보관한다.</summary>
    private sealed class Shot
    {
        public RawImage Image;
        public int From;
        public LobbyDefenseBoard.Monster Target;
        public bool Arrow;
    }

    /// <summary>캔버스 중심 기준의 <paramref name="bounds"/>에 스테이지 제목과 배치 전장을 맞춘다.</summary>
    internal void SetPlacementBounds(Rect bounds)
    {
        _placementBounds = bounds;
        FitTab();
        if (_placing)
        {
            Refresh();
        }
        else
        {
            FitBattlefield();
        }
    }

    /// <summary>배치 시 열 개 행을 남은 높이에 맞추고, 화면 너비를 넘는 열은 가로로 스크롤한다.</summary>
    private void FitBattlefield()
    {
        const float headerSpace = 136f;
        float height = _placing ? FieldHeight : NormalHeight;
        float visibleWidth = FieldWidth;
        float scale = 1f;
        Vector2 center = new Vector2(0f, NormalCenterY);
        Vector2 headerCenter = new Vector2(0f, 410f);
        float headerScale = 1f;
        if (!_placing && _placementBounds.width > 0f)
        {
            float tabScale = _mainTab.localScale.x;
            headerScale = Mathf.Min(_placementBounds.width / FieldWidth, tabScale) / tabScale;
            // 스테이지 패널의 왼쪽 끝은 전장 축소와 관계없이 화면 가장자리에 붙인다.
            headerCenter = new Vector2(400f * headerScale - _canvasSize.x * .5f / tabScale,
                _placementBounds.yMax / tabScale - 65f * headerScale);
        }
        if (_placing && _placementBounds.width > 0f && _placementBounds.height > 0f)
        {
            float tabScale = _mainTab.localScale.x;
            float titleScale = Mathf.Min(_placementBounds.width / FieldWidth, _placementBounds.height / (FieldHeight + headerSpace));
            float titleHeight = headerSpace * titleScale;
            // 제목은 화면에 고정하고 전장의 두 축에 같은 배율을 적용해 셀을 정사각형으로 유지한다.
            float gridScale = (_placementBounds.height - titleHeight) / FieldHeight;
            visibleWidth = Mathf.Min(FieldWidth, _placementBounds.width / gridScale);
            scale = gridScale / tabScale;
            center = (_placementBounds.center - Vector2.up * (titleHeight * .5f)) / tabScale;
            headerScale = titleScale / tabScale;
            headerCenter = new Vector2(_placementBounds.center.x, _placementBounds.yMax - titleHeight * .5f) / tabScale;
        }
        SetBoardFrame(visibleWidth, height, scale, center);
        _stageHeader.localScale = Vector3.one * headerScale;
        _stageHeader.anchoredPosition = headerCenter;
    }

    /// <summary>전장 너비 <paramref name="visibleWidth"/>와 높이 <paramref name="height"/>에 맞춰 표시 영역의
    /// <paramref name="scale"/>과 중심 <paramref name="center"/>을 적용한다.</summary>
    private void SetBoardFrame(float visibleWidth, float height, float scale, Vector2 center)
    {
        RectTransform viewport = _fieldScroll.viewport;
        viewport.sizeDelta = new Vector2(visibleWidth, height);
        viewport.localScale = Vector3.one * scale;
        viewport.anchoredPosition = center;
        rectTransform.sizeDelta = new Vector2(FieldWidth, height);
        // 카드 선택과 전투 갱신 중에는 현재 열을 유지하고, 화면이 넓어질 때만 끝 위치를 당긴다.
        float halfWidth = FieldWidth * .5f;
        float boardX = Mathf.Clamp(rectTransform.anchoredPosition.x, visibleWidth - halfWidth, halfWidth);
        rectTransform.anchoredPosition = new Vector2(boardX, 0f);
        _actorsRoot.sizeDelta = rectTransform.sizeDelta;
        _fieldMask.enabled = _placing;
        _fieldScroll.enabled = _placing;
        _rim.rectTransform.sizeDelta = viewport.sizeDelta + Vector2.one * 10f;
        _rim.rectTransform.localScale = viewport.localScale;
        _rim.rectTransform.anchoredPosition = center;
        _rim.enabled = _placing;
        _background.SetPlacementMode(_placing);
    }

    /// <summary>전장이 <paramref name="position"/>으로 스크롤되면 이동 전의 셀 미리보기를 지운다.</summary>
    private void OnFieldScrolled(Vector2 position)
    {
        if (_placing)
        {
            PreviewCell(-1);
        }
    }

    /// <summary><paramref name="cell"/> 바닥에서 <paramref name="size"/>를 기준으로 캐릭터 몸통 중심을 구한다.</summary>
    private Vector2 ActorCenter(int cell, float size, bool defender = false)
    {
        // 일반 전장에서는 수비 유닛의 발이 흙 타일 중앙에 오도록 큰 초상의 기준점을 올린다.
        float lift = defender ? .76f : .43f;
        return CellCenter(cell, size) + Vector2.up * (_placing ? 0f : size * lift);
    }

    /// <summary><paramref name="monster"/>의 직전 칸과 현재 칸 사이에서 보이는 몸통 위치를 구한다.</summary>
    private Vector2 RaiderPosition(LobbyDefenseBoard.Monster monster)
    {
        Vector2 end = ActorCenter(monster.Cell, CellWidth);
        if (monster.PreviousCell == monster.Cell)
        {
            return end;
        }
        Vector2 start = ActorCenter(monster.PreviousCell, CellWidth);
        return Vector2.Lerp(start, end, Mathf.Clamp01(_elapsed / 0.85f));
    }

    /// <summary><paramref name="size"/> 크기의 셀에 생존·처치된 적과 현재 교전의 투사체만 연결한다.</summary>
    private void RefreshCombatActors(float size)
    {
        foreach (LobbyRaiderView actor in _raiderActors)
        {
            actor.Seen = false;
        }
        foreach (LobbyDefenseBoard.Monster monster in _session.Monsters)
        {
            if (!monster.Ghost)
            {
                BindRaider(monster, size);
            }
        }
        foreach (LobbyDefenseBoard.Monster defeated in _session.Defeated)
        {
            BindRaider(defeated, size);
        }
        foreach (LobbyRaiderView actor in _raiderActors)
        {
            if (!actor.Seen)
            {
                actor.Monster = null;
                actor.Root.gameObject.SetActive(false);
            }
        }
        _shotCount = 0;
        for (int cell = 0; cell < LobbyDefenseBoard.Width * LobbyDefenseBoard.Height; cell++)
        {
            LobbyCard card = _session.CardAt(cell);
            if (card == null || card.Unit.Role != LobbyDefenseBoard.Piece.Archer)
            {
                continue;
            }
            LobbyDefenseBoard.UnitContact hit = _session.ContactAt(card.Cell);
            if (hit.Target == null || hit.Second != _session.Seconds)
            {
                continue;
            }
            if (_shotCount == _shots.Count)
            {
                RawImage image = MakeIcon(_effects, size);
                image.name = "Projectile";
                image.texture = _raiders;
                _shots.Add(new Shot { Image = image });
            }
            Shot shot = _shots[_shotCount++];
            shot.From = card.Cell;
            shot.Target = hit.Target;
            shot.Arrow = card.Unit.Visual == LobbyUnit.VisualStyle.RabbitAtlas;
        }
        for (int i = _shotCount; i < _shots.Count; i++)
        {
            _shots[i].Image.enabled = false;
        }
    }

    /// <summary><paramref name="monster"/>의 기존 배우를 찾아 연결하고 <paramref name="size"/>와 배치 모드에 맞춰 그린다.</summary>
    private void BindRaider(LobbyDefenseBoard.Monster monster, float size)
    {
        LobbyRaiderView actor = null;
        foreach (LobbyRaiderView slot in _raiderActors)
        {
            if (slot.Monster == monster)
            {
                actor = slot;
                break;
            }
            if (slot.Monster == null)
            {
                actor = slot;
            }
        }
        if (actor == null)
        {
            actor = CreateRaider(_actorsRoot);
            _raiderActors.Add(actor);
        }
        if (actor.Monster != monster)
        {
            actor.FacesLeft = false;
        }
        actor.Monster = monster;
        actor.Seen = true;
        int dx = monster.FacingCell % LobbyDefenseBoard.Width - monster.PreviousCell % LobbyDefenseBoard.Width;
        if (dx != 0)
        {
            actor.FacesLeft = dx < 0;
        }
        actor.Root.SetParent(_rows[monster.Cell / LobbyDefenseBoard.Width], false);
        actor.SetAppearance(AtlasRegion((int)monster.Kind, true), size, _placing, monster.Stun > 0);
    }

    /// <summary>배틀 <paramref name="actor"/>도 로비 정찰병의 원화와 <paramref name="stunned"/> 상태를 공유한다.</summary>
    internal static void BindScout(LobbyRaiderView actor, bool stunned) =>
        actor.SetAppearance(AtlasRegion((int)LobbyDefenseBoard.EnemyKind.Scout, true), CellWidth, false, stunned);

    /// <summary><paramref name="index"/>번째 적 또는 효과의 행 <paramref name="upper"/>를 아틀라스 UV로 반환한다.</summary>
    private static Rect AtlasRegion(int index, bool upper) => new Rect(index / 3f, upper ? 0.5f : 0f, 1f / 3f, 0.5f);

    /// <summary>각 적의 걸음과 실제 피격 시점, 사수의 발사와 착탄을 같은 논리 초 안에서 보간한다.</summary>
    private void AnimateCombat()
    {
        foreach (LobbyRaiderView actor in _raiderActors)
        {
            if (actor.Monster != null)
            {
                AnimateRaider(actor);
            }
        }
        for (int i = 0; i < _shotCount; i++)
        {
            AnimateShot(_shots[i]);
        }
    }

    /// <summary><paramref name="actor"/>가 이동·공격·마비·처치 상태에 맞게 걸음, 반동, 체력을 표시한다.</summary>
    private void AnimateRaider(LobbyRaiderView actor)
    {
        LobbyDefenseBoard.Monster monster = actor.Monster;
        bool dead = monster.Health <= 0;
        bool visible = !dead || _elapsed < ImpactEnd;
        actor.Root.gameObject.SetActive(visible);
        if (!visible)
        {
            return;
        }
        bool hit = monster.HitSecond > 0 && monster.HitSecond == _session.Seconds;
        float impact = Mathf.InverseLerp(ImpactTime, ImpactEnd, _elapsed);
        float recoil = hit ? Mathf.Sin(impact * Mathf.PI) : 0f;
        float fade = dead ? 1f - impact : 1f;
        float walk = _elapsed < 0.85f && monster.Cell != monster.PreviousCell ? Mathf.Sin(_elapsed / 0.85f * 4f * Mathf.PI) : 0f;
        float strike = monster.StrikeSecond == _session.Seconds ? Mathf.Sin(Mathf.Clamp01(_elapsed / 0.45f) * Mathf.PI) : 0f;
        actor.Move(RaiderPosition(monster), walk, recoil, fade, strike);
        int health = hit && _elapsed < ImpactTime ? monster.HealthBeforeHit : monster.Health;
        actor.SetHealth(health, monster.MaxHealth, !_placing);
    }

    /// <summary><paramref name="shot"/>의 화살 또는 마법탄을 사수에서 움직이는 실제 표적으로 보내고 착탄을 표시한다.</summary>
    private void AnimateShot(Shot shot)
    {
        Vector2 from = ActorCenter(shot.From, CellWidth, defender: true);
        Vector2 to = RaiderPosition(shot.Target);
        RenderProjectile(shot.Image, from, to, shot.Arrow, _elapsed, _placing ? 24f : 38f);
    }

    /// <summary><paramref name="image"/>의 습격대 아틀라스에서 <paramref name="arrow"/>에 맞는 탄을 <paramref name="from"/>에서 <paramref name="to"/>로 날린다.
    /// <paramref name="elapsed"/>가 착탄 시점에 닿으면 <paramref name="size"/> 기준으로 불꽃을 키우며 지운다.</summary>
    internal static void RenderProjectile(RawImage image, Vector2 from, Vector2 to, bool arrow, float elapsed, float size)
    {
        image.enabled = elapsed >= ReleaseTime && elapsed < ImpactEnd && image.texture != null;
        if (!image.enabled)
        {
            return;
        }
        RectTransform rect = image.rectTransform;
        if (elapsed < ImpactTime)
        {
            float t = Mathf.InverseLerp(ReleaseTime, ImpactTime, elapsed);
            Vector2 aim = to - from;
            image.uvRect = AtlasRegion(arrow ? 0 : 1, false);
            image.color = Color.white;
            rect.anchoredPosition = Vector2.Lerp(from, to, 0.2f + 0.8f * t);
            rect.localEulerAngles = new Vector3(0f, 0f, Mathf.Atan2(aim.y, aim.x) * Mathf.Rad2Deg);
            rect.sizeDelta = Vector2.one * size;
            return;
        }
        float f = Mathf.InverseLerp(ImpactTime, ImpactEnd, elapsed);
        image.uvRect = AtlasRegion(2, false);
        image.color = new Color(1f, 1f, 1f, 1f - f);
        rect.anchoredPosition = to;
        rect.localEulerAngles = new Vector3(0f, 0f, 24f * f);
        rect.sizeDelta = Vector2.one * size * (0.65f + 0.95f * f);
    }

    /// <summary>실제 점유 칸에만 흙이 남고, 트랩은 재충전 중에 흐려진다. 배치 격자는 기존 흙 타일을 쓴다.</summary>
    private void RefreshGround()
    {
        int soil = 0;
        int seals = 0;
        int timers = 0;
        Vector2 tile = Vector2.one * CellWidth;
        for (int cell = 0; cell < LobbyDefenseBoard.Width * LobbyDefenseBoard.Height; cell++)
        {
            bool occupied = _battle == null ? _session.HasUnit(cell) : _battleUnits[cell] != null;
            if (!occupied)
            {
                continue;
            }
            Vector2 center = CellCenter(cell, CellWidth);
            if (!_placing)
            {
                GroundImage(_soil, soil++, _groundPrefab, center, tile);
            }
            LobbyDefenseBoard.Piece role = _battle == null ? _session.PieceAt(cell) : _battleUnits[cell].Role;
            if (role == LobbyDefenseBoard.Piece.Trap)
            {
                Image seal = GroundImage(_seals, seals++, _sealPrefab, center, tile);
                bool ready = _battle == null ? _session.IsCharged(cell) : _recharge[cell] == 0;
                seal.color = ready ? Color.white : new Color32(150, 136, 172, 142);
                if (!ready)
                {
                    int seconds = _battle == null ? _session.CardAt(cell).ReadyAt - _session.Seconds : _recharge[cell];
                    ShowRecharge(timers++, center, seconds);
                }
            }
        }
        for (int i = soil; i < _soil.Count; i++)
        {
            _soil[i].enabled = false;
        }
        for (int i = seals; i < _seals.Count; i++)
        {
            _seals[i].enabled = false;
        }
        for (int i = timers; i < _badges.Count; i++)
        {
            _badges[i].gameObject.SetActive(false);
        }
    }

    /// <summary><paramref name="index"/>번 배지에 <paramref name="center"/> 위치 트랩의 남은 <paramref name="seconds"/>초를 표시한다.</summary>
    private void ShowRecharge(int index, Vector2 center, int seconds)
    {
        if (index == _badges.Count)
        {
            RechargeView badge = Instantiate(_rechargePrefab, _effects);
            LagoonUI.Surface(badge.Background, badge.Background.color);
            _badges.Add(badge);
        }
        RectTransform plate = _badges[index].Background.rectTransform;
        plate.gameObject.SetActive(true);
        plate.anchoredPosition = center + Vector2.down * (_placing ? 9f : 14f);
        _badges[index].Label.text = LocalizationManager.Text("defense.recharge", seconds);
    }

    /// <summary><paramref name="pool"/>의 <paramref name="index"/>번 <paramref name="art"/> 타일을 <paramref name="center"/>에 <paramref name="size"/> 크기로 맞춘다.</summary>
    private Image GroundImage(List<Image> pool, int index, Image art, Vector2 center, Vector2 size)
    {
        if (index == pool.Count)
        {
            pool.Add(Instantiate(art, _floor));
        }
        Image image = pool[index];
        image.enabled = true;
        image.rectTransform.anchoredPosition = center;
        image.rectTransform.sizeDelta = size;
        return image;
    }

    /// <summary><paramref name="mesh"/>에 몬스터가 출현하는 칸을 표시하고 후보 카드의 <paramref name="area"/>가 닿으면 금색으로 강조한다.</summary>
    private void DrawSpawnCells(VertexHelper mesh, Puzzle.Core.AttackArea area)
    {
        Rect board = rectTransform.rect;
        float cellWidth = board.width / LobbyDefenseBoard.Width;
        float edge = board.xMin + cellWidth * LobbyDefenseBoard.SpawnColumnCount;
        DrawRect(mesh, Rect.MinMaxRect(board.xMin, board.yMin, edge, board.yMax), new Color32(40, 146, 109, 95));
        DrawRect(mesh, Rect.MinMaxRect(edge - cellWidth * 0.045f, board.yMin, edge, board.yMax), DeepTeal);
        Rect white = new Rect(0.01f, 0.02f, 0f, 0f);
        bool showRange = !area.IsEmpty && _previewLength != LobbyDefenseBoard.InvalidPlacement;
        for (int row = 0; row < LobbyDefenseBoard.Height; row++)
        {
            int first = row * LobbyDefenseBoard.Width;
            int last = first + LobbyDefenseBoard.SpawnColumnCount - 1;
            if (showRange)
            {
                for (int cell = first; cell <= last; cell++)
                {
                    if (LobbyDefenseBoard.InArea(area, _selected, cell))
                    {
                        Tile(mesh, cell, 0.065f, new Color32(255, 220, 85, 205));
                    }
                }
            }
            GroundDisc(mesh, last, 0.13f, 0.11f, DeepTeal, white, 3);
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="cell"/>에 셀 너비 기준 반경과 <paramref name="uv"/> 텍스처를 가진 다각형을 그린다.</summary>
    private void GroundDisc(VertexHelper mesh, int cell, float radiusX, float radiusY, Color color, Rect uv, int sides = 20)
    {
        Vector2 center = CellCenter(cell, CellWidth);
        int first = mesh.currentVertCount;
        mesh.AddVert(center, color, uv.center);
        for (int i = 0; i < sides; i++)
        {
            float angle = 2f * Mathf.PI * i / sides;
            Vector2 axis = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            Vector2 offset = new Vector2(radiusX * axis.x, radiusY * axis.y) * CellWidth;
            mesh.AddVert(center + offset, color, uv.center + Vector2.Scale(uv.size, axis) * 0.5f);
            mesh.AddTriangle(first, first + 1 + (i + 1) % sides, first + 1 + i);
        }
    }
}
