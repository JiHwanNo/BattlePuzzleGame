using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.Initialization;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;
using UnityEngine.ResourceManagement.ResourceProviders;

/// <summary> 주소별 로딩 요청과 완료 에셋을 공유하고 핸들의 소유권을 관리합니다. </summary>
public class AssetManager
{
    private static AssetManager _instance;
    /// <summary> 전역 에셋 관리자 </summary>
    public static AssetManager Instance
    {
        get
        {
            if (_instance == null)
            {
                _instance = new AssetManager();
            }
            return _instance;
        }
    }

    /// <summary> 에셋 로드 주소와 완료 콜백입니다. </summary>
    /// <typeparam name="T">에셋 타입</typeparam>
    public struct AssetArguments<T>
    {
        public string address;
        public Action<T> successCallback;
        public Action failedCallback;
    }

    /// <summary>화면 구성에 필요한 원화를 동시에 요청하고 캐시에 모두 준비될 때까지 기다린다.</summary>
    internal sealed class PreloadBatch : CustomYieldInstruction
    {
        private int _pending;
        public bool Failed { get; private set; }
        public override bool keepWaiting => _pending > 0;

        /// <summary><paramref name="addresses"/>에 있는 같은 타입의 원화를 공유 로드에 등록한다.</summary>
        internal void Add<T>(params string[] addresses) where T : UnityEngine.Object
        {
            // 캐시 적중 시 콜백이 즉시 실행되므로 먼저 대기 수를 반영한다.
            _pending += addresses.Length;
            foreach (string address in addresses)
            {
                Instance.LoadAssetAsync(new AssetArguments<T>
                {
                    address = address,
                    successCallback = OnLoaded,
                    failedCallback = OnFailed
                });
            }
        }

        /// <summary><paramref name="address"/>의 에셋을 읽고 <paramref name="accept"/>로 참조까지 검사한다.
        /// 실패 시 null을 전달해 같은 묶음에 대체 요청을 추가할 수 있게 하되 씬이 바뀌면 검사를 취소한다.</summary>
        internal void AddChecked<T>(string address, Func<T, bool> accept) where T : UnityEngine.Object
        {
            ulong version = Instance._sceneVersion;
            _pending++;
            Instance.LoadAssetAsync(new AssetArguments<T>
            {
                address = address,
                successCallback = Finish,
                failedCallback = () => Finish(null)
            });

            /// <summary>검사할 <paramref name="asset"/>의 대체 요청이 등록된 뒤 대기 수를 줄인다.</summary>
            void Finish(T asset)
            {
                bool accepted = false;
                try
                {
                    accepted = version == Instance._sceneVersion && accept(asset);
                }
                finally
                {
                    Failed |= !accepted;
                    _pending--;
                }
            }
        }

        /// <summary>준비된 <paramref name="asset"/>이 유효한지 확인하고 대기 수를 줄인다.</summary>
        private void OnLoaded(UnityEngine.Object asset)
        {
            if (asset == null)
            {
                Failed = true;
            }
            _pending--;
        }

        /// <summary>로드 실패 또는 씬 전환으로 취소된 요청을 처리한다.</summary>
        private void OnFailed() => OnLoaded(null);
    }

    /// <summary> 하나의 주소에 대해 동기 및 비동기 호출이 공유하는 요청입니다. </summary>
    private sealed class LoadRequest
    {
        public string Address;
        public Type AssetType;
        public AsyncOperationHandle Handle;
        public bool Completed;
        public bool Released;
        public bool KeepCached;
        public string StartupText;
        public object Result;
        public readonly List<Action<bool, object>> Callbacks = new List<Action<bool, object>>();
    }

    private readonly Dictionary<string, LoadRequest> _requests = new Dictionary<string, LoadRequest>();
    private readonly Dictionary<(string, Type), UnityEngine.Object> _resourcePacket = new Dictionary<(string, Type), UnityEngine.Object>();
    private readonly Dictionary<Texture2D, int> _transientTextures = new Dictionary<Texture2D, int>();
    private Dictionary<string, List<Action<GameObject>>> _pendingPrefabs = new Dictionary<string, List<Action<GameObject>>>();
    private ulong _sceneVersion;
    private readonly HashSet<string> _persistentAddresses = new HashSet<string>();
    private readonly SortedList<string, ResourceLocatorInfo> _packs =
        new SortedList<string, ResourceLocatorInfo>(StringComparer.Ordinal);

