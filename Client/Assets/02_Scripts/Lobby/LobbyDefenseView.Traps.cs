using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비 트랩의 발판, 정령과 공격을 보드가 확정한 발동 순서로 표시한다.</summary>
internal sealed partial class LobbyDefenseView
{
    private Texture2D _spiritPortrait;
    private Texture2D _pressurePlate;
    private Texture2D _ambush;
    private Texture2D _strikeReady;
    private Texture2D _cast;
    private Texture2D _rest;
    private readonly List<TrapActor> _trapActors = new List<TrapActor>();
    private readonly List<RawImage> _attacks = new List<RawImage>();
    private readonly Dictionary<LobbyDefenseBoard.Monster, LightningReaction> _lightning =
        new Dictionary<LobbyDefenseBoard.Monster, LightningReaction>();
    private readonly List<RawImage> _sparks = new List<RawImage>();

    /// <summary>대기 중에는 적 아래에, 발동 중에는 적 앞에 정령을 놓는다.</summary>
    private sealed class TrapActor
    {
        internal RawImage Plate;
        internal RawImage Idle;
        internal Vector2 Center;
        internal TrapEffect Effect;
        internal bool Firing;
    }

    /// <summary>인벤토리와 로비에서 같은 속성 순서의 여섯 원화를 쓴다.</summary>
    private void BindSpiritArt()
    {
        _spiritPortrait = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTrapSpirits");
        _pressurePlate = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTrapPlate");
        _ambush = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTrapAmbush");
        _strikeReady = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTrapReady");
        _cast = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTrapCast");
        _rest = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTrapRest");
    }

    /// <summary><paramref name="sheet"/>에서 <paramref name="effect"/>에 맞는 3열 2행의 한 칸을 <paramref name="icon"/>에 연결한다.</summary>
    private static void SetSpiritArt(RawImage icon, Texture2D sheet, TrapEffect effect)
    {
        int slot = (int)effect;
        icon.texture = sheet;
        icon.uvRect = AtlasRegion(slot % 3, slot < 3);
        icon.color = Color.white;
    }

    /// <summary>아이콘에 속성별 시트의 한 칸을 연결하고 중심 위치와 칸 단위 크기를 적용한다.</summary>
    private static void PoseSpirit(RawImage icon, Texture2D sheet, TrapEffect effect, Vector2 center, float size)
    {
        SetSpiritArt(icon, sheet, effect);
        icon.rectTransform.anchoredPosition = center;
        icon.rectTransform.sizeDelta = Vector2.one * (CellWidth * size);
    }

    /// <summary>지면 갱신 시 배치한 정령과 충전 배지 수를 갱신한다. 새 흙 타일을 추가한 경우에만 정령을 그 위로 옮긴다.</summary>
    private void RefreshSpirits(ref int timers, bool newSoil)
    {
        for (int i = 0; i < _traps.Count; i++)
        {
            if (i == _trapActors.Count)
            {
                _trapActors.Add(new TrapActor
                {
                    Plate = MakeIcon(_floor, CellWidth),
                    Idle = MakeIcon(_floor, CellWidth)
                });
            }
            TrapActor actor = _trapActors[i];
            LobbyCard card = _traps[i];
            int cell = card.Cell;
            actor.Center = CellPosition(cell);
            actor.Effect = card.Unit.Effect;
            if (newSoil)
            {
                actor.Plate.transform.SetAsLastSibling();
                actor.Idle.transform.SetAsLastSibling();
            }
            actor.Firing = false;
            int left = card.ReadyAt - Board.Seconds;
            if (left > 0)
            {
                for (int j = 0; j < Board.TrapHits.Count; j++)
                {
                    if (Board.TrapHits[j].Order == 0 && cell == Board.TrapHits[j].Origin && actor.Effect == Board.TrapHits[j].Effect)
                    {
                        actor.Firing = true;
                        break;
                    }
                }
            }
            actor.Plate.enabled = left > 0;
            actor.Idle.enabled = !actor.Firing;
            if (left <= 0)
            {
                PoseSpirit(actor.Idle, _ambush, actor.Effect, actor.Center + Vector2.up * (.17f * CellWidth), 1.22f);
                continue;
            }
            SetSpiritArt(actor.Plate, _pressurePlate, actor.Effect);
            actor.Plate.rectTransform.anchoredPosition = actor.Center;
            actor.Plate.rectTransform.sizeDelta = new Vector2(1.08f, .78f) * CellWidth;
            if (!actor.Firing)
            {
                actor.Plate.color = new Color(.65f, .65f, .69f);
                PoseSpirit(actor.Idle, _rest, actor.Effect, actor.Center + Vector2.up * (.34f * CellWidth), .86f);
                actor.Idle.color = new Color(.79f, .79f, .85f);
                ShowRecharge(timers++, actor.Center, left, actor.Effect);
            }
        }
        for (int i = _traps.Count; i < _trapActors.Count; i++)
        {
            TrapActor actor = _trapActors[i];
            actor.Plate.enabled = actor.Idle.enabled = false;
        }
    }

