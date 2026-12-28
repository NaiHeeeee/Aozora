# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

"""Export only the opening confirmation illustration with the existing off-screen Raster.exe."""
from pathlib import Path
import subprocess
import sys

from PIL import Image, ImageFilter

here = Path(__file__).resolve().parent
out = here.parents[1] / 'Assets' / 'Resources' / 'LumaDeckSkip.png'
if len(sys.argv) != 2:
    raise SystemExit('Usage: python -I -B ExportSkip.py path/to/Raster.exe')
scale = 4
size = 384 * scale
svg = (here / 'Skip.svg').read_text(encoding='utf-8')
svg = svg.replace('width="384" height="384"', f'width="{size}" height="{size}"', 1)
raw = subprocess.run([Path(sys.argv[1]).resolve(), str(size), str(size)], input=svg.encode(),
                     stdout=subprocess.PIPE, check=True).stdout
art = Image.frombytes('RGBa', (size, size), raw, 'raw', 'BGRa').convert('RGBA')
shadow = Image.new('RGBA', art.size, (24, 70, 117, 0))
shadow.putalpha(art.getchannel('A').filter(ImageFilter.GaussianBlur(4 * scale)).point(lambda a: a * .28))
result = Image.new('RGBA', art.size)
result.paste(shadow, (0, 6 * scale))
result.alpha_composite(art)
result = result.resize((384, 384), Image.Resampling.LANCZOS)
bounds = result.getbbox()
if not bounds or min(*bounds[:2], 384 - bounds[2], 384 - bounds[3]) < 4:
    raise ValueError(f'Illustration empty or clipped: {bounds}')
result.save(out, optimize=True)
print(out.name, result.mode, result.size, bounds, out.stat().st_size)
