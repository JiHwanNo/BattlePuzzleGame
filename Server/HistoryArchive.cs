using System.Text.Json;

namespace PuzzleGame.Server;

/// <summary>완성된 이력 묶음을 따로 보관한다. 진행 파일이 가리키는 묶음만 확정된 이력으로 읽는다.</summary>
internal sealed class HistoryArchive
{
    internal const int PageSize = 256;
    private readonly string _directory;
    private readonly HashSet<string> _recordIds = new HashSet<string>(StringComparer.Ordinal);
    private Guid _indexedId;
    private int _indexedPages;

    /// <summary>로컬 계정의 저장 폴더 <paramref name="directory"/>에 이력을 보관한다.</summary>
    internal HistoryArchive(string directory)
    {
        _directory = directory;
    }

    /// <summary><paramref name="account"/>의 이력 묶음 <paramref name="page"/>에 해당하는 경로를 만든다.</summary>
    private string PagePath(Account account, int page) =>
        Path.Combine(_directory, $"{account.HistoryId:N}-{page}.json");

    /// <summary><paramref name="account"/>의 오래된 이력을 쓴 뒤 진행 파일에 남길 최근 이력만 추린다.</summary>
    internal async Task ArchiveAsync(Account account)
    {
        if (account.Events.Count < PageSize)
        {
            return;
        }
        Directory.CreateDirectory(_directory);
        if (account.HistoryId == Guid.Empty)
        {
            account.HistoryId = Guid.NewGuid();
        }
        int offset = 0;
        while (account.Events.Count - offset >= PageSize)
        {
            // 진행 파일 교체 전에 중단되면 미확정 번호만 다시 쓰며 기존 묶음은 수정하지 않는다.
            string path = PagePath(account, account.HistoryPages);
            await AccountStore.WriteAsync(path, account.Events.GetRange(offset, PageSize));
            account.HistoryPages++;
            offset += PageSize;
        }
        account.Events.RemoveRange(0, offset);
    }

    /// <summary><paramref name="account"/>에 확정된 <paramref name="page"/>가 온전한 묶음인지 확인한다.</summary>
    private async Task<History[]> ReadPageAsync(Account account, int page)
    {
        await using FileStream stream = File.OpenRead(PagePath(account, page));
        History[]? entries = await JsonSerializer.DeserializeAsync<History[]>(stream, GameRules.Fields);
        if (entries == null || entries.Length != PageSize || Array.Exists(entries, entry => entry == null))
        {
            throw new InvalidDataException("저장된 이력 묶음 오류");
        }
        return entries;
    }

    /// <summary>쓰기 잠금 안에서 <paramref name="account"/>의 새 묶음에 있는 완주 기록 ID를 색인한다.</summary>
    private async Task IndexRecordsAsync(Account account)
    {
        if (_indexedId != account.HistoryId || _indexedPages > account.HistoryPages)
        {
            _indexedId = account.HistoryId;
            _indexedPages = 0;
            _recordIds.Clear();
        }
        while (_indexedPages < account.HistoryPages)
        {
            History[] entries = await ReadPageAsync(account, _indexedPages);
            foreach (History entry in entries)
            {
                if (entry.RecordId != null)
                {
                    _recordIds.Add(entry.RecordId);
                }
            }
            _indexedPages++;
        }
    }

    /// <summary>구버전 <paramref name="account"/>의 완주 이력이 별도 묶음에만 남았는지 확인한다.</summary>
    internal async Task<bool> HasBattleAsync(Account account)
    {
        await IndexRecordsAsync(account);
        return _recordIds.Count > 0;
    }

    /// <summary><paramref name="account"/>에 이미 승인한 <paramref name="recordId"/>가 있는지 확인한다.</summary>
    internal async Task<bool> ContainsRecordAsync(Account account, string recordId)
    {
        await IndexRecordsAsync(account);
        return _recordIds.Contains(recordId);
    }

    /// <summary><paramref name="account"/>의 오래된 순서로 <paramref name="offset"/>부터 최대 <paramref name="limit"/>건을 읽는다.</summary>
    internal async Task<List<History>> ReadAsync(Account account, int offset, int limit)
    {
        List<History> result = new List<History>();
        int archived = account.HistoryPages * PageSize;
        while (offset < archived && result.Count < limit)
        {
            History[] entries = await ReadPageAsync(account, offset / PageSize);
            int start = offset % PageSize;
            int count = Math.Min(PageSize - start, limit - result.Count);
            result.AddRange(entries.AsSpan(start, count));
            offset += count;
        }
        int recent = offset - archived;
        if (result.Count < limit && recent < account.Events.Count)
        {
            result.AddRange(account.Events.GetRange(recent, Math.Min(limit - result.Count, account.Events.Count - recent)));
        }
        return result;
    }
}
