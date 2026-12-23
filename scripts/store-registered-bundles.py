# SPDX-License-Identifier: AGPL-3.0-only
"""Copy registered bundles into a closed Beat Saber application and update the index."""
import argparse
import json
from pathlib import Path
import shutil
import tempfile

from bsmac_converter.index import derivative_row, publish_rows, read_index, sha256
from bsmac_converter.mesh_inputs import checked_digest
from bsmac_converter.mod_installer import require_closed, sign


def geometry_receipt(source, row):
    """Keep the bridge's relative layout and its checked mesh data together."""
    if source.name != 'asset.bundle' or source.parent.name != 'Converted':
        return None
    receipt = source.parent.parent / 'receipt.json'
    if receipt.is_symlink() or not receipt.is_file() or receipt.stat().st_size > 16384:
        raise ValueError('Unsafe or missing conversion receipt')
    data = receipt.read_bytes()
    info = json.loads(data)
    if not info.get('geometryProfiles') and not (source.parent / 'geometry.bin').exists():
        return None
    if (info.get('schemaVersion') != 3 or info.get('compatibility') != 'translated'
            or info.get('sourceSha256') != row[0] or info.get('outputSha256') != row[3]
            or not info.get('geometryProfiles') or not info.get('linkedMetalPipelines', 0) > 0):
        raise ValueError('Invalid geometry receipt')
    checked_digest(source.parent, info.get('geometryInputSha256'))
    return data


def store_geometry(destination, source, row, receipt):
    folder = destination / row[3]
    target = folder / 'Converted' / 'asset.bundle'
    if folder.is_symlink() or target.parent.is_symlink() or target.is_symlink():
        raise ValueError('Unexpected symlink at geometry destination')
    if not folder.exists():
        with tempfile.TemporaryDirectory(dir=destination) as tmp:
            stage = Path(tmp) / 'entry'
            bundle = stage / 'Converted' / 'asset.bundle'
            bundle.parent.mkdir(parents=True)
            (stage / 'receipt.json').write_bytes(receipt)
            shutil.copyfile(source, bundle)
            shutil.copyfile(source.parent / 'geometry.bin', bundle.parent / 'geometry.bin')
            if geometry_receipt(bundle, row) != receipt or sha256(bundle) != row[3]:
                raise ValueError('Copied geometry failed validation')
            stage.rename(folder)
    if geometry_receipt(target, row) != receipt:
        raise ValueError('Stored geometry failed validation')
    return target

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('app', type=Path)
parser.add_argument('index', type=Path)
args = parser.parse_args()
require_closed()
app, index = args.app.resolve(strict=True), args.index.resolve(strict=True)
resources = (app / 'Contents/Resources').resolve(strict=True)
destination = resources / 'MetalAssets' / index.stem
if not destination.resolve().is_relative_to(resources):
    parser.error('Bundle destination escapes Resources')
rows = read_index(index)
if not rows:
    parser.error('Empty bundle index')
destination.mkdir(parents=True, exist_ok=True)
updates = []
for key, row in rows.items():
    source = Path(row[4])
    if derivative_row(key, source) != row:
        raise ValueError('Existing derivative does not match index: ' + source.name)
    receipt = geometry_receipt(source, row)
    target = (store_geometry(destination, source, row, receipt) if receipt
              else destination / (row[3] + '.bundle'))
    if target.is_symlink():
        raise ValueError('Unexpected symlink at bundle destination')
    if not receipt and not target.exists():
        with tempfile.NamedTemporaryFile(dir=destination, delete=False) as temp:
            try:
                with source.open('rb') as stream:
                    shutil.copyfileobj(stream, temp)
                temp.flush()
                if sha256(temp.name) != row[3]:
                    raise ValueError('Copied bundle failed verification')
                Path(temp.name).replace(target)
            finally:
                Path(temp.name).unlink(missing_ok=True)
    checked = derivative_row(key, target)
    if checked[:4] != row[:4]:
        raise ValueError('Stored bundle failed CRC or hash verification')
    updates.append(checked)
require_closed()
sign(app)
if rows != read_index(index):
    raise RuntimeError('Bundle index changed while copying. Retry with the game closed.')
# publish_rows also backs up the old index under the lock before a change.
publish_rows(index, updates, replace=True, expected=rows)
print(f'Stored {len(updates)} registrations in {destination}')
