#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>자동으로 유효한 수를 입력하고 실제 서버가 승인한 결과를 확인한다.</summary>
public sealed partial class UiTour
{
    /// <summary>연습 순서 <paramref name="round"/>와 매칭된 퍼즐에 따라 플레이 화면을 기록한다.</summary>
    private IEnumerator Play(int round)
    {
        bool versus = round == 3;
        string[] modes = { "탭 매치", "3매치", "링크", "배치전" };
        string group = versus ? "대전_" : "연습_";
        string name = group + modes[round];
        yield return Until(() => ServerProgress.CanAct && _nav.CanOpenMatch, "참여 준비");
        FindFirstObjectByType<LobbyMain>().OnClickPlay();
        if (versus)
        {
            yield return Until(() => FindFirstObjectByType<PopupBattle>() != null, "매칭");
            yield return Shot("대전_상대 탐색", .8f);
            yield return Shot(name + " 준비", 1f);
        }
        else
        {
            yield return Until(() => FindFirstObjectByType<PopupTutorial>() != null, "튜토리얼 안내");
            PopupTutorial tutorial = FindFirstObjectByType<PopupTutorial>();
            yield return Until(() => !tutorial.GetComponent<PopupBase>().IsAnimating, "튜토리얼 열림");
            if (ServerProgress.Motion)
            {
                // 블록이 사라지기 전에 탭, 교환 화살표, 완성된 연결선을 각각 남긴다.
                TutorialDemoView demo = Read<TutorialDemoView>(tutorial, "_demo");
                float[] phases = { .38f, .17f, .50f };
                yield return Until(() => Read<float>(demo, "_phase") >= phases[round] &&
                    Read<float>(demo, "_phase") < phases[round] + .07f, "조작 시범");
            }
            yield return Shot(name + " 준비", 0f);
            Read<UnityEngine.UI.Button>(tutorial, "_startButton").onClick.Invoke();
        }
        yield return Until(() => GameObject.Find("BattleStartCountdown") != null, "카운트다운", 60f);
        if (versus || round == 0)
        {
            yield return Shot(name + " 카운트다운", .45f);
        }
        PuzzleGameController game = FindFirstObjectByType<PuzzleGameController>();
        yield return Until(() => game.boardView.InputEnabled, "퍼즐 입력");
        IPuzzleBoard board = Read<IPuzzleBoard>(game, "_board");
        foreach (Canvas layer in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            Debug.Log($"UI-LAYER {layer.name} {layer.renderMode} {layer.sortingLayerName} {layer.sortingOrder} {layer.planeDistance} {layer.isRootCanvas}");
        }
        Debug.Log($"UI-BOARD {game.boardView.transform.position} {game.boardView.transform.lossyScale} {_camera.orthographicSize} {_camera.pixelRect}");
        if (StageInjection.Instance.IsTutorial == versus)
        {
            throw new InvalidOperationException("연습 순서 불일치");
        }
        yield return Shot(name + " 플레이");
        PopupPause pause = FindFirstObjectByType<PopupPause>();
        CheckPauseClearance(pause, game.boardView, board);
        if (round == 0 || versus)
        {
            yield return Pause(pause, round == 0);
        }
        bool inPlay = false;
        float end = Time.realtimeSinceStartup + 140f;
        while (board.State != BoardState.Finish)
        {
            if (Time.realtimeSinceStartup > end)
            {
                throw new TimeoutException(name);
            }
            if (!inPlay && board.Objective.RemainingSeconds <= 40)
            {
                inPlay = true;
                yield return Shot(name + " 진행 중", .05f);
            }
            if (board.State == BoardState.Waiting && game.boardView.InputEnabled && !game.boardView.IsAnimating)
            {
                Move(board);
            }
            yield return new WaitForSecondsRealtime(.5f);
        }
        yield return Until(() => FindFirstObjectByType<BattleResultView>() != null, "경기 결과");
        BattleResultView result = FindFirstObjectByType<BattleResultView>();
        CanvasGroup buttons = Read<CanvasGroup>(result, "_actions");
        yield return Until(() => buttons.gameObject.activeInHierarchy && buttons.interactable, "서버 정산");
        yield return Shot(name + " 결과", 1.2f);
        result.OnClickLobby();
        yield return Until(() => game == null, "게임 종료");
        yield return Lobby();
        if (versus)
        {
            yield return Shot("대전_로비 복귀");
        }
    }

