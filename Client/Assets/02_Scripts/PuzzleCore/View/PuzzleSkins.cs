using System;
using UnityEngine;
using Puzzle.Core;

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
    private static int _roundBlock = -1;
    private static int _roundTile = -1;

    /// <summary>로비에 들어올 때 일시정지에서 고른 임시 조합을 해제한다.</summary>
    internal static void ResetRound()
    {
        _roundBlock = _roundTile = -1;
    }

    /// <summary>서버 상품 번호를 프리팹 순서와 독립적인 번역 키로 찾아 미리보기와 게임에 공유한다.</summary>
    internal Style At(bool block, int index)
    {
        Style[] list = block ? _blocks : _tiles;
        string key = SkinCatalog.Key(block, index);
        foreach (Style style in list)
        {
            if (style.Key == key)
            {
                return style;
            }
        }
        return list[0];
    }

    /// <summary>현재 보유한 조합을 반환한다.</summary>
    internal Style Selected(bool block) => Select(block, 0);

    /// <summary>일시정지에서 서버가 확인한 보유 상품만 <paramref name="step"/> 방향으로 순환한다.</summary>
    internal Style Select(bool block, int step)
    {
        int index = block ? _roundBlock : _roundTile;
        if (index < 0)
        {
            index = block ? ServerProgress.BlockSkin : ServerProgress.BoardSkin;
        }
        if ((uint)index >= SkinCatalog.Count || SkinCatalog.Cost(ServerProgress.OwnedSkins, block, index) != 0)
        {
            index = 0;
        }
        if (step != 0)
        {
            do
            {
                index = (index + Math.Sign(step) + SkinCatalog.Count) % SkinCatalog.Count;
            }
            while (SkinCatalog.Cost(ServerProgress.OwnedSkins, block, index) != 0);
            if (block)
            {
                _roundBlock = index;
            }
            else
            {
                _roundTile = index;
            }
        }
        return At(block, index);
    }
}
