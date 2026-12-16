using System;
using System.Security.Cryptography;
using System.Text;

/// <summary>클라이언트와 서버가 같은 게임 데이터 XML을 읽었는지 대조하는 버전 값을 만든다.</summary>
internal static class GameDataVersion
{
    /// <summary>버전에 포함하는 게임 데이터 이름이며 이 순서로 내용을 넘긴다.</summary>
    internal static readonly string[] Names = { "BattleScoreRules", "LobbyStageRules", "LobbyUnitCatalog", "SpendingCosts" };

    /// <summary><see cref="Names"/> 순서로 나열한 XML 본문 <paramref name="texts"/>에서 BOM과 줄바꿈 차이를 없앤 SHA-256 16진수 값을 반환한다.</summary>
    internal static string Compute(string[] texts)
    {
        if (texts == null || texts.Length != Names.Length)
        {
            throw new ArgumentException("게임 데이터 수가 버전 목록과 다릅니다.", nameof(texts));
        }
        StringBuilder joined = new StringBuilder();
        for (int index = 0; index < texts.Length; index++)
        {
            if (texts[index] == null)
            {
                throw new ArgumentException($"{Names[index]} 본문이 없습니다.", nameof(texts));
            }
            joined.Append(Names[index]).Append('\n').Append(texts[index].TrimStart('\uFEFF').Replace("\r\n", "\n")).Append('\0');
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
