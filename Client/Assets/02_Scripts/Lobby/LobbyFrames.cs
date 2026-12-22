using UnityEngine;
using UnityEngine.UI;

/// <summary>필요한 정지 프레임만 묶어 전장 애니메이션과 리그 화면의 원화를 따로 로드한다.</summary>
internal sealed class LobbyFrames : ScriptableObject
{
    [SerializeField] internal Texture2D[] Frames;

    /// <summary>원본 프리팹 또는 아이콘 이름 <paramref name="key"/>에 대응하는 한 장을 <paramref name="target"/>에 연결한다.</summary>
    internal bool Bind(RawImage target, string key)
    {
        foreach (Texture2D frame in Frames)
        {
            if (frame.name == key)
            {
                target.texture = frame;
                target.uvRect = new Rect(0f, 0f, 1f, 1f);
                return true;
            }
        }
        return false;
    }
}
