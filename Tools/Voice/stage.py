"""Rebuild the CPU package or an optional CUDA component using release assets.

Usage: python stage.py <verified-extracted-WH-OP-v1.0> <fresh-app> <new-output>
Pass --accelerator to stage the accelerator folder separately. Models, DLLs and
licenses come from an intact, verified WH-OP build, never the user's profile.
"""
import argparse
import hashlib
from pathlib import Path
from shutil import copyfile

HERE = Path(__file__).resolve().parent
VOICE = Path("WhaleVoicePack")
GPU = VOICE / "Accelerator"


def stage(source, app, target, accelerator=False):
    if target.name != "WH-OP-v1.0" or target.exists():
        raise ValueError("choose a new WH-OP-v1.0 directory")
    if not accelerator and not (app / "WhaleFocus.exe").is_file():
        raise ValueError("missing Windows build")
    manifest = source / GPU / "SHA256SUMS.txt" if accelerator else source / "SHA256SUMS.txt"
    records = {}
    for line in manifest.read_text("utf-8-sig").splitlines():
        digest, path = line.split("  ", 1)
        name = Path(path)
        if (name.is_absolute() or name.drive or name.root or ".." in name.parts
                or name in records):
            raise ValueError("invalid input manifest")
        records[name] = digest
    if accelerator and GPU / "torch/lib/torch_cuda.dll" not in records:
        raise ValueError("missing accelerator")
    if not accelerator and VOICE / "Yu01/yu01.pth" not in records:
        raise ValueError("missing voice package")
    target.mkdir(parents=True)
    for name, digest in records.items():
        if accelerator and not name.is_relative_to(GPU):
            raise ValueError("unexpected accelerator file")
        origin = source / name
        if not origin.resolve().is_relative_to(source.resolve()):
            raise ValueError("unexpected link")
        with origin.open("rb") as f:
            if hashlib.file_digest(f, "sha256").hexdigest() != digest:
                raise ValueError(f"mismatched dependency {name}")
        if not name.is_relative_to(VOICE) and name.as_posix() not in {
            'README.txt', 'CREDITS.txt', '本地朗读说明.txt'
        }:
            origin = app / name
        if name in [VOICE / 'Yu01' / module for module in (
                'reader.py', 'network.py', 'testb.py', 'rmvpe_net.py')]:
            origin = HERE / name.name
        if name.as_posix() in {'本地朗读说明.txt', 'WhaleVoicePack/Notices/Voice.txt'}:
            origin = HERE.parent.parent / 'docs/Voice.txt'
        path = target / name
        path.parent.mkdir(parents=True, exist_ok=True)
        copyfile(origin, path)


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    for field in ('source', 'app', 'target'):
        parser.add_argument(field, type=Path)
    parser.add_argument('--accelerator', action='store_true')
    stage(**vars(parser.parse_args()))
