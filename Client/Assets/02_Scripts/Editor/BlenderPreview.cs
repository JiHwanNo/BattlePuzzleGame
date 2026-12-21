using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>프로젝트에 에셋을 추가하지 않고 Blender가 만든 PNG를 표시한다.</summary>
internal sealed class BlenderPreview : EditorWindow
{
    private Texture2D _frame;
    private string _path;
    private static readonly string[] Sizes = { "원본", "전장 32", "전장 40", "초상 90" };
    private static readonly int[] Pixels = { 0, 32, 40, 90 };
    private int _size;

    /// <summary>렌더링한 <paramref name="path"/>의 PNG를 읽어 기존 미리보기를 교체한다.</summary>
    internal static void ShowFrame(string path)
    {
        byte[] data = File.ReadAllBytes(path);
        Texture2D image = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        image.hideFlags = HideFlags.HideAndDontSave;
        if (!image.LoadImage(data, true))
        {
            DestroyImmediate(image);
            throw new InvalidDataException("Blender 미리보기를 읽을 수 없습니다.");
        }
        BlenderPreview window = GetWindow<BlenderPreview>("Blender 미리보기");
        window.minSize = new Vector2(330f, 200f);
        window.ReleaseFrame();
        window._frame = image;
        window._path = path;
        window.Repaint();
    }

    /// <summary>선택한 픽셀 수에 맞춰 종횡비와 편집기 화면 배율을 반영한다.</summary>
    private void OnGUI()
    {
        if (_frame == null)
        {
            EditorGUILayout.HelpBox("Tools/Blender에서 현재 프레임 미리보기를 실행하세요.", MessageType.Info);
            return;
        }
        _size = GUILayout.Toolbar(_size, Sizes);
        if (GUILayout.Button("PNG 위치 열기"))
        {
            EditorUtility.RevealInFinder(_path);
        }
        Rect area = GUILayoutUtility.GetRect(1, 1, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        if (Event.current.type != EventType.Repaint)
        {
            return;
        }
        EditorGUI.DrawRect(area, new Color32(239, 209, 160, 255));
        float longest = Mathf.Max(_frame.width, _frame.height);
        float pixels = _size == 0 ? longest : Pixels[_size];
        float scale = Mathf.Min(pixels / longest / EditorGUIUtility.pixelsPerPoint,
            Mathf.Min(area.width / _frame.width, area.height / _frame.height));
        Vector2 size = new Vector2(_frame.width, _frame.height) * scale;
        GUI.DrawTexture(new Rect(area.center - size * .5f, size), _frame);
    }

    /// <summary>창이 닫히거나 스크립트가 다시 로드되면 임시 텍스처를 해제한다.</summary>
    private void OnDisable() => ReleaseFrame();

    /// <summary>이 창이 소유한 미리보기만 정리한다.</summary>
    private void ReleaseFrame()
    {
        if (_frame != null)
        {
            DestroyImmediate(_frame);
            _frame = null;
        }
    }
}
