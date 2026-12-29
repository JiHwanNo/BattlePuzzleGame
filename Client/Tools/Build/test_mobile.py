"""Unity 실행 없이 모바일 출력 검증과 실패 처리를 확인한다."""

from contextlib import redirect_stderr
import io
import os
from pathlib import Path
import plistlib
import subprocess
import tempfile
import unittest
from unittest.mock import patch
import zipfile

import cdn
import mobile


class MobileTests(unittest.TestCase):
    def setUp(self):
        work = tempfile.TemporaryDirectory()
        self.addCleanup(work.cleanup)
        self.root = Path(work.name)

    def test_build_directory_removes_long_package_paths(self):
        with mobile.build_directory() as folder:
            self.assertFalse(str(folder).startswith("\\\\?\\"))
            path = folder / "Project/Library/PackageCache"
            if os.name == "nt":
                path = Path("\\\\?\\" + str(path).replace("\\\\", "UNC\\", 1))
            package = path / ("p" * 120) / ("s" * 120)
            package.mkdir(parents=True)
            (package / "CodeGen.asmdef.meta").touch()
        self.assertFalse(folder.exists())

    def test_usb_sign_only_for_android_app(self):
        self.assertEqual(mobile.parse_args(["Android", "--usb-sign", "release"]).usb_sign, "release")
        for options in (["iOS"], ["Android", "--compile-only"], ["Android", "--pack", "GameData"]):
            with self.assertRaises(SystemExit), redirect_stderr(io.StringIO()):
                mobile.parse_args([*options, "--usb-sign", "release"])

    def test_usb_store_must_be_unique(self):
        folder = self.root / "BattlePuzzleGame_Key/Android"
        folder.mkdir(parents=True)
        (folder / "unrelated.p8").touch()
        with self.assertRaises(ValueError):
            mobile.select_keystore([self.root])
        store = folder / "release.keystore"
        store.touch()
        self.assertEqual(mobile.select_keystore([self.root]), store)
        (folder / "another.JKS").touch()
        with self.assertRaises(ValueError):
            mobile.select_keystore([self.root])

    def test_usb_sign_requires_successful_verification(self):
        android = self.root / "Data/PlaybackEngines/AndroidPlayer"
        for name in ("OpenJDK/bin/java.exe", "SDK/build-tools/36.0.0/lib/apksigner.jar"):
            tool = android / name
            tool.parent.mkdir(parents=True)
            tool.touch()
        apk = self.root / "test.apk"
        apk.write_bytes(b"original")
        apk.with_suffix(".signed.apk").write_bytes(b"unverified")
        with patch.object(mobile.getpass, "getpass", side_effect=["test-password", ""]), \
                patch.object(subprocess, "run", side_effect=[None, subprocess.CalledProcessError(1, "verify")]) as run:
            with self.assertRaises(subprocess.CalledProcessError):
                mobile.sign_apk(apk, self.root / "Unity.exe", self.root / "test.jks", "release")
        self.assertEqual(apk.read_bytes(), b"original")
        sign, verify = run.call_args_list
        self.assertNotIn("test-password", str(sign.args))
        self.assertEqual(sign.kwargs["input"], b"test-password\ntest-password\n")
        self.assertIn("verify", verify.args[0])

    def test_arguments(self):
        for value in ("0", "-3", "2100000001", "1.5"):
            with self.subTest(number=value), redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
                mobile.parse_args(["Android", "--number", value])
        for value in ("", "com..example", "game", "com.2test", "com.example/dir"):
            with self.subTest(app=value), redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
                mobile.parse_args(["iOS", "--app-id", value])

    def test_environment_is_selected_only_in_snapshot(self):
        self.assertEqual(mobile.parse_args(["Android"]).env, "dev")
        with redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
            mobile.parse_args(["Android", "--env", "qa"])
        source = (mobile.ROOT / mobile.SETTINGS).read_text(encoding="utf-8")
        asset = self.root / mobile.SETTINGS
        asset.parent.mkdir(parents=True)
        for index, name in enumerate(mobile.ENVIRONMENTS):
            asset.write_text(source, encoding="utf-8")
            mobile.select_environment(self.root, name)
            self.assertIn(f"\n  _environment: {index}\n  _devUsesCdn: 0\n", asset.read_text(encoding="utf-8"))
        asset.write_text(source, encoding="utf-8")
        mobile.select_environment(self.root, mobile.DEV_CDN)
        self.assertIn("\n  _environment: 0\n  _devUsesCdn: 1\n", asset.read_text(encoding="utf-8"))
        self.assertEqual(mobile.parse_args(["Android", "--env", "dev_cdn"]).env, "dev_cdn")
        asset.write_text("m_Name: ServiceSettings\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "_environment"):
            mobile.select_environment(self.root, "live")
        self.assertEqual((mobile.ROOT / mobile.SETTINGS).read_text(encoding="utf-8"), source)

    def test_dev_snapshot_includes_cdn_only_groups(self):
        for group in mobile.CDN_ONLY_GROUPS:
            name = f"{mobile.SCHEMAS}/{group}_BundledAssetGroupSchema.asset"
            source = (mobile.ROOT / name).read_text(encoding="utf-8")
            self.assertIn("\n  m_IncludeInBuild: 0\n", source)
            asset = self.root / name
            asset.parent.mkdir(parents=True, exist_ok=True)
            asset.write_text(source, encoding="utf-8")
        mobile.include_cdn_groups(self.root)
        for group in mobile.CDN_ONLY_GROUPS:
            asset = self.root / mobile.SCHEMAS / f"{group}_BundledAssetGroupSchema.asset"
            self.assertIn("\n  m_IncludeInBuild: 1\n", asset.read_text(encoding="utf-8"))
            asset.write_text("m_Name: schema\n", encoding="utf-8")
        with self.assertRaisesRegex(ValueError, "m_IncludeInBuild"):
            mobile.include_cdn_groups(self.root)

    def test_cdn_folder_mirrors_bucket_layout(self):
        source = self.root / "out"
        source.mkdir()
        with self.assertRaisesRegex(ValueError, "빌드 결과"):
            cdn.publish(source, "GameData", "Android", ["dev"], self.root / "cdn")
        (source / "build.json").write_text("{}")
        (source / "Android-GameData.zip").write_text("zip")
        stale = self.root / "cdn/dev/Android/GameData/old.bundle"
        stale.parent.mkdir(parents=True)
        stale.touch()
        cdn.publish(source, "GameData", "Android", ["dev", "live"], self.root / "cdn")
        for environment in ("dev", "live"):
            folder = self.root / "cdn" / environment / "Android/GameData"
            self.assertEqual({file.name for file in folder.iterdir()}, {"build.json", "Android-GameData.zip"})
        self.assertFalse((self.root / "cdn/alpha").exists())
        self.assertEqual(cdn.parse_args([]).pack, "GameData")

    def test_source_hash_uses_relative_names_and_content(self):
        first = self.root / "Android"
        second = self.root / "iOS"
        for folder in (first, second):
            folder.mkdir()
            (folder / "example").write_bytes(b"unity")
        original = mobile.source_hash(first)
        self.assertEqual(original, mobile.source_hash(second))
        (second / "example").rename(second / "new")
        self.assertNotEqual(original, mobile.source_hash(second))
        (first / "example").write_bytes(b"changed")
        self.assertNotEqual(original, mobile.source_hash(first))

    def test_pack_requires_safe_group_and_exclusive_mode(self):
        for options in (["--pack", ""], ["--pack", "../outside"], ["--pack", "a/b"],
                        ["--compile-only", "--pack", "BuildIn_Document"]):
            with self.subTest(options=options), redirect_stderr(io.StringIO()), self.assertRaises(SystemExit):
                mobile.parse_args(["Android", *options])

    def test_pack_without_hash_or_bundle_is_rejected(self):
        args = mobile.parse_args(["Android", "--pack", "Content"])
        (self.root / "catalog.bin").write_bytes(b"catalog")
        with self.assertRaises(ValueError):
            mobile.archive_pack(self.root, self.root, args)
        (self.root / "catalog.hash").write_text("hash")
        with self.assertRaises(ValueError):
            mobile.archive_pack(self.root, self.root, args)

    def test_pack_exports_only_one_group_without_native_build(self):
        def build_content(command, **kwargs):
            self.assertEqual(command[command.index("-executeMethod") + 1], "MobileBuild.Pack")
            self.assertEqual(kwargs["env"]["MOBILE_PACK"], "BuildIn_Document")
            target = Path(kwargs["env"]["MOBILE_OUTPUT"])
            for name in ("catalog.bin", "catalog.hash", "stages.bundle", "settings.json"):
                (target / name).write_text("test")

        args = mobile.parse_args(["iOS", "--pack", "BuildIn_Document"])
        with patch.object(mobile, "snapshot"), patch.object(mobile, "find_editor", return_value="Unity") as editor, \
                patch.object(subprocess, "run", side_effect=build_content) as run, patch.object(mobile, "build_ios") as ios:
            mobile.build(args, self.root)
            editor.assert_called_once_with("iOS", True)
            run.assert_called_once()
            ios.assert_not_called()
        with zipfile.ZipFile(self.root / "iOS-BuildIn_Document.zip") as archive:
            self.assertEqual(set(archive.namelist()), {
                f"ContentPacks/iOS/BuildIn_Document/{name}"
                for name in ("catalog.bin", "catalog.hash", "stages.bundle")
            })

    def test_apk_needs_local_content(self):
        apk = self.root / "test.apk"
        with zipfile.ZipFile(apk, "w") as archive:
            for path in ("AndroidManifest.xml", "lib/arm64-v8a/libunity.so", "assets/aa/settings.json",
                         "assets/aa/catalog.bin", "assets/aa/catalog.hash"):
                archive.writestr(path, "test")
        with self.assertRaises(ValueError):
            mobile.verify_apk(apk)
        with zipfile.ZipFile(apk, "a") as archive:
            archive.writestr("assets/aa/Android/local.bundle", "test")
        mobile.verify_apk(apk)

    def test_empty_files_or_missing_catalog_fail(self):
        files = ("settings.json", "catalog.bin", "catalog.hash", "Android/local.bundle")
        for bad in files:
            sizes = dict.fromkeys(files, 10)
            sizes[bad] = 0
            with self.subTest(empty=bad), self.assertRaises(ValueError):
                mobile.verify_content(sizes)
            del sizes[bad]
            with self.subTest(missing=bad), self.assertRaises(ValueError):
                mobile.verify_content(sizes)
        apk = self.root / "empty.apk"
        with zipfile.ZipFile(apk, "w") as archive:
            archive.writestr("AndroidManifest.xml", "")
            archive.writestr("lib/arm64-v8a/libunity.so", "test")
            for path in files:
                archive.writestr(f"assets/aa/{path}", "test")
        with self.assertRaisesRegex(ValueError, "AndroidManifest"):
            mobile.verify_apk(apk)

    def test_nonzero_exit_stops_packaging(self):
        args = mobile.parse_args(["Android", "--number", "12"])
        with patch.object(mobile, "snapshot"), patch.object(mobile, "find_editor", return_value="Unity"), \
                patch.object(subprocess, "run", side_effect=subprocess.CalledProcessError(1, "Unity")) as run, \
                patch.object(mobile, "verify_apk") as verify:
            with self.assertRaises(subprocess.CalledProcessError):
                mobile.build(args, self.root)
            verify.assert_not_called()
            command = run.call_args.args[0]
            self.assertEqual(command[command.index("-buildTarget") + 1], "Android")
            self.assertEqual(run.call_args.kwargs["env"]["MOBILE_BUILD_NUMBER"], "12")

    def test_compile_only_skips_native_build_and_packaging(self):
        def compile_scripts(command, **kwargs):
            self.assertEqual(command[command.index("-executeMethod") + 1], "MobileBuild.Compile")
            target = Path(kwargs["env"]["MOBILE_OUTPUT"])
            target.mkdir(parents=True)
            (target / "Assembly-CSharp.dll").touch()

        for platform in ("Android", "iOS"):
            args = mobile.parse_args([platform, "--compile-only"])
            with self.subTest(platform=platform), patch.object(mobile, "snapshot"), \
                    patch.object(mobile, "find_editor", return_value="Unity") as editor, \
                    patch.object(subprocess, "run", side_effect=compile_scripts) as run, \
                    patch.object(mobile, "build_ios") as ios, patch.object(mobile, "verify_apk") as apk:
                mobile.build(args, self.root)
                editor.assert_called_once_with(platform, True)
                run.assert_called_once()
                ios.assert_not_called()
                apk.assert_not_called()
                self.assertEqual(list(self.root.iterdir()), [])

    def test_compile_requires_player_assembly(self):
        args = mobile.parse_args(["Android", "--compile-only"])
        with patch.object(mobile, "snapshot"), patch.object(mobile, "find_editor", return_value="Unity"), \
                patch.object(subprocess, "run"), self.assertRaisesRegex(ValueError, "컴파일 결과"):
            mobile.build(args, self.root)

    def test_compile_failure_reports_only_unique_locations(self):
        args = mobile.parse_args(["iOS", "--compile-only"])
        line = "Assets/Game.cs(12,8): error CS0103: unknown name\n"
        (self.root / "unity.log").write_text("irrelevant\n" + line * 2, encoding="utf-8")
        messages = io.StringIO()
        with patch.object(mobile, "snapshot"), patch.object(mobile, "find_editor", return_value="Unity"), \
                patch.object(subprocess, "run", side_effect=subprocess.CalledProcessError(1, "Unity")), \
                redirect_stderr(messages), self.assertRaises(subprocess.CalledProcessError):
            mobile.build(args, self.root)
        self.assertEqual(messages.getvalue(), "Assets/Game.cs(12,8): error CS0103\n")

    def test_ios_requires_correct_app_before_archiving(self):
        args = mobile.parse_args(["iOS", "--number", "34"])
        export = self.root / "Xcode"
        project = export / "Unity-iPhone.xcodeproj"
        project.mkdir(parents=True)
        (project / "project.pbxproj").touch()
        (export / "Burst_DoNotShip").mkdir()
        app = self.root / "DerivedData/Build/Products/Release-iphoneos/Game.app"
        assets = app / "Data/Raw/aa"
        assets.mkdir(parents=True)
        for name in ("settings.json", "catalog.bin", "catalog.hash", "local.bundle"):
            (assets / name).write_bytes(b"test")
        (app / "Game").write_bytes(b"test")
        info = {"CFBundleIdentifier": args.app_id, "CFBundleExecutable": "Game", "CFBundleVersion": "33"}
        (app / "Info.plist").write_bytes(plistlib.dumps(info))
        def fake_build(command, **kwargs):
            if command[0] == "ditto":
                with zipfile.ZipFile(command[-1], "w") as archive:
                    archive.writestr("file", "test")

        with patch.object(subprocess, "run", side_effect=fake_build) as run:
            with self.assertRaises(ValueError):
                mobile.build_ios(export, self.root, args)
            self.assertEqual(run.call_count, 1)
            self.assertIn("CODE_SIGNING_ALLOWED=NO", run.call_args.args[0])
            info["CFBundleVersion"] = "34"
            (app / "Info.plist").write_bytes(plistlib.dumps(info))
            mobile.build_ios(export, self.root, args)
            self.assertFalse((export / "Burst_DoNotShip").exists())
            self.assertEqual([c.args[0][0] for c in run.call_args_list], ["xcodebuild", "xcodebuild", "ditto", "ditto"])


if __name__ == "__main__":
    unittest.main()
