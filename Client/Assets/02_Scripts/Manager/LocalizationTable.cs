using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

/// <summary>지원 언어, 언어별 폰트 팩과 로컬 키별 문구를 XML에서 검증해 제공한다.
/// 폰트 팩이 없는 언어는 앱에 포함한 기본 폰트로 그릴 수 있도록 ASCII 문구만 허용한다.</summary>
internal sealed class LocalizationTable
{
    internal const string Address = "Localization";

    /// <summary>지원 언어 하나의 코드와, 그 언어를 그리는 데 필요한 폰트 팩 정보다.</summary>
    internal sealed class Language
    {
        /// <summary>두 글자 언어 코드다.</summary>
        internal string Code { get; }
        /// <summary>폰트를 담은 콘텐츠 팩 그룹 이름이다. 기본 폰트로 그리는 언어는 null이다.</summary>
        internal string FontPack { get; }
        /// <summary>팩에서 폰트 에셋을 찾는 주소다. 기본 폰트로 그리는 언어는 null이다.</summary>
        internal string FontAddress { get; }

        /// <summary><paramref name="code"/> 언어와 <paramref name="fontPack"/> 팩의 <paramref name="fontAddress"/> 폰트를 묶는다.</summary>
        internal Language(string code, string fontPack, string fontAddress)
        {
            Code = code;
            FontPack = fontPack;
            FontAddress = fontAddress;
        }
    }

    private static readonly Regex _codePattern = new Regex("^[a-z]{2}$");
    private static readonly Regex _keyPattern = new Regex("^[a-z0-9]+([._][a-z0-9]+)*$");
    private static readonly Regex _packPattern = new Regex("^[A-Za-z0-9][A-Za-z0-9_-]{0,79}$");
    private readonly List<Language> _languages = new List<Language>();
    private readonly Dictionary<string, string[]> _texts = new Dictionary<string, string[]>(StringComparer.Ordinal);

    /// <summary>표에 등록한 지원 언어다.</summary>
    internal IReadOnlyList<Language> Languages => _languages;
    /// <summary>폰트 팩 없이 항상 표시할 수 있는 기본 언어 코드다.</summary>
    internal string DefaultCode { get; }
    /// <summary>폰트 팩을 내려받을 CDN 기준 주소다. 비어 있으면 내려받지 않고 설치된 팩만 쓴다.</summary>
    internal string FontBaseUrl { get; }
    /// <summary>게임 데이터 팩을 내려받을 CDN 기준 주소다. 비어 있으면 내려받지 않고 설치된 팩이나 앱에 포함한 데이터를 쓴다.</summary>
    internal string DataBaseUrl { get; }
    /// <summary>등록한 로컬 키 수다.</summary>
    internal int KeyCount => _texts.Count;

    /// <summary><paramref name="root"/>의 <paramref name="name"/> 속성에서 CDN 기준 주소를 읽는다. 없거나 비어 있으면 빈 문자열이다.</summary>
    private static string ReadBaseUrl(XElement root, string name)
    {
        string value = (string)root.Attribute(name);
        string url = value == null ? string.Empty : value.Trim();
        bool valid = Uri.TryCreate(url, UriKind.Absolute, out Uri address) &&
            (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp);
        if (url.Length > 0 && !valid)
        {
            throw new FormatException($"{name}은 비우거나 http(s) 절대 주소여야 합니다.");
        }
        return url;
    }

    /// <summary><paramref name="root"/>의 언어 목록과 문구를 읽고 규칙에 어긋나면 FormatException을 던진다.</summary>
    private LocalizationTable(XElement root)
    {
        if (root.Name != "Localization")
        {
            throw new FormatException("최상위 요소는 Localization이어야 합니다.");
        }
        foreach (XElement element in root.Elements("Language"))
        {
            AddLanguage(element);
        }
        DefaultCode = (string)root.Attribute("default");
        Language fallback = Find(DefaultCode);
        if (fallback == null || fallback.FontPack != null)
        {
            throw new FormatException("default는 폰트 팩이 없는 등록 언어여야 합니다.");
        }
        FontBaseUrl = ReadBaseUrl(root, "fontBaseUrl");
        DataBaseUrl = ReadBaseUrl(root, "dataBaseUrl");
        foreach (XElement element in root.Elements("Text"))
        {
            AddText(element);
        }
    }

