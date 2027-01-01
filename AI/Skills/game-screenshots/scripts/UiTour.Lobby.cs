#if UNITY_EDITOR
using System.Collections;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비에서 실제 버튼이 사용하는 핸들러를 순서대로 호출한다.</summary>
public sealed partial class UiTour
{
    /// <summary>초기 방어선과 한 장을 배치하는 과정을 기록한다.</summary>
    private IEnumerator Home()
    {
        yield return Shot("로비_메인 전장");
        _nav.OpenIdleReward();
        yield return Shot("로비_방치 보상");
        _nav.CloseIdleReward();
        LobbyDefenseView field = FindFirstObjectByType<LobbyDefenseView>();
        field.BeginPlacement();
        yield return Shot("로비_배치 모드");
        LobbyDefenseBoard board = field.Board;
        LobbyCard card = board.Cards.First(c => c.Unit.Role == LobbyDefenseBoard.Piece.Archer && c.Cell < 0);
        field.SelectCard(card);
        int cell = board.Entrance + board.SpawnColumnCount + 1 - board.Width;
        field.SendMessage("PreviewCell", cell);
        yield return Shot("로비_사거리와 예상 경로");
        yield return Until(() => ServerProgress.CanAct, "배치");
        field.SendMessage("CommitPlacement", cell);
        yield return Until(() => card.Cell == cell && ServerProgress.CanAct, "배치 저장");
        _nav.CancelPlacement();
        yield return Shot("로비_방어 전투", 2f);
    }

    /// <summary>일반과 유료 상품을 살펴보고 테스트 골드로 팩을 연다.</summary>
    private IEnumerator Shop()
    {
        _nav.OnClickTab("0");
        yield return Shot("상점_일반 상점", 1.2f);
        ShopPage shop = FindFirstObjectByType<ShopPage>();
        shop.Click("1");
        yield return Shot("상점_할인 상품 구매 확인");
        shop.Click("close");
        yield return Until(() => ServerProgress.CanAct, "무료 선물 준비");
        shop.Click("0");
        yield return Until(() => (ServerProgress.ShopMask & 1) != 0, "무료 선물");
        yield return Shot("상점_오늘의 선물");
        shop.Click("close");
        shop.Click("0");
        yield return Shot("상점_광고 안내");
        shop.Click("close");
        shop.Click("more");
        yield return Shot("상점_패키지와 단일 상품");
        shop.Click("paid");
        yield return Shot("상점_유료 상점");
        shop.Click("12");
        yield return Shot("상점_결제 안내");
        shop.Click("close");
        shop.Click("basic");
        shop.Click("top");
        shop.Click("draw");
        yield return Until(() => FindFirstObjectByType<ForestPackView>() != null, "팩 상점");
        ForestPackView pack = FindFirstObjectByType<ForestPackView>();
        yield return Shot("카드 팩_팩 수량 선택");
        pack.Buy("10");
        yield return Shot("카드 팩_구매 확인");
        pack.ConfirmPurchase();
        yield return Until(() => pack.Controls.interactable && pack.Picks[0].isActiveAndEnabled, "카드 선택");
        yield return Shot("카드 팩_다섯 장 중 선택");
        pack.Pick("2");
        yield return WaitPack(pack);
        yield return Shot("카드 팩_선택 결과");
        pack.Skip();
        yield return WaitPack(pack);
        yield return Shot("카드 팩_전체 획득 결과");
        pack.Next();
        yield return Until(() => ServerProgress.Pack == null && ServerProgress.CanAct, "팩 수령");
    }

    /// <summary>특별 등급의 추가 확인 단계를 처리한다.</summary>
    private static IEnumerator WaitPack(ForestPackView pack)
    {
        float end = Time.realtimeSinceStartup + 35f;
        while (Read<bool>(pack, "_locked"))
        {
            if (Time.realtimeSinceStartup > end)
            {
                throw new System.TimeoutException("팩 연출");
            }
            if (Read<bool>(pack, "_awaiting"))
            {
                pack.Next();
            }
            yield return null;
        }
    }

    /// <summary>선택할 수 있는 카드 중 첫 번째를 찾는다.</summary>
    private InventoryCardView Card(bool archer = false)
    {
        return _nav.GetComponentsInChildren<InventoryCardView>().FirstOrDefault(c =>
            c.Card != null && c.Inspect.isActiveAndEnabled && c.Inspect.interactable &&
            (!archer || c.Card.Unit.Role == LobbyDefenseBoard.Piece.Archer));
    }

