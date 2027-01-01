using System.Globalization;

namespace PuzzleGame.Server;

/// <summary>로그인 브라우저와 서버가 생성하는 기본 이름에 클라이언트와 같은 문구 표를 사용한다.</summary>
internal static class GameText
{
    private static readonly LocalizationTable Table = Load();

    /// <summary>배포 파일의 위치에 의존하지 않도록 실행 파일에 포함한 표를 한 번 검증한다.</summary>
    private static LocalizationTable Load()
    {
        using Stream stream = typeof(GameText).Assembly.GetManifestResourceStream("PuzzleGame.Localization.xml")
            ?? throw new InvalidDataException("내장 문구 표가 없습니다.");
        using StreamReader reader = new StreamReader(stream);
        if (!LocalizationTable.TryParse(reader.ReadToEnd(), out LocalizationTable table, out string error))
        {
            throw new InvalidDataException(error);
        }
        return table;
    }

    /// <summary><paramref name="language"/>의 <paramref name="key"/>에 <paramref name="values"/>를 채운다.</summary>
    internal static string Get(string language, string key, params object[] values)
    {
        string text = Table.Get(language, key);
        if (text == key)
        {
            throw new InvalidDataException($"서버 문구 누락 {language} {key}");
        }
        return string.Format(CultureInfo.InvariantCulture, text, values);
    }
}
