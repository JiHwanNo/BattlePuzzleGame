using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using TMPro;
using UnityEngine;

/// <summary>선택 언어와 문구 표를 보관하고 로컬 키를 현재 표시 언어의 문구로 바꿔 주는 싱글톤 매니저다.
/// 선택 언어의 폰트가 아직 없으면 앱에 포함한 폰트로 그릴 수 있는 기본 언어로 표시한다.</summary>
public class LocalizationManager : MonoBehaviour
{
    private const string LanguageKey = "Language";
    [SerializeField] private TextAsset _startupTexts;
    private static LocalizationTable _startup;
    private static LocalizationManager _instance;
    private LocalizationTable _table;
    private string _requestedCode;
    private string _fontCode;
    private readonly Dictionary<TMP_Text, string> _pendingNames = new Dictionary<TMP_Text, string>();
    private bool _loadingNames;
    private double _nextNameRetry;

    /// <summary><paramref name="label"/>에 <paramref name="name"/>을 서식 없이 표시하고 한글 이름은 표시 언어와 무관하게 공통 한국어 팩을 쓴다.</summary>
    internal static void ShowNickname(TMP_Text label, string name)
    {
        label.richText = false;
        label.overflowMode = TextOverflowModes.Truncate;
        if (_instance != null)
        {
            _instance._pendingNames.Remove(label);
            if (_instance._fontCode != "ko" && HasHangul(name) && Main.Instance != null && _instance._table != null)
            {
                LocalizationTable.Language korean = _instance._table.Find("ko");
                if (korean != null && korean.FontPack != null)
                {
                    label.text = Text("lobby.player_default");
                    if (Time.realtimeSinceStartupAsDouble < _instance._nextNameRetry)
                    {
                        return;
                    }
                    _instance._pendingNames[label] = name;
                    if (!_instance._loadingNames)
                    {
                        _instance.StartCoroutine(_instance.LoadNicknameFont(korean));
                    }
                    return;
                }
            }
        }
        label.text = string.IsNullOrWhiteSpace(name) ? Text("lobby.player_default") : name;
    }

    /// <summary><paramref name="name"/>에 완성형 한글 또는 호환 자모가 있는지 확인한다.</summary>
    private static bool HasHangul(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return false;
        }
        foreach (char letter in name)
        {
            if ((letter >= '가' && letter <= '힣') || (letter >= 'ㄱ' && letter <= 'ㅣ'))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>대기 중인 닉네임이 <paramref name="korean"/> 팩 요청을 공유한다. 그 사이 교체되거나 사라진 이름은 건너뛴다.</summary>
    private IEnumerator LoadNicknameFont(LocalizationTable.Language korean)
    {
        _loadingNames = true;
        yield return Main.Instance.EnsureLanguageFont(korean, null);
        if (_fontCode == korean.Code)
        {
            foreach (KeyValuePair<TMP_Text, string> entry in _pendingNames)
            {
                if (entry.Key != null)
                {
                    entry.Key.text = entry.Value;
                }
            }
        }
        else
        {
            // 로비 잔액이 갱신될 때마다 실패한 다운로드를 다시 요청하지 않는다.
            _nextNameRetry = Time.realtimeSinceStartupAsDouble + 30d;
        }
        _pendingNames.Clear();
        _loadingNames = false;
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
        PrepareStartup(_startupTexts);
    }

    /// <summary>공용 씬보다 먼저 뜨는 타이틀과 직접 실행 씬에서 같은 내장 표 <paramref name="asset"/>을 한 번 읽는다.</summary>
    internal static void PrepareStartup(TextAsset asset)
    {
        if (_startup != null || asset == null)
        {
            return;
        }
        if (!LocalizationTable.TryParse(asset.text, out _startup, out string error))
        {
            Debug.LogError($"[시작 문구] {error}");
        }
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

    /// <summary><paramref name="language"/>의 <paramref name="font"/>를 연결하고 표시 언어가 바뀔 때만 알린다.</summary>
    internal void AttachFont(LocalizationTable.Language language, TMP_FontAsset font)
    {
        if (font == null || language == null)
        {
            return;
        }
        // 기본 폰트에 없는 글자만 이 폰트에서 찾으므로 영문과 숫자의 모양은 바뀌지 않는다.
        if (!TMP_Settings.fallbackFontAssets.Contains(font))
        {
            TMP_Settings.fallbackFontAssets.Insert(0, font);
        }
        string previous = DisplayCode;
        _fontCode = language.Code;
        if (previous != DisplayCode)
        {
            Notify();
        }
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

    /// <summary>타이틀과 로딩은 카탈로그와 선택 언어에 관계없이 씬에 포함된 영문 표의 <paramref name="key"/>에 <paramref name="arguments"/>를 채운다.</summary>
    internal static string StartupText(string key, params object[] arguments)
    {
        if (_startup == null)
        {
            return key;
        }
        string text = _startup.Get(_startup.DefaultCode, key);
        if (arguments == null || arguments.Length == 0)
        {
            return text;
        }
        return string.Format(CultureInfo.InvariantCulture, text, arguments);
    }

    /// <summary>현재 언어로 <paramref name="key"/>의 문구에 <paramref name="arguments"/>를 채운다.</summary>
    internal static string Text(string key, params object[] arguments)
    {
        return Text(TextLanguage.Default, key, arguments);
    }

    /// <summary><paramref name="language"/>를 지정하면 선택 언어와 관계없이 그 언어로, Default이면 현재 표시 언어로 <paramref name="key"/>의 문구를 찾아 <paramref name="arguments"/>로 채운다.
    /// 타이틀과 로딩은 별도의 내장 표를 읽는 StartupText를 사용한다.</summary>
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
