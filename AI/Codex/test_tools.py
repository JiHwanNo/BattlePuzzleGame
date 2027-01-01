"""탐색·본문 경계·진단 요약의 회귀 테스트."""
import io
import os
import subprocess
import sys
import unittest
from contextlib import redirect_stdout
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

import context
import measure
import methods
import verify_docs
import unity_log

HERE = Path(__file__).resolve().parent


def run_tool(name, *args):
    return subprocess.run([sys.executable, "-B", str(HERE / name), *args],
                          capture_output=True, encoding="utf-8", cwd=HERE)


class ContextTests(unittest.TestCase):
    def test_batch_queries(self):
        result = run_tool("context.py", "loading", "GET /user/session", "--direct")
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn("LoadingScreen.cs", result.stdout)
        self.assertIn("SessionCheck.Request()", result.stdout)
        self.assertNotIn("연관 후보", result.stdout)
        partial = run_tool("context.py", "없는 탐색 문구", "loading")
        self.assertNotEqual(partial.returncode, 0)
        self.assertIn("LoadingScreen.cs", partial.stdout)
        self.assertIn("없는 탐색 문구", partial.stderr)

    def test_feature_routes(self):
        for query, expected in (
            ("inventory", ("LOBBY-TABS.md:", "UI.md:", "FilterOwnedCards")),
            ("swap", ("INGAME.md:", "ProcessSwapInput", "퍼즐 조작과 득점")),
            ("loading", ("GAME-FLOW.md:", "LoadingScreen.cs")),
            ("ExecuteBatchMovement", ("PuzzleBoardView.cs", "INGAME.md:")),
        ):
            with self.subTest(query=query):
                result = run_tool("context.py", query)
                self.assertEqual(result.returncode, 0, result.stderr)
                for value in expected:
                    self.assertIn(value, result.stdout)

    def test_server_routes(self):
        for query in ("identity", "/user/identity", "GET /user/identity", "서버 계정 확인", "유저 정보"):
            with self.subTest(query=query):
                result = run_tool("context.py", query, "--direct")
                self.assertEqual(result.returncode, 0, result.stderr)
                for expected in ("Server/README.md", "GAME-FLOW.md:", "IMPLEMENTATION.md:",
                                 "GET /user/identity", "IdentityLayer.cs", "UserDataManager.cs", "Main.cs"):
                    self.assertIn(expected, result.stdout)
                self.assertLessEqual(len(result.stdout.encode()), 4096)
        for query in ("server", "서버"):
            self.assertIn("Server/README.md", run_tool("context.py", query).stdout)

    def test_local_api_coverage(self):
        for route in ("GET /health", "GET /user/identity"):
            result = run_tool("context.py", route, "--direct")
            self.assertIn("Server/Program.cs", result.stdout)
        for path in ("guest", "refresh", "start", "poll", "cancel", "logout", "delete"):
            with self.subTest(path=path):
                route = f"POST /auth/{path}"
                result = run_tool("context.py", route, "--direct")
                self.assertEqual(result.returncode, 0, result.stderr)
                self.assertIn(route, result.stdout)
                self.assertIn("GameSession.", result.stdout)
                self.assertIn("Server/SocialLogin.cs", result.stdout)
                self.assertNotIn("클라이언트 규격만 있음", result.stdout)
        for obsolete in ("POST /auth/login", "POST /auth/link"):
            self.assertNotIn(obsolete, dict(context.local_routes()))
            self.assertNotIn(obsolete, {f"{verb} /{path}" for _, verb, path, _, _ in context.api_routes()})

    def test_client_only_route(self):
        # 클라이언트가 먼저 추가한 경로에는 실제 서버 구현을 표시하지 않는다.
        args = SimpleNamespace(direct=True, related=False, limit=5, budget=4096)
        with patch.object(context, "local_routes", return_value=[]):
            result = context.lookup("post /auth/guest", [], args)
        self.assertIn("클라이언트 규격만 있음", result)
        self.assertNotIn("Server/SocialLogin.cs", result)

    def test_session_and_preview(self):
        for query in ("GET /user/session", "정기 접속 확인", "SessionCheck.Request"):
            result = run_tool("context.py", query, "--direct")
            for expected in ("IdentityLayer.cs", "SessionCheck.Request()", "Server/AccountStore.cs",
                             "GAME-FLOW.md:", "GET /user/session"):
                self.assertIn(expected, result.stdout)
        for route in ("GET /user/replays?match=1", "GET /user/replays?match=1&preview=1"):
            result = run_tool("context.py", route)
            self.assertIn("Server/AccountStore.cs", result.stdout)
            self.assertNotIn("클라이언트 규격만 있음", result.stdout)

    def test_detail_specs(self):
        for query, name in (("강등 보호", "LEAGUE-RATING.md"), ("공식전 상대 선정", "LEAGUE-SEASON.md")):
            self.assertIn(name + ":", run_tool("context.py", query).stdout)

    def test_api_table_matches_client(self):
        routes = list(context.api_routes())
        self.assertTrue(routes)
        for _, verb, path, call, filename in routes:
            with self.subTest(path=path):
                source = methods.source_path(filename).read_text(encoding="utf-8-sig")
                self.assertIn('"' + path + '"', source)
                methods.selected_methods(source.splitlines(), [call.removesuffix("()")])
                result = run_tool("context.py", f"{verb} /{path}")
                self.assertIn(filename, result.stdout)
                self.assertIn(call, result.stdout)

    def test_limit_and_no_matches(self):
        result = run_tool("context.py", "로비", "--limit", "1")
        self.assertIn("건 더 있음", result.stdout)
        self.assertNotEqual(run_tool("context.py", "missing_symbol_xyz").returncode, 0)
        result = run_tool("context.py", "ExecuteBatchMovement", "--related")
        self.assertIn("MAP.md:", result.stdout)


    def test_related_and_fallback(self):
        tags = run_tool("context.py", "태그")
        for symbol in ("FilterOwnedCards", "FillTags", "SelectTag"):
            self.assertIn(symbol, tags.stdout)
        self.assertIn("STAGE_MAP_TOOL.md", run_tool("context.py", "StageMapValidator").stdout)
        self.assertIn("재검색", run_tool("context.py", "ApplyInventoryFilter").stdout)

    def test_compact_mapping(self):
        result = run_tool("context.py", "HasUnresolvableCascade")
        self.assertIn("HasUnresolvableCascade", result.stdout)
        self.assertIn("ThreeMatchPuzzleBoard.cs", result.stdout)
        self.assertNotIn("FindMatches", result.stdout)
        full = run_tool("context.py", "HasUnresolvableCascade", "--budget", "0")
        self.assertIn("FindMatches", full.stdout)
        self.assertIn("MatchTargetsExpanding", full.stdout)

    def test_terminal_encoding(self):
        command = [sys.executable, "-B", str(HERE / "context.py"), "OnClickLoad"]
        outputs = [subprocess.check_output(command, env=dict(os.environ, PYTHONIOENCODING=codec))
                   for codec in ("utf-8", "cp949")]
        self.assertEqual(outputs[0], outputs[1])
        self.assertIn("기술 문서", outputs[1].decode("utf-8"))
        self.assertNotIn(b"\r\n", outputs[1])

    def test_adjust_output(self):
        small = run_tool("context.py", "로비", "--limit", "100")
        full = run_tool("context.py", "로비", "--limit", "100", "--budget", "0")
        self.assertIn("출력 축소", small.stdout)
        self.assertIn("직접 일치", small.stdout)
        self.assertLessEqual(len(small.stdout.encode()), 4096)
        self.assertGreater(len(full.stdout), len(small.stdout))