    /// <summary><paramref name="element"/>의 언어 코드와 폰트 팩 정보를 검증해 등록한다.</summary>
    private void AddLanguage(XElement element)
    {
        string code = (string)element.Attribute("code");
        if (code == null || !_codePattern.IsMatch(code) || Find(code) != null)
        {
            throw new FormatException($"Language의 code는 중복 없는 소문자 두 글자여야 합니다: {code}");
        }
        string pack = (string)element.Attribute("fontPack");
        string address = (string)element.Attribute("fontAddress");
        if (string.IsNullOrEmpty(pack) != string.IsNullOrEmpty(address) || (pack != null && !_packPattern.IsMatch(pack)))
        {
            throw new FormatException($"{code}: fontPack과 fontAddress는 함께 지정하고 fontPack은 팩 그룹 이름이어야 합니다.");
        }
        _languages.Add(new Language(code, string.IsNullOrEmpty(pack) ? null : pack, string.IsNullOrEmpty(address) ? null : address));
    }

    /// <summary><paramref name="element"/>의 로컬 키와 모든 언어의 문구를 검증해 등록한다.</summary>
    private void AddText(XElement element)
    {
        string key = (string)element.Attribute("key");
        if (key == null || !_keyPattern.IsMatch(key) || _texts.ContainsKey(key))
        {
            throw new FormatException($"Text의 key는 중복 없는 소문자·숫자와 점·밑줄 구분이어야 합니다: {key}");
        }
        string[] values = new string[_languages.Count];
        for (int index = 0; index < _languages.Count; index++)
        {
            Language language = _languages[index];
            string value = (string)element.Attribute(language.Code);
            if (string.IsNullOrEmpty(value))
            {
                throw new FormatException($"{key}: {language.Code} 문구가 없습니다.");
            }
            if (language.FontPack == null && !IsAscii(value))
            {
                throw new FormatException($"{key}: {language.Code} 문구는 기본 폰트에 있는 ASCII 문자만 쓸 수 있습니다.");
            }
            if (!HasSameArguments(values[0], value, index))
            {
                throw new FormatException($"{key}: {language.Code} 문구의 {{n}} 자리 표시가 다른 언어와 다릅니다.");
            }
            values[index] = value;
        }
        _texts.Add(key, values);
    }

    /// <summary><paramref name="value"/>가 기본 폰트에 들어 있는 인쇄 가능한 ASCII 문자와 줄바꿈으로만 이루어졌는지 확인한다.</summary>
    private static bool IsAscii(string value)
    {
        foreach (char letter in value)
        {
            if ((letter < ' ' || letter > '~') && letter != '\n')
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>첫 언어 문구 <paramref name="first"/>와 <paramref name="value"/>가 같은 {0}~{9} 자리 표시를 쓰고 값을 채울 수 있는 형식인지 확인한다.
    /// <paramref name="index"/>가 0이면 형식만 확인한다.</summary>
    private static bool HasSameArguments(string first, string value, int index)
    {
        try
        {
            string.Format(CultureInfo.InvariantCulture, value, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0);
        }
        catch (FormatException)
        {
            return false;
        }
        for (int argument = 0; index > 0 && argument < 10; argument++)
        {
            if (UsesArgument(first, argument) != UsesArgument(value, argument))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary><paramref name="text"/>가 <paramref name="argument"/>번 자리 표시를 {0} 또는 {0:형식} 꼴로 쓰는지 확인한다.</summary>
    private static bool UsesArgument(string text, int argument)
    {
        return text.Contains("{" + argument + "}") || text.Contains("{" + argument + ":");
    }

    /// <summary><paramref name="xml"/> 전체를 검증해 <paramref name="table"/> 또는 실패 사유 <paramref name="error"/>를 반환한다.</summary>
    internal static bool TryParse(string xml, out LocalizationTable table, out string error)
    {
        table = null;
        if (string.IsNullOrWhiteSpace(xml))
        {
            error = "문구 표가 비어 있습니다.";
            return false;
        }
        try
        {
            using (StringReader source = new StringReader(xml))
            using (XmlReader reader = XmlReader.Create(source))
            {
                table = new LocalizationTable(XDocument.Load(reader).Root);
            }
            error = null;
            return true;
        }
        catch (Exception exception) when (exception is XmlException || exception is FormatException)
        {
            table = null;
            error = exception.Message;
            return false;
        }
    }

    /// <summary><paramref name="code"/>에 해당하는 등록 언어를 반환하고 없으면 null을 반환한다.</summary>
    internal Language Find(string code)
    {
        foreach (Language language in _languages)
        {
            if (language.Code == code)
            {
                return language;
            }
        }
        return null;
    }

    /// <summary><paramref name="code"/> 언어의 <paramref name="key"/> 문구를 반환한다. 등록하지 않은 키나 언어는 누락을 알아볼 수 있게 키를 그대로 돌려준다.</summary>
    internal string Get(string code, string key)
    {
        if (key == null || !_texts.TryGetValue(key, out string[] values))
        {
            return key;
        }
        for (int index = 0; index < _languages.Count; index++)
        {
            if (_languages[index].Code == code)
            {
                return values[index];
            }
        }
        return key;
    }
}
