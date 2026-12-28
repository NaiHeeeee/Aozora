// SPDX-License-Identifier: MPL-2.0
import { createHash } from 'node:crypto'
import { createReadStream } from 'node:fs'
import { readFile, stat } from 'node:fs/promises'
import { join } from 'node:path'

export const repo = 'https://github.com/NaiHeeeee/Aozora'
export const resources = 'https://github.com/NaiHeeeee/Aozora-Resources'
const resourceTag = 'resources-1'
export const library = {
  release: resources + '/releases/tag/' + resourceTag,
  volumes: ['01','02'].map(part => `${resources}/releases/download/${resourceTag}/Aozora-Library-1-${part}.zip`),
  checksums: resources + '/blob/main/releases/' + resourceTag + '.sha256'
}
export const sceneDigest = 'a7672cae8492a2d98f37882ca23a9590c4a057d728e77ce13fc4a5f3bc2a8e47'

// Only links to public shares are rendered. Keep unopened channels null.
function checkMirrors(mirrors) {
  const providers = { baidu: 'pan.baidu.com', drive: 'drive.google.com' }
  for (const kind of ['player', 'full', 'resources']) {
    for (const [key, host] of Object.entries(providers)) {
      const value = mirrors[kind][key]
      if (value === null) continue
      const url = new URL(value)
      if (url.origin !== 'https://' + host || url.username || url.password || url.pathname === '/' ||
          /[<>"'\s]|[?&](?:access_token|token|key|auth|signature)=/i.test(value)) {
        throw new Error('Invalid public share link for ' + kind + '/' + key)
      }
    }
  }
}

export async function digest(path) {
  const hash = createHash('sha256')
  for await (const chunk of createReadStream(path)) hash.update(chunk)
  return hash.digest('hex')
}

// The same approved file identities supply the home CTA and the download page.
// The signed-off hashes must not come from the directory being checked.
export async function checkRelease(config, artifacts) {
  checkMirrors(config.mirrors)
  const { version, player, source, checksums, release } = config
  if (!/^\d+\.\d+\.\d+$/.test(version) || player !== 'Aozora-Windows-x64.zip' ||
      source !== 'Aozora-source.zip' || checksums !== 'SHA256SUMS.txt') {
    throw new Error('Unexpected version or asset names')
  }
  if (release === null) return null
  if (!artifacts || !release || ![version, 'v' + version].includes(release.tag)) {
    throw new Error('Select the approved version tag and matching local directory')
  }
  const list = await readFile(join(artifacts, checksums), 'utf8')
  const sums = new Map()
  for (const line of list.trim().split(/\r?\n/)) {
    const m = /^([a-f0-9]{64})\s+\*?([^/\\]+)$/i.exec(line)
    if (!m || ![source, player].includes(m[2]) || sums.has(m[2])) throw new Error('Invalid checksum list')
    sums.set(m[2], m[1].toLowerCase())
  }
  const files = {}
  for (const name of [player, source, checksums]) {
    const path = join(artifacts, name)
    const info = await stat(path)
    if (!info.isFile() || !info.size) throw new Error('Missing or empty attachment')
    const hash = await digest(path)
    if (release.sha256?.[name] !== hash || (name !== checksums && sums.get(name) !== hash)) {
      throw new Error('Unapproved or mismatched attachment ' + name)
    }
    files[name] = { hash, bytes: info.size }
  }
  return { files, tag: release.tag }
}
