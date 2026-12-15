using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.AddressableAssets;
using UnityEditor.AddressableAssets.Build;
using UnityEditor.AddressableAssets.Settings;
using UnityEditor.AddressableAssets.Settings.GroupSchemas;
using UnityEditor.Build;
using UnityEditor.Build.Player;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

/// <summary>격리한 프로젝트에서 모바일 C# 컴파일을 검사하거나 콘텐츠와 앱을 빌드한다.</summary>
public static class MobileBuild
{
    /// <summary>에디터 임포트 후 실제 플레이어 전처리 조건으로 C#만 컴파일한다.</summary>
    public static void Compile()
    {
        BuildTarget target = ValidateTarget();
        ScriptCompilationSettings settings = new ScriptCompilationSettings
        {
            target = target,
            group = BuildPipeline.GetBuildTargetGroup(target)
        };
        string output = Environment.GetEnvironmentVariable("MOBILE_OUTPUT");
        Directory.CreateDirectory(output);
        ScriptCompilationResult result = PlayerBuildInterface.CompilePlayerScripts(settings, output);
        if (result.assemblies == null || !File.Exists(Path.Combine(output, "Assembly-CSharp.dll")))
        {
            throw new BuildFailedException($"{target} 게임 스크립트 컴파일에 실패했습니다.");
        }
        Debug.Log($"[모바일 CI] {target} C# 컴파일 완료");
    }

    /// <summary>배치 모드의 Unity 버전과 요청한 플랫폼의 빌드 모듈을 확인한다.</summary>
    private static BuildTarget ValidateTarget()
    {
        if (Application.unityVersion != Environment.GetEnvironmentVariable("MOBILE_EDITOR_VERSION"))
        {
            throw new BuildFailedException($"프로젝트와 다른 Unity 버전입니다. {Application.unityVersion}");
        }
        BuildTarget target = EditorUserBuildSettings.activeBuildTarget;
        string expected = Environment.GetEnvironmentVariable("MOBILE_TARGET");
        if (!Application.isBatchMode || target.ToString() != expected ||
            (target != BuildTarget.Android && target != BuildTarget.iOS))
        {
            throw new BuildFailedException($"모바일 빌드 대상 불일치 (요청 {expected}, 현재 {target})");
        }

        BuildTargetGroup group = BuildPipeline.GetBuildTargetGroup(target);
        if (!BuildPipeline.IsBuildTargetSupported(group, target))
        {
            throw new BuildFailedException($"{target} 빌드 모듈이 필요합니다.");
        }

        return target;
    }

    /// <summary>배치 모드에서 지정한 플랫폼의 앱 설정과 씬을 검증하고 빌드한다.</summary>
    public static void Run()
    {
        BuildTarget target = ValidateTarget();
        string[] scenes = GetScenes();
        ConfigurePlayer(target);
        PrepareSettings();
        BuildContent();
        BuildPlayerOptions options = new BuildPlayerOptions
        {
            target = target,
            targetGroup = BuildPipeline.GetBuildTargetGroup(target),
            scenes = scenes,
            locationPathName = Environment.GetEnvironmentVariable("MOBILE_OUTPUT"),
            options = BuildOptions.StrictMode
        };
        BuildReport report = BuildPipeline.BuildPlayer(options);
        if (report == null || report.summary.result != BuildResult.Succeeded)
        {
            throw new BuildFailedException($"{target} 플레이어 빌드에 실패했습니다.");
        }
        Debug.Log($"[모바일 빌드] {target} 완료, 씬 {scenes.Length}개, {report.summary.totalSize}바이트");
    }

    /// <summary>빌드 설정의 활성 씬 순서를 유지하고 시작 씬과 필수 씬 누락을 확인한다.</summary>
    private static string[] GetScenes()
    {
        List<string> paths = new List<string>();
        foreach (EditorBuildSettingsScene scene in EditorBuildSettings.scenes)
        {
            if (!scene.enabled)
            {
                continue;
            }
            if (!File.Exists(scene.path))
            {
                throw new BuildFailedException($"씬 파일이 없습니다. {scene.path}");
            }
            paths.Add(scene.path);
        }

        const string folder = "Assets/01_Scenes/";
        if (paths.Count == 0 || paths[0] != folder + "TitleScene.unity")
        {
            throw new BuildFailedException("첫 번째 활성 씬은 TitleScene이어야 합니다.");
        }
        foreach (string name in new[] { "SharedScene", "LoadingScene", "LobbyScene", "GameScene" })
        {
            if (!paths.Contains(folder + name + ".unity"))
            {
                throw new BuildFailedException($"필수 씬이 빌드에 없습니다. {name}");
            }
        }
        return paths.ToArray();
    }