class MethodTests(unittest.TestCase):
    def test_qualified_method(self):
        session = run_tool("methods.py", "IdentityLayer.cs", "SessionCheck.Request")
        self.assertIn('"user/session"', session.stdout)
        self.assertNotIn('"user/identity"', session.stdout)
        account = run_tool("methods.py", "IdentityLayer.cs", "IdentityLayer.Request")
        self.assertNotIn('"user/session"', account.stdout)
        self.assertIn('Endpoint', account.stdout)
        self.assertNotEqual(run_tool("methods.py", "IdentityLayer.cs", "Missing.Request").returncode, 0)

    def test_repository_and_unity_paths(self):
        unity = "Assets/02_Scripts/UI/UIButton.cs"
        expected = context.ROOT / "Client" / unity
        for argument in ("Client/" + unity, unity, "UI/UIButton.cs"):
            self.assertEqual(methods.source_path(argument), expected)

    def test_method_and_overloads(self):
        lines = """private int Read(int x) => x;
private int Read(
    int x, int y)
{
    if (x > 0)
    {
        return y;
    }
    return x;
}
private int _value = Read(1);""".splitlines()
        hits = list(methods.declarations(lines))
        self.assertEqual([name for _, name, _ in hits], ["Read", "Read"])
        self.assertEqual([methods.end_line(lines, i, indent) for i, _, indent in hits], [1, 10])

    def test_generic_field_is_not_method(self):
        lines = ["/// 목록", "private readonly List<int> _ids = new List<int>();",
                 "public T Read<T>(int index) => default;"]
        self.assertEqual(list(methods.declarations(lines)), [(2, "Read", "")])

    def test_tuple_return_types(self):
        lines = ["internal Queue<(int Cell, CombatHit Hit, bool Extra)> TrackHits()",
                 "private static (EnemyKind First, EnemyKind Boss)[] ReadCrews(XElement pirates)",
                 "public Sample(int a) : base(a)",
                 "private (int, int) _pair = Read(1);",
                 "private readonly (EnemyKind First, EnemyKind Boss)[] _crews;"]
        self.assertEqual([name for _, name, _ in methods.declarations(lines)], ["TrackHits", "ReadCrews", "Sample"])

    def test_filter_and_body(self):
        file = "LobbyNavigation.Inventory.cs"
        result = run_tool("methods.py", file, "--filter", "tag")
        self.assertIn("SelectTag", result.stdout)
        self.assertNotIn("FilterOwnedCards", result.stdout)
        result = run_tool("methods.py", file, "SelectTag")
        self.assertIn("_selectedTags.Remove", result.stdout)
        self.assertNotIn("private void ApplyInventoryFilter", result.stdout)
        self.assertNotEqual(run_tool("methods.py", file, "MissingMethod").returncode, 0)

    def test_invalid_path_and_ambiguous_body(self):
        for argument in ("../outside.cs", "docs/UI.md", "/tmp/Example.cs"):
            with self.assertRaises(ValueError):
                methods.source_path(argument)
        with self.assertRaises(ValueError):
            methods.end_line(["public void Broken()", "{"], 0, "")


