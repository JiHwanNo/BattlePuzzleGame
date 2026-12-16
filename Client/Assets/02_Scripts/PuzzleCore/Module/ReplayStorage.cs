using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace Puzzle.Core
{
    /// <summary>
    /// 리플레이 데이터를 로컬 파일 시스템에 JSON 형식으로 저장하고 불러오는 유틸리티 클래스입니다.
    /// 저장 경로: Application.persistentDataPath/Replay/
    /// </summary>
    public static class ReplayStorage
    {
        /// <summary> 리플레이 파일이 저장되는 디렉터리 이름 </summary>
        private const string ReplayDirectory = "Replay";
        private static readonly PuzzleType[] _modes = { PuzzleType.ThreeMatch, PuzzleType.Link, PuzzleType.TapMatch };

        /// <summary>90초를 완주한 <paramref name="replayData"/>를 같은 퍼즐의 이전 기록과 교체하고 저장 경로를 반환한다.</summary>
        public static string Save(ReplayData replayData)
        {
            if (!IsFinishedBattle(replayData))
            {
                return null;
            }
            PuzzleType mode = replayData.RecordedPuzzleType;
            if (mode == PuzzleType.None)
            {
                Debug.LogError("[ReplayStorage] 저장할 퍼즐 모드를 확인할 수 없습니다.");
                return null;
            }
            try
            {
                string directoryPath = GetReplayDirectoryPath();
                Directory.CreateDirectory(directoryPath);
                string filePath = SlotPath(directoryPath, mode);
                if (!TryInspectSlot(filePath, mode, out _, out string backupPath))
                {
                    return null;
                }
                // 같은 폴더에서 쓰기를 마친 뒤 교체해 중단된 쓰기가 직전 완주 기록을 훼손하지 않게 한다.
                string pending = filePath + ".tmp~";
                File.WriteAllText(pending, JsonUtility.ToJson(replayData));
                MoveIntoSlot(pending, filePath, backupPath);
                return filePath;
            }
            catch (Exception e)
            {
                Debug.LogError($"리플레이 저장 실패: {e.Message}");
                return null;
            }
        }

        /// <summary><paramref name="record"/>가 90초를 끝까지 진행한 대전인지 검사한다.</summary>
        private static bool IsFinishedBattle(ReplayData record) =>
            record != null && record.timeLimit == GameSpec.BattleDurationSeconds && record.IsCompleteBattleRecord();

        /// <summary><paramref name="directory"/> 아래 <paramref name="mode"/>의 고정 기록 경로를 반환한다.</summary>
        private static string SlotPath(string directory, PuzzleType mode) => Path.Combine(directory, $"replay_{mode}.json");

        /// <summary><paramref name="path"/>의 <paramref name="mode"/> 기록을 <paramref name="previous"/>로 읽고, 복구가 필요하면 <paramref name="backupPath"/>를 정한다.</summary>
        private static bool TryInspectSlot(string path, PuzzleType mode, out ReplayData previous, out string backupPath)
        {
            previous = null;
            backupPath = null;
            if (!File.Exists(path))
            {
                return true;
            }
            try
            {
                previous = JsonUtility.FromJson<ReplayData>(File.ReadAllText(path));
            }
            catch (ArgumentException exception)
            {
                Debug.LogWarning($"[ReplayStorage] 손상된 슬롯의 원본을 보관합니다: {path} ({exception.Message})");
            }
            if (previous != null && (previous.formatVersion > ReplayData.CurrentFormatVersion ||
                previous.comboRuleVersion > ReplayData.CurrentComboRuleVersion || previous.numericRuleVersion > ReplayData.CurrentNumericRuleVersion ||
                previous.randomVersion > PuzzleRandom.CurrentVersion || previous.defenseRuleVersion > BattleDefenseRules.CurrentVersion))
            {
                Debug.LogWarning($"[ReplayStorage] 더 새 버전의 기록을 보존합니다: {path}");
                return false;
            }
            if (!IsFinishedBattle(previous) || previous.RecordedPuzzleType != mode)
            {
                previous = null;
                backupPath = path + "." + Guid.NewGuid().ToString("N") + ".bak~";
            }
            return true;
        }

        /// <summary><paramref name="source"/>를 <paramref name="destination"/>에 반영하고, <paramref name="backupPath"/>가 있으면 기존 파일도 함께 보존한다.</summary>
        private static void MoveIntoSlot(string source, string destination, string backupPath)
        {
            if (File.Exists(destination))
            {
                File.Replace(source, destination, backupPath);
            }
            else
            {
                File.Move(source, destination);
            }
        }

        /// <summary><paramref name="record"/>의 기록 시각을 읽고, 옛 기록에 시각이 없으면 <paramref name="path"/>의 수정 시각을 사용한다.</summary>
        private static DateTimeOffset RecordedTime(ReplayData record, string path)
        {
            if (DateTimeOffset.TryParse(record.recordedAt, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out DateTimeOffset time))
            {
                return time;
            }
            return File.GetLastWriteTimeUtc(path);
        }

        /// <summary>세 개의 고정 파일에서 완주 기록만 읽어 최신순으로 <paramref name="records"/>에 반환한다.</summary>
        internal static bool TryLoadLatest(out ReplayData[] records)
        {
            string directory = GetReplayDirectoryPath();
            List<(DateTimeOffset time, PuzzleType mode, ReplayData record)> latest = new List<(DateTimeOffset, PuzzleType, ReplayData)>(_modes.Length);
            bool readFailure = false;
            foreach (PuzzleType mode in _modes)
            {
                string path = SlotPath(directory, mode);
                try
                {
                    if (File.Exists(path))
                    {
                        ReplayData record = JsonUtility.FromJson<ReplayData>(File.ReadAllText(path));
                        if (IsFinishedBattle(record) && record.RecordedPuzzleType == mode)
                        {
                            latest.Add((RecordedTime(record, path), mode, record));
                        }
                    }
                }
                catch (ArgumentException exception)
                {
                    Debug.LogWarning($"[ReplayStorage] 퍼즐 기록을 읽을 수 없습니다: {path} ({exception.Message})");
                }
                catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
                {
                    Debug.LogWarning($"[ReplayStorage] 완주 기록 조회 실패: {path} ({exception.Message})");
                    readFailure = true;
                }
            }
            latest.Sort((a, b) => a.time != b.time ? b.time.CompareTo(a.time) : a.mode.CompareTo(b.mode));
            records = new ReplayData[latest.Count];
            for (int i = 0; i < latest.Count; i++)
            {
                records[i] = latest[i].record;
            }
            return !readFailure || records.Length != 0;
        }

        /// <summary>로비를 열기 전에 이전 날짜별 파일을 프레임에 나누어 퍼즐별 최신 완주 기록으로 옮긴다.</summary>
        internal static IEnumerator MigrateLegacyRecords()
        {
            string directory = GetReplayDirectoryPath();
            string[] files;
            try
            {
                files = Directory.GetFiles(directory, "replay_????????_??????.json");
            }
            catch (DirectoryNotFoundException)
            {
                yield break;
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException)
            {
                Debug.LogWarning($"[ReplayStorage] 이전 기록 조회 실패: {exception.Message}");
                yield break;
            }
            Array.Sort(files, StringComparer.Ordinal);
            System.Diagnostics.Stopwatch budget = System.Diagnostics.Stopwatch.StartNew();
            for (int i = files.Length - 1; i >= 0; i--)
            {
                string path = files[i];
                if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(path), "'replay_'yyyyMMdd_HHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
                {
                    MigrateLegacyFile(directory, path);
                }
                if (budget.ElapsedMilliseconds >= 4)
                {
                    yield return null;
                    budget.Restart();
                }
            }
        }

        /// <summary><paramref name="path"/>의 기록을 <paramref name="directory"/>의 같은 퍼즐 기록과 비교해 최신 완주만 남긴다.</summary>
        private static void MigrateLegacyFile(string directory, string path)
        {
            try
            {
                ReplayData incoming = JsonUtility.FromJson<ReplayData>(File.ReadAllText(path));
                if (!IsFinishedBattle(incoming))
                {
                    return;
                }
                PuzzleType mode = incoming.RecordedPuzzleType;
                if (mode == PuzzleType.None)
                {
                    return;
                }
                string slot = SlotPath(directory, mode);
                if (!TryInspectSlot(slot, mode, out ReplayData previous, out string backupPath))
                {
                    return;
                }
                if (previous != null && RecordedTime(previous, slot) >= RecordedTime(incoming, path))
                {
                    File.Delete(path);
                    return;
                }
                MoveIntoSlot(path, slot, backupPath);
            }
            catch (Exception exception) when (exception is IOException || exception is UnauthorizedAccessException || exception is ArgumentException)
            {
                Debug.LogWarning($"[ReplayStorage] 이전 기록을 이관하지 못했습니다: {path} ({exception.Message})");
            }
        }

        /// <summary>
        /// 지정된 경로에서 리플레이 데이터를 불러옵니다.
        /// </summary>
        /// <param name="filePath">리플레이 JSON 파일의 전체 경로</param>
        /// <returns>로드된 리플레이 데이터. 실패 시 null</returns>
        public static ReplayData Load(string filePath)
        {
            try
            {
                if (!File.Exists(filePath))
                {
                    Debug.LogError($"리플레이 파일을 찾을 수 없습니다: {filePath}");
                    return null;
                }

                string json = File.ReadAllText(filePath);
                ReplayData replayData = JsonUtility.FromJson<ReplayData>(json);

                if (replayData == null)
                {
                    Debug.LogError($"[ReplayStorage] 리플레이 JSON 파싱 결과가 null입니다: {filePath}");
                    return null;
                }

                if (replayData.inputs == null || replayData.inputEnds == null)
                {
                    Debug.LogError($"[ReplayStorage] 리플레이 데이터에 입력 기록이 누락되었습니다: {filePath}");
                    return null;
                }

                if (string.IsNullOrEmpty(replayData.ruleAddress) || string.IsNullOrEmpty(replayData.stageAddress))
                {
                    Debug.LogError($"[ReplayStorage] 리플레이 데이터에 규칙/스테이지 주소가 누락되었습니다: {filePath}");
                    return null;
                }

                if (replayData.formatVersion < 0 || replayData.formatVersion > ReplayData.CurrentFormatVersion ||
                    replayData.comboRuleVersion < 0 || replayData.comboRuleVersion > ReplayData.CurrentComboRuleVersion ||
                    replayData.numericRuleVersion < 0 || replayData.numericRuleVersion > ReplayData.CurrentNumericRuleVersion)
                {
                    Debug.LogError($"[ReplayStorage] 지원하지 않는 리플레이 버전입니다: 형식 {replayData.formatVersion}, 콤보 규칙 {replayData.comboRuleVersion}, 수치 규칙 {replayData.numericRuleVersion}");
                    return null;
                }
                if (replayData.formatVersion == ReplayData.CurrentFormatVersion &&
                    (replayData.frameCount == 0 || replayData.finalScore < 0 ||
                     !ObjectiveManager.IsValidTimeLimit(replayData.timeLimit, replayData.numericRuleVersion == 0) ||
                     (replayData.mode != GameMode.Stage && replayData.mode != GameMode.Battle) ||
                     (replayData.mode == GameMode.Battle && !replayData.IsCompleteBattleRecord())))
                {
                    Debug.LogError($"[ReplayStorage] 종료 규칙 또는 완료 기록이 올바르지 않습니다: {filePath}");
                    return null;
                }

                Debug.Log($"리플레이 로드 완료: {filePath}");
                return replayData;
            }
            catch (Exception e)
            {
                Debug.LogError($"리플레이 로드 실패: {e.Message}");
                return null;
            }
        }

        /// <summary>
        /// 리플레이 저장 디렉터리의 전체 경로를 반환합니다.
        /// 에디터에서는 프로젝트 내부(Assets/05_Table/Replay), 빌드에서는 persistentDataPath를 사용합니다.
        /// </summary>
        /// <returns>리플레이 디렉터리 경로</returns>
        public static string GetReplayDirectoryPath()
        {
#if UNITY_EDITOR
            return Path.Combine(Application.dataPath, "05_Table", ReplayDirectory);
#else
            return Path.Combine(Application.persistentDataPath, ReplayDirectory);
#endif
        }
    }
}
