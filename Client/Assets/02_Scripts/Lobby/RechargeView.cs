using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>트랩의 남은 재충전 시간을 표시하는 배지의 배경과 문구를 연결한다.</summary>
internal sealed class RechargeView : MonoBehaviour
{
    [SerializeField] internal Image Background;
    [SerializeField] internal TMP_Text Label;
}
