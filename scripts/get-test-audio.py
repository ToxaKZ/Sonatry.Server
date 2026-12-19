"""Download public human speech fixtures. No recordings or model weights enter Git."""
import argparse
import csv
import hashlib
import json
from pathlib import Path
import subprocess
import tarfile
import urllib.request

parser = argparse.ArgumentParser()
parser.add_argument("directory", type=Path)
args = parser.parse_args()
args.directory.mkdir(parents=True, exist_ok=True)

def download(url, target):
    if not target.exists():
        with urllib.request.urlopen(url, timeout=60) as response, target.open("wb") as output:
            while block := response.read(1024 * 1024):
                output.write(block)

jfk_url = "https://raw.githubusercontent.com/ggml-org/whisper.cpp/master/samples/jfk.wav"
download(jfk_url, args.directory / "jfk.wav")
base = "https://huggingface.co/datasets/google/fleurs/resolve/main/data/ru_ru/"
download(base + "test.tsv", args.directory / "fleurs-ru-test.tsv")
member_name = "test/10000611681338527501.wav"
original = args.directory / "ru-fleurs.wav"
if not original.exists():
    with urllib.request.urlopen(base + "audio/test.tar.gz", timeout=60) as response:
        with tarfile.open(fileobj=response, mode="r|gz") as archive:
            for member in archive:
                if member.name == member_name:
                    if not member.isfile() or member.size > 5_000_000:
                        raise ValueError("Unexpected fixture size/type")
                    original.write_bytes(archive.extractfile(member).read())
                    break
            else:
                raise ValueError("Russian fixture not found")
expected_sha = "08d7f2cd51bb0de6d00655368d9926888930a8a2482ee48153c1b099dcc2a7e4"
if hashlib.sha256(original.read_bytes()).hexdigest() != expected_sha:
    raise ValueError("Russian fixture checksum changed")
subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", str(original), "-ar", "16000", "-ac", "1",
                "-c:a", "pcm_s16le", str(args.directory / "ru.wav")], check=True)
rows = csv.reader((args.directory / "fleurs-ru-test.tsv").read_text().splitlines(), delimiter="\t")
row = next(row for row in rows if member_name.split("/")[-1] in row)
manifest = {
    "english": {"url": jfk_url, "license": "whisper.cpp MIT sample / US presidential speech"},
    "russian": {"url": base + "audio/test.tar.gz", "member": member_name,
                "source": "Google FLEURS, ru_ru/test, id 1819", "license": "CC BY 4.0",
                "transcript": row[2], "sha256_original": expected_sha},
}
(args.directory / "manifest.json").write_text(json.dumps(manifest, ensure_ascii=False, indent=2))
print(args.directory.resolve())
