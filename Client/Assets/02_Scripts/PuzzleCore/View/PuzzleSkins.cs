using System;
using UnityEngine;

/// <summary>논리 블록과 격자 모양은 유지하고 블록과 바닥의 표시 재질을 독립적으로 고른다.</summary>
[CreateAssetMenu(menuName = "Puzzle/보드와 블록 스킨")]
internal sealed class PuzzleSkins : ScriptableObject
{
    /// <summary>저장 순서와 무관한 번역 키와 공유 재질을 연결한다. 기본 원화는 재질을 비워 둔다.</summary>
    [Serializable]
    internal struct Style
    {
        public string Key;
        public Material Finish;
    }

    [SerializeField] private Style[] _blocks;
    [SerializeField] private Style[] _tiles;
    private const string BlockKey = "Puzzle.Cosmetic.Block";
    private const string TileKey = "Puzzle.Cosmetic.Tile";

    /// <summary>현재 <paramref name="block"/> 종류에서 저장한 항목을 찾고 없으면 첫 항목으로 복귀한다.</summary>
    internal Style Selected(bool block) => Select(block, 0);

    /// <summary><paramref name="block"/>이 참이면 블록, 아니면 보드 선택을 <paramref name="step"/>만큼 순환한다.</summary>
    internal Style Select(bool block, int step)
    {
        Style[] list = block ? _blocks : _tiles;
        if (list == null || list.Length == 0)
        {
            return new Style { Key = block ? "skin.jelly" : "skin.lagoon" };
        }
        string key = block ? BlockKey : TileKey;
        string saved = PlayerPrefs.GetString(key, "");
        int index = 0;
        for (int i = 0; i < list.Length; i++)
        {
            if (list[i].Key == saved)
            {
                index = i;
                break;
            }
        }
        if (step != 0)
        {
            index = (index + step + list.Length) % list.Length;
            PlayerPrefs.SetString(key, list[index].Key);
            PlayerPrefs.Save();
        }
        return list[index];
    }
}
