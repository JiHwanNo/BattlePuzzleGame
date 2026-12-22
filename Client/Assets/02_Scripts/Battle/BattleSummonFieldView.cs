using System.Collections.Generic;
using Puzzle.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>대전 전장에 고정 배치와 실시간 방어 전투를 그린다.</summary>
internal sealed class BattleSummonFieldView : MonoBehaviour
{
    [SerializeField] private LobbyDefenseView _board;
    [SerializeField] private RectTransform _viewport;
    [SerializeField] private Image _shade;
    [SerializeField] private TextMeshProUGUI _label;
    [SerializeField] private BattleRaiderView _raiderPrefab;
    [SerializeField] private BattleHitGraphic _hitPrefab;
    [SerializeField] internal RectTransform PreviewHost;
    private BattleSummonField _field;
    private string _title;
    private int[] _displayedPerCell;
    private readonly Dictionary<int, BattleRaiderView> _actorsById = new Dictionary<int, BattleRaiderView>();
    private readonly List<BattleRaiderView> _raiders = new List<BattleRaiderView>();
    private readonly Stack<BattleRaiderView> _spareRaiders = new Stack<BattleRaiderView>();
    private readonly List<RaiderImpact> _pendingImpacts = new List<RaiderImpact>();
    private ulong[] _shownHitTicks;
    private readonly Stack<BattleHitGraphic> _spareHits = new Stack<BattleHitGraphic>();
    private readonly List<BattleHitGraphic> _visibleHits = new List<BattleHitGraphic>();
    private int _lastCount = -1;
    private int _lastOccupancyVersion = -1;
    private int _lastCombatVersion = -1;
    private ulong _lastFrame = ulong.MaxValue;

    /// <summary>탄착 시점에 반영할 정찰병의 체력과 피격 자세를 보관한다.</summary>
    private struct RaiderImpact
    {
        public BattleRaiderView Actor;
        public float At;
        public int Damage;
        public bool IsTrap;
    }

    /// <summary>프리팹에 <paramref name="template"/>의 글꼴과 <paramref name="field"/>에 확정된 배치를 연결한다.</summary>
    internal void Initialize(TMP_Text template, BattleSummonField field)
    {
        _field = field;
        _title = LocalizationManager.Text("battle.my_field");
        _board.BindBattle(field);
        LagoonUI.Surface(_shade, _shade.color);
        _label.font = template.font;
        _label.fontSharedMaterial = template.fontSharedMaterial;
        int cellCount = field.Defense.Width * field.Defense.Height;
        _displayedPerCell = new int[cellCount];
        _shownHitTicks = new ulong[cellCount];
        FitField();
        Refresh();
    }

    /// <summary>상대 미리보기 아래에 로비의 전장을 맞춘다. 카운트다운 중 화면이 회전한 경우에도 즉시 반영한다.</summary>
    internal void FitField()
    {
        Vector2 size = _viewport.rect.size;
        if (_field == null || size.x <= 0f || size.y <= 0f)
        {
            return;
        }
        float previewScale = Mathf.Min(1f, size.y * 0.22f / BattleReplayPreview.MaxHeight);
        PreviewHost.localScale = Vector3.one * previewScale;
        _board.FitBattle(size, BattleReplayPreview.MaxHeight * previewScale);
    }

