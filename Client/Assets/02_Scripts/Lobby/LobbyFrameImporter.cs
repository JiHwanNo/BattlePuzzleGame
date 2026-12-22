#if UNITY_EDITOR
using System.Collections.Generic;
using System.IO;
using UnityEditor.AssetImporters;
using UnityEngine;

/// <summary>편집기에서 기존 시트의 지정 영역만 복사한다. 원본 PNG와 런타임 읽기 설정을 유지한다.</summary>
[ScriptedImporter(2, "lobbyframes")]
internal sealed class LobbyFrameImporter : ScriptedImporter
{
    /// <summary>목록의 프리팹 초상이나 리그 탭 영역을 <paramref name="context"/>의 독립 텍스처로 등록한다.</summary>
    public override void OnImportAsset(AssetImportContext context)
    {
        List<Texture2D> frames = new List<Texture2D>();
        foreach (string line in File.ReadAllLines(context.assetPath))
        {
            if (string.IsNullOrWhiteSpace(line))
            {
                continue;
            }
            string[] parts = line.Split(' ', System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 6)
            {
                throw new InvalidDataException($"로비 원화 경로와 픽셀 영역을 확인하세요. {line}");
            }
            string key = parts[0];
            string path = "Assets/Resources/" + parts[1];
            context.DependsOnSourceAsset(path);
            Texture2D source = new Texture2D(2, 2);
            try
            {
                if (!source.LoadImage(File.ReadAllBytes(path)))
                {
                    throw new InvalidDataException(path);
                }
                int x = int.Parse(parts[2]);
                int y = int.Parse(parts[3]);
                int width = int.Parse(parts[4]);
                int height = int.Parse(parts[5]);
                if (x < 0 || y < 0 || width <= 0 || height <= 0 || x > source.width - width || y > source.height - height)
                {
                    throw new InvalidDataException($"로비 원화 영역이 시트 밖입니다. {line}");
                }
                Texture2D frame = new Texture2D(width, height, TextureFormat.RGBA32, false);
                frame.name = key;
                frame.wrapMode = TextureWrapMode.Clamp;
                frame.SetPixels(source.GetPixels(x, y, width, height));
                frame.Apply(false, true);
                context.AddObjectToAsset(key, frame);
                frames.Add(frame);
            }
            finally
            {
                DestroyImmediate(source);
            }
        }
        LobbyFrames catalog = ScriptableObject.CreateInstance<LobbyFrames>();
        catalog.Frames = frames.ToArray();
        context.AddObjectToAsset("catalog", catalog);
        context.SetMainObject(catalog);
    }
}
#endif