class LogTests(unittest.TestCase):
    def summary(self, data, context=0):
        out = io.StringIO()
        with redirect_stdout(out):
            unity_log.summarize(io.StringIO(data), 1, context)
        return out.getvalue()

    def test_diagnostics(self):
        data = """12:30:00 Assets/X.cs(1,2): warning CS0001: example
12:30:01 Assets/X.cs(1,2): warning CS0001: example
Assets/X.cs(5,6): error CS0002: example
  at Example.Run()
NullReferenceException: example
"""
        result = self.summary(data, 1)
        self.assertIn("경고 2행 / 1종", result)
        self.assertIn("오류 2행 / 2종", result)
        self.assertIn("L3 ×1", result)
        self.assertIn("L4   at Example.Run()", result)
        self.assertIn("1종 더 있음", result)

    def test_unity_failures(self):
        data = """[StageInjection] 스테이지 JSON 로드 실패: example
UnityEngine.Debug:LogError (object)
Aborting batchmode due to failure:
Test Run Failed.
"""
        self.assertIn("오류 3행 / 3종", self.summary(data))
        for text in ("Build failed with errors.", "Crash!!!", "Failed to load scene",
                     "Error building Player because scripts had compiler errors"):
            self.assertIn("오류 1행", self.summary(text))
        self.assertIn("문제 발생", self.summary("문제 발생\nUnityEngine.Debug:LogError (object)"))
        self.assertIn("경고 1행", self.summary("UnityEngine.Debug:LogWarning (object)"))
        self.assertIn("오류 0행", self.summary("오류: 0\nTests failed: 0"))

    def test_explicit_unity_severity(self):
        message = "[ReplayStorage] 이전 기록 조회 실패: demo"
        for prefix in ("", "UnityEngine.StackTraceUtility:ExtractStackTrace ()\n"):
            result = self.summary(f"{message}\n{prefix}UnityEngine.Debug:LogWarning (object)")
            self.assertIn("오류 0행", result)
            self.assertIn("경고 1행", result)
            self.assertIn(f"L1 ×1 {message}", result)
            result = self.summary(f"{message}\n{prefix}UnityEngine.Debug:LogError (object)")
            self.assertIn("오류 1행", result)
            self.assertIn(f"L1 ×1 {message}", result)
        self.assertIn("오류 0행", self.summary("warning: 조회 실패: demo\n실패: 0건"))

    def test_results_and_incomplete_log(self):
        self.assertIn("오류 0행", self.summary("Test Count: 1, Errors: 0, Failed: 0"))
        self.assertIn("오류 1행", self.summary("Test Count: 1, Failed: 1"))
        self.assertNotIn("결과 원문", self.summary("Starting build"))
        self.assertIn("생략", self.summary("[Error] password field unavailable"))


