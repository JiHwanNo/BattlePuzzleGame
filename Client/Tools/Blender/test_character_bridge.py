"""설치된 Blender로 연결, 원본 보존, 카메라 유무와 출력 파일을 확인한다."""

import json
import os
from pathlib import Path
import shutil
import struct
import subprocess
import tempfile
import unittest


BRIDGE = Path(__file__).with_name("character_bridge.py")


class CharacterBridgeTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        binary = os.environ.get("BLENDER_PATH") or shutil.which("blender")
        if not binary:
            raise RuntimeError("BLENDER_PATH에 Blender 실행 파일 경로를 지정하세요.")
        cls.command = [binary, "--background", "--factory-startup", "--disable-autoexec", "--python-exit-code", "1"]
        work = tempfile.TemporaryDirectory(prefix="Blender 연동 ")
        cls.addClassCleanup(work.cleanup)
        cls.root = Path(work.name)
        cls.source = cls.root / "캐릭터 테스트.blend"
        cls.empty = cls.root / "카메라 없음.blend"
        setup = (
            "import bpy; scene=bpy.context.scene; scene.frame_set(12); "
            "scene.render.resolution_x=1024; scene.render.resolution_y=512; "
            f"bpy.ops.wm.save_as_mainfile(filepath={str(cls.source)!r}); "
            "scene.camera=None; "
            f"bpy.ops.wm.save_as_mainfile(filepath={str(cls.empty)!r})"
        )
        subprocess.run(cls.command + ["--python-expr", setup], check=True, timeout=60, stdout=subprocess.DEVNULL)

    def invoke(self, name, *args, success=True):
        output = self.root / name
        command = self.command + ["--python", str(BRIDGE), "--", "--output", str(output), *args]
        run = subprocess.run(command, capture_output=True, timeout=180)
        self.assertEqual(run.returncode == 0, success, (run.stdout + run.stderr)[-1600:])
        report = output / "report.json"
        if not success:
            self.assertFalse(report.exists())
            self.assertFalse((output / "preview.png").exists())
            return None
        return json.loads(report.read_text(encoding="utf-8"))

    def test_connection(self):
        info = self.invoke("probe")
        self.assertTrue(info["background"])
        self.assertTrue(info["blender"])
        self.assertNotIn("source", info)

    def test_preview_does_not_change_source(self):
        original = self.source.read_bytes()
        info = self.invoke("render", "--blend", str(self.source), "--preview")
        self.assertEqual(info["frame"], 12)
        self.assertEqual(info["source"], self.source.name)
        self.assertEqual(info["meshes"], 1)
        self.assertEqual(info["armatures"], 0)
        self.assertEqual(self.source.read_bytes(), original)
        header = (self.root / "render" / info["preview"]).read_bytes()[:26]
        self.assertEqual(header[:8], b"\x89PNG\r\n\x1a\n")
        self.assertEqual(struct.unpack(">IIBB", header[16:26]), (512, 256, 8, 6))

    def test_missing_camera_allows_inspection_only(self):
        info = self.invoke("inspect", "--blend", str(self.empty))
        self.assertIsNone(info["camera"])
        self.assertNotIn("preview", info)
        self.invoke("no-camera", "--blend", str(self.empty), "--preview", success=False)

    def test_invalid_input(self):
        self.invoke("wrong-extension", "--blend", str(BRIDGE), success=False)
        self.invoke("absent", "--blend", str(self.root / "missing.blend"), success=False)


if __name__ == "__main__":
    unittest.main()
