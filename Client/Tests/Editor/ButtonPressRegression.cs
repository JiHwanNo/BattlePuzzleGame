#if UNITY_EDITOR
using System;
using System.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

/// <summary>격리된 사본의 Assets에 복사한 뒤 ButtonPressRegression.Run으로 실행하는 버튼 입력 검사다.</summary>
public sealed class ButtonPressRegression : MonoBehaviour
{
    private const string Token = "ButtonPressRegression.Run";
    private const string Prefabs = "Assets/Resources/Prefab/UI/";
    private Mouse _mouse;
    private int _clicks;

    /// <summary>공용 씬에서 에디터 초기화를 마치고 플레이 모드로 전환한다.</summary>
    public static void Run()
    {
        EditorSceneManager.OpenScene("Assets/01_Scenes/SharedScene.unity");
        EditorApplication.delayCall += Enter;
    }

    /// <summary>일반 플레이에 영향을 주지 않도록 이번 실행만 표시한다.</summary>
    private static void Enter()
    {
        SessionState.SetBool(Token, true);
        EditorApplication.EnterPlaymode();
    }

    /// <summary>공용 씬의 입력 모듈 위에 검사용 캔버스를 준비한다.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Begin()
    {
        if (!SessionState.GetBool(Token, false))
        {
            return;
        }
        SessionState.SetBool(Token, false);
        Application.runInBackground = true;
        // 배치 모드에는 포커스를 받을 게임 뷰가 없다.
        InputSystem.settings = Instantiate(InputSystem.settings);
        InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
        InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
        GameObject canvas = new GameObject("Canvas", typeof(Canvas), typeof(GraphicRaycaster));
        Canvas view = canvas.GetComponent<Canvas>();
        view.renderMode = RenderMode.ScreenSpaceOverlay;
        view.sortingOrder = 32000;
        canvas.AddComponent<ButtonPressRegression>();
    }

