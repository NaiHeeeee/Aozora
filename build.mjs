// SPDX-License-Identifier: MPL-2.0
import { mkdir, readFile, writeFile } from 'node:fs/promises'
import { fileURLToPath } from 'node:url'
import { join } from 'node:path'
import { deepStrictEqual } from 'node:assert/strict'
import { renderPage } from './lib/pages.mjs'
import { checkImages, checkRelease, digest, sceneDigest } from './lib/release.mjs'
import { languages, route, routes } from './lib/routes.mjs'

const root = fileURLToPath(new URL('.', import.meta.url))
const config = JSON.parse(await readFile(join(root, 'release.json'), 'utf8'))
const check = process.argv[2] === '--check'
const release = await checkRelease(config, process.argv[check ? 3 : 2])
if (release && await digest(join(root,'media','azusa.png')) !== sceneDigest) {
  throw new Error('The website still is missing or differs from the approved reference')
}
await checkImages(root)

function structure(value) {
  if (typeof value === 'string' && value.trim()) return 'text'
  if (Array.isArray(value)) return value.map(structure)
  if (!value || typeof value !== 'object') throw new Error('Empty or invalid translation')
  return Object.fromEntries(Object.entries(value).map(([key, text]) => [key, structure(text)]))
}

const pages = new Map()
let expected
for (const lang of Object.keys(languages)) {
  const { default: copy } = await import(`./content/${lang}.mjs`)
  expected ??= structure(copy)
  deepStrictEqual(structure(copy), expected)
  for (const page of routes) {
    const html = renderPage(lang, page, copy, config, release)
    if (/undefined|\b[A-Z]:[\\/]|file:\/\/|data:image|<audio|<video|<iframe/i.test(html)) {
      throw new Error('Unexpected page data in ' + route(lang, page))
    }
    pages.set(route(lang, page), html.replace(/^ +\n/gm, ''))
  }
}
pages.set('', `<!doctype html>
<html lang="zh-CN">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width,initial-scale=1">
  <meta http-equiv="refresh" content="0;url=zh-CN/">${release ? '' : '\n  <meta name="robots" content="noindex, nofollow">'}
  <title>晴窗 Aozora</title>
  <link rel="icon" href="assets/aozora.svg">
</head>
<body><nav>${Object.entries(languages).map(([id,name])=>`<a lang="${id}" href="${id}/">${name}</a>`).join(' · ')}</nav></body>
</html>\n`)
for (const [path, html] of pages) {
  const dir = join(root, path)
  if (check) {
    deepStrictEqual(await readFile(join(dir,'index.html'), 'utf8'), html, 'Outdated page at /' + path)
    continue
  }
  await mkdir(dir,{recursive:true})
  await writeFile(join(dir,'index.html'), html)
}
process.stdout.write(`${pages.size - 1} localized pages + entry / ${release ? release.tag : 'local preview'}\n`)