    /// <summary>목록, 상세, 치료, 성장, 아이템과 스킨을 확인한다.</summary>
    private IEnumerator Inventory()
    {
        yield return new WaitForSecondsRealtime(1f);
        _nav.OnClickTab("1");
        _nav.OpenInventoryCards();
        Read<ScrollRect>(_nav, "_inventoryScroll").verticalNormalizedPosition = 1f;
        yield return Shot("인벤토리_보유 카드");
        InventorySortMenu sort = Read<InventorySortMenu>(_nav, "_sortMenu");
        sort.OpenSortMenu();
        yield return Shot("인벤토리_정렬 기준");
        sort.CloseSortMenu();
        InventoryTagView tag = _nav.GetComponentInChildren<InventoryTagView>();
        tag.OnClickTag();
        yield return Shot("인벤토리_태그 필터");
        tag.OnClickTag();
        yield return new WaitForSecondsRealtime(.4f);
        Card(true).OnClickInspect();
        yield return Shot("인벤토리_카드 상세", .8f);
        _nav.ToggleDetailStat("0");
        yield return Shot("인벤토리_공격력 상세");
        _nav.ToggleDetailStat("0");
        _nav.ToggleDetailStat("2");
        yield return Shot("인벤토리_회복약과 치료");
        _nav.CancelTreatment();
        _nav.OpenAttackPreview();
        yield return Shot("인벤토리_공격 범위와 특성", .8f);
        _nav.CloseAttackPreview();
        _nav.BackFromDetail();
        yield return new WaitForSecondsRealtime(.65f);
        _nav.OpenUpgrade();
        yield return Shot("성장_강화 대상 선택");
        Card(true).OnClickInspect();
        yield return Shot("성장_강화 미리보기");
        _nav.CloseGrowth();
        _nav.CancelSelection();
        _nav.OpenSalvage();
        yield return Shot("성장_분해 대상 선택");
        Card().OnClickInspect();
        yield return Shot("성장_분해 미리보기");
        _nav.CloseGrowth();
        _nav.CancelSelection();
        _nav.OpenFusion();
        yield return Shot("성장_합성 대상 선택");
        if (Card() != null)
        {
            Card().OnClickInspect();
            yield return Shot("성장_합성 재료 선택");
            Card().OnClickInspect();
            yield return Shot("성장_합성 미리보기");
            _nav.CloseFusion();
            _nav.CancelSelection();
        }
        _nav.CancelSelection();
        _nav.OpenInventoryItems();
        yield return Shot("인벤토리_아이템");
        _nav.ShowSandTip();
        yield return Shot("인벤토리_황금 모래 설명");
        InventorySkins skins = Read<InventorySkins>(_nav, "_skinShelf");
        skins.OpenShelf();
        yield return Shot("스킨_블록");
        skins.PreviewSkin("1");
        skins.ChooseCategory("1");
        skins.PreviewSkin("1");
        yield return Shot("스킨_보드와 조합 미리보기");
        skins.ApplySkin();
        yield return Shot("스킨_구매 확인");
        skins.CloseDialog();
        skins.PreviewSkin("2");
        skins.ChooseCategory("0");
        skins.PreviewSkin("2");
        yield return Shot("스킨_크리스털과 숲 조합");
        skins.ChooseCategory("2");
        yield return Shot("스킨_디펜스 배경");
        skins.PreviewSkin("1");
        yield return Shot("스킨_버드나무 숲 미리보기");
        skins.PreviewSkin("2");
        yield return Shot("스킨_햇살 초원 미리보기");
        skins.AllSkins();
        yield return Shot("스킨_전체 목록");
        skins.CloseDialog();
    }

    /// <summary>리그의 하위 페이지를 거쳐 옵션과 메인으로 이동한다.</summary>
    private IEnumerator League()
    {
        _nav.OnClickTab("3");
        yield return Until(() => FindFirstObjectByType<LeaguePage>() != null, "리그");
        yield return Shot("리그_시즌 메인", 1.2f);
        LeaguePage league = FindFirstObjectByType<LeaguePage>();
        league.Navigate("ranking");
        yield return Shot("리그_내 성적");
        league.Navigate("table");
        yield return Shot("리그_보상표");
        league.Navigate("history");
        yield return Shot("리그_시즌 기록");
        league.Navigate("home");
        league.Navigate("close");
        yield return new WaitForSecondsRealtime(.8f);
        _nav.OnClickTab("4");
        yield return Shot("옵션_소리와 화면 전환", .9f);
        _nav.OnClickTab("2");
        yield return new WaitForSecondsRealtime(1f);
    }
}
#endif
