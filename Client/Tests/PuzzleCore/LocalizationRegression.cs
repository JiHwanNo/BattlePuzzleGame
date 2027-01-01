using System;
using System.Collections.Generic;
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
        CheckStartupAndDisplay(table);
        CheckPauseGuide(table);
        foreach (string key in new[]
        {
            "result.counting", "result.checking", "result.mode", "result.puzzle", "result.scouts", "result.count",
            "result.per_scout", "result.no_defense", "result.total", "result.lobby", "defense.retry",
            "game.win", "game.lose", "game.draw"
        })
        {
            CheckTranslation(table, key);
        }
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

        // 인벤토리 탭과 아이템 용도를 번역하고 거래 시 보충 버튼은 짧게 유지한다.
        foreach (string language in new[] { "en", "ko" })
        {
            string dia = table.Get(language, "currency.dia");
            if (table.Get(language, "currency.gem") != dia || table.Get(language, "league.dia") != dia ||
                table.Get(language, "shop.gold") != table.Get(language, "common.gold"))
            {
                throw new InvalidOperationException($"상점·리그·상단 재화 이름 불일치 {language}");
            }
            if (table.Get(language, "currency.all_card_point") == "currency.all_card_point" ||
                table.Get(language, "currency.card_point") == "currency.card_point")
            {
                throw new InvalidOperationException($"강화 재료 번역 누락 {language}");
            }
            foreach (string key in new[] { "inv.cards", "inv.items", "inv.unit_sand", "inv.no_sand", "inv.potion_use", "inv.sand_use",
                "match.free", "tutorial.cost", "tutorial.start", "inv.card_sand_tip", "inv.golden_sand_tip", "inv.card_count_tip", "inv.gold_tip",
                "inv.paid_gold_tip", "inv.life_tip", "inv.dia_tip", "inv.paid_dia_tip" })
            {
                string tip = table.Get(language, key);
                if (string.IsNullOrWhiteSpace(tip) || tip == key || tip.Contains("{"))
                {
                    throw new InvalidOperationException($"인벤토리·재화·연습 문구 누락 {language} {key}");
                }
            }
            foreach (string key in new[] { "tutorial.demo_tap", "tutorial.demo_swap", "tutorial.demo_link" })
            {
                string instruction = string.Format(table.Get(language, key), "#DB3840");
                if (!instruction.Contains("<color=#DB3840>") || !instruction.Contains("</color>"))
                {
                    throw new InvalidOperationException($"연습 시범 강조 문구 누락 {language} {key}");
                }
            }
            string specific = string.Format(table.Get(language, "inv.unit_sand_tip"), "TestCard");
            if (!specific.Contains("TestCard") || table.Get(language, "inv.card_sand_tip") == table.Get(language, "inv.golden_sand_tip"))
            {
                throw new InvalidOperationException($"전용·공용 재료 설명 구분 누락 {language}");
            }
            foreach (string key in new[] { "growth.all_card_point_on", "growth.all_card_point_off", "board.need_card_point",
                "board.need_all_card_point", "growth.full", "board.card_point_cap" })
            {
                string label = string.Format(table.Get(language, key), 2);
                if (label == key || string.IsNullOrWhiteSpace(label) || label.Contains("모래") ||
                    label.Contains("sand", StringComparison.OrdinalIgnoreCase) || label.Contains("stardust", StringComparison.OrdinalIgnoreCase) ||
                    (key == "growth.all_card_point_on" && !label.Contains("2")))
                {
                    throw new InvalidOperationException($"강화 재료 이름 노출 또는 보충 수량 누락 {language} {key}");
                }
            }
            string next = string.Format(table.Get(language, "growth.next"), 28, 29);
            string row = string.Format(table.Get(language, "growth.row"), next, 3, 12);
            string count = string.Format(table.Get(language, "growth.next"), "1,211", "1,209");
            if (!row.Contains("28") || !row.Contains("29") || !row.Contains("3") || !row.Contains("12") ||
                (count != "1,211 → 1,209" && count != "1,211 -> 1,209"))
            {
                throw new InvalidOperationException($"강화 미리보기 값·상한 또는 전후 수량 표기 오류 {language}");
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

    /// <summary>내장 영문 표가 외부 <paramref name="table"/>과 일치하며 화면 표시 형식이 두 언어에서 동작하는지 확인한다.</summary>
    private static void CheckStartupAndDisplay(LocalizationTable table)
    {
        string xml = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "StartupLocalization.xml"));
        if (!LocalizationTable.TryParse(xml, out LocalizationTable startup, out string error))
        {
            throw new InvalidOperationException($"내장 영문 표를 읽지 못함 {error}");
        }
        if (startup.DefaultCode != "en" || startup.Languages.Count != 1 ||
            string.Format(startup.Get("en", "startup.data_download"), 47) != "Downloading game data... 47%" ||
            string.Format(startup.Get("en", "loading.scene_open"), "Lobby") != "Opening Lobby...")
        {
            throw new InvalidOperationException("내장 영문 표의 언어 또는 다운로드·씬 전환 안내가 다름");
        }
        foreach (XElement row in XDocument.Parse(xml).Root.Elements("Text"))
        {
            string key = (string)row.Attribute("key");
            string embedded = startup.Get("en", key);
            if (embedded == key || embedded != table.Get("en", key))
            {
                throw new InvalidOperationException($"시작 문구 누락 또는 불일치 {key}");
            }
        }
        if (table.Get("en", "match.cpu") != "CPU" ||
            string.Format(table.Get("ko", "account.guest_name"), "12345678") != "게스트-12345678" ||
            string.Format(table.Get("ko", "account.tester_name"), "demo") != "테스터-demo")
        {
            throw new InvalidOperationException("서버 기본 이름의 접두사 또는 식별자 치환이 다름");
        }
        foreach (string key in new[] { "battle.combo", "battle.fever_multiplier", "battle.pivot_banner",
            "battle.fever_banner", "battle.pivot_fever_banner", "board_view.art_failed", "game.retry", "ready.start",
            "account.return_to_game", "account.guest_name", "account.tester_name" })
        {
            CheckTranslation(table, key);
        }
        foreach (string language in new[] { "ko", "en" })
        {
            string signed = table.Get(language, "common.signed");
            if (string.Format(System.Globalization.CultureInfo.InvariantCulture, signed, 4500) != "+4,500" ||
                string.Format(System.Globalization.CultureInfo.InvariantCulture, signed, -4500) != "-4,500")
            {
                throw new InvalidOperationException($"재화 증감 부호 또는 천 단위 표시 오류 {language}");
            }
            string bundle = string.Format(table.Get(language, "shop.bundle_lines"), "A", 2, "B", 5);
            string combo = string.Format(table.Get(language, "battle.combo"), 12);
            string clock = string.Format(table.Get(language, "lobby.life_timer"), 1, 9);
            string price = string.Format(table.Get(language, "shop.discount_price"), 100, 80);
            if (bundle != "A x2\nB x5" || !combo.Contains("12") || !clock.Contains("01:09") ||
                !price.Contains("<s>100</s>") || !price.Contains("80"))
            {
                throw new InvalidOperationException($"묶음 수량, 콤보, 라이프 시간 또는 할인가 표시 오류 {language}");
            }
        }
    }

    /// <summary>일시정지 버튼과 도움말 원본에 등록한 모든 키가 <paramref name="table"/>에서 번역되고 현재 감점이 표시되는지 확인한다.</summary>
    private static void CheckPauseGuide(LocalizationTable table)
    {
        string[] controls =
        {
            "pause.title", "pause.resume", "pause.leave", "pause.question", "pause.paid", "pause.warning",
            "common.cancel", "pause.back", "pause.guide", "pause.details", "common.previous", "common.next",
            "game.checking_account"
        };
        foreach (string key in controls)
        {
            CheckTranslation(table, key);
        }
        HashSet<string> topics = new HashSet<string>(StringComparer.Ordinal);
        string title = null;
        bool hasBody = false;
        foreach (string line in File.ReadLines(Path.Combine(AppContext.BaseDirectory, "PopupPause.prefab")))
        {
            string field = line.Trim();
            if (field.StartsWith("Key:", StringComparison.Ordinal))
            {
                // 숫자 예시처럼 두 언어에서 같은 값을 쓰는 문구도 있다.
                string key = field.Substring("Key:".Length).Trim();
                if (string.IsNullOrEmpty(key) || table.Get("ko", key) == key || table.Get("en", key) == key)
                {
                    throw new InvalidOperationException($"일시정지 문구 누락 {key}");
                }
            }
            else if (field.StartsWith("TitleKey:", StringComparison.Ordinal))
            {
                if (title != null)
                {
                    throw new InvalidOperationException($"일시정지 상세 설명 누락 {title}");
                }
                title = field.Substring("TitleKey:".Length).Trim();
                CheckTranslation(table, title);
                hasBody = false;
            }
            else if (field.StartsWith("BodyKey:", StringComparison.Ordinal))
            {
                string key = field.Substring("BodyKey:".Length).Trim();
                if (title == null || hasBody || key != title + "_body")
                {
                    throw new InvalidOperationException($"일시정지 요약 연결 오류 {key}");
                }
                CheckTranslation(table, key);
                hasBody = true;
            }
            else if (field.StartsWith("DetailKey:", StringComparison.Ordinal))
            {
                string key = field.Substring("DetailKey:".Length).Trim();
                if (title == null || !hasBody || key != title + "_detail" || !topics.Add(title))
                {
                    throw new InvalidOperationException($"일시정지 상세 설명 연결 오류 {key}");
                }
                CheckTranslation(table, key);
                title = null;
            }
        }
        string[] required = { "swap", "link", "tap", "pivot", "score", "combo", "defense", "goal" };
        foreach (string topic in required)
        {
            if (!topics.Contains("pause." + topic))
            {
                throw new InvalidOperationException($"일시정지 페이지 누락 {topic}");
            }
        }
        if (title != null)
        {
            throw new InvalidOperationException($"일시정지 상세 설명 누락 {title}");
        }
        foreach (string language in new[] { "ko", "en" })
        {
            if (string.Format(table.Get(language, "common.progress"), 2, 7) != "2 / 7")
            {
                throw new InvalidOperationException($"일시정지 쪽수 표시 오류 {language}");
            }
            foreach (string key in new[] { "pause.defense_body", "pause.defense_detail" })
            {
                string template = table.Get(language, key);
                if (!string.Format(template, 37).Contains("37") || !string.Format(template, 81).Contains("81"))
                {
                    throw new InvalidOperationException($"정찰병 감점 치환 실패 {language} {key}");
                }
            }
        }
    }

    /// <summary><paramref name="table"/>에서 <paramref name="key"/>가 누락되거나 번역 없이 그대로 표시되면 알린다.</summary>
    private static void CheckTranslation(LocalizationTable table, string key)
    {
        string korean = table.Get("ko", key);
        string english = table.Get("en", key);
        if (string.IsNullOrWhiteSpace(key) || korean == key || english == key || korean == english)
        {
            throw new InvalidOperationException($"게임 문구의 한국어 또는 영어 번역 누락 {key}");
        }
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
