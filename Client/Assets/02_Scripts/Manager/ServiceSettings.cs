using System;
using UnityEngine;

/// <summary>빌드가 접속하는 서비스 환경이다.</summary>
internal enum ServiceEnvironment
{
    Dev,
    Alpha,
    Live
}

/// <summary>환경별 CDN·서버 주소와 이 빌드가 쓸 환경을 담는 설정 에셋이다. 타이틀 씬이 참조해 시작할 때 <see cref="Main"/>에 전달한다.</summary>
[CreateAssetMenu(fileName = "ServiceSettings", menuName = "PuzzleGame/Service Settings")]
internal sealed class ServiceSettings : ScriptableObject
{
    /// <summary>한 환경의 접속 주소다.</summary>
    [Serializable]
    private sealed class Endpoint
    {
        [Tooltip("이 환경의 콘텐츠 팩 CDN 폴더 주소. <주소>/<플랫폼>/<팩 이름>/ 아래에서 받는다. 비우면 내려받지 않는다.")]
        public string CdnBaseUrl;
        [Tooltip("이 환경의 게임 서버 주소. 비우면 기본 로컬 서버를 쓴다.")]
        public string ServerBaseUrl;
    }

    [Tooltip("이 빌드가 접속할 환경")]
    [SerializeField] private ServiceEnvironment _environment;
    [Tooltip("Dev 환경에서도 콘텐츠 팩을 CDN에서 받는다. 끄면 Dev 앱은 포함한 어드레서블을 직접 쓴다. Alpha·Live는 항상 CDN에서 받는다.")]
    [SerializeField] private bool _devUsesCdn;
    [InspectorName("Test UID")]
    [Tooltip("Dev 로컬 서버에서 사용할 계정. 영문·숫자·하이픈·밑줄 1~64자. 비우면 서버 기본 계정을 사용한다. 플레이를 다시 시작하면 적용된다.")]
    [SerializeField] private string _testUid;
    [InspectorName("Dev Guest Login")]
    [Tooltip("Dev에서 게스트로 로그인하고 다음 실행에 같은 계정을 복구한다. Test UID가 우선한다. Alpha·Live는 항상 로그인한다.")]
    [SerializeField] private bool _devGuestLogin;
    [SerializeField] private Endpoint _dev = new Endpoint();
    [SerializeField] private Endpoint _alpha = new Endpoint();
    [SerializeField] private Endpoint _live = new Endpoint();

    /// <summary>이 빌드가 접속할 환경이다.</summary>
    internal ServiceEnvironment Environment => _environment;
    /// <summary>서비스 환경에서는 인증을 강제하고, 개발 환경에서는 지정 UID와 기본 계정을 별도로 유지한다.</summary>
    internal bool UsesGuestLogin => _environment != ServiceEnvironment.Dev || (_devGuestLogin && TestUid.Length == 0);
    /// <summary>Dev에서만 로컬 테스트 계정을 지정한다. 다른 환경은 서버에서 계정을 결정한다.</summary>
    internal string TestUid
    {
        get
        {
            if (_environment != ServiceEnvironment.Dev || _testUid == null)
            {
                return string.Empty;
            }
            return _testUid.Trim();
        }
    }
    /// <summary>이 빌드가 콘텐츠 팩을 CDN에서 받는지 나타낸다. Dev는 CDN용 빌드일 때만, Alpha·Live는 항상 받는다.</summary>
    internal bool UsesCdn => _environment != ServiceEnvironment.Dev || _devUsesCdn;
    /// <summary>선택한 환경에서 콘텐츠 팩을 내려받을 CDN 폴더 주소다. 비어 있거나 http(s) 절대 주소가 아니면 빈 문자열이다.</summary>
    internal string CdnBaseUrl => Read(Current.CdnBaseUrl, "CDN");
    /// <summary>선택한 환경의 게임 서버 주소다. 비어 있거나 http(s) 절대 주소가 아니면 빈 문자열이다.</summary>
    internal string ServerBaseUrl => Read(Current.ServerBaseUrl, "서버");

    private Endpoint Current
    {
        get
        {
            switch (_environment)
            {
                case ServiceEnvironment.Alpha: return _alpha;
                case ServiceEnvironment.Live: return _live;
                default: return _dev;
            }
        }
    }

    /// <summary><paramref name="value"/>를 다듬어 http(s) 절대 주소일 때만 반환하고, 잘못된 값이면 <paramref name="label"/>과 함께 경고한 뒤 빈 문자열을 반환한다.</summary>
    private string Read(string value, string label)
    {
        string url = value == null ? string.Empty : value.Trim().TrimEnd('/');
        bool valid = Uri.TryCreate(url, UriKind.Absolute, out Uri address) &&
            (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp);
        if (url.Length > 0 && !valid)
        {
            Debug.LogWarning($"[서비스 설정] {_environment} {label} 주소는 비우거나 http(s) 절대 주소여야 합니다. {url}");
        }
        return valid ? url : string.Empty;
    }
}
