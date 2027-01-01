#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>임시 프로젝트에서만 실행한다. 두 번의 에디터 실행 사이에 구매 응답이 유실된 상황을 재현한다.</summary>
public static class PendingActionPlayRegression
{
    private static double _indexDeadline;

    /// <summary>검사용 빈 씬에서 플레이 모드를 시작한다.</summary>
    public static void Run()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PUZZLE_RECOVERY_PHASE")))
        {
            throw new InvalidOperationException("복구 테스트 설정이 없습니다.");
        }
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        _indexDeadline = EditorApplication.timeSinceStartup + 60;
        EditorApplication.delayCall += StartPlay;
    }

    /// <summary>시작 중인 검색 인덱스가 만들어지고 나서 플레이 모드에 진입한다.</summary>
    private static void StartPlay()
    {
        if (!System.IO.File.Exists("UserSettings/Search.index"))
        {
            Check(EditorApplication.timeSinceStartup < _indexDeadline, "검색 인덱스 생성 시간 초과");
            EditorApplication.delayCall += StartPlay;
            return;
        }
        EditorApplication.EnterPlaymode();
    }

    /// <summary>환경 변수로 지정한 임시 로컬 서버에서만 인증 없는 두 개발 계정으로 실행한다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void StartTest()
    {
        string phase = Environment.GetEnvironmentVariable("PUZZLE_RECOVERY_PHASE");
        if (phase != "send" && phase != "recover")
        {
            return;
        }
        string server = Environment.GetEnvironmentVariable("PUZZLE_RECOVERY_SERVER");
        if (!Uri.TryCreate(server, UriKind.Absolute, out Uri endpoint) || !endpoint.IsLoopback || endpoint.Port == 7777)
        {
            EditorApplication.Exit(2);
            return;
        }
        GameObject holder = new GameObject("PendingActionPlayRegression");
        NetworkManager network = holder.AddComponent<NetworkManager>();
        GameDataManager data = holder.AddComponent<GameDataManager>();
        data.Apply(Environment.GetEnvironmentVariable("PUZZLE_RECOVERY_VERSION"));
        UserDataManager user = holder.AddComponent<UserDataManager>();
        network.StartCoroutine(Verify(user, server, phase));
    }

    /// <summary>새 프로세스에서 <paramref name="user"/>를 초기화하고 <paramref name="server"/>에 <paramref name="phase"/> 단계의 요청을 보낸다.</summary>
    private static IEnumerator Verify(UserDataManager user, string server, string phase)
    {
        string uid = Environment.GetEnvironmentVariable("PUZZLE_RECOVERY_UID");
        PendingActionStore store = new PendingActionStore(Application.persistentDataPath, server, uid, "test:");
        NetworkManager network = NetworkManager.Instance;
        if (phase == "recover")
        {
            string original = store.Read();
            Check(original != null, "이전 실행 구매 파일");
            foreach (string kind in new[] { "enter", "retry", "open" })
            {
                string testUid = uid + "-" + kind;
                network.Initialize(server, testUid, false);
                yield return user.VerifyProgress(false);
                Check(!ServerProgress.Failed && user.Profile.Revision == 1, "검사용 첫 접속");
                ulong lives = user.Profile.Lives;
                PendingActionStore pending = new PendingActionStore(Application.persistentDataPath, server, testUid, "test:");
                if (kind == "open")
                {
                    // 승인된 과거 접속의 영수증만으로 로비를 열지 않고 새 접속을 확인한다.
                    ServerProgress.Send("open");
                    ServerProgress.Clear();
                    yield return new WaitForSecondsRealtime(1);
                }
                else
                {
                    pending.Save(original.Replace(uid, testUid).Replace("packBuy", kind).Replace("\"first\":1", "\"first\":0"));
                    ServerProgress.Clear();
                }
                user.Identity.Clear();
                yield return user.VerifyProgress(false);
                Check(!ServerProgress.Failed && user.Profile.Revision == (kind == "open" ? 3 : 2) &&
                    user.Profile.Lives == lives && pending.Read() == null, "재접속 처리 " + kind);
                ServerProgress.Clear();
                user.Identity.Clear();
            }
            network.Initialize(server, uid + "-other", false);
            yield return user.VerifyProgress(false);
            Check(original != null && original == store.Read() && !ServerProgress.Failed &&
                user.Profile.Revision == 1 && ServerProgress.Pack == null, "다른 UID의 구매 격리");
            // 다른 계정은 같은 입력을 저장만 한 뒤, 첫 전송 전에 종료한 상황을 만든다.
            string otherUid = uid + "-other";
            PendingActionStore other = new PendingActionStore(Application.persistentDataPath, server, otherUid, "test:");
            other.Save(original.Replace(uid, otherUid));
            ServerProgress.Clear();
            user.Identity.Clear();
            yield return user.VerifyProgress(false);
            Check(!ServerProgress.Failed && user.Profile.Revision == 3 && user.Profile.FreeGold == 108 &&
                ServerProgress.Pack != null && other.Read() == null && original == store.Read(), "전송 전 종료 복구");
            ServerProgress.Clear();
            user.Identity.Clear();
        }
        network.Initialize(server, uid, false);
        yield return user.VerifyProgress(false);
        Check(!ServerProgress.Failed && ServerProgress.Board != null && user.Profile.Uid == uid, "접속과 전장 복원");
        if (phase == "send")
        {
            Check(user.Profile.Revision == 1 && store.Read() == null, "첫 접속 승인");
            ServerProgress.Send("packBuy", first: 1);
            string saved = store.Read();
            Check(saved != null && saved.Contains("packBuy") && !saved.Contains("accessToken"), "구매 전송 시 원본 보관");
            // 응답 콜백을 적용하지 않은 채 프로세스를 종료한다. 서버 승인은 바깥 검사에서 확인한다.
            ServerProgress.Clear();
            yield return new WaitForSecondsRealtime(1);
            Check(saved == store.Read(), "응답 유실 시 파일 유지");
        }
        else
        {
            Check(user.Profile.Revision == 3 && user.Profile.FreeGold == 108 &&
                ServerProgress.Pack != null && ServerProgress.Pack.Total == 1 && store.Read() == null, "한 번 차감 후 팩 복구");
        }
        Debug.Log("PendingActionPlayRegression OK " + phase);
        EditorApplication.Exit(0);
    }

    /// <summary><paramref name="ok"/>가 거짓이면 <paramref name="label"/> 단계에서 배치 검사를 중단한다.</summary>
    private static void Check(bool ok, string label)
    {
        if (!ok)
        {
            Debug.LogError(label);
            EditorApplication.Exit(1);
            throw new InvalidOperationException(label);
        }
    }
}
#endif
