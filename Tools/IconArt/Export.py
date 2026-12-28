# SPDX-License-Identifier: MPL-2.0
#
# This Source Code Form is subject to the terms of the Mozilla Public
# License, v. 2.0. If a copy of the MPL was not distributed with this
# file, You can obtain one at https://mozilla.org/MPL/2.0/.
# Copyright (c) 2026 NaiHe

"""Compile the interface masks and colorful dock from the editable SVG sheets."""
import argparse
from pathlib import Path
import re
import subprocess
import xml.etree.ElementTree as ET

from PIL import Image, ImageFilter

HERE = Path(__file__).resolve().parent
ASSETS = HERE.parents[1] / 'Assets'
TARGET = ASSETS / 'Resources' / 'LumaDeckUiAtlas.png'
SCALE = 3
WIDTH, HEIGHT = 1008, 840
TILES = (('standard', 9, 112, 0), ('compact', 18, 56, 672))
DOCK = ('Picture', 'Album', 'Camera', 'Library')


def check_svg(svg):
    source = (ASSETS / 'Player' / 'UiArt.cs').read_text(encoding='utf-8-sig')
    names = re.search(r'enum UiIcon\s*\{([^}]+)\}', source)[1].split(',')
    names = [name.strip() for name in names]
    if len(set(names)) != 54 or len(names) != 54:
        raise ValueError('Update both atlas layouts and UiArt.Draw when changing the icon count.')
    doc = ET.fromstring(svg)
    ids = [node.get('id') for node in doc.iter() if node.get('id')]
    if len(set(ids)) != len(ids):
        raise ValueError('Duplicate id in Icons.svg')
    for ref in re.findall(r'xlink:href="([^"]+)"|url\(([^)]+)\)', svg):
        target = ''.join(ref)
        if not target.startswith('#') or target[1:] not in ids:
            raise ValueError('Unknown SVG reference ' + target)
    for key, columns, _, _ in TILES:
        prefix = '#sp-' if key == 'standard' else '#sp-mini-'
        actual = [(e.get('{http://www.w3.org/1999/xlink}href'), int(e.get('x')), int(e.get('y')))
                  for e in doc.find(f'./*[@id="{key}"]')]
        expected = [(prefix + n.lower(), 3 + (i % columns) * 70, 3 + (i // columns) * 70)
                    for i, n in enumerate(names)]
        if actual != expected:
            raise ValueError(key + ' sheet order or spacing differs from UiIcon')
    return names


def rasterize(svg, renderer, height=HEIGHT):
    w, h = WIDTH * SCALE, height * SCALE
    svg = svg.replace(f'width="{WIDTH}" height="{height}"', f'width="{w}" height="{h}"', 1)
    pixels = subprocess.run([renderer, str(w), str(h)], input=svg.encode(), stdout=subprocess.PIPE,
                            check=True).stdout
    # Direct2D's memory layout is premultiplied, top row first.
    return Image.frombytes('RGBa', (w, h), pixels, 'raw', 'BGRa')


def finish_cell(tile, cell, shadowed):
    alpha = tile.getchannel('a')
    bounds = alpha.getbbox()
    if not bounds or min(*bounds[:2], tile.width - bounds[2], tile.height - bounds[3]) == 0:
        raise ValueError(f'Empty or clipped silhouette, bounds {bounds}')
    # Keep the original cool drop shadow inside its own slot, with a transparent gutter.
    result = tile.convert('RGBA')
    if shadowed:
        shadow = Image.new('RGBA', tile.size, (35, 73, 113, 0))
        blur = alpha.filter(ImageFilter.GaussianBlur(cell * SCALE / 68))
        shadow.putalpha(blur.point(lambda a: a * .21))
        underlay = Image.new('RGBA', tile.size)
        underlay.paste(shadow, (0, round(cell * SCALE * .03)))
        result = Image.alpha_composite(underlay, result)
    # A non-ringing outer edge keeps the hollow heart transparent inside.
    kernel = Image.Resampling.LANCZOS if shadowed else Image.Resampling.BICUBIC
    result = result.resize((cell, cell), kernel)
    gutter = 2
    output = Image.new('RGBA', result.size)
    output.paste(result.crop((gutter, gutter, cell - gutter, cell - gutter)), (gutter, gutter))
    return output


def dock_cell(tile, name):
    # Fit the actual silhouette, not the SVG view box. Preserve the camera's wider shape.
    art = tile.crop(tile.getchannel('a').getbbox())
    height = {'Camera': 82, 'Library': 86}.get(name, 88) * SCALE
    art = art.resize((round(art.width * height / art.height), height), Image.Resampling.LANCZOS)
    if name == 'Library':
        art = art.rotate(13, Image.Resampling.BICUBIC, expand=True)
    canvas = Image.new('RGBA', (128 * SCALE, 128 * SCALE))
    # The rounded note ends two pixels above the other colored contours.
    baseline = 110 if name == 'Album' else 108
    canvas.paste(art.convert('RGBA'), ((canvas.width - art.width) // 2, baseline * SCALE - art.height))
    rim = Image.new('RGBA', canvas.size, 'white')
    rim.putalpha(canvas.getchannel('A').filter(ImageFilter.MaxFilter(6 * SCALE + 1)))
    return finish_cell(Image.alpha_composite(rim, canvas).convert('RGBa'), 128, True)


def export(renderer, proof):
    svg = (HERE / 'Icons.svg').read_text(encoding='utf-8')
    names = check_svg(svg)
    raster = rasterize(svg, renderer)
    controls = (HERE / 'Controls.svg').read_text(encoding='utf-8')
    positions = [(name, f'translate({i % 9 * 24} {i // 9 * 24})') for i, name in enumerate(names)]
    if [(e.get('id'), e.get('transform')) for e in ET.fromstring(controls)] != positions:
        raise ValueError('Controls.svg grid differs from UiIcon')
    lines = rasterize(controls, renderer, 672)
    mask = Image.new('L', (WIDTH, HEIGHT))
    dock = Image.new('RGBA', (128 * len(DOCK), 128))
    step = 112 * SCALE
    for key, columns, cell, top in TILES:
        seen = set()
        tiles = []
        for i, name in enumerate(names):
            x, y = (i % columns) * cell, top + (i // columns) * cell
            # Export both sizes from the same vector edges, without a second resize.
            bounds = (i % 9 * step, i // 9 * step, (i % 9 + 1) * step, (i // 9 + 1) * step)
            try:
                tile = finish_cell(lines.crop(bounds), cell, False).getchannel('A')
                if key == 'standard' and name in DOCK:
                    dock.paste(dock_cell(raster.crop(bounds), name), (128 * DOCK.index(name), 0))
            except ValueError as error:
                raise ValueError(f'{key}/{name}: {error}') from error
            # Direct2D rounds vector edges independently. Mirror the final pixels exactly.
            if name == 'Right':
                tile = tiles[names.index('Left')].transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            if tile.tobytes() in seen:
                raise ValueError(f'Duplicate raster tile {key}/{name}')
            seen.add(tile.tobytes())
            mask.paste(tile, (x, y))
            tiles.append(tile)
        if proof:
            proof.mkdir(parents=True, exist_ok=True)
            preview(tiles, key, proof)
    atlas = Image.new('RGBA', mask.size, 'white')
    atlas.putalpha(mask)
    atlas.save(TARGET, optimize=True)
    dock.save(TARGET.with_name('LumaDeckDock.png'), optimize=True)
    print(f'{len(names)} icons x {len(TILES)} sizes, {WIDTH} x {HEIGHT}, {TARGET.stat().st_size} bytes')


def preview(tiles, key, directory):
    sizes = [72, 36] if key == 'standard' else [32, 24, 18, 14]
    columns = 9
    rows = (len(tiles) + columns - 1) // columns
    width = columns * (sizes[0] + 12)
    height = rows * sum(size + 10 for size in sizes)
    sheet = Image.new('RGBA', (width, 2 * height), '#f5fbff')
    sheet.paste('#1b3c5f', (0, height, width, height * 2))
    top = 0
    for size in sizes:
        step = width // columns
        for i, tile in enumerate(tiles):
            alpha = tile.resize((size, size), Image.Resampling.LANCZOS)
            x = step * (i % columns) + (step - size) // 2
            y = top + (i // columns) * (size + 10) + 5
            sheet.paste('#007cb4', (x, y, x + size, y + size), alpha)
            sheet.paste('white', (x, y + height, x + size, y + height + size), alpha)
        top += rows * (size + 10)
    sheet.convert('RGB').save(directory / (key + '.png'))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--renderer', required=True, type=Path, help='Path to the compiled Raster.exe')
    parser.add_argument('--proof', type=Path, help='Optional preview directory outside Assets')
    args = parser.parse_args()
    export(args.renderer.resolve(), args.proof)
