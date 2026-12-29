// SPDX-License-Identifier: MPL-2.0
// Serve only the static pages, their public dependencies and one verified local still.
import { createServer } from 'node:http'
import { readFile } from 'node:fs/promises'
import { createHash } from 'node:crypto'
import { fileURLToPath } from 'node:url'
import { resolve, extname } from 'node:path'
import { languages, routes, route } from './lib/routes.mjs'
import { checkImages, imageHashes, sceneDigest } from './lib/release.mjs'

const types = {'.html':'text/html; charset=utf-8', '.css':'text/css; charset=utf-8', '.js':'text/javascript; charset=utf-8', '.svg':'image/svg+xml', '.png':'image/png', '.webp':'image/webp'}
const prefix = '/Aozora/'
const pages = new Set(['index.html','assets/aozora.svg','assets/site.css','assets/site.js','assets/pointer.js','LICENSE', ...Object.keys(imageHashes)])
for (const lang of Object.keys(languages)) for (const page of routes) pages.add(route(lang, page) + 'index.html')

export async function preview(root, scene, port) {
  const picture = await readFile(scene)
  if (createHash('sha256').update(picture).digest('hex') !== sceneDigest) {
    throw new Error('The selected Azusa capture does not match the reference PNG')
  }
  await checkImages(root)
  const server = createServer(async (request, response) => {
    response.setHeader('Cache-Control', 'no-store')
    response.setHeader('X-Content-Type-Options','nosniff')
    response.setHeader('Referrer-Policy','no-referrer')
    response.setHeader('Content-Security-Policy', "default-src 'self'; object-src 'none'; base-uri 'none'; frame-ancestors 'none'")
    const path = request.url.split('?')[0]
    const fail = code => { response.writeHead(code); response.end() }
    if (!['GET','HEAD'].includes(request.method)) return fail(405)
    if (request.headers.host !== '127.0.0.1:' + server.address().port) return fail(403)
    if (path === '/' || path === '/Aozora' || pages.has(path.slice(prefix.length)+'/index.html') && path.startsWith(prefix)) {
      response.writeHead(302,{ Location:path === '/' || path === '/Aozora' ? prefix : path + '/' })
      return response.end()
    }
    if (!path.startsWith(prefix)) return fail(404)
    const key = path.slice(prefix.length) + (path.endsWith('/') ? 'index.html' : '')
    if (!pages.has(key) && key !== 'media/azusa.png') return fail(404)
    try {
      const content = key === 'media/azusa.png' ? picture : await readFile(resolve(root, key))
      response.writeHead(200,{'Content-Type':types[extname(key)] || 'text/plain; charset=utf-8','Content-Length':content.length})
      response.end(request.method === 'HEAD' ? undefined : content)
    } catch { fail(404) }
  })
  await new Promise((ok,fail) => server.once('error',fail).listen(port,'127.0.0.1',ok))
  return server
}

if (process.argv[1] === fileURLToPath(import.meta.url)) {
  if (!process.argv[2]) throw new Error('Usage: node preview.mjs <verified PNG> [port]')
  const server = await preview(fileURLToPath(new URL('.', import.meta.url)), process.argv[2], Number(process.argv[3] ?? 4187))
  process.stdout.write(`http://127.0.0.1:${server.address().port}${prefix}\n`)
}