    /// <summary>발판을 누른 뒤 정령이 솟아올라 발사하고 한 논리 초 안에 돌아온다.</summary>
    private void AnimateSpirits()
    {
        int sparks = 0;
        int attacks = 0;
        for (int i = 0; i < _traps.Count; i++)
        {
            TrapActor actor = _trapActors[i];
            if (!actor.Firing)
            {
                continue;
            }
            bool lightning = actor.Effect == TrapEffect.Lightning;
            float press = lightning ? .145f : .07f;
            float launch = lightning ? .235f : .205f;
            actor.Idle.enabled = _elapsed < press;

            actor.Plate.enabled = _elapsed >= launch;
            if (actor.Idle.enabled)
            {
                PoseSpirit(actor.Idle, _ambush, actor.Effect, actor.Center + Vector2.up * (.17f * CellWidth), 1.22f);
                continue;
            }
            if (attacks == _attacks.Count)
            {
                _attacks.Add(MakeIcon(_effects, CellWidth));
            }
            RawImage attack = _attacks[attacks++];
            attack.enabled = true;
            if (!actor.Plate.enabled)
            {
                PoseSpirit(attack, _strikeReady, actor.Effect, actor.Center + Vector2.up * (.24f * CellWidth), 1.22f);
                continue;
            }
            float rise = Mathf.Clamp01((_elapsed - launch) / (lightning ? .16f : .23f));
            float fall = Mathf.Clamp01((_elapsed - .77f) / .23f);
            float lift = rise * (2f - rise);
            float x = (lightning ? 1.13f : .84f) * lift * (1f - fall);
            float y = .32f + .84f * lift * (1f - fall * fall);
            bool cast = _elapsed >= (lightning ? .355f : .30f) && _elapsed < (lightning ? .63f : .79f);
            PoseSpirit(attack, cast ? _cast : _spiritPortrait, actor.Effect,
                actor.Center + CellWidth * new Vector2(x, y), cast ? 1.61f : .94f);
            if (!lightning && cast)
            {
                EmitSparks(actor, ref sparks);
            }
        }
        for (int i = attacks; i < _attacks.Count; i++)
        {
            _attacks[i].enabled = false;
        }
        for (int i = sparks; i < _sparks.Count; i++)
        {
            _sparks[i].enabled = false;
        }
    }

    /// <summary>정령의 발사 위치를 기준으로 현재 사용 중인 탄 다음부터 속성탄을 표시한다.</summary>
    private void EmitSparks(TrapActor actor, ref int used)
    {
        for (int n = 0; n < 8; n++)
        {
            float phase = (_elapsed - .31f - n * .031f) / .18f;
            if (phase < 0f || phase >= 1f)
            {
                continue;
            }
            if (used == _sparks.Count)
            {
                RawImage image = MakeIcon(_effects, CellWidth);
                image.texture = _raiders;
                image.uvRect = AtlasRegion(1, false);
                _sparks.Add(image);
            }
            RawImage spark = _sparks[used++];
            spark.enabled = true;
            float wave = Mathf.Sin(phase * Mathf.PI);
            float dx = Mathf.Lerp(.40f, -.42f, phase);
            float dy = Mathf.Lerp(.85f, .59f, phase) + wave * (n % 3 - 1) * .09f;
            spark.rectTransform.anchoredPosition = actor.Center + CellWidth * new Vector2(dx, dy);
            spark.rectTransform.sizeDelta = Vector2.one * CellWidth * (.27f + .11f * wave);
            spark.color = Color.Lerp(TrapTint(actor.Effect), Color.white, n % 2 * .36f);
        }
    }

    /// <summary>같은 초에 여러 발판이 맞힌 적도 도착 순번별로 피해를 합산한다.</summary>
    private struct LightningReaction
    {
        internal float Step;
        internal int SecondDamage;
        internal int ThirdDamage;
    }

    /// <summary>발동 기록을 한 번만 읽어 적마다 가장 빠른 도착 시각과 아직 보이지 않을 피해를 정한다.</summary>
    private void BindLightning()
    {
        _lightning.Clear();
        for (int i = 0; i < Board.TrapHits.Count; i++)
        {
            if (Board.TrapHits[i].Effect != TrapEffect.Lightning)
            {
                continue;
            }
            LobbyDefenseBoard.Monster target = Board.TrapHits[i].Target;
            int order = Board.TrapHits[i].Order;
            float step = order == 0 ? .37f : ArcTime(order) - .03f;
            _lightning.TryGetValue(target, out LightningReaction reaction);
            reaction.Step = reaction.Step == 0f ? step : Mathf.Min(step, reaction.Step);
            if (order == 1)
            {
                reaction.SecondDamage += Board.TrapHits[i].Damage;
            }
            else if (order == 2)
            {
                reaction.ThirdDamage += Board.TrapHits[i].Damage;
            }
            _lightning[target] = reaction;
        }
    }

    /// <summary>첫 타격을 0으로 세어 순번별 전류 도착 시각을 구한다.</summary>
    private static float ArcTime(int order) => ImpactTime + order * .165f;

    /// <summary>연쇄 목록과 같은 적 인스턴스의 현재 표시 좌표를 얻는다.</summary>
    private Vector2 ArcPoint(LobbyDefenseBoard.Monster target)
    {
        foreach (LobbyRaiderView actor in _raiderActors)
        {
            if (actor.Monster == target)
            {
                return actor.Root.anchoredPosition + Vector2.down * (CellWidth * .13f);
            }
        }
        return RaiderPosition(target);
    }

    /// <summary>정령에서 첫 표적으로, 이후에는 직전 표적의 현재 위치에서 다음 표적으로 잇는다.</summary>
    private void AnimateLightning(int index, ref int used)
    {
        int order = Board.TrapHits[index].Order;
        float age = _elapsed - ArcTime(order);
        if (age < -.12f || age > .24f)
        {
            return;
        }
        Vector2 end = ArcPoint(Board.TrapHits[index].Target);
        Vector2 start = order == 0
            ? CellPosition(Board.TrapHits[index].Origin) + new Vector2(.43f, .84f) * CellWidth
            : ArcPoint(Board.TrapHits[index - 1].Target);
        TakeFlash(used++).ShowArc(start, end, age, order);
    }
}