    /// <summary>게임 시간이 멈춘 상태로 실제 프리팹 두 종류에 마우스와 터치 입력을 보낸다.</summary>
    private IEnumerator Start()
    {
        Time.timeScale = 0f;
        _mouse = InputSystem.AddDevice<Mouse>();
        UIButton button = Instantiate(AssetDatabase.LoadAssetAtPath<UIButton>(Prefabs + "Module/Button.prefab"), transform);
        button.SetCallback(this, nameof(Count), "");
        button.transform.localScale = Vector3.one * 1.2f;
        yield return null;
        yield return null;
        Vector2 center = button.transform.position;
        Send(center, false);
        yield return null;
        Send(center, true);
        yield return null;
        Check(Mathf.Approximately(button.transform.localScale.x, 1.08f) && _clicks == 0, "공용 버튼 누름");
        Send(center + Vector2.right * 150f, false);
        yield return new WaitForSecondsRealtime(0.25f);
        Check(button.transform.localScale == Vector3.one * 1.2f && _clicks == 0, "바깥에서 취소");
        Send(center, true);
        yield return null;
        Send(center, false);
        yield return null;
        Check(_clicks == 1, "클릭 한 번 전달");
        Send(center, true);
        yield return null;
        Check(Mathf.Approximately(button.transform.localScale.x, 1.08f), "연타 시 배율 유지");
        button.gameObject.SetActive(false);
        Check(button.transform.localScale == Vector3.one * 1.2f, "누르는 중 비활성화");
        Send(center, false);
        yield return null;

        Touchscreen screen = InputSystem.AddDevice<Touchscreen>();
        button.gameObject.SetActive(true);
        Send(center, true);
        yield return null;
        Check(Mathf.Approximately(button.transform.localScale.x, 1.08f), "입력 장치 전환 전 누름");
        TouchState touch = new TouchState { touchId = 1, position = center + Vector2.right * 150f, phase = TouchPhase.Began };
        InputSystem.QueueStateEvent(screen, touch);
        yield return new WaitForSecondsRealtime(0.25f);
        Check(button.transform.localScale == Vector3.one * 1.2f && _clicks == 1, "터치 전환으로 마우스 누름 취소");
        touch.phase = TouchPhase.Ended;
        InputSystem.QueueStateEvent(screen, touch);
        yield return null;
        Send(center, false);
        yield return null;
        button.gameObject.SetActive(false);

        PopupPause pause = Instantiate(AssetDatabase.LoadAssetAtPath<PopupPause>(Prefabs + "Popup/PopupPause.prefab"), transform);
        RectTransform trigger = (RectTransform)pause.transform.Find("PauseButton");
        trigger.gameObject.SetActive(true);
        yield return null;
        Vector2 border = trigger.TransformPoint(Vector2.right * trigger.rect.width * 0.48f);
        Send(border, true);
        yield return null;
        Check(trigger.localScale == Vector3.one * 0.9f && pause.ContainsTrigger(border), "축소 중 정지 버튼 외곽에서 퍼즐 입력 차단");
        Send(center, true);
        yield return null;
        Send(center, false);
        yield return new WaitForSecondsRealtime(0.25f);
        Check(trigger.localScale == Vector3.one && !pause.IsOpen, "정지 버튼 밖으로 드래그 후 취소");
        Transform overlay = pause.transform.Find("Overlay");
        overlay.gameObject.SetActive(true);
        Transform panel = overlay.Find("SafePanel");
        Button leave = panel.Find("Menu/AskLeave").GetComponent<Button>();
        leave.interactable = false;
        yield return null;
        RectTransform rect = (RectTransform)leave.transform;
        Vector2 edge = rect.TransformPoint(Vector2.right * rect.rect.width * 0.48f);
        Send(edge, true);
        yield return null;
        Check(rect.localScale == Vector3.one, "잠긴 버튼");
        Send(edge, false);
        yield return null;
        leave.interactable = true;
        Send(edge, true);
        yield return new WaitForSecondsRealtime(0.25f);
        Check(rect.localScale == Vector3.one * 0.9f && leave.gameObject.activeInHierarchy, "가장자리 길게 누름");
        Send(edge, false);
        yield return null;
        Check(panel.Find("Confirm").gameObject.activeInHierarchy && !leave.gameObject.activeInHierarchy, "나가기 확인 전환");
        pause.CancelLeave();
        Check(leave.gameObject.activeInHierarchy && rect.localScale == Vector3.one, "메뉴 복귀");

        touch = new TouchState { touchId = 2, position = edge, phase = TouchPhase.Began };
        InputSystem.QueueStateEvent(screen, touch);
        yield return null;
        Check(rect.localScale == Vector3.one * 0.9f && leave.gameObject.activeInHierarchy, "터치 누름");
        touch.phase = TouchPhase.Ended;
        InputSystem.QueueStateEvent(screen, touch);
        yield return null;
        Check(panel.Find("Confirm").gameObject.activeInHierarchy && rect.localScale == Vector3.one, "터치 해제와 복원");
        Debug.Log("BUTTON PRESS PASSED");
        EditorApplication.Exit(0);
    }

    /// <summary>마우스를 <paramref name="position"/>으로 옮기고 왼쪽 버튼을 <paramref name="down"/> 상태로 설정한다.</summary>
    private void Send(Vector2 position, bool down)
    {
        MouseState state = new MouseState { position = position };
        InputSystem.QueueStateEvent(_mouse, state.WithButton(MouseButton.Left, down));
    }

    /// <summary>공용 버튼의 실제 콜백 횟수를 기록한다.</summary>
    public void Count()
    {
        _clicks++;
    }

    /// <summary><paramref name="result"/>가 거짓이면 실패한 <paramref name="step"/>을 보고한다.</summary>
    private static void Check(bool result, string step)
    {
        if (!result)
        {
            Debug.LogError(step);
            EditorApplication.Exit(1);
            throw new InvalidOperationException(step);
        }
    }
}
#endif
