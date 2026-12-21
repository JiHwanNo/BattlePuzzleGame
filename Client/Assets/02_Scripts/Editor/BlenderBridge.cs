using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using Process = System.Diagnostics.Process;
using ProcessStartInfo = System.Diagnostics.ProcessStartInfo;

/// <summary>편집기에서만 Blender를 실행해 연결과 캐릭터 파일을 검사하고 한 프레임을 미리 본다.</summary>
internal static class BlenderBridge
{
    private const string PathKey = "BattlePuzzleGame.BlenderExecutable";
    private const string Menu = "Tools/Blender/";
    private static Process _process;
    private static Task<string> _output;
    private static Task<string> _errors;
    private static string _result;
    private static bool _preview;
    private static double _deadline;

    /// <summary>이 컴퓨터에서 사용할 Blender 실행 파일을 지정한다.</summary>
    [MenuItem(Menu + "실행 파일 지정")]
    private static void SelectExecutable()
    {
        string path = EditorUtility.OpenFilePanel("Blender 실행 파일", "", Application.platform == RuntimePlatform.WindowsEditor ? "exe" : "");
        if (!string.IsNullOrEmpty(path))
        {
            EditorPrefs.SetString(PathKey, path);
            Check();
        }
    }

    /// <summary>사용자 지정 경로와 환경 변수를 우선하고 Windows의 기본 설치 경로를 확인한다.</summary>
    private static string Executable()
    {
        string path = EditorPrefs.GetString(PathKey, "");
        if (File.Exists(path))
        {
            return path;
        }
        path = Environment.GetEnvironmentVariable("BLENDER_PATH");
        if (File.Exists(path))
        {
            return path;
        }
        string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        path = Path.Combine(local, "Programs", "Blender Foundation", "blender-4.5.16-windows-x64", "blender.exe");
        if (File.Exists(path))
        {
            return path;
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            "Blender Foundation", "Blender 4.5", "blender.exe");
    }

    /// <summary>백그라운드에서 Blender Python API의 버전을 확인한다.</summary>
    [MenuItem(Menu + "연결 확인")]
    public static void Check() => Run("", false);

    /// <summary>선택한 원본의 메시, 뼈대, 카메라와 동작을 검사한다.</summary>
    [MenuItem(Menu + "캐릭터 파일 검사")]
    private static void Inspect() => SelectSource(false);

    /// <summary>저장된 현재 프레임을 투명 배경의 PNG로 확인한다.</summary>
    [MenuItem(Menu + "현재 프레임 미리보기")]
    private static void Preview() => SelectSource(true);

    /// <summary>파일을 선택한 뒤 <paramref name="preview"/>가 참이면 렌더링까지 요청한다.</summary>
    private static void SelectSource(bool preview)
    {
        string path = EditorUtility.OpenFilePanel("캐릭터 원본 선택", "", "blend");
        if (!string.IsNullOrEmpty(path))
        {
            Run(path, preview);
        }
    }

    /// <summary>동시에 하나의 작업만 실행한다.</summary>
    [MenuItem(Menu + "실행 파일 지정", true)]
    [MenuItem(Menu + "연결 확인", true)]
    [MenuItem(Menu + "캐릭터 파일 검사", true)]
    [MenuItem(Menu + "현재 프레임 미리보기", true)]
    private static bool CanStart() => _process == null;

