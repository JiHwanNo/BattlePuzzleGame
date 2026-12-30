using UnityEngine;

/// <summary>
/// 사운드 재생 및 관리를 담당하는 싱글톤 매니저
/// </summary>
public class SoundManager : MonoBehaviour
{
    private static SoundManager _instance;
    private static readonly string[] EnabledKeys = { "Audio.Enabled.0", "Audio.Enabled.1" };
    private static readonly string[] LevelKeys = { "Audio.Level.0", "Audio.Level.1" };
    private static readonly float?[] Volumes = new float?[2];

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static SoundManager Instance => _instance;

    /// <summary>기기별 배경음과 효과음의 음소거 상태를 읽는다.</summary>
    internal static bool Enabled(int channel) => PlayerPrefs.GetInt(EnabledKeys[channel], 1) != 0;

    /// <summary>음소거 중에도 사용자가 고른 음량을 유지한다.</summary>
    internal static int Level(int channel) => Mathf.Clamp(PlayerPrefs.GetInt(LevelKeys[channel], 100), 0, 100);

    /// <summary>재생할 때 적용할 음량 배율이다. 0은 배경음, 1은 효과음이다.</summary>
    internal static float Volume(int channel) => Volumes[channel] ??= Enabled(channel) ? Level(channel) * .01f : 0f;

    /// <summary>조작한 채널의 음량과 스위치를 기기에 저장한다.</summary>
    internal static void SetChannel(int channel, bool enabled, int level)
    {
        PlayerPrefs.SetInt(EnabledKeys[channel], enabled ? 1 : 0);
        PlayerPrefs.SetInt(LevelKeys[channel], Mathf.Clamp(level, 0, 100));
        Volumes[channel] = null;
    }

    /// <summary>
    /// 싱글톤 인스턴스 등록 및 중복 방지
    /// </summary>
    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
    }
}
