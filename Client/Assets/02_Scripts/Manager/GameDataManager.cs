using UnityEngine;

/// <summary>
/// 게임 데이터 로드 및 관리를 담당하는 싱글톤 매니저
/// </summary>
public class GameDataManager : MonoBehaviour
{
    private static GameDataManager _instance;

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static GameDataManager Instance => _instance;

    /// <summary>현재 세션에 적용한 대전 종료 점수 규칙이며 시작 데이터를 읽기 전에는 null이다.</summary>
    internal BattleScoreRules BattleScoreRules { get; private set; }

    /// <summary>현재 세션에 적용한 로비 방어전 스테이지 규칙이며 시작 데이터를 읽기 전에는 null이다.</summary>
    internal LobbyStageRules LobbyStageRules { get; private set; }

    /// <summary>현재 세션이 읽은 게임 데이터 XML의 버전 값이며 서버가 자기 데이터와 대조한다. 읽기 전에는 null이다.</summary>
    internal string DataVersion { get; private set; }

    /// <summary>읽은 게임 데이터 XML로 계산한 <paramref name="dataVersion"/>을 현재 세션에 기록한다.</summary>
    internal void Apply(string dataVersion)
    {
        DataVersion = dataVersion;
    }

    /// <summary>검증을 마친 <paramref name="battleScore"/>를 현재 세션의 게임 데이터로 적용한다.</summary>
    internal void Apply(BattleScoreRules battleScore)
    {
        BattleScoreRules = battleScore;
    }

    /// <summary>검증을 마친 <paramref name="lobbyStages"/>를 현재 세션의 게임 데이터로 적용한다.</summary>
    internal void Apply(LobbyStageRules lobbyStages)
    {
        LobbyStageRules = lobbyStages;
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
