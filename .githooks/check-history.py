"""Check all newly published commits without printing sensitive content."""
import re
import subprocess
import sys

base, tip = sys.argv[1:]
pattern = re.compile(
    rb"(?i:bearer)\s+[a-zA-Z0-9._~+/-]{12,}|"
    rb"(?i:otp|otpcode)['\x22]?\s*[=:]\s*['\x22]?[0-9]{6}\b|"
    rb"eyJ[a-zA-Z0-9_-]+\.[a-zA-Z0-9_-]+\.[a-zA-Z0-9_-]+|"
    rb"-----BEGIN (?:[A-Z ]+ )?PRIVATE KEY-----|"
    rb"(?:gh[pousr]_|github_pat_)[a-zA-Z0-9_]{20,}|"
    rb"(?i:password|client_?secret|api_?key|secret_?key|secret_?access_?key|access_?token)['\x22]?\s*(?:[=:]\s*['\x22][^'\x22\r\n]{4,}['\x22]|=\s*[a-zA-Z0-9+/_.-]{8,}(?=[ \t]*\r?$))",
    re.MULTILINE
)
if len(sys.argv) == 3 and sys.argv[1] == "--profile":
    if pattern.search(sys.argv[2].encode()):
        sys.exit("Push interrompido: possível segredo no perfil de revisão.")
    sys.exit(0)
commits = subprocess.check_output(["git", "rev-list", f"{base}..{tip}"]).splitlines()
def inspect(blob):
    if not blob.strip(b"0"):
        return
    if subprocess.check_output(["git", "cat-file", "-t", blob]).strip() != b"blob":
        sys.exit("Push interrompido: objeto não verificável.")
    if int(subprocess.check_output(["git", "cat-file", "-s", blob])) > 16 * 1024 * 1024:
        sys.exit("Push interrompido: ficheiro demasiado grande para revisão local.")
    content = subprocess.check_output(["git", "cat-file", "blob", blob])
    if pattern.search(content.replace(b"\0", b"")):
        sys.exit("Push interrompido: possível segredo no histórico.")

for commit in commits:
    if pattern.search(subprocess.check_output(["git", "log", "-1", "--format=%B", commit])):
        sys.exit("Push interrompido: possível segredo na mensagem.")
    changes = subprocess.check_output([
        "git", "diff-tree", "--root", "-m", "-r", "--no-commit-id", "--no-renames",
        "--raw", "--no-abbrev", "-z", commit
    ])
    records = iter(changes.split(b"\0")[:-1])
    for metadata in records:
        path = next(records)
        if pattern.search(path):
            sys.exit("Push interrompido: possível segredo no caminho.")
        name = path.rsplit(b"/", 1)[-1]
        if name == b".env" or (name.startswith(b".env.") and not name.endswith(b".example")):
            sys.exit("Push interrompido: ficheiro de ambiente no histórico.")
        old, new = metadata.split()[2:4]
        # A removed secret is still visible in the review diff. Fail closed before
        # sending it to a reviewer, even for a cleanup of an existing secret.
        inspect(old)
        inspect(new)