    /// <summary><paramref name="target"/>에 맞춰 앱 식별자와 빌드 번호, 출력 형식을 지정한다.</summary>
    private static void ConfigurePlayer(BuildTarget target)
    {
        string identifier = Environment.GetEnvironmentVariable("MOBILE_APP_ID");
        string number = Environment.GetEnvironmentVariable("MOBILE_BUILD_NUMBER");
        PlayerSettings.productName = "PuzleBattleGame";
        if (target == BuildTarget.Android)
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, identifier);
            PlayerSettings.Android.bundleVersionCode = int.Parse(number);
            PlayerSettings.Android.useCustomKeystore = false;
            EditorUserBuildSettings.exportAsGoogleAndroidProject = false;
            EditorUserBuildSettings.buildAppBundle = false;
        }
        else
        {
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.iOS, identifier);
            PlayerSettings.iOS.buildNumber = number;
            PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
        }
    }

    /// <summary>임시 프로젝트에서 지정한 그룹의 번들과 독립 카탈로그만 내보낸다.</summary>
    public static void Pack()
    {
        BuildTarget target = ValidateTarget();
        string name = Environment.GetEnvironmentVariable("MOBILE_PACK");
        string output = Environment.GetEnvironmentVariable("MOBILE_OUTPUT");
        AddressableAssetSettings settings = PrepareSettings();
        AddressableAssetGroup selected = settings.FindGroup(name);
        if (selected == null || selected.entries.Count == 0 || !selected.HasSchema<BundledAssetGroupSchema>())
        {
            throw new BuildFailedException($"비어 있지 않은 번들 그룹을 지정하세요. {name}");
        }

        // 절대 경로를 카탈로그에 굽지 않고 설치한 폴더를 읽을 때 결정한다.
        settings.BuildRemoteCatalog = false;
        settings.profileSettings.SetValue(settings.activeProfileId, AddressableAssetSettings.kRemoteBuildPath, output);
        settings.profileSettings.SetValue(settings.activeProfileId, AddressableAssetSettings.kRemoteLoadPath,
            "{Pack_" + name + "}");
        foreach (AddressableAssetGroup group in settings.groups)
        {
            BundledAssetGroupSchema schema = group.GetSchema<BundledAssetGroupSchema>();
            if (schema == null)
            {
                continue;
            }
            schema.IncludeInBuild = group == selected;
            if (!schema.BuildPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteBuildPath) ||
                !schema.LoadPath.SetVariableByName(settings, AddressableAssetSettings.kRemoteLoadPath))
            {
                throw new BuildFailedException($"팩 경로를 설정하지 못했습니다. {group.Name}");
            }
        }
        BuildContent();
        foreach (string file in new[] { "catalog.bin", "catalog.hash" })
        {
            File.Copy(Path.Combine(Addressables.BuildPath, file), Path.Combine(output, file));
        }
        VerifyPack(selected, output);
        Debug.Log($"[콘텐츠 팩] {target} / {name} 완료");
    }

    /// <summary><paramref name="output"/>에서 카탈로그를 열어 <paramref name="selected"/>의 주소와 번들 경로를 대조한다.</summary>
    private static void VerifyPack(AddressableAssetGroup selected, string output)
    {
        AsyncOperationHandle<IResourceLocator> handle = AssetManager.OpenPackCatalog(output);
        try
        {
            IResourceLocator catalog = handle.WaitForCompletion();
            if (catalog == null || Addressables.GetLocatorInfo(catalog) == null)
            {
                throw new BuildFailedException("독립 카탈로그를 읽을 수 없습니다.");
            }
            List<AddressableAssetEntry> entries = new List<AddressableAssetEntry>();
            foreach (AddressableAssetEntry entry in selected.entries)
            {
                if (!File.Exists(entry.AssetPath) && !Directory.Exists(entry.AssetPath))
                {
                    throw new BuildFailedException($"팩 원본이 없습니다. {entry.address}");
                }
                entry.GatherAllAssets(entries, true, true, false);
            }
            foreach (AddressableAssetEntry entry in entries)
            {
                if (!catalog.Locate(entry.address, null, out IList<IResourceLocation> locations) || locations.Count == 0)
                {
                    throw new BuildFailedException($"카탈로그에 주소가 없습니다. {entry.address}");
                }
            }
            int bundles = AssetManager.CountValidPackBundles(catalog, output);
            if (entries.Count == 0 || bundles == 0)
            {
                throw new BuildFailedException("콘텐츠 팩에 유효한 주소 또는 번들이 없습니다.");
            }
            Debug.Log($"[콘텐츠 팩] 주소 {entries.Count}개, 번들 {bundles}개 확인");
        }
        finally
        {
            Addressables.Release(handle);
        }
    }

    /// <summary>플랫폼 설정을 확인하고 플레이어 빌드 중 중복 콘텐츠 빌드를 끈다.</summary>
    private static AddressableAssetSettings PrepareSettings()
    {
        AddressableAssetSettings settings = AddressableAssetSettingsDefaultObject.Settings;
        if (settings == null)
        {
            throw new BuildFailedException("Addressables 설정을 찾지 못했습니다.");
        }
        settings.BuildAddressablesWithPlayerBuild = AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
        return settings;
    }

    /// <summary>현재 설정으로 선택한 콘텐츠를 빌드하고 오류를 전파한다.</summary>
    private static void BuildContent()
    {
        AddressableAssetSettings.BuildPlayerContent(out AddressablesPlayerBuildResult result);
        if (result == null || !string.IsNullOrEmpty(result.Error))
        {
            string reason = result == null ? "결과 없음" : result.Error;
            throw new BuildFailedException($"Addressables 빌드 실패. {reason}");
        }
    }
}
