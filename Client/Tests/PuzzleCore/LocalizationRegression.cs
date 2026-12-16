using System;
using System.IO;
using System.Xml.Linq;

/// <summary>실제 문구 표의 형식과 언어·폰트 팩 규칙, 잘못된 표의 거부를 확인한다.</summary>
internal static class LocalizationRegression
{
    private const string Header = "<Localization default=\"en\"><Language code=\"en\" /><Language code=\"ko\" fontPack=\"Font_Ko\" fontAddress=\"Font_Ko\" />";

    /// <summary>게임이 읽는 문구 표와 규칙 위반 사례를 차례로 검사한다.</summary>
    internal static void Run()
    {
        string xml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Localization.xml"));
        if (!LocalizationTable.TryParse(xml, out LocalizationTable table, out string error))
        {
            throw new InvalidOperationException($"실제 문구 표를 읽지 못함: {error}");
        }
        LocalizationTable.Language korean = table.Find("ko");
        if (table.DefaultCode != "en" || table.Languages.Count != 2 || korean == null || korean.FontPack != "Font_Ko" ||
            table.Find("en").FontPack != null || table.KeyCount == 0)
        {
            throw new InvalidOperationException("문구 표의 언어 또는 폰트 팩 구성이 다름");
        }
        if (table.Get("ko", "startup.retry") != "다시 시도" || table.Get("en", "startup.retry") != "Retry" ||
            table.Get("ko", "missing.key") != "missing.key" || table.Get("jp", "startup.retry") != "startup.retry")
        {
            throw new InvalidOperationException("문구 조회 또는 누락 키 처리 결과가 다름");
        }

        if (table.Get("ko", "lobby.join") != "참여하기" ||
            table.Get("ko", "lobby.league_pending") != "리그 일정 준비 중" ||
            string.Format(table.Get("ko", "lobby.league_days"), 2, 8, 4, 9) != "리그 종료까지 2일 08:04:09" ||
            string.Format(table.Get("en", "lobby.league_hours"), 0, 1, 2) != "League ends in 00:01:02")
        {
            throw new InvalidOperationException("리그 참여 버튼의 일정 안내 또는 남은 시간 형식이 다름");
        }

        if (table.Get("ko", "lobby.unranked") != "미배치" ||
            string.Format(table.Get("ko", "defense.wave"), 1, 2) != "웨이브 1/2" ||
            string.Format(table.Get("ko", "defense.timer"), 2, 3, "다음 소환 2초") != "02:03  ·  다음 소환 2초" ||
            string.Format(table.Get("ko", "defense.recharge"), 3) != "3초" ||
            string.Format(table.Get("en", "defense.recharge"), 3) != "3s")
        {
            throw new InvalidOperationException("로비 등급·웨이브·트랩 남은 시간 표기가 다름");
        }

        // 재화 이름을 바꿔도 각 언어의 강화 문구가 전달받은 이름을 그대로 표시해야 한다.
        foreach (string language in new[] { "en", "ko" })
        {
            if (table.Get(language, "currency.all_card_point") == "currency.all_card_point" ||
                table.Get(language, "currency.card_point") == "currency.card_point")
            {
                throw new InvalidOperationException($"강화 재료 이름 누락 {language}");
            }
            const string label = "TestPoint";
            foreach (string key in new[] { "board.need_all_card_point", "growth.all_card_point_on", "growth.all_card_point_off" })
            {
                if (!string.Format(table.Get(language, key), label).Contains(label))
                {
                    throw new InvalidOperationException($"재화 이름 누락 {language} {key}");
                }
            }
            string current = string.Format(table.Get(language, "growth.materials"), label, 11);
            string after = string.Format(table.Get(language, "growth.materials_after"), label, 11, 9);
            if (!current.Contains(label) || !current.Contains("11") || !after.Contains(label) ||
                !after.Contains("11") || !after.Contains("9") || !string.Format(table.Get(language, "growth.cost"), 2).Contains("2"))
            {
                throw new InvalidOperationException($"강화 전후 재화 이름 누락 {language}");
            }
        }

        // 카드 데이터가 이름·거리·등급으로 가리키는 로컬 키가 문구 표에 모두 있어야 한다.
        XDocument catalog = XDocument.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "LobbyUnitCatalog.xml")));
        foreach (XElement row in catalog.Descendants())
        {
            foreach (string attribute in new[] { "name", "distance" })
            {
                XAttribute key = row.Attribute(attribute);
                if (key != null && table.Get("en", key.Value) == key.Value)
                {
                    throw new InvalidOperationException($"카드 데이터의 {attribute} '{key.Value}'가 문구 표에 없음");
                }
            }
        }

        Accept(Header + "<Text key=\"a.b_c\" en=\"Wait {0}\" ko=\"대기 {0}\" /></Localization>", "정상 표");
        Accept(Header + "<Text key=\"a\" en=\"{0:N0} in {1:00}\" ko=\"{1:00} 뒤 {0:N0}\" /></Localization>", "형식 지정 자리 표시");
        Reject(Header + "<Text key=\"a\" en=\"Wait {0:N0}\" ko=\"대기\" /></Localization>", "형식 지정 자리 표시 불일치");
        Reject(Header + "<Text key=\"a\" en=\"Wait {x\" ko=\"대기\" /></Localization>", "채울 수 없는 자리 표시");
        Reject(Header + "<Text key=\"a\" en=\"Wait\" /></Localization>", "언어 문구 누락");
        Reject(Header + "<Text key=\"a\" en=\"Wait…\" ko=\"대기\" /></Localization>", "기본 폰트에 없는 글자");
        Reject(Header + "<Text key=\"a\" en=\"Wait {0}\" ko=\"대기\" /></Localization>", "자리 표시 불일치");
        Reject(Header + "<Text key=\"a\" en=\"A\" ko=\"가\" /><Text key=\"a\" en=\"B\" ko=\"나\" /></Localization>", "키 중복");
        Reject(Header + "<Text key=\"A B\" en=\"A\" ko=\"가\" /></Localization>", "키 형식");
        Reject("<Localization default=\"ko\"><Language code=\"ko\" fontPack=\"Font_Ko\" fontAddress=\"Font_Ko\" /></Localization>", "폰트 팩이 필요한 기본 언어");
        Reject("<Localization default=\"en\"><Language code=\"en\" /><Language code=\"ko\" fontPack=\"Font_Ko\" /></Localization>", "폰트 주소 누락");
        Reject("<Localization default=\"en\"><Language code=\"en\" />", "닫히지 않은 XML");
    }

    /// <summary><paramref name="xml"/>이 유효한 표로 읽히지 않으면 <paramref name="label"/>과 함께 알린다.</summary>
    private static void Accept(string xml, string label)
    {
        if (!LocalizationTable.TryParse(xml, out _, out string error))
        {
            throw new InvalidOperationException($"{label}: 거부됨 ({error})");
        }
    }

    /// <summary><paramref name="xml"/>이 거부되지 않으면 <paramref name="label"/>과 함께 알린다.</summary>
    private static void Reject(string xml, string label)
    {
        if (LocalizationTable.TryParse(xml, out _, out string error) || string.IsNullOrEmpty(error))
        {
            throw new InvalidOperationException($"{label}: 잘못된 표가 통과함");
        }
    }
}
