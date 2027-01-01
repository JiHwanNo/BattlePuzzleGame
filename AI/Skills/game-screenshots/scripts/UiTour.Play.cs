#if UNITY_EDITOR
using System;
using System.Collections;
using Puzzle.Core;
using UnityEngine;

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
        if (round == 0 || versus)
        {
            yield return Pause(round == 0);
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

    /// <summary>일시정지 안내와 <paramref name="details"/>에 따라 추가 팝업을 촬영한다.</summary>
    private IEnumerator Pause(bool details)
    {
        PopupPause pause = FindFirstObjectByType<PopupPause>();
        pause.OpenPause();
        yield return Until(() => pause.IsOpen, "일시정지");
        if (details)
        {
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
            pause.PreviousPage();
            yield return Shot("대전_최종 점수 도움말");
            pause.OpenDetails();
            yield return Shot("대전_최종 점수 상세");
            pause.CloseDetails();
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
