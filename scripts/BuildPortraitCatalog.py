"""Build the bundled fingerprint catalog from an installed 可能是麦的 mod (Python 3 + Pillow).

Usage: python scripts/BuildPortraitCatalog.py <path-to-mod-folder>
Only hashes and relative asset paths are written. No artwork is copied.
"""

import argparse
import base64
import hashlib
from io import BytesIO
from pathlib import Path, PurePosixPath, PureWindowsPath
from xml.etree import ElementTree

from PIL import Image


MOD_ID = "PortraitRetextureEdgeFix"
DEFAULT_OUTPUT = Path(__file__).resolve().parents[1] / "src/Infrastructure/PortraitCatalog.tsv"


def to_linear_byte(value):
    srgb = value / 255
    linear = srgb / 12.92 if srgb <= 0.04045 else ((srgb + 0.055) / 1.055) ** 2.4
    return round(linear * 255)


LINEAR_RGBA = [to_linear_byte(value) for value in range(256)] * 3 + list(range(256))


def listed_paths(root, filename, path_column):
    """Read the two layouts: key/file/flags and speaker/line/file/flags."""
    paths = set()
    for number, line in enumerate((root / filename).read_text("utf-8-sig").splitlines(), 1):
        line = line.strip()
        if not line or line.startswith(("#", "!")):
            continue
        fields = [field.strip() for field in line.split("\t")]
        if len(fields) <= path_column or not fields[path_column]:
            raise ValueError(f"{filename}:{number}: expected a PNG path")
        raw = fields[path_column].replace("\\", "/")
        path = PurePosixPath(raw)
        if PureWindowsPath(raw).drive or path.is_absolute() or ".." in path.parts:
            raise ValueError(f"{filename}:{number}: unsafe relative path {raw!r}")
        flags = {flag.strip().casefold() for field in fields[path_column + 1:] for flag in field.split(",")}
        key = path.as_posix().casefold()
        if not flags.intersection({"ui", "scene"}) and key.startswith(("art/base/", "art/faces/")):
            if path.suffix.casefold() != ".png":
                raise ValueError(f"{filename}:{number}: unsupported portrait format {raw!r}")
            paths.add(key)
    return paths


def rows_for_png(data, relative):
    file_hash = hashlib.sha256(data).hexdigest()
    with Image.open(BytesIO(data)) as png:
        if png.format != "PNG":
            raise ValueError(f"{relative} is not a PNG")
        # Unity ReadPixels/GetPixels32 starts at the bottom left.
        rgba = png.convert("RGBA").transpose(Image.Transpose.FLIP_TOP_BOTTOM)
    raw_hash = hashlib.sha256(rgba.tobytes()).digest()
    # A linear render target can decode sRGB before writing RGBA8. Both candidates
    # still require an exact match of the entire frame, including the alpha channel.
    linear_hash = hashlib.sha256(rgba.point(LINEAR_RGBA).tobytes()).digest()
    for digest in dict.fromkeys((raw_hash, linear_hash)):
        signature = f"{rgba.width}x{rgba.height}:{base64.b64encode(digest).decode('ascii')}"
        yield "\t".join((MOD_ID, signature, relative, file_hash))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mod_folder", type=Path)
    parser.add_argument("--output", type=Path, default=DEFAULT_OUTPUT)
    args = parser.parse_args()
    root = args.mod_folder.resolve(strict=True)
    if ElementTree.parse(root / "manifest.xml").findtext("ID") != MOD_ID:
        parser.error(f"expected the {MOD_ID} mod folder")
    ordinary = listed_paths(root, "retexture.tsv", 1)
    faces = listed_paths(root, "faces.tsv", 2)
    required = ordinary | faces
    files = {}
    # Use the real on-disk spelling for ModHelper.ReadModFileBytes.
    for file in root.rglob("*"):
        relative = file.relative_to(root).as_posix()
        key = relative.casefold()
        if key not in required:
            continue
        if key in files or not file.resolve(strict=True).is_relative_to(root) or not file.is_file():
            raise ValueError(f"ambiguous or invalid portrait path: {relative}")
        files[key] = file
    missing = required - files.keys()
    if missing:
        raise ValueError(f"missing referenced portraits: {', '.join(sorted(missing))}")
    if not ordinary or not faces:
        raise ValueError("no standard portraits or no dialogue portraits in the supplied mod")
    rows = []
    for key in sorted(files):
        file = files[key]
        rows.extend(rows_for_png(file.read_bytes(), file.relative_to(root).as_posix()))
    args.output.write_bytes(("\n".join(rows) + "\n").encode("utf-8"))
    print(f"{len(ordinary)} standard paths, {len(faces)} dialogue paths, "
          f"{len(files)} unique PNGs, {len(rows)} catalog rows.")


if __name__ == "__main__":
    main()
