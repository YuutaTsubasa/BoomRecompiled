"""Exercise the normal build without changing a tracked file or requiring a ROM."""
from pathlib import Path
from tempfile import TemporaryDirectory
import subprocess

ROOT = Path(__file__).resolve().parents[1]


def build(directory, *options):
    return subprocess.run(
        ["dotnet", "build", "-c", "Release", "-m:1", "-p:NuGetAudit=false", *options],
        cwd=directory, capture_output=True, text=True, errors="replace",
    )


def check(parent):
    with TemporaryDirectory(prefix="yts-probe-", dir=parent) as work:
        directory = Path(work)
        (directory / "Probe.csproj").write_text('<Project Sdk="Microsoft.NET.Sdk" />', encoding="utf-8")
        source = directory / "Layout.cs"
        source.write_text("internal static class Layout { internal static int Row(int i) => 190 + i * 150; }",
                          encoding="utf-8")
        result = build(directory)
        if result.returncode == 0 or "YTS0001" not in result.stdout:
            raise RuntimeError(f"{parent.name} did not reject magic numbers\n{result.stdout}{result.stderr}")

        source.write_text("""internal static class Layout
{
    private const int FIRST_ROW = 190, ROW_HEIGHT = 150;
    internal static int Row(int i) => FIRST_ROW + i * ROW_HEIGHT;
}
""", encoding="utf-8")
        output = directory / "bin" / "custom"
        result = build(directory, "--no-restore", "-o", str(output))
        if result.returncode:
            raise RuntimeError(result.stdout + result.stderr)
        if not (output / "Probe.dll").is_file():
            raise RuntimeError("Missing probe assembly")
        if any(output.rglob("Yts.Analyzers.*")):
            raise RuntimeError("Analyzer leaked into runtime output")
        result = build(directory, "--no-restore", "-p:RunAnalyzers=false")
        if result.returncode == 0 or "YTS analysis is required" not in result.stdout:
            raise RuntimeError(f"{parent.name} accepted disabled analysis or failed unexpectedly\n{result.stdout}{result.stderr}")
        print(f"PASS {parent.name} rejects YTS0001 and builds the corrected source")


if __name__ == "__main__":
    for tree in ("src", "tests", "platforms"):
        check(ROOT / tree)
