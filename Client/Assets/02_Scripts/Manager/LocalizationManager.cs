using System;
using System.Globalization;
using TMPro;
using UnityEngine;

/// <summary>선택 언어와 문구 표를 보관하고 로컬 키를 현재 표시 언어의 문구로 바꿔 주는 싱글톤 매니저다.
/// 선택 언어의 폰트가 아직 없으면 앱에 포함한 폰트로 그릴 수 있는 기본 언어로 표시한다.</summary>
public class LocalizationManager : MonoBehaviour
{
    private const string LanguageKey = "Language";
    private static LocalizationManager _instance;
    private LocalizationTable _table;
    private string _requestedCode;
    private string _fontCode;
    private bool _checkedNicknameFont;

    /// <summary>사용자 입력 <paramref name="name"/>은 태그로 해석하지 않는다. 한국어 팩이 없을 때 한글 닉네임에만 기기 글꼴을 연결한다.</summary>
    internal static void ShowNickname(TMP_Text label, string name)
    {
        label.richText = false;
        label.overflowMode = TextOverflowModes.Truncate;
        if (_instance != null && !_instance._checkedNicknameFont && !string.IsNullOrEmpty(name))
        {
            foreach (char letter in name)
            {
                if (letter < '가' || letter > '힣')
                {
                    continue;
                }
                _instance._checkedNicknameFont = true;
                if (!label.font.HasCharacter(letter, true))
                {
#if UNITY_EDITOR_WIN || UNITY_STANDALONE_WIN
                    const string family = "Malgun Gothic";
#elif UNITY_EDITOR_OSX || UNITY_STANDALONE_OSX || UNITY_IOS
                    const string family = "Apple SD Gothic Neo";
#else
                    const string family = "Noto Sans CJK KR";
#endif
                    TMP_FontAsset fallback = TMP_FontAsset.CreateFontAsset(family, "Regular");
                    if (fallback != null)
                    {
                        TMP_Settings.fallbackFontAssets.Add(fallback);
                    }
                }
                break;
            }
        }
        label.text = string.IsNullOrWhiteSpace(name) ? Text("lobby.player_default") : name;
    }

    /// <summary> 전역 접근을 위한 싱글톤 인스턴스 </summary>
    public static LocalizationManager Instance => _instance;

    /// <summary>표시 언어나 문구 표가 바뀌어 화면의 글자를 다시 넣어야 할 때 알린다.</summary>
    internal event Action Changed;
    /// <summary>문구 표를 적용했는지 나타낸다.</summary>
    internal bool HasTable => _table != null;

    /// <summary>사용자가 고른 언어다. 표를 적용하기 전에는 null이다.</summary>
    internal LocalizationTable.Language RequestedLanguage => _table == null ? null : _table.Find(_requestedCode);

    /// <summary>고른 언어에 폰트 팩이 필요한데 아직 폰트를 연결하지 않았는지 나타낸다.</summary>
    internal bool NeedsFont
    {
        get
        {
            LocalizationTable.Language language = RequestedLanguage;
            return language != null && language.FontPack != null && _fontCode != language.Code;
        }
    }

