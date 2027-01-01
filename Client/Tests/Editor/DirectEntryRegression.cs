#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>임시 Unity 프로젝트에서 타이틀 없이 실행한 Dev의 서버 주소와 선택 계정을 검사한다.</summary>
public static class DirectEntryRegression
{
    /// <summary>같은 설정 사본에서 UID 지정과 해제를 반복하며 직접 실행 경로를 확인한다.</summary>
    public static void Run()
    {
        ServiceSettings settings = Object.Instantiate(AssetDatabase.LoadAssetAtPath<ServiceSettings>("Assets/04_Resources/ServiceSettings.asset"));
        try
        {
            foreach (string uid in new[] { "10001", "", "10002" })
            {
                Check(settings, uid);
            }
        }
        finally
        {
            Object.DestroyImmediate(settings);
        }
    }

    /// <summary>설정 <paramref name="settings"/>의 <paramref name="uid"/>를 바꿔도 같은 로컬 서버를 쓰는지 검사한다.</summary>
    private static void Check(ServiceSettings settings, string uid)
    {
        const string server = "http://localhost:8888";
        using SerializedObject config = new SerializedObject(settings);
        config.FindProperty("_environment").enumValueIndex = (int)ServiceEnvironment.Dev;
        config.FindProperty("_testUid").stringValue = uid;
        SerializedProperty guest = config.FindProperty("_devGuestLogin");
        if (guest != null)
        {
            guest.boolValue = false;
        }
        config.FindProperty("_dev").FindPropertyRelative("ServerBaseUrl").stringValue = server;
        config.ApplyModifiedPropertiesWithoutUndo();
        GameObject holder = new GameObject("DirectEntryRegression");
        try
        {
            NetworkManager network = holder.AddComponent<NetworkManager>();
            using SerializedObject fields = new SerializedObject(network);
            fields.FindProperty("_directEntrySettings").objectReferenceValue = settings;
            fields.ApplyModifiedPropertiesWithoutUndo();
            network.Initialize();
            if (network.BaseUrl != server || network.TestUid != uid)
            {
                throw new System.InvalidOperationException("직접 실행 시 설정된 서버 주소 또는 계정이 달라졌습니다.");
            }
            Debug.Log($"직접 실행 검사 통과 [{uid}] {network.BaseUrl}");
        }
        finally
        {
            Object.DestroyImmediate(holder);
        }
    }
}
#endif
