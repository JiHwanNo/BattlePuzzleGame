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
    internal const float CellWidth = 37.2f;
    [SerializeField] private RectTransform[] _rows;
    private readonly List<LobbyRaiderView> _raiderActors = new List<LobbyRaiderView>();
    private readonly List<Shot> _shots = new List<Shot>();
    [SerializeField] private BattleHitGraphic _trapHitPrefab;
    private readonly List<BattleHitGraphic> _trapFlashes = new List<BattleHitGraphic>();
    [SerializeField] private RectTransform _effects;
    private RectTransform _stageHeader;
    [SerializeField] private RectTransform _floor;
    private readonly List<Image> _soil = new List<Image>();
    private readonly List<Image> _seals = new List<Image>();
    private readonly List<RechargeView> _badges = new List<RechargeView>();
    [SerializeField] private Image _rim;
    [SerializeField] private RectMask2D _fieldMask;
    [SerializeField] private RectTransform _viewport;
    private Texture2D _raiders;
    private int _shotCount;
    private BattleSummonField _battle;
    private LobbyUnit[] _battleUnits;
    private readonly List<int> _battleTraps = new List<int>();
    private int[] _recharge;
    private int _destroyedUnits;
    private int _trapVersion;
    private ulong _nextRecharge;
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
        internal bool Defending;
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
        _battleUnits = new LobbyUnit[Rows * Columns];
        _recharge = new int[_battleUnits.Length];
        _battleTraps.Clear();
        _destroyedUnits = field.DestroyedUnits;
        _nextIdle = ulong.MaxValue;
        foreach (BattleDefenseSnapshot.PlacedCard card in field.Defense.Cards)
        {
            if (card.RechargeSeconds == 0 && field.UnitHealth[card.Cell] == 0)
            {
                continue;
            }
            LobbyUnit.TryGetById(card.UnitKey, out _battleUnits[card.Cell]);
            if (card.RechargeSeconds > 0)
            {
                _battleTraps.Add(card.Cell);
            }
        }
        CollectBattleCells();
        RefreshTrapTimers();
        // 첫 화면 크기가 정해지기 전에 카드와 지면을 놓을 격자 좌표부터 준비한다.
        SetBoardFrame(MapSize, Vector2.zero);
        RefreshGround();
        RefreshUnitIcons();
    }

    /// <summary>배치 연결과 파괴 직후에만 표시할 칸을 모아 기존 칸 번호 순서를 유지한다.</summary>
    private void CollectBattleCells()
    {
        _occupiedCells.Clear();
        for (int cell = 0; cell < _battleUnits.Length; cell++)
        {
            if (_battleUnits[cell] != null)
            {
                _occupiedCells.Add(cell);
            }
        }
    }

    /// <summary>트랩 발동이나 남은 초 변경 후 피벗 가속을 포함한 다음 표시 시각을 예약한다.</summary>
    private bool RefreshTrapTimers()
    {
        _trapVersion = _battle.TrapVersion;
        _nextRecharge = ulong.MaxValue;
        bool changed = false;
        foreach (int cell in _battleTraps)
        {
            int remaining = _battle.RechargeSecondsLeft(cell, out ulong next);
            _nextRecharge = System.Math.Min(_nextRecharge, next);
            if (remaining != _recharge[cell])
            {
                _recharge[cell] = remaining;
                changed = true;
            }
        }
        return changed;
    }

    /// <summary>배틀 영역 <paramref name="size"/>에서 상대 퍼즐 높이 <paramref name="header"/>를 제외한 공간에 전장을 맞춘다.</summary>
    internal void FitBattle(Vector2 size, float header)
    {
        // 로비의 고정 창과 배틀 캔버스에서 두 번 축소되지 않도록 실제 표시 영역으로 한 번만 계산한다.
        _background.rectTransform.SetFrame(Vector2.zero, size);
        Vector2 available = new Vector2(size.x, Mathf.Max(1f, size.y - header));
        FitOverview(available, Vector2.down * (header * .5f));
    }

    /// <summary>배틀의 <paramref name="combatChanged"/>와 대기 복귀 틱, 트랩 재충전 초가 바뀔 때만 배치를 다시 표시한다.</summary>
    internal void RefreshBattle(bool combatChanged)
    {
        bool changed = _destroyedUnits != _battle.DestroyedUnits;
        if (changed)
        {
            _destroyedUnits = _battle.DestroyedUnits;
            foreach (BattleDefenseSnapshot.PlacedCard card in _battle.Defense.Cards)
            {
                if (card.RechargeSeconds == 0 && _battle.UnitHealth[card.Cell] == 0)
                {
                    _battleUnits[card.Cell] = null;
                }
            }
            CollectBattleCells();
        }
        if (_trapVersion != _battle.TrapVersion || _battle.TrapClock >= _nextRecharge)
        {
            changed |= RefreshTrapTimers();
        }
        if (changed)
        {
            RefreshGround();
        }
        if (changed || combatChanged || _battle.CurrentFrame >= _nextIdle)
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
            LobbyDefenseBoard.UnitContact contact = Board.ContactAt(cell);
            return new AttackPose
            {
                Aim = new Vector2(contact.ColumnDelta, -contact.RowDelta),
                Age = contact.Second > 0 && contact.Second == Board.Seconds ? _elapsed : 1f,
                Id = contact.Second,
                Defending = contact.Defending,
                FinishingBlow = contact.FinishingBlow
            };
        }
        BattleSummonField.Contact strike = _battle.Contacts[cell];
        BattleSummonField.CombatHit hit = _battle.LastHits[cell];
        // 봉쇄 피격이 겹쳐도 방울펭귄은 표적을 향해 사격한다.
        bool bubbleShot = hit.HasHit && !hit.IsTrap &&
            _battle.CurrentFrame - hit.Frame < GameSpec.LogicFramesPerSecond &&
            _battleUnits[cell] != null && _battleUnits[cell].Trait == UnitTrait.Bubble;
        if (!bubbleShot && strike.Frame > 0 && _battle.CurrentFrame - strike.Frame < GameSpec.LogicFramesPerSecond)
        {
            // 로비와 같이 방어 동작을 우선하고, 끝나면 아직 진행 중인 사격 동작으로 돌아간다.
            _nextIdle = System.Math.Min(_nextIdle, strike.Frame + GameSpec.LogicFramesPerSecond);
            return new AttackPose
            {
                Aim = new Vector2(strike.From % Columns - cell % Columns, cell / Columns - strike.From / Columns),
                Age = (float)(_battle.CurrentFrame - strike.Frame) / GameSpec.LogicFramesPerSecond,
                Id = (int)strike.Frame,
                Defending = true
            };
        }
        if (!hit.HasHit)
        {
            return new AttackPose { Age = 1f };
        }
        ulong idle = hit.Frame + GameSpec.LogicFramesPerSecond;
        if (idle > _battle.CurrentFrame && idle < _nextIdle)
        {
            _nextIdle = idle;
        }
        return new AttackPose
        {
            Aim = BattleAim(cell, hit.TargetCell),
            Age = (float)(_battle.CurrentFrame - hit.Frame) / GameSpec.LogicFramesPerSecond,
            Id = (int)hit.Frame,
            FinishingBlow = hit.Defeated
        };
    }

    /// <summary>사격 자세와 투사체가 공유하는 <paramref name="cell"/>에서 <paramref name="target"/>까지의 격자 방향을 구한다.</summary>
    internal Vector2 BattleAim(int cell, int target)
    {
        int width = Columns;
        return new Vector2(target % width - cell % width, cell / width - target / width);
    }

    /// <summary><paramref name="cell"/>의 사수가 로비 토끼의 화살을 쓰는지 판정한다.</summary>
    internal bool FiresArrow(int cell) => _battleUnits[cell] != null && _battleUnits[cell].Visual == LobbyUnit.VisualStyle.RabbitAtlas;

    /// <summary>트랩이 놓인 <paramref name="cell"/>의 바닥 중심을 반환한다.</summary>
    internal Vector2 CellPosition(int cell) => CellCenter(cell, CellWidth);

    /// <summary>배틀의 <paramref name="cell"/>을 이동·사격·트랩에 맞는 <paramref name="defender"/> 발높이로 변환한다.</summary>
    internal Vector2 BattlePosition(int cell, bool defender = false) => ActorCenter(cell, CellWidth, defender);

    /// <summary><paramref name="cell"/>의 발밑을 기준으로 행별 표시 순서를 결정한다.</summary>
    internal RectTransform ActorRow(int cell) => _rows[cell / Columns];

    /// <summary><paramref name="parent"/> 아래에 로비와 배틀이 공유하는 몬스터 프리팹을 연결한다.</summary>
    internal LobbyRaiderView CreateRaider(Transform parent)
    {
        LobbyRaiderView actor = Instantiate(_raiderPrefab, parent, false);
        actor.Initialize();
        return actor;
    }

    /// <summary>이번 논리 초에 실제로 발사된 투사체와 목표를 보관한다.</summary>
    private sealed class Shot
    {
        public RawImage Image;
        public int From;
        public LobbyDefenseBoard.Monster Target;
        public bool Arrow;
        public int BubbleDirection;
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

    /// <summary>프리팹의 기존 행을 유지하고 추가 행은 배우가 들어오기 전에 빈 행을 복제해 이펙트 아래에 둔다.</summary>
    private void PrepareRows()
    {
        int original = _rows.Length;
        if (Rows <= original)
        {
            return;
        }
        System.Array.Resize(ref _rows, Rows);
        for (int row = original; row < Rows; row++)
        {
            RectTransform layer = Instantiate(_rows[0], _actorsRoot, false);
            layer.name = "ActorRow" + row;
            layer.SetSiblingIndex(_effects.GetSiblingIndex());
            _rows[row] = layer;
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
        return Vector2.Lerp(start, end, Mathf.Clamp01(_elapsed / WalkDuration(monster)));
    }

    /// <summary>적의 걸음과 투사체가 같은 위치를 사용하도록 이동 시간을 공유한다.</summary>
    private float WalkDuration(LobbyDefenseBoard.Monster monster) =>
        _lightning.TryGetValue(monster, out LightningReaction reaction) ? reaction.Step : .85f;

    /// <summary><paramref name="size"/> 크기의 셀에 생존·처치된 적과 현재 교전의 투사체만 연결한다.</summary>
    private void RefreshCombatActors(float size)
    {
        BindLightning();
        foreach (LobbyRaiderView actor in _raiderActors)
        {
            actor.Seen = false;
        }
        foreach (LobbyDefenseBoard.Monster monster in Board.Monsters)
        {
            if (!monster.Ghost)
            {
                BindRaider(monster, size);
            }
        }
        foreach (LobbyDefenseBoard.Monster defeated in Board.Defeated)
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
        foreach (int cell in _occupiedCells)
        {
            LobbyCard card = Board.CardAt(cell);
            if (card == null || card.Unit.Role != LobbyDefenseBoard.Piece.Archer)
            {
                continue;
            }
            LobbyDefenseBoard.UnitContact hit = Board.ContactAt(card.Cell);
            if (hit.Target == null || hit.Second != Board.Seconds)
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
            shot.BubbleDirection = -1;
            if (card.Unit.Trait == Puzzle.Core.UnitTrait.Bubble && hit.FinishingBlow)
            {
                shot.BubbleDirection = DirectionIndex(new Vector2(hit.ColumnDelta, -hit.RowDelta));
                shot.Image.enabled = false;
            }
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
            actor.Face(Vector2.right);
        }
        actor.Monster = monster;
        actor.Seen = true;
        int dx = monster.FacingCell % Columns - monster.PreviousCell % Columns;
        int dy = monster.PreviousCell / Columns - monster.FacingCell / Columns;
        actor.Face(new Vector2(dx, dy));
        actor.Root.SetParent(_rows[monster.Cell / Columns], false);
        actor.SetAppearance(monster.Kind, size, _placing, monster.Stun > 0);
    }

    /// <summary>배틀 <paramref name="actor"/>도 로비 정찰병의 원화와 <paramref name="stunned"/> 상태를 공유한다.</summary>
    internal static void BindScout(LobbyRaiderView actor, bool stunned) =>
        actor.SetAppearance(LobbyDefenseBoard.EnemyKind.Scout, CellWidth, false, stunned);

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
        int effects = 0;
        for (int i = 0; i < _shotCount; i++)
        {
            AnimateShot(_shots[i], ref effects);
        }
        AnimateSpirits();
        AnimateTraps(effects);
    }

    /// <summary>마스크 안의 전장 전체를 덮는 물방울·트랩 효과 중 <paramref name="index"/>번째를 재사용한다.</summary>
    private BattleHitGraphic TakeFlash(int index)
    {
        if (index == _trapFlashes.Count)
        {
            BattleHitGraphic graphic = Instantiate(_trapHitPrefab, _effects, false);
            graphic.rectTransform.pivot = new Vector2(.5f, .5f);
            graphic.rectTransform.sizeDelta = rectTransform.rect.size;
            _trapFlashes.Add(graphic);
        }
        BattleHitGraphic flash = _trapFlashes[index];
        flash.gameObject.SetActive(true);
        return flash;
    }

    /// <summary>물방울이 사용한 <paramref name="used"/>개 다음부터 트랩 파동을 그리고 남은 효과를 숨긴다.</summary>
    private void AnimateTraps(int used)
    {
        float time = _elapsed - 0.3f;
        for (int i = 0; i < Board.TrapHits.Count; i++)
        {
            TrapEffect effect = Board.TrapHits[i].Effect;
            if (effect == TrapEffect.Lightning)
            {
                AnimateLightning(i, ref used);
            }
            else if (time >= 0f && time < BattleHitGraphic.TrapDuration)
            {
                Vector2 center = CellPosition(Board.TrapHits[i].Cell);
                TakeFlash(used++).ShowTrap(effect, center, center, time);
            }
        }
        for (int i = used; i < _trapFlashes.Count; i++)
        {
            _trapFlashes[i].gameObject.SetActive(false);
        }
    }

    /// <summary><paramref name="actor"/>가 이동·공격·마비·처치 상태에 맞게 걸음, 반동, 체력을 표시한다.</summary>
    private void AnimateRaider(LobbyRaiderView actor)
    {
        LobbyDefenseBoard.Monster monster = actor.Monster;
        bool hit = monster.HitSecond > 0 && monster.HitSecond == Board.Seconds;
        int health = hit && _elapsed < ImpactTime ? monster.HealthBeforeHit : Mathf.Max(0, monster.Health);
        float showHit = ImpactTime;
        float showEnd = ImpactEnd;
        if (hit && _elapsed >= ImpactTime && _lightning.TryGetValue(monster, out LightningReaction reaction))
        {
            // 방어 보드는 이미 모든 피해를 적용했다. 아직 닿지 않은 연쇄분만 잠시 돌려놓는다.
            if (_elapsed < ArcTime(1))
            {
                health += reaction.SecondDamage;
            }
            else if (reaction.SecondDamage > 0)
            {
                showHit = ArcTime(1);
            }
            if (_elapsed < ArcTime(2))
            {
                health += reaction.ThirdDamage;
            }
            else if (reaction.ThirdDamage > 0)
            {
                showHit = ArcTime(2);
            }
            hit = health != monster.HealthBeforeHit;
            showEnd = Mathf.Min(.99f, showHit + .34f);
        }
        bool dead = health <= 0;
        bool visible = !dead || _elapsed < showEnd;
        actor.Root.gameObject.SetActive(visible);
        if (!visible)
        {
            return;
        }
        float impact = Mathf.InverseLerp(showHit, showEnd, _elapsed);
        float recoil = hit ? Mathf.Sin(impact * Mathf.PI) : 0f;
        float fade = dead ? 1f - impact : 1f;
        float step = WalkDuration(monster);
        float walk = _elapsed < step && monster.Cell != monster.PreviousCell ? Mathf.Sin(_elapsed / step * 4f * Mathf.PI) : 0f;
        float strike = monster.StrikeSecond == Board.Seconds ? Mathf.Sin(Mathf.Clamp01(_elapsed / 0.45f) * Mathf.PI) : 0f;
        actor.SetStatus(monster.SlowSteps > 0, monster.WetUntil > Board.Seconds);
        bool special = monster.SkillSecond == Board.Seconds && _elapsed < .42f;
        actor.Move(RaiderPosition(monster), walk, recoil, fade, strike, special);
        actor.SetHealth(health, monster.MaxHealth, !_placing);
    }

    /// <summary><paramref name="shot"/>을 표적으로 보내고 물방울이면 사용한 효과 수 <paramref name="used"/>를 늘린다.</summary>
    private void AnimateShot(Shot shot, ref int used)
    {
        Vector2 from = ActorCenter(shot.From, CellWidth, defender: true);
        Vector2 to = RaiderPosition(shot.Target);
        if (shot.BubbleDirection >= 0)
        {
            if (_elapsed > BattleHitGraphic.BubbleRelease && _elapsed < ImpactEnd)
            {
                float size = CellWidth * (_placing ? 1.12f : 1.92f);
                TakeFlash(used++).ShowBubble(from, to, shot.BubbleDirection, _elapsed, size);
            }
            return;
        }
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

    /// <summary>정령의 투사체와 대전 전장의 문양에 같은 <paramref name="effect"/>별 색을 적용한다.</summary>
    internal static Color TrapTint(TrapEffect effect)
    {
        switch (effect)
        {
            case TrapEffect.Fire: return new Color32(255, 93, 60, 255);
            case TrapEffect.Ice: return new Color32(120, 255, 255, 255);
            case TrapEffect.Lightning: return new Color32(255, 236, 70, 255);
            case TrapEffect.Water: return new Color32(68, 160, 255, 255);
            case TrapEffect.Mud: return new Color32(190, 134, 61, 255);
            default: return Color.white;
        }
    }

    /// <summary>점유 칸에는 현재 스킨의 지면을 놓는다. 배치 중에는 격자가 지면을 그리고 트랩은 재충전 중에 흐려진다.</summary>
    private void RefreshGround()
    {
        int previousSoil = _soil.Count;
        int soil = 0;
        int seals = 0;
        int timers = 0;
        Vector2 tile = Vector2.one * CellWidth;
        foreach (int cell in _occupiedCells)
        {
            if (_battle != null && _battleUnits[cell] == null)
            {
                continue;
            }
            Vector2 center = CellCenter(cell, CellWidth);
            if (!_placing)
            {
                GroundImage(_soil, soil++, _groundPrefab, center, tile).sprite = _skin.Ground;
            }
            if (_battle != null && _battleUnits[cell].Role == LobbyDefenseBoard.Piece.Trap)
            {
                Image seal = GroundImage(_seals, seals++, _sealPrefab, center, tile);
                bool ready = _recharge[cell] == 0;
                LobbyUnit unit = _battleUnits[cell];
                Color tint = TrapTint(unit.Effect);
                seal.color = ready ? tint : tint * new Color32(150, 136, 172, 142);
                if (!ready || unit.Effect != TrapEffect.Stun)
                {
                    ShowRecharge(timers++, center, _recharge[cell], unit.Effect);
                }
            }
        }
        if (_battle == null)
        {
            RefreshSpirits(ref timers, previousSoil != _soil.Count);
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

    /// <summary><paramref name="index"/>번 배지에 <paramref name="center"/> 위치의 <paramref name="effect"/> 또는
    /// 남은 <paramref name="seconds"/>초를 표시한다. 적의 몸을 가리지 않게 우측 아래에 둔다.</summary>
    private void ShowRecharge(int index, Vector2 center, int seconds, TrapEffect effect)
    {
        if (index == _badges.Count)
        {
            RechargeView badge = Instantiate(_rechargePrefab, _effects);
            LagoonUI.Surface(badge.Background, badge.Background.color);
            _badges.Add(badge);
        }
        RectTransform plate = _badges[index].Background.rectTransform;
        plate.gameObject.SetActive(true);
        plate.localScale = Vector3.one * (_placing ? .51f : .61f);
        plate.anchoredPosition = center + new Vector2(9f, -13f);
        _badges[index].Label.text = seconds > 0 ? LocalizationManager.Text("defense.recharge", seconds)
            : LocalizationManager.Text("combat.mark_" + effect.ToString().ToLowerInvariant());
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

    /// <summary><paramref name="mesh"/>에 출현·도착 구역을 표시하고 후보 카드의 <paramref name="area"/>가 닿는 출현 칸을 강조한다.</summary>
    private void DrawSpawnCells(VertexHelper mesh, Puzzle.Core.AttackArea area)
    {
        Rect board = rectTransform.rect;
        float cellWidth = board.width / Columns;
        float edge = board.xMin + cellWidth * Board.SpawnColumnCount;
        DrawRect(mesh, Rect.MinMaxRect(board.xMin, board.yMin, edge, board.yMax), new Color32(40, 146, 109, 95));
        DrawRect(mesh, Rect.MinMaxRect(edge - cellWidth * 0.045f, board.yMin, edge, board.yMax), DeepTeal);
        float goal = board.xMax - cellWidth * Board.ExitColumnCount;
        Color32 purple = new Color32(112, 65, 163, 255);
        DrawRect(mesh, Rect.MinMaxRect(goal, board.yMin, board.xMax, board.yMax), new Color32(171, 108, 222, 120));
        DrawRect(mesh, Rect.MinMaxRect(goal, board.yMin, goal + cellWidth * 0.045f, board.yMax), purple);
        Rect white = new Rect(0.01f, 0.02f, 0f, 0f);
        bool showRange = !area.IsEmpty && _previewLength != LobbyDefenseBoard.InvalidPlacement;
        for (int row = 0; row < Rows; row++)
        {
            int first = row * Columns;
            int last = first + Board.SpawnColumnCount - 1;
            if (showRange)
            {
                for (int cell = first; cell <= last; cell++)
                {
                    if (Board.InArea(area, _selected, cell))
                    {
                        Tile(mesh, cell, 0.065f, new Color32(255, 220, 85, 205));
                    }
                }
            }
            GroundDisc(mesh, last, 0.13f, 0.11f, DeepTeal, white, 3);
            GroundDisc(mesh, first + Columns - Board.ExitColumnCount, 0.13f, 0.11f, purple, white, 3);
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
