using System.Collections.Generic;
using Puzzle.Core;
using UnityEngine;
using UnityEngine.UI;

/// <summary>로비 흙 아틀라스로 정찰병의 길과 배치 카드 발밑을 초지에 부드럽게 섞어 그린다.</summary>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class BattleRouteGraphic : MaskableGraphic
{
    private readonly List<Vector2> _centers = new List<Vector2>();
    private BattleDefenseSnapshot _defense;
    private Texture2D _terrain;
    public override Texture mainTexture => _terrain != null ? _terrain : base.mainTexture;

    /// <summary><paramref name="points"/>의 꺾인 모서리를 둥글게 잇고 <paramref name="defense"/>의 카드 위치와 흙 무늬를 준비한다.</summary>
    internal void SetPath(List<Vector2> points, BattleDefenseSnapshot defense)
    {
        _defense = defense;
        _terrain = AssetManager.Instance.LoadAsset<Texture2D>("LobbyTerrain");
        _centers.Clear();
        for (int i = 0; i < points.Count; i++)
        {
            Vector2 center = points[i];
            if (i == 0 || i == points.Count - 1)
            {
                _centers.Add(center);
                continue;
            }
            Vector2 incoming = (center - points[i - 1]).normalized;
            Vector2 outgoing = (points[i + 1] - center).normalized;
            if (incoming == outgoing)
            {
                _centers.Add(center);
                continue;
            }
            Vector2 start = center - incoming * 12f;
            Vector2 end = center + outgoing * 12f;
            for (int step = 0; step <= 4; step++)
            {
                float t = step * 0.25f;
                _centers.Add(Vector2.Lerp(Vector2.Lerp(start, center, t), Vector2.Lerp(center, end, t), t));
            }
        }
        SetVerticesDirty();
    }

    /// <summary><paramref name="mesh"/>에 가장자리가 잔디로 번지는 흙길과 캐릭터 발밑 흙을 같은 텍스처로 그린다.</summary>
    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        if (_defense == null)
        {
            return;
        }
        for (int i = 0; i < _centers.Count; i++)
        {
            Vector2 from = _centers[Mathf.Max(0, i - 1)];
            Vector2 to = _centers[Mathf.Min(i + 1, _centers.Count - 1)];
            Vector2 normal = Vector2.Perpendicular((to - from).normalized);
            Vector2 center = _centers[i];
            float width = 13f + Mathf.Sin(center.x * 0.037f + center.y * 0.053f);
            int row = mesh.currentVertCount;
            AddGroundVertex(mesh, center - normal * (width + 4f), 0);
            AddGroundVertex(mesh, center - normal * (width - 3f), 118);
            AddGroundVertex(mesh, center, 165);
            AddGroundVertex(mesh, center + normal * (width - 3f), 118);
            AddGroundVertex(mesh, center + normal * (width + 4f), 0);
            if (i > 0)
            {
                for (int across = 0; across < 4; across++)
                {
                    int index = row + across;
                    mesh.AddTriangle(index - 5, index, index - 4);
                    mesh.AddTriangle(index - 4, index, index + 1);
                }
            }
        }
        float cell = rectTransform.rect.width / _defense.Width;
        foreach (BattleDefenseSnapshot.PlacedCard card in _defense.Cards)
        {
            Vector2 center = new Vector2((card.Cell % _defense.Width + 0.5f) * cell, -(card.Cell / _defense.Width + 0.5f) * cell);
            AddFooting(mesh, center, cell);
        }
    }

    /// <summary><paramref name="mesh"/>의 <paramref name="point"/>에 연속적인 흙 UV와 가장자리 <paramref name="opacity"/>를 기록한다.</summary>
    private static void AddGroundVertex(VertexHelper mesh, Vector2 point, byte opacity)
    {
        // 흙은 아틀라스 오른쪽 절반이다. 지면 좌표로 타일을 왕복 샘플링하면 구간이 바뀌는 곳에도 이음매가 생기지 않는다.
        float u = 0.53f + 0.44f * Mathf.PingPong(point.x / 115f, 1f);
        float v = 0.05f + 0.90f * Mathf.PingPong(-point.y / 115f, 1f);
        mesh.AddVert(point, new Color32(255, 249, 225, opacity), new Vector2(u, v));
    }

    /// <summary><paramref name="mesh"/>에 <paramref name="center"/> 발밑의 흙을 <paramref name="cell"/>에 비례하는 타원으로 그린다.</summary>
    private static void AddFooting(VertexHelper mesh, Vector2 center, float cell)
    {
        const int sides = 18;
        int first = mesh.currentVertCount;
        AddGroundVertex(mesh, center, 200);
        for (int i = 0; i < sides; i++)
        {
            float angle = 2f * Mathf.PI * i / sides;
            Vector2 edge = new Vector2(Mathf.Cos(angle) * cell * 0.62f, Mathf.Sin(angle) * cell * 0.25f);
            AddGroundVertex(mesh, center + edge * 0.73f, 150);
            AddGroundVertex(mesh, center + edge, 0);
        }
        for (int i = 0; i < sides; i++)
        {
            int spoke = first + 1 + i * 2;
            int next = first + 1 + ((i + 1) % sides) * 2;
            mesh.AddTriangle(first, next, spoke);
            mesh.AddTriangle(spoke, next, spoke + 1);
            mesh.AddTriangle(spoke + 1, next, next + 1);
        }
    }
}