    /// <summary>일시정지 버튼과 왼쪽 위 퍼즐 칸의 화면 사각형이 겹치는지 검사한다.</summary>
    private void CheckPauseClearance(PopupPause pause, PuzzleBoardView view, IPuzzleBoard board)
    {
        RectTransform trigger = Read<RectTransform>(pause, "_trigger");
        Vector3[] corners = new Vector3[4];
        trigger.GetWorldCorners(corners);
        Vector2 min = RectTransformUtility.WorldToScreenPoint(_camera, corners[0]);
        Vector2 max = RectTransformUtility.WorldToScreenPoint(_camera, corners[2]);
        Vector3 cell = view.GetLocalPos(new GridPos(0, board.Height - 1));
        Vector3 edge = new Vector3(1f, 1f, 0f) * (view.cellSize * .5f);
        Vector2 low = _camera.WorldToScreenPoint(view.transform.TransformPoint(cell - edge));
        Vector2 high = _camera.WorldToScreenPoint(view.transform.TransformPoint(cell + edge));
        if (Rect.MinMaxRect(min.x, min.y, max.x, max.y).Overlaps(Rect.MinMaxRect(low.x, low.y, high.x, high.y)))
        {
            throw new InvalidOperationException("일시정지 버튼이 퍼즐 왼쪽 위 칸을 가립니다.");
        }
    }

    /// <summary>화면에서 <paramref name="button"/> 중앙을 실제로 받는 대상에만 클릭을 전달한다.</summary>
    private void ClickPauseButton(Transform button)
    {
        Canvas.ForceUpdateCanvases();
        PointerEventData pointer = new PointerEventData(EventSystem.current)
        {
            position = RectTransformUtility.WorldToScreenPoint(_camera, button.position)
        };
        List<RaycastResult> hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(pointer, hits);
        if (hits.Count == 0 || ExecuteEvents.GetEventHandler<IPointerClickHandler>(hits[0].gameObject) != button.gameObject)
        {
            string receiver = hits.Count == 0 ? "없음" : hits[0].gameObject.name;
            throw new InvalidOperationException($"버튼 {button.name} 중앙의 입력 대상이 잘못되었습니다. 수신 대상 {receiver}");
        }
        ExecuteEvents.Execute(button.gameObject, pointer, ExecuteEvents.pointerClickHandler);
    }

    /// <summary>일시정지 <paramref name="pause"/>에서 <paramref name="details"/>이면 빠른 전환과 전체 설명을 확인한다.</summary>
    private IEnumerator Pause(PopupPause pause, bool details)
    {
        ClickPauseButton(Read<RectTransform>(pause, "_trigger"));
        yield return Until(() => pause.IsOpen, "일시정지");
        if (details)
        {
            yield return Shot("일시정지_메뉴");
            Transform menu = Read<GameObject>(pause, "_menu").transform;
            Transform guide = Read<GameObject>(pause, "_guide").transform;
            Transform detail = Read<GameObject>(pause, "_details").transform;
            ClickPauseButton(menu.Find("OpenGuide"));
            // 새 화면이 그려진 직후 상세로 진입하고 확대 시간이 지난 뒤 돌아와도 배율이 복구되어야 한다.
            yield return new WaitForSecondsRealtime(.08f);
            ClickPauseButton(guide.Find("ReadMore"));
            yield return new WaitForSecondsRealtime(PopupMotion.Duration + .1f);
            ClickPauseButton(detail.Find("Back"));
            if (!guide.gameObject.activeInHierarchy || guide.localScale != Vector3.one)
            {
                throw new InvalidOperationException("상세에서 복귀한 게임 설명의 표시 상태 또는 배율이 잘못되었습니다.");
            }
            int pages = Read<ICollection>(pause, "_pages").Count;
            for (int i = 0; i < pages; i++)
            {
                string topic = Read<TMPro.TMP_Text>(pause, "_heading").text;
                yield return Shot("일시정지_" + topic);
                pause.OpenDetails();
                yield return Shot("일시정지_" + topic + " 상세");
                pause.CloseDetails();
                pause.NextPage();
            }
            pause.CloseGuide();
            pause.OpenSkins();
            yield return Shot("일시정지_스킨 조합");
            pause.CloseSkins();
            pause.AskLeave();
            yield return Shot("일시정지_나가기 확인");
            pause.CancelLeave();
        }
        else
        {
            yield return Shot("대전_일시정지");
            pause.OpenGuide();
            pause.PreviousPage();
            yield return Shot("대전_최종 점수 도움말");
            pause.OpenDetails();
            yield return Shot("대전_최종 점수 상세");
            pause.CloseDetails();
            pause.CloseGuide();
        }
        pause.Resume();
        yield return Until(() => !pause.IsOpen, "재개");
    }

    /// <summary>서버의 연습 상대처럼 <paramref name="board"/>에서 가능한 수를 찾아 입력한다.</summary>
    private static void Move(IPuzzleBoard board)
    {
        switch (board)
        {
            case TapMatchPuzzleBoard tap when tap.TryFindTap(out GridPos position):
                board.Input(position);
                break;
            case ThreeMatchPuzzleBoard three when three.TryFindSwap(out GridPos from, out GridPos to):
                board.Input(from);
                board.Input(to);
                break;
            case LinkPuzzleBoard link when link.TryFindLink(true, out PuzzleCell center, out PuzzleCell first, out PuzzleCell second):
                board.Input(first.Position);
                board.Input(center.Position);
                board.Input(second.Position);
                break;
            default:
                return;
        }
        board.InputEnd();
    }
}
#endif
