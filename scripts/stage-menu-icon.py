#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-only
"""Decode only the installed ChatPlex 6.4.5 spinner for the macOS menu hook."""
import hashlib
from pathlib import Path
import struct
import sys


def stage(resource: Path, output: Path):
    from PIL import Image, ImageSequence

    digest = "00c036fa3de33cad2a4a219a590547ebaba4a87c3c7d8559a4fdfdb7fbb8258b"
    if resource.stat().st_size != 324094 or hashlib.sha256(resource.read_bytes()).hexdigest() != digest:
        raise ValueError("Unrecognized local WebP resource")
    with Image.open(resource) as image:
        if image.format != "WEBP" or image.size != (512, 512) or image.n_frames != 72:
            raise ValueError("Unexpected logo dimensions")
        # Leave space for the SDK's two-pixel gutters in its 2048px atlas.
        data = bytearray()
        for frame in ImageSequence.Iterator(image):
            rgba = frame.convert("RGBA").resize((192, 192), Image.Resampling.LANCZOS)
            data.extend(struct.pack("<H", frame.info["duration"]))
            data.extend(rgba.transpose(Image.Transpose.FLIP_TOP_BOTTOM).tobytes())
    if len(data) != 72 * (2 + 192 * 192 * 4):
        raise ValueError("Unexpected logo frame count")
    with output.open("xb") as f:
        f.write(b"BMI1" + hashlib.sha256(data).digest() + data)
    output.chmod(0o600)


if __name__ == "__main__":
    stage(Path(sys.argv[1]), Path(sys.argv[2]))