class AuditTests(unittest.TestCase):
    def assert_project_link(self, name, expected):
        """Windows의 core.symlinks=false에서는 체크아웃된 경로와 Git 링크 원본을 모두 검사한다."""
        link = context.ROOT / name
        target = (link.parent / expected).resolve(strict=True)
        if link.is_symlink():
            self.assertEqual(Path(os.readlink(link)).as_posix(), expected)
            self.assertTrue(link.samefile(target))
            return
        self.assertEqual(os.name, "nt")
        config = subprocess.check_output(["git", "config", "--bool", "core.symlinks"], cwd=context.ROOT)
        self.assertEqual(config.strip(), b"false")
        entry = subprocess.check_output(["git", "ls-files", "--stage", "--", name], cwd=context.ROOT)
        self.assertTrue(entry.startswith(b"120000 "), entry)
        original = subprocess.check_output(["git", "show", ":" + name], cwd=context.ROOT)
        self.assertEqual(original, expected.encode())
        self.assertEqual(link.read_bytes(), original)

    def test_ai_document_links(self):
        for name in ("AGENTS.md", "CLAUDE.md"):
            self.assert_project_link(name, "AI/" + name)
        entries = [(context.ROOT / name).resolve() for name in measure.ENTRY]
        self.assertEqual(entries.count(context.ROOT / "AI/AGENTS.md"), 1)

    def test_project_skill_links(self):
        skills = context.ROOT / "AI/Skills"
        self.assert_project_link(".agents/skills", "../AI/Skills")
        self.assertTrue(any(skills.glob("*/SKILL.md")))

    def test_workspace_documents(self):
        documents = {p.relative_to(context.ROOT).as_posix() for p in verify_docs.documents()}
        for name in ("README.md", "AI/AGENTS.md", "AI/Agents/AGENT_TEAM.md",
                     "Client/docs/MAP.md", "Client/Assets/06_Markdown/MAP.md", "Server/README.md",
                     "AdminTool/README.md", "AdminTool/ROADMAP.md", "Design/BattleLeague/README.md", "Design/BattleLeague/gameplay-references.md",
                     "Design/BattleLeague/score-attack-references.md"):
            self.assertIn(name, documents)

    def test_all_sources_mapped(self):
        sources = verify_docs.mapped_sources()
        for name in ("AdminAccounts.cs", "AdminHost.cs"):
            self.assertIn(context.ROOT / "AdminTool" / name, sources)
        self.assertEqual(list(verify_docs.check_mapping(context.mapping_rows(), sources)), [])

    def test_server_symbols(self):
        for symbol, name in (("FindOpponent", "LocalBattleMatches"), ("IndexRecordsAsync", "HistoryArchive")):
            result = run_tool("context.py", symbol, "--direct")
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertIn("Server/README.md:", result.stdout)
            self.assertIn(f"Server/{name}.cs", result.stdout)
        row = "| 시즌 | [리그](BattleLeague.cs) | `MissingMethod` |"
        issues = verify_docs.check_mapping([("Server/README.md:1", row, set())], verify_docs.mapped_sources())
        self.assertIn("MissingMethod", next(issues))

    def test_missing_source_and_method(self):
        path = methods.SCRIPTS / "UI/UIButton.cs"
        row = "| 예시 | [버튼](../Assets/02_Scripts/UI/UIButton.cs) | `Removed` |"
        symbols = verify_docs.symbols(["public void Other() => Removed();"])
        issues = list(verify_docs.check_mapping([("UI.md:1", row, set())], {path: symbols}))
        self.assertIn("Removed", issues[0])
        self.assertIn("매핑 누락", next(verify_docs.check_mapping([], {path: symbols})))

    def test_links_and_anchor(self):
        path = context.DOCS / "UI.md"
        lines = ["## 한글 제목", "[정상](#한글-제목)", "[오류](#없는-절)",
                 "[삭제](MissingFile.md)", "```", "[무시](MissingFile.md)", "```"]
        problems = list(verify_docs.check_links(path, lines, {path: verify_docs.anchors(lines)}))
        self.assertEqual(len(problems), 2)

    def test_measure_growth(self):
        row = dict(selected=50, full=100, context=20, docs=20, methods=10)
        self.assertFalse(measure.diagnose(row, row, 10))
        self.assertIn("--direct", measure.diagnose(dict(row, context=23), row, 10))
        self.assertIn("절감 없음", measure.diagnose(dict(row, selected=110), row, 10))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", newline="\n")
    sys.stderr.reconfigure(encoding="utf-8", newline="\n")
    unittest.main()
