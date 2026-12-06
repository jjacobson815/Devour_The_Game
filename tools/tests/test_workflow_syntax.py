import ast
import pathlib
import sys


def main() -> int:
    repo_root = pathlib.Path(__file__).resolve().parents[2]
    wf_path = repo_root / "tools" / "workflows" / "audit_accretion_invariants.py"
    if not wf_path.exists():
        print(f"MISSING: {wf_path}", file=sys.stderr)
        return 1

    src = wf_path.read_text(encoding="utf-8")
    if "SimClient.cs" in src:
        print("FORBIDDEN: Workflow references non-existent SimClient.cs", file=sys.stderr)
        return 1
    if "godot.exe" in src:
        print("FORBIDDEN: Workflow must use godot_console.exe, not GUI godot.exe", file=sys.stderr)
        return 1
    if "godot_console.exe" not in src:
        print("MISSING: Workflow must reference godot_console.exe for Gate 4", file=sys.stderr)
        return 1
    if "dirty_tracked" not in src:
        print("MISSING: Workflow must guard against dirty_tracked before workspace='branch'", file=sys.stderr)
        return 1

    # Wrap top-level await script in async def so ast.parse validates Python 3.8+ syntax
    indented = "\n".join("    " + line for line in src.splitlines())
    tree = ast.parse(f"async def __workflow__():\n{indented}\n", filename=str(wf_path))

    phases = []
    agent_calls = 0
    for node in ast.walk(tree):
        if isinstance(node, ast.Call) and isinstance(node.func, ast.Name):
            if node.func.id == "phase" and node.args and isinstance(node.args[0], ast.Constant):
                phases.append(node.args[0].value)
            elif node.func.id == "agent":
                agent_calls += 1
                has_schema = any(kw.arg == "schema" for kw in node.keywords) or len(node.args) >= 2
                if not has_schema:
                    print(f"ERROR: agent() call at line {node.lineno - 1} missing schema=", file=sys.stderr)
                    return 1

    expected_phases = {"Discover", "Parallel Audit", "Isolated Worktree Fixes", "Final Gate"}
    if not expected_phases.issubset(set(phases)):
        print(f"MISSING PHASES: expected {expected_phases}, got {phases}", file=sys.stderr)
        return 1
    if agent_calls < 4:
        print(f"Expected >= 4 agent() calls, found {agent_calls}", file=sys.stderr)
        return 1

    print(f"WORKFLOW OK (phases={len(phases)}, agent_calls={agent_calls})")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
