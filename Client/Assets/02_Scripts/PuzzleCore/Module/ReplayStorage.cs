using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Puzzle.Core
{
    /// <summary>서버의 최근 대전 기록과 첫 접속 때만 사용하는 이전 기기 기록을 읽는다.</summary>
    public static class ReplayStorage
    {
        /// <summary>이번 매칭 응답의 <paramref name="source"/>를 최신 순으로 검증해 <paramref name="records"/>에 반환한다.</summary>
        internal static bool TryLoadLatest(string[] source, out ReplayData[] records)
        {
            List<ReplayData> latest = new List<ReplayData>();
            records = Array.Empty<ReplayData>();
            if (source == null)
            {
                return false;
            }
            foreach (string text in source)
            {
                ReplayData data;
                try
                {
                    data = JsonUtility.FromJson<ReplayData>(text);
                }
                catch (ArgumentException)
                {
                    return false;
                }
                if (data == null || !data.IsCompleteBattleRecord())
                {
                    return false;
                }
                latest.Add(data);
            }
            records = latest.ToArray();
            return true;
        }

        /// <summary>기존 파일을 그대로 두고 퍼즐 종류마다 가장 최근에 완주한 기록을 골라 <paramref name="records"/>에 담는다.</summary>
        internal static bool TryReadLegacy(out string[] records)
        {
#if UNITY_EDITOR
            string directory = Path.Combine(Application.dataPath, "05_Table", "Replay");
#else
            string directory = Path.Combine(Application.persistentDataPath, "Replay");
#endif
            records = Array.Empty<string>();
            string[] files;
            try
            {
                files = Directory.GetFiles(directory, "replay_*.json");
            }
            catch (DirectoryNotFoundException)
            {
                return true;
            }
            catch (Exception error) when (error is IOException || error is UnauthorizedAccessException)
            {
                Debug.LogWarning("[대전] 이전 기록 폴더를 열 수 없습니다. 접근 권한을 확인하세요.");
                return false;
            }
            List<(PuzzleType mode, DateTimeOffset time, string json)> slots =
                new List<(PuzzleType, DateTimeOffset, string)>();
            foreach (string path in files)
            {
                try
                {
                    string json = File.ReadAllText(path);
                    ReplayData data = JsonUtility.FromJson<ReplayData>(json);
                    if (data == null || !data.IsCompleteBattleRecord() || data.RecordedPuzzleType == PuzzleType.None ||
                        data.frameCount != GameSpec.BattleFrameCount)
                    {
                        continue;
                    }
                    if (!DateTimeOffset.TryParse(data.recordedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTimeOffset time))
                    {
                        time = File.GetLastWriteTimeUtc(path);
                    }
                    int index = slots.FindIndex(item => item.mode == data.RecordedPuzzleType);
                    if (index < 0)
                    {
                        slots.Add((data.RecordedPuzzleType, time, json));
                    }
                    else if (slots[index].time < time)
                    {
                        slots[index] = (data.RecordedPuzzleType, time, json);
                    }
                }
                catch (Exception error) when (error is ArgumentException || error is IOException || error is UnauthorizedAccessException)
                {
                    Debug.LogWarning($"[대전] 이전 기록을 읽지 못했습니다. {Path.GetFileName(path)}");
                }
            }
            slots.Sort((a, b) => b.time.CompareTo(a.time));
            records = slots.ConvertAll(item => item.json).ToArray();
            return true;
        }
    }
}