    /// <summary>원본 <paramref name="source"/>와 미리보기 여부 <paramref name="preview"/>를 별도 프로세스에 넘긴다.</summary>
    internal static void Run(string source, bool preview)
    {
        if (!CanStart())
        {
            throw new InvalidOperationException("이미 Blender 작업이 진행 중입니다.");
        }
        string root = Directory.GetParent(Application.dataPath).FullName;
        string script = Path.Combine(root, "Tools", "Blender", "character_bridge.py");
        string executable = Executable();
        if (!File.Exists(executable) || !File.Exists(script))
        {
            Finish("Tools/Blender/실행 파일 지정과 Tools/Blender/character_bridge.py 경로를 확인하세요.");
            return;
        }
        try
        {
            _preview = preview;
            _result = Path.Combine(root, "Library", "BlenderBridge", Guid.NewGuid().ToString("N"));
            string args = $"--background --factory-startup --disable-autoexec --python-exit-code 1 --python \"{script}\" -- --output \"{_result}\"";
            if (!string.IsNullOrEmpty(source))
            {
                if (source.Contains("\""))
                {
                    throw new ArgumentException("파일 경로에 큰따옴표가 있습니다.");
                }
                args += $" --blend \"{source}\"";
            }
            if (preview)
            {
                args += " --preview";
            }
            ProcessStartInfo info = new ProcessStartInfo(executable, args)
            {
                WorkingDirectory = root,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            _process = Process.Start(info);
            _output = _process.StandardOutput.ReadToEndAsync();
            _errors = _process.StandardError.ReadToEndAsync();
            _deadline = EditorApplication.timeSinceStartup + (preview ? 180 : 60);
            AssemblyReloadEvents.beforeAssemblyReload += Stop;
            EditorApplication.quitting += Stop;
            EditorApplication.update += Poll;
            Debug.Log("[Blender] 작업을 시작했습니다.");
        }
        catch (Exception error)
        {
            Finish(error.Message);
        }
    }

    /// <summary>편집기 입력을 막지 않고 결과 파일과 종료 코드를 확인한다.</summary>
    private static void Poll()
    {
        try
        {
            if (EditorApplication.timeSinceStartup >= _deadline)
            {
                Finish("작업 시간 한도를 넘겼습니다.");
                return;
            }
            if (!_process.HasExited || !_output.IsCompleted || !_errors.IsCompleted)
            {
                return;
            }
            string report = Path.Combine(_result, "report.json");
            string png = Path.Combine(_result, "preview.png");
            if (_process.ExitCode != 0 || !File.Exists(report) || (_preview && !File.Exists(png)))
            {
                Finish($"작업 실패 (종료 코드 {_process.ExitCode})\n{_errors.Result}\n{_output.Result}");
                return;
            }
            Debug.Log($"[Blender] {File.ReadAllText(report)}\n{report}");
            if (_preview && !Application.isBatchMode)
            {
                BlenderPreview.ShowFrame(png);
            }
            Finish(null);
        }
        catch (Exception error)
        {
            Finish(error.Message);
        }
    }

    /// <summary>작업 실패 사유 <paramref name="error"/>를 표시하고 일괄 검사에서는 종료 코드를 반환한다.</summary>
    private static void Finish(string error)
    {
        Stop();
        if (error != null)
        {
            Debug.LogError("[Blender] " + error);
        }
        if (Application.isBatchMode)
        {
            EditorApplication.Exit(error == null ? 0 : 1);
        }
    }

    /// <summary>작업이 오래 걸리면 사용자가 직접 중단할 수 있다.</summary>
    [MenuItem(Menu + "작업 취소")]
    private static void Cancel()
    {
        Stop();
        Debug.Log("[Blender] 작업을 취소했습니다.");
    }

    /// <summary>편집기가 실행한 Blender가 있을 때만 취소를 허용한다.</summary>
    [MenuItem(Menu + "작업 취소", true)]
    private static bool CanCancel() => _process != null;

    /// <summary>편집기 종료 또는 스크립트 갱신 시 이번에 실행한 프로세스만 정리한다.</summary>
    private static void Stop()
    {
        EditorApplication.update -= Poll;
        EditorApplication.quitting -= Stop;
        AssemblyReloadEvents.beforeAssemblyReload -= Stop;
        if (_process != null)
        {
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill();
                }
            }
            catch (InvalidOperationException)
            {
                // 종료 여부를 확인한 직후 Blender가 먼저 종료된 경우다.
            }
            finally
            {
                _process.Dispose();
                _process = null;
                _output = null;
                _errors = null;
            }
        }
    }
}
