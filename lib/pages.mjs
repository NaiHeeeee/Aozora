// SPDX-License-Identifier: MPL-2.0
import { icon } from './icons.mjs'
import { languages, routes, route, topics } from './routes.mjs'
import { repo, resources, library } from './release.mjs'

const keys = ['Tab', '← / →', 'M', 'Ctrl + E', 'Ctrl + M', 'Ctrl + R']
const help = { folder: 'library', packs: 'offline', silent: 'music', network: 'updates', playback: 'install', exit: 'wallpaper' }
const esc = str => str.replaceAll('&', '&amp;').replaceAll('"', '&quot;').replaceAll('<', '&lt;').replaceAll('>', '&gt;')
const wrap = text => esc(text).replace(/\b(Aozora\.exe|AozoraLibrary|library\.json|resources\.json|Resources|THIRD-PARTY-LICENSES\.txt|LICENSE|SHA-256)\b/g, '<code>$1</code>')

// All links are relative so the generated pages also work below a repository prefix.
export function renderPage(lang, page, copy, config, release, origin = repo) {
  const {nav, brand, character, download:d, changes:c, guide:g, faq:f} = copy
  const root = page === 'home' ? '../' : '../../'
  const url = (name, hash = '') => root + route(lang, name) + (hash ? '#' + hash : '')
  const asset = file => root + 'assets/' + file
  const button = (href, glyph, label, main = false) =>
    `<a class="action${main ? ' primary' : ''}" href="${href}">${icon(glyph)}${label}</a>`
  const related = (href, label) => `<a class="related" href="${href}">${label}${icon('next')}</a>`
  const languageLink = code => root + route(code, page)
  // Match the height-limited stage as well as the narrow-screen layout.
  const sizes = page === 'home'
    ? '(max-width: 730px) 92vw, (max-width: 860px) 89vw, (max-width: 1040px) 83vw, (max-height: 800px) min(77vw, max(590px, 177.78svh - 607px)), (min-width: 1450px) min(80vw, clamp(600px, 145svh - 472px, 1660px)), min(80vw, max(614px, 145svh - 426px))'
    : '(max-width: 730px) 92vw, min(92vw, 1660px, max(676px, 160svh - 535px))'
  const variants = [768,960,1440,1920].map(width => `${root}media/azusa-${width}.webp ${width}w`)
  const scene = `<picture>
          <source type="image/webp" srcset="${variants.join(', ')}" sizes="${sizes}">
          <img class="azusa" width="1920" height="1080" decoding="async" fetchpriority="high" src="${root}media/azusa.png" alt="${esc(copy.image)}">
        </picture>`
  const version = esc(config.version)
  const packageURL = name => `${origin}/releases/download/${release.tag}/${name}`
  const download = () => button(packageURL(config.player), 'windows', copy.windows, true)
  const state = release ? d.ready : d.pending
  const showFull = release && Object.values(config.mirrors.full).some(Boolean)
  const intro = (label, line = '') => `<header class="page-intro"><h1>${label}</h1>${line ? `<p>${line}</p>` : ''}</header>`

  function navLinks(names) {
    return names.map(key => `<a href="${url(key)}"${key === page ? ' aria-current="page"' : ''}>${icon(key)}<span>${nav[key]}</span></a>`).join('')
  }
  function header() {
    const links = ['preview','download','changelog','faq']
    return `<a class="skip" href="#main">${copy.skip}</a>
    <header class="mast" id="top">
      <a class="brand" href="${url('home')}" aria-label="${brand} · ${nav.home}"${page === 'home' ? ' aria-current="page"' : ''}>
        <img width="44" height="44" src="${asset('aozora.svg')}" alt="">${brand}
      </a>
      <nav class="site-nav" aria-label="${copy.menu}">${navLinks(links)}</nav>
      <div class="utilities">
        <label class="language">${icon('globe')}<span>${languages[lang]}</span>${icon('down')}
          <select aria-label="${copy.language}">${Object.entries(languages).map(([id,name]) =>
            `<option lang="${id}" value="${languageLink(id)}"${id === lang ? ' selected' : ''}>${name}</option>`).join('')}</select>
        </label>
        <details class="compact">
          <summary aria-label="${copy.menu}">${icon('menu')}${icon('close')}</summary>
          <nav aria-label="${copy.menu}">${navLinks(['download','changelog','guide','faq'])}</nav>
        </details>
      </div>
    </header>`
  }

  function home() {
    return `<h1>${copy.headline[0]}${lang === 'en' ? ' ' : ''}<span>${copy.headline[1]}</span></h1>
      <div class="actions">${release ? download() + button(url('guide'),'guide',copy.start)
        : button(url('guide'),'guide',copy.start,true) + button(url('download'),'windows',nav.download)}</div>
      <p class="requirements"><span>Windows x64</span> <span>${copy.needs}</span> <a href="${url('download','resources')}">${copy.resources}</a></p>
      <a class="scene-link" href="${url('preview')}">
        <figure>${scene}<figcaption><strong>${character}</strong><span>${nav.preview}${icon('next')}</span></figcaption></figure>
      </a>`
  }

  function preview() {
    return `<div class="scene-heading">
        <a href="${url('home')}">${icon('back')}${nav.home}</a>
        <h1>${character}</h1>
        <a class="open-image" href="${root}media/azusa-1920.webp">${icon('expand')}${copy.enlarge}</a>
      </div>
      <figure>
        <a class="still open-image" href="${root}media/azusa-1920.webp" aria-label="${copy.enlarge} · ${character}">${scene}</a>
        <figcaption>${copy.caption}</figcaption>
      </figure>
      <div class="topics" role="tablist" aria-label="${nav.preview}">
        ${topics.map((topic,i) => `<button type="button" role="tab" id="tab-${topic}" aria-controls="${topic}" aria-selected="${i === 0}" tabindex="${i === 0 ? 0 : -1}">${icon(topic)}${copy.features[i][0]}</button>`).join('')}
      </div>
      ${topics.map((topic,i) => `<section role="tabpanel" aria-labelledby="tab-${topic}" id="${topic}"${i ? ' hidden' : ''}>
        <p>${copy.features[i][1]}</p>${related(url('guide',topic),copy.learn)}</section>`).join('')}
      <dialog id="lightbox" aria-labelledby="image-title">
        <div class="bar"><strong id="image-title">${character}</strong>
          <button type="button" class="zoom" aria-pressed="false" aria-label="${copy.actual}" data-fit="${copy.fit}" data-actual="${copy.actual}">1:1</button>
          <button type="button" class="dismiss" aria-label="${copy.close}" autofocus>${icon('close')}</button>
        </div>
        <div class="photo" tabindex="0" role="group" aria-label="${copy.zoomHelp}"></div>
        <p role="status" data-error="${esc(copy.zoomError)}">${copy.zoomHelp}</p>
      </dialog>`
  }

  function channels(kind) {
    const main = kind === 'player' && release ? packageURL(config.player) : kind === 'resources' ? library.release : null
    const mirrors = kind === 'resources' || release ? config.mirrors[kind] : {}
    const code = mirrors.baidu && new URL(mirrors.baidu).searchParams.get('pwd')
    const list = [
      ['github', 'GitHub Releases', 'code', main],
      ['baidu', d.baidu, 'cloud', mirrors.baidu],
      ['drive', 'Google Drive', 'drive', mirrors.drive]
    ].filter(([, , , href]) => href)
    if (!list.length) return ''
    return `<div class="channels" data-kind="${kind}">${list.map(([id,name,glyph,href]) =>
      `<a class="channel" data-provider="${id}" href="${esc(href)}" rel="noreferrer">${icon(glyph)}<span>${name}${id === 'baidu' && code ? `<small class="share-code">${d.shareCode} ${esc(code)}</small>` : ''}</span>${icon(id === 'github' && kind === 'player' ? 'download' : 'external')}</a>`).join('')}</div>`
  }

  function downloads() {
    return `${intro(nav.download)}
      <section class="player-sheet" id="player">
        <div class="player-name">${icon('windows')}<div><h2>${d.player}</h2>
          <p class="file-version">Aozora ${version} · x64</p></div></div>
        <span class="state">${state}</span>
        <p>${d.note}${release ? '' : ` <a class="get-library" href="#resources">${d.before}${icon('down')}</a>`}</p>
        ${channels('player')}
        <div class="actions">${related(url('guide','install'),copy.start)}${related(url('changelog'),nav.changelog)}</div>
        ${release ? `<code class="checksum">${d.githubPlayer} · SHA-256 · ${release.files[config.player].hash}</code>` : ''}
      </section>
      ${showFull ? `<section class="text-block collection" id="full">
        <h2>${d.full}</h2><p>${d.fullInfo}</p>
        ${channels('full')}
        ${related(url('guide','full'),d.openFull)}
      </section>` : ''}
      <section class="text-block collection" id="resources">
        <h2>${d.library}</h2><p>${d.libraryInfo}</p>
        <div class="volumes">${d.volumes.map((label,i) =>
          `<a class="channel" href="${library.volumes[i]}" rel="noreferrer">${icon('download')}<span>${label}</span><small>ZIP</small></a>`).join('')}</div>
        ${channels('resources')}
        <div class="actions">
          <a class="related" rel="noreferrer" href="${library.checksums}">${d.librarySums}${icon('external')}</a>
          ${related(url('guide','library'),d.openLibrary)}
        </div>
      </section>
      <section class="files">
        <h2>${d.bundle}</h2>
        ${[[config.source,'code',d.source,d.sourceNote],[config.checksums,'check',d.sums,d.sumsNote]].map(([name,glyph,title,note]) =>
          `<div class="file">${icon(glyph)}<div><h3>${title}</h3><p>${note}</p>
          ${release ? `<code>${name}</code>` : ''}</div>
          ${release ? `<a class="file-link" aria-label="${title}" href="${packageURL(name)}">${icon('download')}</a>` : `<span>${d.pending}</span>`}</div>`).join('')}
      </section>
      <section id="verify" class="text-block"><h2>${d.verify}</h2><p>${d.check}</p>
        ${release && (showFull || Object.values(config.mirrors.player).some(Boolean)) ? `<p>${d.mirrorCheck}</p>` : ''}
        <pre><code>Get-FileHash .\\${config.player} -Algorithm SHA256
Get-FileHash .\\${config.source} -Algorithm SHA256</code></pre><p>${d.integrity}</p>
      </section>`
  }

  function changelog() {
    return `${intro(nav.changelog,release ? c.live : c.intro)}
      <article class="release">
        <header><h2>Aozora ${version}</h2><span class="state">${release ? c.published : c.next}</span></header>
        ${c.items.map(([title,note],i) => `<section><span>${icon(['music','wallpaper','check'][i])}</span>
          <div><h3>${title}</h3><p>${note}</p></div></section>`).join('')}
        <aside><h3>${c.upgrade}</h3><p>${c.warning}</p></aside>
        <div class="actions">${button(url('download'),'windows',nav.download,true)}
        ${release ? related(origin + '/releases/tag/' + release.tag,c.notes) : related(url('guide','updates'),g.sections.updates[0])}</div>
      </article>`
  }

  function readingPage() {
    const sections = Object.entries(copy[page].sections).filter(([id]) => id !== 'full' || showFull)
    const outside = (href, label) => `<a class="related" rel="noreferrer" href="${href}">${label}${icon('external')}</a>`
    const extra = {
      project: outside(repo,repo) + (release ? '' : `<p class="access-note">${copy.license.pending}</p>`),
      covered: outside('https://www.mozilla.org/en-US/MPL/2.0/', 'Mozilla Public License 2.0'),
      companion: related(url('download','verify'),d.verify),
      tooling: outside(resources,resources),
      spine: outside('https://en.esotericsoftware.com/spine-runtimes-license', 'Spine Runtimes License Agreement') +
        outside('https://en.esotericsoftware.com/spine-editor-license', 'Spine Editor License Agreement'),
      rights: related(url('privacy','scope'),nav.privacy),
      site: outside('https://docs.github.com/en/site-policy/privacy-policies/github-general-privacy-statement',copy.privacy.github) +
        outside('https://developers.cloudflare.com/speed/observatory/rum-beacon/','Cloudflare Web Analytics'),
      service: outside('https://unity.com/legal/privacy-policy',copy.privacy.unity),
      scope: related(url('license','rights'),nav.license),
      online: related(url('guide','updates'),g.sections.updates[0]),
      full: related(url('download','full'),d.full),
      install: related(url('download','verify'),d.verify),
      offline: related(url('faq','packs'),f.items.packs[0]),
      prepare: related(url('download','resources'),copy.resources),
      updates: `<p>${g.updateSteps}</p>`,
      shortcuts: `<dl class="keys">${keys.map((key,i) => `<div><dt><kbd>${key}</kbd></dt><dd>${g.keys[i]}</dd></div>`).join('')}</dl>`,
      safety: related(url('privacy','control'),nav.privacy)
    }
    return `${intro(nav[page],copy[page].intro)}
      <div class="manual">
        <nav aria-label="${copy.contents}"><h2>${copy.contents}</h2>
        ${sections.map(([id,[title]]) => `<a href="#${id}">${title}</a>`).join('')}</nav>
        <article>${sections.map(([id,[title,...paragraphs]]) =>
          `<section id="${id}"><h2>${title}</h2>${paragraphs.map(text => `<p>${wrap(text)}</p>`).join('')}${extra[id] || (topics.includes(id) ? related(url('preview',id),nav.preview) : '')}</section>`).join('')}</article>
      </div>`
  }

  function faq() {
    return `${intro(nav.faq,f.intro)}
      <div class="questions">
        ${Object.entries(f.items).map(([id,[title,note]]) => `<details id="${id}">
          <summary>${title}${icon('plus')}</summary>
          <div class="answer"><p>${wrap(note)}</p><div class="answer-actions">
            ${related(url('guide',help[id]),f.more)}
            <button class="share" type="button" data-copied="${f.copied}" data-manual="${f.manual}">${icon('link')}<span>${f.share}</span></button>
          </div><div class="share-result" role="status"></div></div>
        </details>`).join('')}
      </div>
      <div class="actions">${button(url('guide'),'guide',nav.guide,true)}</div>`
  }

  const title = page === 'home' ? copy.title : nav[page]
  const main = { home, preview, download: downloads, changelog, guide: readingPage, faq, privacy: readingPage, license: readingPage }[page]
  return `<!doctype html>
<html lang="${lang}">
<head>
  <meta charset="utf-8">
  <meta name="viewport" content="width=device-width, initial-scale=1">
  <meta name="theme-color" content="#e5f5ff">
  <meta name="description" content="${esc(copy[page]?.intro || copy.description)}">
  ${release ? '' : '<meta name="robots" content="noindex, nofollow">'}
  <title>${title} · ${brand}</title>
  ${Object.keys(languages).map(id=>`<link rel="alternate" hreflang="${id}" href="${languageLink(id)}">`).join('\n  ')}
  <link rel="icon" href="${asset('aozora.svg')}">
  <link rel="stylesheet" href="${asset('site.css')}">
  <script data-cfasync="false" defer src="${asset('site.js')}"></script>
</head>
<body class="${page}">
  ${header()}
  <main id="main">${main()}</main>
  <footer>
    <nav aria-label="${copy.menu}">${routes.filter(k=>k!==page || k==='privacy' || k==='license').map(k=>`<a href="${url(k)}"${k===page?' aria-current="page"':''}>${nav[k]}</a>`).join('')}</nav>
    <div><p>${copy.disclaimer}</p><a href="#top" aria-label="${copy.top}">${icon('up')}</a></div>
  </footer>
</body>
</html>\n`
}
