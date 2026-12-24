"""Tests for `wiki_lint.py --refresh`: line anchors must follow the code.

    python3 .agent/scripts/test_wiki_lint.py
"""
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

LINT = Path(__file__).with_name("wiki_lint.py")
CODE = "".join(f"line {n}\n" for n in range(1, 11))


class RefreshMovesAnchors(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory(dir=Path.cwd())
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        (self.root / "wiki").mkdir()
        self.code = self.root / "code.txt"
        self.page = self.root / "wiki" / "page.md"
        self.run_in_root("git", "init", "-q")
        self.code.write_text(CODE)
        sha = self.run_in_root("git", "hash-object", "-w", "code.txt").strip()
        self.page.write_text(f"---\nchecked:\n  code.txt: {sha}\n---\n\nSix to eight (repo: code.txt#L6-L8). One (repo: code.txt#L1).\n")
        self.commit()

    def run_in_root(self, *args):
        return subprocess.run(args, cwd=self.root, capture_output=True, text=True, check=True).stdout

    def commit(self):
        self.run_in_root("git", "add", "-A")
        self.run_in_root("git", "-c", "user.name=t", "-c", "user.email=t@example.invalid", "commit", "-qm", "t")

    def refresh(self, *page):
        return self.run_in_root(sys.executable, str(LINT), "--refresh", *page)

    def test_lines_added_above_move_the_range(self):
        self.code.write_text("new a\nnew b\n" + CODE)
        self.refresh()
        self.assertIn("code.txt#L8-L10)", self.page.read_text())
        self.assertIn("code.txt#L3)", self.page.read_text())

    def test_one_page_refresh_moves_them_too(self):
        self.code.write_text("new a\n" + CODE)
        self.refresh("wiki/page.md")
        self.assertIn("code.txt#L7-L9)", self.page.read_text())

    def test_a_removed_line_inside_the_range_shortens_it_and_asks_for_a_read(self):
        self.code.write_text(CODE.replace("line 7\n", ""))
        out = self.refresh()
        self.assertIn("code.txt#L6-L7)", self.page.read_text())
        self.assertIn("RE-READ", out)

    def test_refreshing_twice_between_commits_does_not_move_twice_or_stop_moving(self):
        self.code.write_text("new a\n" + CODE)
        self.refresh()
        self.refresh()
        self.assertIn("code.txt#L7-L9)", self.page.read_text())
        self.code.write_text("new b\nnew a\n" + CODE)
        self.refresh()
        self.assertIn("code.txt#L8-L10)", self.page.read_text())

    def test_an_anchor_already_fixed_by_hand_is_left_alone(self):
        self.code.write_text("new a\n" + CODE)
        self.page.write_text(self.page.read_text().replace("#L6-L8", "#L7-L9"))
        out = self.refresh()
        self.assertIn("code.txt#L7-L9)", self.page.read_text())
        self.assertIn("edited by hand", out)


if __name__ == "__main__":
    unittest.main()
