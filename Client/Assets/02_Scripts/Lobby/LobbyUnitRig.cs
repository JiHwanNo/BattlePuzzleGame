using UnityEngine;
using UnityEngine.UI;

/// <summary>로비와 대전에서 공유하는 유닛 프리팹의 애니메이션과 대표 초상을 연결한다.</summary>
internal sealed class LobbyUnitRig : MonoBehaviour
{
    [SerializeField] internal Animator Animator;
    [SerializeField] internal CanvasGroup Group;
    [SerializeField] internal RawImage Portrait;

    internal const float PenguinJumpDuration = .72f;

    /// <summary>방울펭귄이 웃기 시작한 뒤 <paramref name="age"/>초의 두 번 뛰는 높이를 원화 픽셀로 구한다.</summary>
    internal static float PenguinJumpHeight(float age)
    {
        if (age <= .26f || age >= .7f)
        {
            return 0f;
        }
        if (age < .51f)
        {
            return 20f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.26f, .51f, age));
        }
        return 8f * Mathf.Sin(Mathf.PI * Mathf.InverseLerp(.51f, .7f, age));
    }

    /// <summary>카탈로그에서 지정한 <paramref name="path"/>의 원본 프리팹에 연결된 뷰를 반환한다.</summary>
    internal static LobbyUnitRig Load(string path)
    {
        GameObject prefab = AssetManager.Instance.LoadResource<GameObject>(path);
        if (prefab == null)
        {
            return null;
        }
        if (!prefab.TryGetComponent(out LobbyUnitRig rig))
        {
            Debug.LogError($"[로비] {path} 루트에 LobbyUnitRig가 없습니다.");
        }
        return rig;
    }
}