    /// <summary>지금 화면에 쓰는 언어 코드다. 폰트를 기다리는 동안에는 기본 언어다.</summary>
    internal string DisplayCode
    {
        get
        {
            if (_table == null)
            {
                return null;
            }
            return NeedsFont ? _table.DefaultCode : _requestedCode;
        }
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

    /// <summary>검증을 마친 <paramref name="table"/>을 적용하고 저장한 언어, 없으면 기기 언어로 선택 언어를 정한다.</summary>
    internal void Apply(LocalizationTable table)
    {
        _table = table;
        string code = PlayerPrefs.GetString(LanguageKey, string.Empty);
        if (table.Find(code) == null)
        {
            code = Application.systemLanguage == SystemLanguage.Korean ? "ko" : table.DefaultCode;
        }
        _requestedCode = table.Find(code) == null ? table.DefaultCode : code;
        Notify();
    }

    /// <summary>표에 등록한 <paramref name="code"/> 언어를 선택해 저장한다. 폰트 팩이 필요하면 연결할 때까지 기본 언어로 표시한다.</summary>
    internal bool SetLanguage(string code)
    {
        if (_table == null || _table.Find(code) == null)
        {
            return false;
        }
        _requestedCode = code;
        PlayerPrefs.SetString(LanguageKey, code);
        PlayerPrefs.Save();
        Notify();
        return true;
    }

    /// <summary>내려받은 <paramref name="font"/>를 모든 글자의 대체 폰트 맨 앞에 연결하고 선택 언어로 표시를 바꾼다.</summary>
    internal void AttachFont(TMP_FontAsset font)
    {
        LocalizationTable.Language language = RequestedLanguage;
        if (font == null || language == null)
        {
            return;
        }
        // 기본 폰트에 없는 글자만 이 폰트에서 찾으므로 영문과 숫자의 모양은 바뀌지 않는다.
        if (!TMP_Settings.fallbackFontAssets.Contains(font))
        {
            TMP_Settings.fallbackFontAssets.Insert(0, font);
        }
        _fontCode = language.Code;
        Notify();
    }

    /// <summary>현재 표시 언어에서 <paramref name="key"/>의 문구를 찾고 <paramref name="arguments"/>를 {0}부터 채운다. 없는 키는 키를 그대로 돌려준다.</summary>
    internal string Get(string key, params object[] arguments)
    {
        if (_table == null)
        {
            return key;
        }
        string text = _table.Get(DisplayCode, key);
        if (arguments == null || arguments.Length == 0)
        {
            return text;
        }
        return string.Format(CultureInfo.InvariantCulture, text, arguments);
    }

    /// <summary>매니저가 있으면 <paramref name="key"/>의 문구를 <paramref name="arguments"/>로 채워 돌려주고, 없으면 키를 그대로 돌려준다.</summary>
    internal static string Text(string key, params object[] arguments)
    {
        return Text(TextLanguage.Default, key, arguments);
    }

    /// <summary><paramref name="language"/>를 지정하면 선택 언어와 관계없이 그 언어로, Default이면 현재 표시 언어로 <paramref name="key"/>의 문구를 찾아 <paramref name="arguments"/>로 채운다.
    /// 언어 폰트를 받기 전에 뜨는 로딩 화면처럼 언어를 고정할 문구에 쓴다.</summary>
    internal static string Text(TextLanguage language, string key, params object[] arguments)
    {
        if (_instance == null || _instance._table == null)
        {
            return key;
        }
        string code = language == TextLanguage.Default ? _instance.DisplayCode : GetCode(language);
        string text = _instance._table.Get(code, key);
        if (arguments == null || arguments.Length == 0)
        {
            return text;
        }
        return string.Format(CultureInfo.InvariantCulture, text, arguments);
    }

    /// <summary><paramref name="language"/>에 해당하는 문구 표의 언어 코드를 반환한다.</summary>
    private static string GetCode(TextLanguage language)
    {
        switch (language)
        {
            case TextLanguage.Korean: return "ko";
            default: return "en";
        }
    }

    /// <summary>표시 언어가 바뀌었음을 듣고 있는 화면에 알린다.</summary>
    private void Notify()
    {
        if (Changed != null)
        {
            Changed.Invoke();
        }
    }
}

/// <summary>문구를 읽을 언어 지정이다. Default는 사용자가 고른 언어 설정을 따른다.</summary>
internal enum TextLanguage
{
    /// <summary>현재 언어 설정을 따른다.</summary>
    Default,
    /// <summary>항상 영어로 읽는다.</summary>
    English,
    /// <summary>항상 한국어로 읽는다.</summary>
    Korean
}
