using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>씬에 포함된 배경과 글자로 타이틀을 연출하고, 공용 초기화가 끝나면 서비스 설정을 넘기고 로딩 화면을 연다.</summary>
public class TitleMain : MonoBehaviour
{
    [SerializeField] private TMP_Text _logo;
    [SerializeField] private TextAsset _startupTexts;
    [SerializeField] private Image _background;
    [SerializeField] private ServiceSettings _settings;
    private const float RevealSeconds = 1f;
    private const float HoldSeconds = 1f;
    private Camera _sharedCamera;
    private Color _previousCameraColor;

    /// <summary>공용 카메라가 타이틀을 그리기 전에 씬에 저장된 시작색을 적용한다.</summary>
    private void OnEnable()
    {
#if UNITY_EDITOR
        // 에디터가 첫 UI 셰이더를 준비하는 동안 청록 대체색을 그리지 않도록 한다.
        UnityEditor.ShaderUtil.CompilePass(_background.materialForRendering, 0, true);
        UnityEditor.ShaderUtil.CompilePass(_logo.fontSharedMaterial, 0, true);
#endif
        LocalizationManager.PrepareStartup(_startupTexts);
        _logo.text = LocalizationManager.StartupText("startup.logo");
        SceneManager.sceneLoaded += OnSceneLoaded;
        SetOpeningCameraColor();
    }

    /// <summary><paramref name="scene"/>이 <paramref name="mode"/>로 열려 공용 카메라가 준비되면 시작색을 적용한다.</summary>
    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => SetOpeningCameraColor();

    /// <summary>공용 카메라의 배경색을 보관하고 타이틀의 첫 화면과 맞춘다.</summary>
    private void SetOpeningCameraColor()
    {
        Camera camera = CameraController.MainCamera;
        if (camera == null)
        {
            return;
        }
        _previousCameraColor = camera.backgroundColor;
        _sharedCamera = camera;
        camera.backgroundColor = Color.black;
        SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    /// <summary>타이틀이 닫히면 공용 카메라가 다음 화면에서 사용할 배경색을 복원한다.</summary>
    private void OnDisable()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        if (_sharedCamera != null)
        {
            _sharedCamera.backgroundColor = _previousCameraColor;
            _sharedCamera = null;
        }
    }

    /// <summary>배경색을 밝히며 로고의 자간을 좁히고 연출과 공용 씬 준비가 끝나면 이동한다.</summary>
    private IEnumerator Start()
    {
        Color openingColor = _background.color;
        Color settledColor = new Color32(26, 92, 45, 255);
        float settledSpacing = _logo.characterSpacing;
        float elapsed = 0f;
        while (elapsed < RevealSeconds)
        {
            float reveal = Mathf.SmoothStep(0f, 1f, elapsed / RevealSeconds);
            _background.color = Color.Lerp(openingColor, settledColor, reveal);
            _logo.characterSpacing = Mathf.Lerp(settledSpacing + 12f, settledSpacing, reveal);
            _logo.alpha = reveal;
            yield return null;
            elapsed += Time.unscaledDeltaTime;
        }
        _background.color = settledColor;
        _logo.characterSpacing = settledSpacing;
        _logo.alpha = 1f;
        yield return new WaitForSecondsRealtime(HoldSeconds);
        while (Main.Instance == null)
        {
            yield return null;
        }
        Main.Instance.Apply(_settings);
        Main.Instance.MoveScene(SceneEnum.TitleScene, SceneEnum.LobbyScene);
    }
}