    /// <summary>설치된 카탈로그의 변경을 확인하고 새 목록까지 적용한 결과를 <paramref name="completed"/>에 전달한다.</summary>
    internal IEnumerator RefreshCatalogs(Action<bool> completed)
    {
        AsyncOperationHandle<List<string>> check = Addressables.CheckForCatalogUpdates(false);
        yield return check;
        bool checkedCatalogs = check.Status == AsyncOperationStatus.Succeeded;
        List<string> changed = check.Result;
        Addressables.Release(check);
        if (!checkedCatalogs || changed == null)
        {
            completed(false);
            yield break;
        }
        if (changed.Count > 0)
        {
            AsyncOperationHandle<List<IResourceLocator>> update = Addressables.UpdateCatalogs(changed, false);
            yield return update;
            bool updated = update.Status == AsyncOperationStatus.Succeeded;
            Addressables.Release(update);
            if (!updated)
            {
                completed(false);
                yield break;
            }
        }

        bool mobile = Application.platform == RuntimePlatform.Android || Application.platform == RuntimePlatform.IPhonePlayer;
        // CDN을 쓰지 않는 빌드는 다른 빌드가 기기에 남긴 팩이 앱에 포함한 콘텐츠를 가리지 않도록 설치 팩을 읽지 않는다.
        if (mobile && UsesInstalledPacks)
        {
            string platform = Application.platform == RuntimePlatform.Android ? "Android" : "iOS";
            string root = Path.Combine(Application.persistentDataPath, "ContentPacks", platform);
            // 지난 세션에 받아 둔 새 팩은 이번 세션에 어떤 팩도 읽기 전에만 교체한다. 읽은 뒤에 바꾸면 열린 카탈로그가 사라진 번들을 가리킨다.
            if (_packs.Count == 0)
            {
                ContentPackDownloader.ApplyStaged(root);
            }
            yield return LoadInstalledPacks(root, completed);
            yield break;
        }
        completed(true);
    }

    /// <summary>기기에 설치한 콘텐츠 팩을 읽을지 나타낸다. CDN을 쓰지 않는 빌드는 끄고 앱에 포함한 콘텐츠만 쓴다.</summary>
    internal bool UsesInstalledPacks { get; set; } = true;

