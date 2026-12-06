import hashlib
import json
import struct
from pathlib import Path

meta = json.loads(Path("update.json").read_text(encoding="utf-8"))
base = Path("prior/PaperOrbit.exe").read_bytes()
assert hashlib.sha256(base).hexdigest() == meta["base"], "Unexpected base release"
exe = bytearray(base[:meta["prefix"]])
struct.pack_into("<Q", exe, meta["pointer"], meta["manifest"])
for edit in meta["edits"]:
    data = bytes.fromhex(edit["hex"])
    exe[edit["at"]:edit["at"] + len(data)] = data
exe.extend(Path("payload.bin").read_bytes())
assert len(exe) == meta["size"] and hashlib.sha256(exe).hexdigest() == meta["result"], "Asset mismatch"
Path("artifacts").mkdir(exist_ok=True)
Path("artifacts/PaperOrbit.exe").write_bytes(exe)