    /// <summary>로비의 전장 표시와 배틀의 정찰병 무리, 피격 효과를 같은 논리 틱으로 갱신한다.</summary>
    internal void Refresh()
    {
        bool combatChanged = _lastCombatVersion != _field.CombatVersion;
        if (!combatChanged && _lastFrame == _field.CurrentFrame && _lastOccupancyVersion == _field.OccupancyVersion)
        {
            return;
        }
        _lastFrame = _field.CurrentFrame;
        if (_lastOccupancyVersion != _field.OccupancyVersion || combatChanged)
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
        _board.RefreshBattle(combatChanged);
        float now = (float)_field.CurrentFrame / GameSpec.LogicFramesPerSecond;
        if (combatChanged)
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
                RegisterRaiderHit(card, hit, now);
                IReadOnlyList<BattleSummonField.CombatHit> extra = _field.ExtraHits(card.Cell);
                if (extra != null)
                {
                    int previous = hit.TargetCell;
                    foreach (BattleSummonField.CombatHit other in extra)
                    {
                        RegisterRaiderHit(card, other, now, previous);
                        previous = other.TargetCell;
                    }
                }
            }
        }
        AnimateRaiders(now);
        for (int i = _visibleHits.Count - 1; i >= 0; i--)
        {
            BattleHitGraphic flash = _visibleHits[i];
            if (!flash.Refresh(RaiderHitPosition(flash.Hit), now))
            {
                flash.gameObject.SetActive(false);
                _visibleHits.RemoveAt(i);
                _spareHits.Push(flash);
            }
        }
    }

    /// <summary>로비 전장 위에 <paramref name="card"/>의 <paramref name="hit"/> 연출을 <paramref name="now"/>부터 재생한다.
    /// 번개는 <paramref name="previous"/>의 직전 대상 위치에서 이어진다.</summary>
    private void BeginEffect(BattleDefenseSnapshot.PlacedCard card, BattleSummonField.CombatHit hit, float now, int previous = -1)
    {
        BattleHitGraphic flash;
        if (_spareHits.Count > 0)
        {
            flash = _spareHits.Pop();
            flash.gameObject.SetActive(true);
        }
        else
        {
            flash = Instantiate(_hitPrefab, _board.Effects, false);
            flash.Projectile.texture = _board.RaiderSheet;
        }
        Vector2 center = hit.IsTrap ? _board.CellPosition(hit.TargetCell) : _board.BattlePosition(card.Cell, true);
        Vector2 source = card.Effect == TrapEffect.Lightning && previous >= 0 ? _board.CellPosition(previous) : center;
        int bubbleDirection = -1;
        if (previous < 0 && card.Trait == UnitTrait.Bubble && hit.Defeated && !hit.IsTrap)
        {
            bubbleDirection = LobbyDefenseView.DirectionIndex(_board.BattleAim(card.Cell, hit.TargetCell));
        }
        flash.Show(card.Cell, center, _board.FiresArrow(card.Cell), hit, now, card.Effect, source, bubbleDirection);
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
                    hidden.Visual.Root.localScale = Vector3.one;
                    hidden.GroupCount = 0;
                    hidden.Badge.gameObject.SetActive(false);
                    RectTransform hiddenRow = _board.ActorRow(cell);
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
            RectTransform row = _board.ActorRow(cell);
            if (actor.Root.parent != row)
            {
                actor.Root.SetParent(row, false);
            }
            actor.Seen = true;
            if (actor.Companion != companion)
            {
                actor.Companion = companion;
                actor.Visual.Root.localScale = companion ? Vector3.one * 0.8f : Vector3.one;
            }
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
        actor.Visual.Root.localScale = Vector3.one;
        actor.Visual.FacesLeft = false;
        actor.Falling = false;
        actor.RecoilAt = float.NegativeInfinity;
        actor.Root.SetParent(_board.ActorRow(monster.Cell), false);
        actor.Visual.Root.anchoredPosition = ScoutCenter(monster.Cell);
        actor.Root.gameObject.SetActive(true);
        actor.Badge.gameObject.SetActive(false);
        _actorsById.Add(monster.Id, actor);
        _raiders.Add(actor);
        return actor;
    }

    /// <summary><paramref name="card"/>의 타격 <paramref name="hit"/>을 <paramref name="now"/>에 표시하고 번개는 <paramref name="previous"/>에서 잇는다.
    /// 유닛 파괴 후 남은 화상·점액 피해는 빈칸에서 투사체를 발사하지 않고 즉시 반영한다.</summary>
    private void RegisterRaiderHit(BattleDefenseSnapshot.PlacedCard card, BattleSummonField.CombatHit hit, float now, int previous = -1)
    {
        bool hasSource = _field.HasHitSource(card.Cell);
        BattleRaiderView actor = GetRaider(hit.Target);
        if (!actor.Seen && hit.Defeated)
        {
            actor.Monster = hit.Target;
            actor.Root.SetParent(_board.ActorRow(hit.TargetCell), false);
            actor.Badge.gameObject.SetActive(false);
        }
        // 판정이 끝난 체력에 아직 화면에서 도착하지 않은 피해만 더해, 먼저 밟은 트랩과 비행 중인 사격을 각각 표시한다.
        int remaining = Mathf.Max(0, hit.HealthAfter);
        int damage = hit.Target.Health - remaining;
        actor.RemainingHealth = Mathf.Min(actor.RemainingHealth, remaining);
        actor.PendingDamage += damage;
        float impactTime = hit.IsTrap || !hasSource ? now : now + LobbyDefenseView.ImpactTime;
        _pendingImpacts.Add(new RaiderImpact { Actor = actor, At = impactTime, Damage = damage, IsTrap = hit.IsTrap });
        actor.Pending++;
        if (hasSource)
        {
            BeginEffect(card, hit, now, previous);
        }
    }

    /// <summary><paramref name="hit"/>의 정찰병이 이동하거나 쓰러지는 중에도 같은 배우의 몸통을 투사체가 따라간다.</summary>
    private Vector2 RaiderHitPosition(BattleSummonField.CombatHit hit)
    {
        if (_actorsById.TryGetValue(hit.Target.Id, out BattleRaiderView actor))
        {
            return actor.Visual.Root.anchoredPosition;
        }
        return ScoutCenter(hit.TargetCell);
    }

    /// <summary>정찰병의 발이 <paramref name="cell"/> 중심에 닿도록 몸통을 로비의 발높이만큼 들어 올린다.</summary>
    private Vector2 ScoutCenter(int cell) => _board.BattlePosition(cell);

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
            float recoil = Mathf.Sin(Mathf.PI * reaction);
            float fade = actor.Falling ? 1f - reaction : 1f;
            bool stunned = actor.Monster.StunUntil > _field.CurrentFrame;
            LobbyRaiderView scout = actor.Visual;
            if (scout.Stun.enabled != stunned)
            {
                LobbyDefenseView.BindScout(scout, stunned);
            }
            scout.SetStatus(actor.Monster.SlowSteps > 0, actor.Monster.WetUntil > _field.CurrentFrame);
            float strike = 0f;
            BattleSummonField.Monster monster = actor.Monster;
            if (!actor.Falling && monster.StrikeTarget >= 0 && monster.StrikeFrame >= monster.EnteredFrame)
            {
                float age = (_field.CurrentFrame - monster.StrikeFrame) / (.5f * _field.StepFrames);
                if (age < 1f)
                {
                    scout.FacesLeft = monster.StrikeTarget % _field.Defense.Width < monster.Cell % _field.Defense.Width;
                    strike = Mathf.Sin(age * Mathf.PI);
                }
            }
            scout.Move(body, walk, recoil, fade, strike);
            scout.SetHealth(actor.Companion ? 0 : actor.VisibleHealth, _field.ScoutHealth, true);
        }
    }

    /// <summary><paramref name="actor"/>가 실제로 지난 두 칸의 보간 위치와 걸음의 흔들림 <paramref name="walk"/>를 구한다.</summary>
    private Vector2 WalkingPosition(BattleRaiderView actor, out float walk)
    {
        BattleSummonField.Monster monster = actor.Monster;
        Vector2 end = ScoutCenter(monster.Cell);
        if (actor.Companion)
        {
            end += new Vector2(-0.25f, 0.19f) * LobbyDefenseView.CellWidth;
        }
        walk = 0f;
        // 로비의 가로와 세로 칸 크기가 다르므로 화면 거리 대신 셀 좌표로 인접 여부를 판정한다.
        int width = _field.Defense.Width;
        int dx = monster.Cell % width - monster.PreviousCell % width;
        int dy = monster.Cell / width - monster.PreviousCell / width;
        if (Mathf.Abs(dx) + Mathf.Abs(dy) != 1)
        {
            return end;
        }
        Vector2 delta = ScoutCenter(monster.Cell) - ScoutCenter(monster.PreviousCell);
        if (delta.x != 0f)
        {
            actor.Visual.FacesLeft = delta.x < 0f;
        }
        if (monster.StunUntil > monster.EnteredFrame)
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
        BattleRaiderView actor = Instantiate(_raiderPrefab, _board.Effects, false);
        actor.Bind(_board.CreateRaider(actor.Root));
        actor.Number.font = _label.font;
        actor.Number.fontSharedMaterial = _label.fontSharedMaterial;
        return actor;
    }
}
