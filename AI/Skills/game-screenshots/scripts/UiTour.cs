#if UNITY_EDITOR
using System;
using System.Collections;
using System.IO;
using System.Reflection;
using Puzzle.Core;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;

/// <summary>임시 프로젝트에서 실제 씬을 순회하며 같은 크기의 세로 화면을 기록한다.</summary>
[DefaultExecutionOrder(30000)]
public sealed partial class UiTour : MonoBehaviour
{
    private const string Token = "UiTour.Request";
    private const int Width = 800;
    private const int Height = 1422;
    private Camera _camera;
    private RenderTexture _target;
    private Texture2D _pixels;
    private string _output;
    private string _url;
    private int _count;
    private bool _failed;
    private LobbyNavigation _nav;

    /// <summary>에디터에서 사본의 타이틀을 연다.</summary>
    public static void Run()
    {
        if (Application.productName != "UIReview" || !File.Exists("../capture.txt"))
        {
            throw new InvalidOperationException("촬영 사본이 아닙니다.");
        }
        EditorSceneManager.OpenScene("Assets/01_Scenes/TitleScene.unity");
        EditorApplication.delayCall += StartPlay;
    }

    /// <summary>초기 인덱싱과 씬 준비가 끝난 뒤 재생한다.</summary>
    private static void StartPlay()
    {
        if (!File.Exists("UserSettings/Search.index"))
        {
            EditorApplication.delayCall += StartPlay;
            return;
        }
        PlayerPrefs.SetString("Language", "ko");
        SessionState.SetBool(Token, true);
        EditorApplication.EnterPlaymode();
    }

    /// <summary>자동 순회 요청에만 씬 전환을 따라가는 기록기를 만든다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Boot()
    {
        if (SessionState.GetBool(Token, false))
        {
            SessionState.SetBool(Token, false);
            Application.runInBackground = true;
            GameObject host = new GameObject("UiTour");
            DontDestroyOnLoad(host);
            host.AddComponent<UiTour>();
        }
    }

    /// <summary>코루틴 예외가 나면 다음 프레임에서 실패로 종료한다.</summary>
    private void CheckLog(string message, string trace, LogType type)
    {
        if (type == LogType.Exception || type == LogType.Assert)
        {
            _failed = true;
        }
    }

    /// <summary>배치 모드에서 오버레이도 게임 카메라에 포함하고 씬의 기준 배율을 유지한다.</summary>
    private void LateUpdate()
    {
        if (_failed)
        {
            EditorApplication.Exit(2);
            return;
        }
        if (_camera == null)
        {
            _camera = CameraController.MainCamera;
            if (_camera == null)
            {
                return;
            }
            // 게임 씬 진입 시 Camera.main으로 찾을 수 있어야 한다.
            Debug.Log($"UI-TOUR 화면 {Screen.width}x{Screen.height}");
            _camera.targetTexture = _target;
            _camera.aspect = (float)Width / Height;
        }
        foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
        {
            if (!canvas.isRootCanvas)
            {
                continue;
            }
            // 씬 전용 카메라가 사라진 동안 배경을 전경 오버레이로 변환하지 않는다.
            if (canvas.name == "TutorialScenery")
            {
                canvas.worldCamera = _camera;
                continue;
            }
            if (canvas.renderMode != RenderMode.ScreenSpaceOverlay)
            {
                continue;
            }
            float units = canvas.referencePixelsPerUnit;
            if (canvas.TryGetComponent(out CanvasScaler scaler))
            {
                scaler.enabled = false;
            }
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = _camera;
            canvas.planeDistance = 5f;
            canvas.sortingLayerName = "Popup";
            canvas.sortingOrder = canvas.gameObject.scene.name == "SharedScene" ? 110 : 0;
            canvas.scaleFactor = 1f;
            canvas.referencePixelsPerUnit = units;
        }
    }

    /// <summary>준비 조건 <paramref name="ready"/>가 시간 안에 충족돼야 다음 조작을 진행한다.</summary>
    private static IEnumerator Until(Func<bool> ready, string step, float seconds = 30f)
    {
        float end = Time.realtimeSinceStartup + seconds;
        while (!ready())
        {
            if (Time.realtimeSinceStartup > end)
            {
                throw new TimeoutException(step);
            }
            yield return null;
        }
    }

    /// <summary>화면 전환이 끝나면 <paramref name="label"/>로 원본 프레임을 저장한다.</summary>
    private IEnumerator Shot(string label, float delay = .55f)
    {
        if (delay > 0f)
        {
            yield return new WaitForSecondsRealtime(delay);
        }
        Canvas.ForceUpdateCanvases();
        foreach (Camera camera in Camera.allCameras)
        {
            if (camera != _camera && camera.targetTexture != null)
            {
                camera.Render();
            }
        }
        _camera.Render();
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = _target;
        _pixels.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
        _pixels.Apply();
        RenderTexture.active = previous;
        string name = $"{++_count:00}_{label}.png";
        File.WriteAllBytes(Path.Combine(_output, name), _pixels.EncodeToPNG());
        Debug.Log("UI-TOUR " + name);
    }

    /// <summary>네트워크와 화면 전환이 끝난 로비에서 테스트 서버 주소를 대조한다.</summary>
    private IEnumerator Lobby()
    {
        yield return Until(() => FindFirstObjectByType<LobbyNavigation>() != null &&
            !Main.Instance.IsMovingScene && ServerProgress.CanAct && ServerProgress.Defense != null, "로비", 75f);
        if (NetworkManager.Instance.BaseUrl != _url)
        {
            throw new InvalidOperationException("접속 주소 불일치");
        }
        _nav = FindFirstObjectByType<LobbyNavigation>();
        yield return new WaitForSecondsRealtime(.6f);
    }

    /// <summary>시작, 로비, 세 가지 연습과 배치전을 순서대로 촬영한다.</summary>
    private IEnumerator Start()
    {
        Application.logMessageReceived += CheckLog;
        string[] config = File.ReadAllLines("../capture.txt");
        _url = config[0];
        _output = config[1];
        _target = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
        _pixels = new Texture2D(Width, Height, TextureFormat.RGB24, false);
        yield return Until(() => _camera != null, "공용 카메라");
        yield return Shot("시작_타이틀", 1.15f);
        yield return Until(() => FindFirstObjectByType<LoadingScreen>() != null, "로딩");
        yield return null;
        yield return Shot("시작_로딩", 0f);
        yield return Lobby();
        yield return Home();
        yield return Shop();
        yield return Inventory();
        yield return League();
        for (int round = 0; round < 4; round++)
        {
            yield return Play(round);
        }
        _nav.OnClickTab("3");
        yield return Shot("대전_배치전 진행 상황", 1f);
        File.WriteAllText(Path.Combine(_output, "complete.txt"), _count.ToString());
        EditorApplication.Exit(0);
    }

    /// <summary>테스트 중에만 사용하도록 외부에 노출되지 않은 화면 상태를 읽는다.</summary>
    private static T Read<T>(object owner, string name)
    {
        FieldInfo field = owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
        return (T)field.GetValue(owner);
    }
}
#endif
