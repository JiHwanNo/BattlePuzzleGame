"""Unity가 지정한 새 작업 폴더에 Blender 검사 결과와 선택한 한 프레임을 기록한다."""

import argparse
import json
from pathlib import Path
import sys

import bpy


def render_preview(scene, folder):
    """씬의 카메라 구도와 종횡비를 유지하고 긴 변을 512픽셀 이하로 제한한다."""
    if scene.camera is None:
        raise ValueError("미리보기에 사용할 활성 카메라가 없습니다.")
    render = scene.render
    scale = min(1.0, 512 / max(render.resolution_x, render.resolution_y))
    render.resolution_x = max(4, round(render.resolution_x * scale))
    render.resolution_y = max(4, round(render.resolution_y * scale))
    render.resolution_percentage = 100
    render.use_compositing = False
    render.use_sequencer = False
    render.use_multiview = False
    render.use_border = False
    render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 8
    render.film_transparent = True
    render.image_settings.file_format = "PNG"
    render.image_settings.color_mode = "RGBA"
    render.image_settings.color_depth = "8"
    render.filepath = str(folder / "preview.png")
    if "FINISHED" not in bpy.ops.render.render(write_still=True):
        raise RuntimeError("미리보기 렌더링에 실패했습니다.")


def main():
    """파일을 지정하지 않으면 API 연결만 확인한다. 원본은 저장하지 않는다."""
    parser = argparse.ArgumentParser()
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--blend", type=Path)
    parser.add_argument("--preview", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1:])
    result = {"blender": bpy.app.version_string, "background": bpy.app.background}
    if args.preview and not args.blend:
        parser.error("미리보기에는 .blend 원본이 필요합니다.")
    if args.blend:
        source = args.blend.resolve(strict=True)
        if source.suffix.lower() != ".blend" or not source.is_file():
            raise ValueError(".blend 파일을 선택하세요.")
        if "FINISHED" not in bpy.ops.wm.open_mainfile(filepath=str(source), load_ui=False, use_scripts=False):
            raise RuntimeError("Blender가 원본을 열지 못했습니다.")
        scene = bpy.context.scene
        result.update(
            source=source.name,
            scene=scene.name,
            frame=scene.frame_current,
            camera=scene.camera.name if scene.camera else None,
            meshes=sum(obj.type == "MESH" for obj in scene.objects),
            armatures=sum(obj.type == "ARMATURE" for obj in scene.objects),
            actions=sorted(action.name for action in bpy.data.actions),
        )

    folder = args.output.resolve()
    folder.mkdir(parents=True, exist_ok=False)
    if args.preview:
        render_preview(scene, folder)
        result["preview"] = "preview.png"
    (folder / "report.json").write_text(json.dumps(result, ensure_ascii=False, indent=2), encoding="utf-8")


if __name__ == "__main__":
    main()