    /// <summary>이번 세션에 <paramref name="group"/> 이름의 콘텐츠 팩을 읽어 두었는지 확인한다.</summary>
    internal bool HasPack(string group)
    {
        for (int i = 0; i < _packs.Count; i++)
        {
            if (Path.GetFileName(_packs.Keys[i]) == group)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary><paramref name="folder"/>를 번들 루트로 지정하고 호출자가 해제할 카탈로그 핸들을 반환한다.</summary>
    public static AsyncOperationHandle<IResourceLocator> OpenPackCatalog(string folder)
    {
        string root = folder.Replace('\\', '/').TrimEnd('/');
        AddressablesRuntimeProperties.SetPropertyValue("Pack_" + Path.GetFileName(root), root);
        return Addressables.LoadContentCatalogAsync(root + "/catalog.bin", false);
    }

    /// <summary><paramref name="catalog"/>의 번들이 모두 <paramref name="folder"/> 안에 있으면 개수를 반환하고 누락 시 0을 반환한다.</summary>
    public static int CountValidPackBundles(IResourceLocator catalog, string folder)
    {
        int count = 0;
        foreach (IResourceLocation location in catalog.AllLocations)
        {
            if (!(location.Data is AssetBundleRequestOptions options))
            {
                continue;
            }
            string path = location.InternalId;
            if (Path.GetDirectoryName(path) != folder)
            {
                return 0;
            }
            FileInfo file = new FileInfo(path);
            if (!file.Exists || file.Length == 0 || (options.BundleSize > 0 && file.Length != options.BundleSize))
            {
                return 0;
            }
            count++;
        }
        return count;
    }

    /// <summary><paramref name="folder"/>의 선택 팩이 미완성이라면 내장 콘텐츠를 가리지 않도록 제외한다.</summary>
    private static bool HasCatalogFiles(string folder)
    {
        FileInfo catalog = new FileInfo(Path.Combine(folder, "catalog.bin"));
        FileInfo hash = new FileInfo(Path.Combine(folder, "catalog.hash"));
        return catalog.Exists && catalog.Length > 0 && hash.Exists && hash.Length > 0;
    }

    /// <summary><paramref name="root"/>의 팩을 세션당 한 번 등록하고 결과를 <paramref name="completed"/>에 전달한다.</summary>
    private IEnumerator LoadInstalledPacks(string root, Action<bool> completed)
    {
        string[] folders;
        try
        {
            folders = Directory.Exists(root) ? Directory.GetDirectories(root) : Array.Empty<string>();
        }
        catch (Exception error)
        {
            Debug.LogWarning($"[콘텐츠 팩] 설치 폴더 조회 실패. 내장 데이터를 사용합니다. {error.Message}");
            completed(true);
            yield break;
        }
        foreach (string folder in folders)
        {
            if (_packs.ContainsKey(folder))
            {
                continue;
            }
            if (!HasCatalogFiles(folder))
            {
                Debug.LogWarning($"[콘텐츠 팩] 미완성 팩을 건너뜁니다. {Path.GetFileName(folder)}");
                continue;
            }
            AsyncOperationHandle<IResourceLocator> handle = OpenPackCatalog(folder);
            yield return handle;
            ResourceLocatorInfo info = null;
            IResourceLocator catalog = handle.Status == AsyncOperationStatus.Succeeded ? handle.Result : null;
            try
            {
                if (catalog != null && CountValidPackBundles(catalog, folder) > 0)
                {
                    info = Addressables.GetLocatorInfo(catalog);
                }
            }
            catch (Exception error)
            {
                Debug.LogWarning($"[콘텐츠 팩] 번들 검사 실패. {error.Message}");
            }
            finally
            {
                if (catalog != null && info == null)
                {
                    Addressables.RemoveResourceLocator(catalog);
                }
                Addressables.Release(handle);
            }
            if (info == null)
            {
                Debug.LogWarning($"[콘텐츠 팩] 유효하지 않은 팩을 건너뜁니다. {Path.GetFileName(folder)}");
                continue;
            }
            _packs.Add(folder, info);
        }
        completed(true);
    }

    /// <summary>설치한 팩에서 <paramref name="address"/>의 위치를 먼저 찾고 없으면 기존 주소 조회를 사용한다.</summary>
    private AsyncOperationHandle<T> LoadFromCatalog<T>(string address)
    {
        for (int i = 0; i < _packs.Count; i++)
        {
            ResourceLocatorInfo pack = _packs.Values[i];
            if (pack.Locator.Locate(address, typeof(T), out IList<IResourceLocation> locations) && locations.Count > 0)
            {
                return Addressables.LoadAssetAsync<T>(locations[0]);
            }
        }
        return Addressables.LoadAssetAsync<T>(address);
    }

    /// <summary>시작 데이터 <paramref name="address"/>의 원문을 <paramref name="completed"/>에 전달하고 다음 시도가 새 카탈로그를 읽도록 핸들을 해제한다.</summary>
    internal IEnumerator ReadStartupText(string address, Action<string> completed)
    {
        ulong version = _sceneVersion;
        LoadRequest request = GetOrStartRequest<TextAsset>(address, false);
        if (request == null)
        {
            completed(null);
            yield break;
        }
        if (!request.Completed)
        {
            yield return request.Handle;
            CompleteRequest(request);
        }
        string text = null;
        if (version == _sceneVersion || _persistentAddresses.Contains(address))
        {
            text = request.StartupText;
            if (!request.Released && request.Result is TextAsset asset)
            {
                text = asset.text;
            }
        }
        completed(text);
    }

    /// <summary> 진행 중인 로딩 또는 완료 에셋을 공유하여 비동기 요청합니다. </summary>
    /// <typeparam name="T">에셋 타입</typeparam>
    /// <param name="args">로드 주소와 콜백</param>
    internal void LoadAssetAsync<T>(AssetArguments<T> args)
    {
        LoadRequest request = GetOrStartRequest<T>(args.address);
        if (request == null || request.Released)
        {
            if (args.failedCallback != null)
            {
                args.failedCallback.Invoke();
            }
            return;
        }
        if (request.Completed)
        {
            if (args.successCallback != null)
            {
                args.successCallback.Invoke((T)request.Result);
            }
            return;
        }
        /// <summary> 공유 로드 결과를 해당 요청의 콜백에 전달합니다. </summary>
        /// <param name="success">로드 성공 여부</param>
        /// <param name="result">로드한 에셋</param>
        void OnLoadCompleted(bool success, object result)
        {
            if (success)
            {
                if (args.successCallback != null)
                {
                    args.successCallback.Invoke((T)result);
                }
            }
            else
            {
                if (args.failedCallback != null)
                {
                    args.failedCallback.Invoke();
                }
            }
        }

        request.Callbacks.Add(OnLoadCompleted);
        if (request.Handle.IsDone)
        {
            CompleteRequest(request);
        }
    }

    /// <summary><paramref name="address"/>의 로드를 공유하고 <paramref name="keepCached"/>이면 일반 요청자의 에셋 수명을 유지한다.</summary>
    private LoadRequest GetOrStartRequest<T>(string address, bool keepCached = true)
    {
        if (string.IsNullOrEmpty(address))
        {
            Debug.LogError("[AssetManager] 에셋 주소가 비어 있습니다.");
            return null;
        }
        if (_requests.TryGetValue(address, out LoadRequest existing))
        {
            if (existing.AssetType != typeof(T))
            {
                Debug.LogError($"[AssetManager] 같은 주소에 다른 타입을 요청했습니다: {address}, {existing.AssetType} / {typeof(T)}");
                return null;
            }
            existing.KeepCached |= keepCached;
            return existing;
        }

        LoadRequest request = new LoadRequest { Address = address, AssetType = typeof(T), KeepCached = keepCached };
        try
        {
            request.Handle = LoadFromCatalog<T>(address);
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);
            return null;
        }
        _requests.Add(address, request);
        request.Handle.Completed += operation => CompleteRequest(request);
        return request;
    }

    /// <summary> 로딩 완료를 한 번만 반영하고 대기 중인 모든 요청자에게 알립니다. </summary>
    /// <param name="request">완료할 공유 요청</param>
    private void CompleteRequest(LoadRequest request)
    {
        if (request.Completed || request.Released)
        {
            return;
        }
        request.Completed = true;
        bool success = request.Handle.Status == AsyncOperationStatus.Succeeded;
        if (success)
        {
            request.Result = request.Handle.Result;
            if (!request.KeepCached)
            {
                // 모든 시작 XML 독자가 같은 관리 문자열을 받도록 원문을 복사한 뒤 핸들을 한 번만 반납한다.
                if (request.Result is TextAsset asset)
                {
                    request.StartupText = asset.text;
                }
                request.Result = null;
                _requests.Remove(request.Address);
                ReleaseHandle(request);
            }
        }
        else
        {
            Debug.LogError($"[AssetManager] 에셋 로드 실패: {request.Address}");
            _requests.Remove(request.Address);
            ReleaseHandle(request);
        }
        NotifyCallbacks(request, success);
    }

    /// <summary> 한 콜백의 예외가 다른 요청자의 완료 통지를 막지 않도록 개별 호출합니다. </summary>
    /// <param name="request">통지할 요청</param>
    /// <param name="success">로드 성공 여부</param>
    private void NotifyCallbacks(LoadRequest request, bool success)
    {
        // 콜백에서 씬 전환이나 재요청을 실행할 수 있으므로 먼저 대기 목록의 소유권을 분리합니다.
        var callbacks = request.Callbacks.ToArray();
        request.Callbacks.Clear();
        for (int i = 0; i < callbacks.Length; i++)
        {
            try
            {
                callbacks[i](success && !request.Released, request.Result);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
    }

    /// <summary> 진행 중인 비동기 요청이 있으면 같은 핸들의 완료를 기다립니다. </summary>
    /// <typeparam name="T">에셋 타입</typeparam>
    /// <param name="address">에셋 주소</param>
    /// <returns>완료된 에셋 또는 실패 시 기본값</returns>
    internal T LoadAsset<T>(string address)
    {
        LoadRequest request = GetOrStartRequest<T>(address);
        if (request == null || request.Released)
        {
            return default;
        }
        if (!request.Completed)
        {
            try
            {
                request.Handle.Convert<T>().WaitForCompletion();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
                if (!request.Released)
                {
                    _requests.Remove(address);
                    ReleaseHandle(request);
                    NotifyCallbacks(request, false);
                }
                return default;
            }
            CompleteRequest(request);
        }
        return request.Released ? default : (T)request.Result;
    }

    /// <summary> 씬 전환 후에도 유지할 주소를 등록합니다. </summary>
    /// <param name="address">유지할 에셋 주소</param>
    internal void MarkPersistent(string address)
    {
        _persistentAddresses.Add(address);
    }

    /// <summary> 완료 캐시와 진행 중인 요청을 함께 정리하고 취소된 요청자에게 실패를 알립니다. </summary>
    internal void ReleaseAll()
    {
        _sceneVersion++;
        // 취소 콜백에서 시작한 다음 씬의 요청은 유지하도록 이전 참조부터 비운다.
        _resourcePacket.Clear();
        Dictionary<string, List<Action<GameObject>>> pendingPrefabs = _pendingPrefabs;
        _pendingPrefabs = new Dictionary<string, List<Action<GameObject>>>();
        List<LoadRequest> releases = new List<LoadRequest>();
        foreach (LoadRequest request in _requests.Values)
        {
            if (!_persistentAddresses.Contains(request.Address))
            {
                releases.Add(request);
            }
        }
        // 실패 콜백에서 같은 주소를 다시 요청해도 새 요청까지 지우지 않도록 먼저 분리합니다.
        for (int i = 0; i < releases.Count; i++)
        {
            _requests.Remove(releases[i].Address);
            ReleaseHandle(releases[i]);
        }
        for (int i = 0; i < releases.Count; i++)
        {
            NotifyCallbacks(releases[i], false);
        }
        foreach (List<Action<GameObject>> waiters in pendingPrefabs.Values)
        {
            NotifyPrefabWaiters(waiters, null);
        }
    }

    /// <summary> 공유 핸들을 정확히 한 번 해제합니다. </summary>
    /// <param name="request">해제할 요청</param>
    private void ReleaseHandle(LoadRequest request)
    {
        if (request.Released)
        {
            return;
        }
        request.Released = true;
        if (request.Handle.IsValid())
        {
            Addressables.Release(request.Handle);
        }
    }

    /// <summary>
    /// 프리팹 에셋을 비동기적으로 로드하고 실제 게임 오브젝트로 생성(Instantiate)합니다.
    /// </summary>
    /// <param name="args">로드 설정 인자</param>
    /// <param name="parent">생성될 오브젝트의 부모 Transform</param>
    internal void LoadGameObjectAsync(AssetArguments<GameObject> args, Transform parent = null)
    {
        if (string.IsNullOrEmpty(args.address))
        {
            Debug.LogError("Addressable 주소가 비어 있습니다.");
            if (args.failedCallback != null)
            {
                args.failedCallback.Invoke();
            }
            return;
        }

        Action<GameObject> originalSuccessCallback = args.successCallback;
        bool requiresParent = !ReferenceEquals(parent, null);
        /// <summary> 로드한 프리팹의 인스턴스를 생성하여 전달합니다. </summary>
        /// <param name="loadedPrefab">로드한 프리팹</param>
        void OnPrefabLoaded(GameObject loadedPrefab)
        {
            if (requiresParent && parent == null)
            {
                return;
            }
            if (loadedPrefab != null)
            {
                GameObject instance = UnityEngine.Object.Instantiate(loadedPrefab, parent);
                if (originalSuccessCallback != null)
                {
                    originalSuccessCallback.Invoke(instance);
                }
            }
            else
            {
                Debug.LogError($"프리팹 인스턴스화 실패! 주소: {args.address}");
                if (args.failedCallback != null)
                {
                    args.failedCallback.Invoke();
                }
            }
        }

        args.successCallback = OnPrefabLoaded;

        LoadAssetAsync(args);
    }

    /// <summary>
    /// 프리팹을 동기적으로 로드하고 실제 게임 오브젝트로 생성합니다.
    /// </summary>
    /// <param name="address">에셋 주소</param>
    /// <param name="parent">부모 Transform</param>
    /// <returns>생성된 게임 오브젝트</returns>
    internal GameObject LoadGameObject(string address, Transform parent = null)
    {
        GameObject prefab = LoadAsset<GameObject>(address);
        if (prefab != null)
        {
            return UnityEngine.Object.Instantiate(prefab, parent);
        }

        Debug.LogError($"게임 오브젝트 로드 실패! 주소: {address}");
        return null;
    }

    #region Resources

    /// <summary>전장과 풀의 객체가 파괴된 뒤 참조가 사라진 프리팹과 원화를 회수한다.</summary>
    internal IEnumerator UnloadUnusedResources()
    {
        yield return null;
        yield return Resources.UnloadUnusedAssets();
    }

    /// <summary>씬이 바뀌기 전에 끝난 <paramref name="path"/>의 비동기 로드만 캐시하고 <paramref name="completed"/>에 전달한다.</summary>
    internal IEnumerator LoadResourceAsync<T>(string path, Action<T> completed) where T : UnityEngine.Object
    {
        if (_resourcePacket.TryGetValue((path, typeof(T)), out UnityEngine.Object cached) && cached != null)
        {
            completed((T)cached);
            yield break;
        }
        ulong version = _sceneVersion;
        ResourceRequest request = Resources.LoadAsync<T>(path);
        yield return request;
        T result = version == _sceneVersion ? request.asset as T : null;
        if (result != null)
        {
            _resourcePacket[(path, typeof(T))] = result;
        }
        completed(result);
    }

    /// <summary>
    /// Resources 폴더에서 에셋을 동기적으로 로드합니다. 이미 캐싱된 경우 즉시 반환합니다.
    /// </summary>
    /// <typeparam name="T">에셋 타입 (UnityEngine.Object 파생)</typeparam>
    /// <param name="path">Resources 폴더 기준 상대 경로 (확장자 제외)</param>
    /// <returns>로드된 에셋 혹은 null</returns>
    internal T LoadResource<T>(string path) where T : UnityEngine.Object
    {
        if (string.IsNullOrEmpty(path))
        {
            Debug.LogError($"[AssetManager] LoadResource<{typeof(T).Name}> 호출 시 경로가 비어 있습니다.");
            return null;
        }

        if (_resourcePacket.TryGetValue((path, typeof(T)), out UnityEngine.Object cached) && cached != null)
        {
            return (T)cached;
        }

        T result = Resources.Load<T>(path);
        if (result != null)
        {
            _resourcePacket[(path, typeof(T))] = result;
        }
        else
        {
            Debug.LogError($"[AssetManager] Resources 로드 실패! 타입: {typeof(T).Name}, 경로: {path}");
        }
        return result;
    }

    /// <summary>로딩 화면이 <paramref name="path"/>의 내장 원화를 사용하는 동안만 참조를 유지한다.</summary>
    internal Texture2D LoadTransientResourceTexture(string path)
    {
        if (string.IsNullOrEmpty(path))
        {
            return null;
        }
        Texture2D texture = Resources.Load<Texture2D>(path);
        if (texture == null)
        {
            Debug.LogError($"[AssetManager] 로딩 원화를 찾을 수 없습니다: {path}");
            return null;
        }
        _transientTextures.TryGetValue(texture, out int count);
        _transientTextures[texture] = count + 1;
        return texture;
    }

    /// <summary>마지막 화면이 <paramref name="texture"/>를 놓으면 일반 캐시 소유 여부를 확인한 뒤 원화를 해제한다.</summary>
    internal void ReleaseTransientResourceTexture(Texture2D texture)
    {
        if (texture == null || !_transientTextures.TryGetValue(texture, out int count))
        {
            return;
        }
        if (count > 1)
        {
            _transientTextures[texture] = count - 1;
            return;
        }
        _transientTextures.Remove(texture);
        if (!_resourcePacket.ContainsValue(texture))
        {
            Resources.UnloadAsset(texture);
        }
    }

    /// <summary>
    /// Resources 폴더의 프리팹을 동기적으로 로드하고 실제 게임 오브젝트로 생성합니다.
    /// </summary>
    /// <param name="path">Resources 폴더 기준 상대 경로 (확장자 제외)</param>
    /// <param name="parent">부모 Transform</param>
    /// <returns>생성된 게임 오브젝트 혹은 null</returns>
    internal GameObject LoadGameObjectFromResources(string path, Transform parent = null)
    {
        GameObject prefab = LoadResource<GameObject>(path);
        if (prefab != null)
        {
            return UnityEngine.Object.Instantiate(prefab, parent);
        }

        Debug.LogError($"[AssetManager] 프리팹 인스턴스화 실패! 경로: {path}");
        return null;
    }

    /// <summary><paramref name="args"/>의 프리팹 원본은 요청 간에 공유하고 유효한 <paramref name="parent"/>마다 인스턴스를 하나씩 만든다.
    /// <paramref name="isCurrent"/>로 화면이 아직 그 인스턴스를 기다리는지 확인한다.</summary>
    internal void LoadGameObjectFromResourcesAsync(AssetArguments<GameObject> args, Transform parent = null, Func<bool> isCurrent = null)
    {
        bool requiresParent = !ReferenceEquals(parent, null);
        ulong version = _sceneVersion;

        /// <summary>부모가 살아 있고 호출한 화면이 아직 같은 요청을 기다리는지 반환한다.</summary>
        bool OwnerIsCurrent() => (!requiresParent || parent != null) && (isCurrent == null || isCurrent());

        /// <summary>유효한 요청자에게 <paramref name="prefab"/>의 인스턴스 또는 실패를 전달한다.</summary>
        void Deliver(GameObject prefab)
        {
            if (!OwnerIsCurrent())
            {
                return;
            }
            if (prefab == null || version != _sceneVersion)
            {
                if (args.failedCallback != null)
                {
                    args.failedCallback();
                }
                return;
            }
            GameObject instance = null;
            try
            {
                instance = UnityEngine.Object.Instantiate(prefab, parent);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
            // 프리팹의 Awake에서도 현재 화면을 닫거나 씬 전환을 시작할 수 있다.
            bool ownerIsCurrent = OwnerIsCurrent();
            if (instance == null || !ownerIsCurrent || version != _sceneVersion)
            {
                if (instance != null)
                {
                    UnityEngine.Object.Destroy(instance);
                }
                if (ownerIsCurrent && args.failedCallback != null)
                {
                    args.failedCallback();
                }
                return;
            }
            if (args.successCallback != null)
            {
                args.successCallback(instance);
            }
        }

        if (string.IsNullOrEmpty(args.address))
        {
            Debug.LogError("[AssetManager] Resources 경로가 비어 있습니다.");
            Deliver(null);
            return;
        }
        if (_resourcePacket.TryGetValue((args.address, typeof(GameObject)), out UnityEngine.Object cached) && cached != null)
        {
            Deliver((GameObject)cached);
            return;
        }
        if (_pendingPrefabs.TryGetValue(args.address, out List<Action<GameObject>> waiters))
        {
            waiters.Add(Deliver);
            return;
        }
        waiters = new List<Action<GameObject>> { Deliver };
        _pendingPrefabs.Add(args.address, waiters);
        ResourceRequest request;
        try
        {
            request = Resources.LoadAsync<GameObject>(args.address);
        }
        catch (Exception exception)
        {
            _pendingPrefabs.Remove(args.address);
            Debug.LogException(exception);
            NotifyPrefabWaiters(waiters, null);
            return;
        }

        /// <summary><paramref name="operation"/>이 현재 씬에서 시작한 로드이면 이후 재요청과 분리한 다음 대기자에게 전달한다.</summary>
        void OnLoaded(AsyncOperation operation)
        {
            if (version != _sceneVersion)
            {
                return;
            }
            _pendingPrefabs.Remove(args.address);
            GameObject prefab = request.asset as GameObject;
            if (prefab != null)
            {
                _resourcePacket[(args.address, typeof(GameObject))] = prefab;
            }
            else
            {
                Debug.LogError($"[AssetManager] Resources 프리팹 로드 실패! 경로: {args.address}");
            }
            NotifyPrefabWaiters(waiters, prefab);
        }
        request.completed += OnLoaded;
    }

    /// <summary><paramref name="waiters"/> 모두에게 <paramref name="prefab"/>을 전달하고 한 콜백의 예외는 개별 기록한다.</summary>
    private static void NotifyPrefabWaiters(List<Action<GameObject>> waiters, GameObject prefab)
    {
        for (int i = 0; i < waiters.Count; i++)
        {
            try
            {
                waiters[i](prefab);
            }
            catch (Exception exception)
            {
                Debug.LogException(exception);
            }
        }
        waiters.Clear();
    }

    #endregion
}
