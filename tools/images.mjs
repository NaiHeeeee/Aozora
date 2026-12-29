// SPDX-License-Identifier: MPL-2.0
// Offline only. Ordinary site builds use the checked-in, verified images.
import { spawnSync } from 'node:child_process'
import { writeFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import { digest, sceneDigest } from '../lib/release.mjs'

const root = new URL('../', import.meta.url)
const original = new URL('media/azusa.png', root)
if (await digest(original) !== sceneDigest) throw new Error('Unexpected source capture')

async function encode(file, args, input) {
  const result = spawnSync('ffmpeg', ['-hide_banner','-loglevel','error',...args,'pipe:1'], {
    input, windowsHide: true, maxBuffer: 8 * 1024 * 1024
  })
  if (result.error) throw result.error
  if (result.status || !result.stdout.length) throw new Error(result.stderr.toString())
  const target = new URL(file, root)
  await writeFile(target, result.stdout)
  process.stdout.write(`${file}  ${result.stdout.length}  ${await digest(target)}\n`)
}

for (const width of [768, 960, 1440, 1920]) {
  await encode(`media/azusa-${width}.webp`, ['-nostdin','-i',fileURLToPath(original),'-frames:v','1',
    '-vf',`scale=${width}:-2:flags=lanczos`,'-c:v','libwebp','-quality','95','-compression_level','4','-f','webp'])
}

// Aozora 1.0.0, LocalCursor.Sample. Coordinates start at the top left.
const outline = [[2.7,2.35], [20.5,18.6], [11,20.5], [2.7,26.65]]
const clamp = x => Math.min(1, Math.max(0, x))
const smooth = x => clamp(x) ** 2 * (3 - 2 * clamp(x))
const mix = (a, b, t) => a.map((v, i) => v + (b[i] - v) * clamp(t))
function distance(x, y) {
  let [ax, ay] = outline.at(-1)
  let d = Infinity, inside = false
  for (const [bx, by] of outline) {
    const dx = bx - ax, dy = by - ay, px = x - ax, py = y - ay
    if ((ay > y) !== (by > y) && px < dx * py / dy) inside = !inside
    const t = clamp((px * dx + py * dy) / (dx * dx + dy * dy))
    d = Math.min(d, Math.hypot(px - dx * t, py - dy * t))
    ax = bx
    ay = by
  }
  return inside ? -d : d
}

function sample(x, y) {
  const d = distance(x, y)
  if (d > 1.3) return [51, 67, 93, d > 2.6 ? .38 * clamp(3.65 - distance(x - .3, y - 1.4)) : 1]
  const violet = smooth((x - 7) / 10)
  if (d >= -1.3) return mix(mix([255,255,255], [224,246,255], y / 26), [241,225,255], violet)
  const sky = smooth((y + .72 * x - 8.5) / 15)
  return mix(mix([123,230,255], [215,240,255], sky), [213,174,255], violet * clamp((y - 11) / 6))
}

const pixels = new Uint8ClampedArray(32 * 32 * 4)
// Accumulate normalized, premultiplied channels in the client's single precision.
const sum = new Float32Array(4)
for (let i = 0; i < 32 * 32; i++) {
  sum.fill(0)
  for (let j = 0; j < 16; j++) {
    const color = sample(i % 32 + (j % 4 + .5) / 4, (i >> 5) + ((j >> 2) + .5) / 4)
    const alpha = color[3] ?? 1
    for (let c = 0; c < 3; c++) sum[c] += Math.fround(color[c] / 255 * alpha)
    sum[3] += alpha
  }
  if (!sum[3]) continue
  for (let c = 0; c < 3; c++) pixels[i * 4 + c] = sum[c] / sum[3] * 255
  pixels[i * 4 + 3] = sum[3] * 255 / 16
}
await encode('assets/arrow.png', ['-f','rawvideo','-pixel_format','rgba','-video_size','32x32',
  '-i','pipe:0','-frames:v','1','-c:v','png','-f','image2pipe'], pixels)
