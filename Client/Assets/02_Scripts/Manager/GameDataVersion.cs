using System;
using System.Security.Cryptography;
using System.Text;

/// <summary>클라이언트와 서버가 같은 게임 데이터와 대전 규칙을 읽었는지 대조하는 지문을 만든다.</summary>
internal static class GameDataVersion
{
    /// <summary>버전에 포함하는 게임 데이터 이름이며 이 순서로 내용을 넘긴다.</summary>
    internal static readonly string[] Names = { "BattleScoreRules", "LobbyStageRules", "LobbyUnitCatalog", "SpendingCosts" };

    /// <summary><see cref="Names"/> 순서의 XML <paramref name="texts"/>와 판정 버전으로 데이터 지문을 만든다.
    /// 웨이브 전환 시 표적을 초기화하는 로비 판정을 구분한다.</summary>
    internal static string Compute(string[] texts) => Compute(Names, texts, "LobbyStageRules/5\0");

    /// <summary>로비 표적 처리만 달랐던 버전의 저장된 대전 기록을 같은 XML <paramref name="texts"/>로 대조한다.</summary>
    internal static string PreviousReplayVersion(string[] texts) => Compute(Names, texts, "LobbyStageRules/4\0");

    /// <summary>대전 <paramref name="rule"/>과 맵 <paramref name="stage"/>의 JSON 원문을 사용해 공용 지문을 만든다.</summary>
    internal static string BattleFingerprint(string rule, string stage) =>
        Compute(new[] { "Rule", "Stage" }, new[] { rule, stage });

    /// <summary><paramref name="prefix"/> 뒤에 <paramref name="names"/>와 정규화한 <paramref name="texts"/>를 차례로 붙여 해시한다.</summary>
    private static string Compute(string[] names, string[] texts, string prefix = "")
    {
        if (texts == null || texts.Length != names.Length)
        {
            throw new ArgumentException("게임 데이터 수가 버전 목록과 다릅니다.", nameof(texts));
        }
        StringBuilder joined = new StringBuilder(prefix);
        for (int index = 0; index < texts.Length; index++)
        {
            if (texts[index] == null)
            {
                throw new ArgumentException($"{names[index]} 본문이 없습니다.", nameof(texts));
            }
            joined.Append(names[index]).Append('\n').Append(texts[index].TrimStart('\uFEFF').Replace("\r\n", "\n")).Append('\0');
        }
        using (SHA256 sha = SHA256.Create())
        {
            byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(joined.ToString()));
            StringBuilder hex = new StringBuilder(hash.Length * 2);
            foreach (byte value in hash)
            {
                hex.Append(value.ToString("x2"));
            }
            return hex.ToString();
        }
    }
}
