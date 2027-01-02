#!/usr/bin/env python3
"""Tests for check_no_model_names.py. Plain python, no pytest.

    python3 .agent/scripts/test_check_no_model_names.py

Each check has a passing and a failing fixture in a temp repo. Model names
are built from pieces so this file carries no model name literal.
"""

import importlib.util
import sys
import tempfile
from pathlib import Path

HERE = Path(__file__).resolve().parent
spec = importlib.util.spec_from_file_location("check_no_model_names", HERE / "check_no_model_names.py")
checker = importlib.util.module_from_spec(spec)
spec.loader.exec_module(checker)

FAMILY = "son" + "net"
CLAUDE = "cla" + "ude"
GPT = "gp" + "t"
VENDOR = "gem" + "ini"
ORCHESTRATOR_OK = """---
name: orchestrator
model: inherit
---

# Orchestrator

## Available agents

- `test-engineer`: unit tests
"""


def make_repo(files: dict) -> Path:
    root = Path(tempfile.mkdtemp(prefix="nomodel-"))
    for rel, text in files.items():
        path = root / rel
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(text, encoding="utf-8")
    return root


def base_files(**overrides) -> dict:
    files = {
        "AGENTS.md": "# AGENTS\n\nRun the checks. Claude Code is the host.\n",
        ".agent/agents/orchestrator.md": ORCHESTRATOR_OK,
        ".agent/agents/test-engineer.md": "---\nname: test-engineer\nmodel: inherit\n---\n\nTests.\n",
        ".agent/prompts/orchestrator-v2.md": "---\nname: orchestrator\n---\n\nPlan and verify.\n",
        ".agent/rules/rules.md": "Rules only.\n",
    }
    files.update(overrides)
    return files


def hits_for(**overrides) -> list:
    return checker.run(make_repo(base_files(**overrides)))


def test_clean_repo_passes():
    assert hits_for() == [], "clean repo with Claude Code and model: inherit must pass"


def test_agents_md_model_name_fails():
    hits = hits_for(**{"AGENTS.md": f"Use {CLAUDE}-5 for this.\n"})
    assert hits, "versioned family in AGENTS.md must fail"


def test_bare_family_name_fails():
    assert hits_for(**{"AGENTS.md": f"Use {FAMILY} for this.\n"}), "a family name with no version must fail"


def labels_for(text: str) -> str:
    return " ".join(hits_for(**{".agent/rules/rules.md": text + "\n"}))


def test_each_id_pattern_fails_with_its_label():
    assert "model name with version" in labels_for("fa" + "ble 5")
    assert "o-series id" in labels_for("use o" + "1 here")
    assert "o-series id" in labels_for("use o" + "1-preview here")
    assert "gpt model" in labels_for(GPT + "_4")
    assert "vendor model" in labels_for("qw" + "en3")
    assert "vendor model" in labels_for("ll" + "ama-3")


def test_persona_model_name_fails_case_insensitive():
    hits = hits_for(**{".agent/agents/test-engineer.md": f"Pick {CLAUDE.upper()} 5 here.\n"})
    assert hits, "upper-case model family in a persona must fail"


def test_prompt_model_name_fails():
    hits = hits_for(**{".agent/prompts/orchestrator-v2.md": f"Use {GPT}-4 for this.\n"})
    assert hits, "gpt model in a prompt must fail"


def test_rules_vendor_name_fails_and_plain_word_passes():
    assert hits_for(**{".agent/rules/rules.md": f"Route to {VENDOR} now.\n"}), "vendor model in rules must fail"
    assert hits_for(**{".agent/rules/rules.md": "Plain words: fast and cheap.\n"}) == []


def test_model_frontmatter_value_fails():
    text = f"---\nname: test-engineer\nmodel: {FAMILY}\n---\n\nTests.\n"
    hits = hits_for(**{".agent/agents/test-engineer.md": text})
    assert any("model frontmatter" in h or "model name" in h for h in hits), "model: other than inherit must fail"


def test_model_inherit_passes():
    text = "---\nname: test-engineer\nmodel: inherit\n---\n\nTests.\n"
    assert hits_for(**{".agent/agents/test-engineer.md": text}) == []


def test_listed_agent_without_file_fails():
    text = ORCHESTRATOR_OK + "- `ghost-agent`: does not exist\n"
    hits = hits_for(**{".agent/agents/orchestrator.md": text})
    assert any("ghost-agent" in h for h in hits), "listed agent without a file must fail"


def test_missing_available_agents_section_fails():
    text = "---\nname: orchestrator\nmodel: inherit\n---\n\n# Orchestrator\n"
    hits = hits_for(**{".agent/agents/orchestrator.md": text})
    assert any("Available agents" in h for h in hits), "missing section must fail"


def test_agent_name_after_section_is_not_checked():
    text = ORCHESTRATOR_OK + "\n## Other\n\n- `ghost-agent`: outside the section\n"
    assert hits_for(**{".agent/agents/orchestrator.md": text}) == []


def main() -> int:
    tests = [value for name, value in sorted(globals().items()) if name.startswith("test_")]
    for test in tests:
        test()
        print(f"ok {test.__name__}")
    print(f"{len(tests)} tests passed")
    return 0


if __name__ == "__main__":
    sys.exit(main())
