using TMPro;
using UnityEngine;
using UnityEngine.Scripting;
using UnityEngine.UI;

/// <summary>옵션 페이지의 두 음량 슬라이더와 음소거 상태를 관리한다.</summary>
internal sealed class AudioOptions : MonoBehaviour
{
    [SerializeField] private TMP_Text[] _captions;
    [SerializeField] private Image[] _surfaces;
    [SerializeField] private Image[] _switches;
    [SerializeField] private TMP_Text[] _states;
    [SerializeField] private RectTransform[] _knobs;
    [SerializeField] private Slider[] _sliders;
    [SerializeField] private TMP_Text[] _percent;

    /// <summary>옵션을 처음 열 때 번역과 버튼 표면을 준비한다.</summary>
    private void Start()
    {
        foreach (Image image in _surfaces)
        {
            LagoonUI.PrepareSurface(image);
        }
        foreach (TMP_Text label in _captions)
        {
            label.text = LocalizationManager.Text(label.name);
        }
        Refresh(0);
        Refresh(1);
    }

    /// <summary>채널의 저장 음량과 독립 스위치 상태를 표시한다.</summary>
    private void Refresh(int index)
    {
        bool on = SoundManager.Enabled(index);
        _sliders[index].SetValueWithoutNotify(SoundManager.Level(index));
        _sliders[index].interactable = on;
        _states[index].text = LocalizationManager.Text(on ? "options.on" : "options.off");
        _states[index].color = on ? Color.white : new Color32(30, 64, 67, 255);
        _states[index].rectTransform.SetAnchors(on ? .04f : .46f, .06f, on ? .54f : .96f, .94f);
        _knobs[index].SetAnchors(on ? .57f : .05f, .1f, on ? .95f : .43f, .9f);
        LagoonUI.Surface(_switches[index], on ? new Color32(9,177,138,255) : new Color32(137,173,175,255));
        _percent[index].text = LocalizationManager.Text("common.percent", SoundManager.Level(index));
    }

    /// <summary>선택한 채널의 음소거만 전환한다.</summary>
    [Preserve]
    public void ToggleAudio(string channel)
    {
        int index = int.Parse(channel);
        SoundManager.SetChannel(index, !SoundManager.Enabled(index), SoundManager.Level(index));
        Refresh(index);
    }

    /// <summary>슬라이더의 정수 음량을 반영한다.</summary>
    [Preserve]
    public void ChangeVolume(float value)
    {
        for (int i = 0; i < _sliders.Length; i++)
        {
            int level = (int)_sliders[i].value;
            if (level != SoundManager.Level(i))
            {
                SoundManager.SetChannel(i, SoundManager.Enabled(i), level);
                _percent[i].text = LocalizationManager.Text("common.percent", level);
            }
        }
    }

    /// <summary>드래그 도중 디스크 쓰기를 피하고 패널을 닫을 때 저장한다.</summary>
    private void OnDisable() => PlayerPrefs.Save();
}
